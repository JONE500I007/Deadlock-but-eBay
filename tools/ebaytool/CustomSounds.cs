// Custom sounds (custom_items/custom_items.json, "sounds"): an .ogg / .wav / .mp3 file becomes a game sound (.vsnd_c, an MP3 stream like the
// game's own) plus a soundevent (added to soundevents/powerups.vsndevts_c) the Broker plugin plays by name.
// The .vsnd_c is a copy of one of the game's sound files with its numbers changed and our MP3 data at the end (the same layout as the game's).
using System.Text;
using System.Text.Json.Nodes;
using NAudio.Lame;
using NAudio.Wave;
using NVorbis;
using SteamDatabase.ValvePak;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

static class CustomSounds
{
    // the donors: a game MP3 sound and a small soundevent file
    const string DonorSound = "sounds/mods/weapon/backstabber/backstabber_damage_tick_02.vsnd_c";
    // our events are added to one of the game's own soundevent files (the game loads those through its manifests; a new file of our own is not loaded)
    const string DonorEvents = "soundevents/powerups.vsndevts_c";
    // Deadlock: 1 m = 52.49 game units
    const double UnitsPerMeter = 52.49;

    public static JsonArray? Load(string root)
    {
        var path = Path.Combine(root, "custom_items", "custom_items.json");
        return File.Exists(path) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path), null, CustomItems.JsonOpts)?["sounds"] as JsonArray : null;
    }

    static byte[] Read(Package pak, string path)
    {
        pak.ReadEntry(pak.FindEntry(path) ?? throw new FileNotFoundException(path), out var bytes);
        return bytes;
    }

    // audio file -> (mp3 bytes, rate, channels, samples per channel)
    static (byte[] Mp3, int Rate, int Channels, int Samples) ToMp3(string file)
    {
        var pcm = new MemoryStream();
        int rate, channels;
        if (file.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            {
                // an .mp3 is decoded to PCM first (the tool then makes the game's MP3 from it, like for an .ogg)
                using var mp3In = new Mp3FileReader(file);
                rate = mp3In.WaveFormat.SampleRate; channels = mp3In.WaveFormat.Channels;
                mp3In.CopyTo(pcm);
            }
        else if (file.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            using var ogg = new VorbisReader(file);
            rate = ogg.SampleRate; channels = ogg.Channels;
            var buffer = new float[rate * channels];
            int read;
            while ((read = ogg.ReadSamples(buffer, 0, buffer.Length)) > 0)
                for (var i = 0; i < read; i++)
                {
                    var s = (short)Math.Clamp((int)Math.Round(buffer[i] * 32767f), short.MinValue, short.MaxValue);
                    pcm.WriteByte((byte)(s & 0xFF)); pcm.WriteByte((byte)((s >> 8) & 0xFF));
                }
        }
        else
        {
            using var wav = new WaveFileReader(file);
            rate = wav.WaveFormat.SampleRate; channels = wav.WaveFormat.Channels;
            if (wav.WaveFormat.BitsPerSample != 16) throw new InvalidDataException($"{file}: only 16-bit .wav is supported (use .ogg or .mp3)");
            wav.CopyTo(pcm);
        }
        if (channels > 2) throw new InvalidDataException($"{file}: {channels} channels (mono or stereo only)");
        var samples = (int)(pcm.Length / 2 / channels);
        var mp3Out = new MemoryStream();
        using (var writer = new LameMP3FileWriter(mp3Out, new WaveFormat(rate, 16, channels), 128))
            writer.Write(pcm.GetBuffer(), 0, (int)pcm.Length);
        return (mp3Out.ToArray(), rate, channels, samples);
    }

    // a resource file with one block replaced and (optionally) stream data after the blocks, in the game's own layout
    static byte[] Reassemble(byte[] file, uint replaceType, byte[] newData, byte[]? tail)
    {
        var blockOffset = BitConverter.ToUInt32(file, 8);
        var blockCount = BitConverter.ToInt32(file, 12);
        var blocks = new List<(uint type, byte[] data)>();
        for (var i = 0; i < blockCount; i++)
        {
            var entry = 8 + (int)blockOffset + i * 12;
            var type = BitConverter.ToUInt32(file, entry);
            var off = entry + 4 + (int)BitConverter.ToUInt32(file, entry + 4);
            var size = (int)BitConverter.ToUInt32(file, entry + 8);
            blocks.Add((type, type == replaceType ? newData : file.AsSpan(off, size).ToArray()));
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0u);
        w.Write(BitConverter.ToUInt16(file, 4));
        w.Write(BitConverter.ToUInt16(file, 6));
        w.Write(8u);
        w.Write(blockCount);
        var table = ms.Position;
        foreach (var b in blocks) { w.Write(b.type); w.Write(0u); w.Write(0u); }
        for (var i = 0; i < blocks.Count; i++)
        {
            if (blocks[i].data.Length > 0) while (ms.Position % 16 != 0) w.Write((byte)0); // an empty block (DATA) stays where it is, like the game's
            var start = ms.Position;
            w.Write(blocks[i].data);
            var end = ms.Position;
            ms.Position = table + i * 12 + 4;
            w.Write((uint)(start - (table + i * 12 + 4)));
            w.Write((uint)blocks[i].data.Length);
            ms.Position = end;
        }
        ms.Position = 0;
        w.Write((uint)ms.Length);   // the size without the stream data, as the game's files have it
        ms.Position = ms.Length;
        if (tail != null) w.Write(tail);
        return ms.ToArray();
    }

    // sets a number in the same kind the file already has it
    static void SetNumber(KVObject parent, string name, double value)
    {
        parent[name] = parent[name].ValueType switch
        {
            KVValueType.UInt32 => new KVObject((uint)value),
            KVValueType.Int32 => new KVObject((int)value),
            KVValueType.Int64 => new KVObject((long)value),
            KVValueType.UInt64 => new KVObject((ulong)value),
            KVValueType.FloatingPoint => new KVObject((float)value),
            KVValueType.FloatingPoint64 => new KVObject(value),
            _ => new KVObject((int)value),
        };
    }

    public static string Build(JsonArray sounds, string root, Package gamePak, Dictionary<string, byte[]> outFiles)
    {
        var report = new StringBuilder();
        var events = new List<(string Name, string Vsnd, double Duration, double Volume, int FalloffMin, int FalloffMax)>();
        // "game_vsnd": [paths]: an event of our own that plays the game's own sound files (a game event is not always loaded or played the way we need: ours is)
        var gameEvents = new List<(string Name, string[] Files, double Duration, double Volume, int FalloffMin, int FalloffMax)>();
        foreach (var node in sounds)
        {
            var def = node!.AsObject();
            if (def["game_vsnd"] is JsonArray gameFiles)
            {
                var fullM = def["full_volume_m"]?.GetValue<double>() ?? 7.5;
                var fadeM = def["fade_out_m"]?.GetValue<double>() ?? 30;
                gameEvents.Add(((string)def["event"]!, gameFiles.Select(f => (string)f!).ToArray(), def["duration"]?.GetValue<double>() ?? 2,
                    def["volume"]?.GetValue<double>() ?? 0, (int)Math.Round(fullM * UnitsPerMeter), (int)Math.Round(fadeM * UnitsPerMeter)));
                report.AppendLine($"== custom sound {(string)def["event"]!}: the game's own {string.Join(", ", gameFiles.Select(f => Path.GetFileName((string)f!)))}");
                continue;
            }
            var file = Path.Combine(root, ((string)def["file"]!).Replace('/', Path.DirectorySeparatorChar));
            var eventName = (string)def["event"]!;
            var stem = Path.GetFileNameWithoutExtension(file).ToLowerInvariant(); // (the game looks resource paths up in lower case: a file named Indomitable_proc_01.mp3 would not be found)
            var (mp3, rate, channels, samples) = ToMp3(file);
            var duration = (double)samples / rate;

            // the sound file: the game's own sound file with our numbers and our MP3 data at the end
            var donor = Read(gamePak, DonorSound);
            var res = new Resource { FileName = DonorSound };
            res.Read(new MemoryStream(donor));
            var ctrl = (BinaryKV3)res.Blocks.First(b => b.Type == BlockType.CTRL);
            var sound = ctrl.Data.Root["m_vSound"];
            SetNumber(sound, "m_nRate", rate);
            SetNumber(sound, "m_nChannels", channels);
            SetNumber(sound, "m_nSampleCount", samples);
            SetNumber(sound, "m_flDuration", duration);
            SetNumber(sound, "m_nStreamingSize", mp3.Length);
            using var ctrlStream = new MemoryStream();
            ctrl.Serialize(ctrlStream);
            var vsndPath = $"sounds/custom/{stem}.vsnd_c";
            outFiles[vsndPath] = Reassemble(donor, 0x4C525443 /* CTRL */, ctrlStream.ToArray(), mp3);

            var full = def["full_volume_m"]?.GetValue<double>() ?? 7.5;
            var fade = def["fade_out_m"]?.GetValue<double>() ?? 30;
            events.Add((eventName, vsndPath.Replace(".vsnd_c", ".vsnd"), duration, def["volume"]?.GetValue<double>() ?? 0,
                (int)Math.Round(full * UnitsPerMeter), (int)Math.Round(fade * UnitsPerMeter)));
            report.AppendLine($"== custom sound {eventName}: {Path.GetFileName(file)} -> {vsndPath} ({duration:0.00} s, {rate} Hz, {channels} ch, {mp3.Length} bytes MP3), full volume to {full} m, gone at {fade} m");
        }

        // the soundevent file: the game's own file with our events added
        var evDonor = Read(gamePak, DonorEvents);
        var evRes = new Resource { FileName = DonorEvents };
        evRes.Read(new MemoryStream(evDonor));
        var evRoot = ((BinaryKV3)evRes.DataBlock!).Data.Root;
        // (the file keeps its own events)
        foreach (var e in events)
        {
            var ev = KVObject.Collection();
            ev["base"] = new KVObject("Base.Mod");
            ev["volume"] = new KVObject(e.Volume);
            ev["volume_falloff_min"] = new KVObject(e.FalloffMin);   // full volume up to here, then it fades with the distance
            ev["volume_falloff_max"] = new KVObject(e.FalloffMax);   // and is gone here
            ev["vsnd_files"] = new KVObject(e.Vsnd);
            ev["vsnd_duration"] = new KVObject((float)e.Duration);
            evRoot[e.Name] = ev;
        }
        foreach (var e in gameEvents)
        {
            var ev = KVObject.Collection();
            ev["base"] = new KVObject("Base.Mod");
            ev["volume"] = new KVObject(e.Volume);
            ev["volume_falloff_min"] = new KVObject(e.FalloffMin);
            ev["volume_falloff_max"] = new KVObject(e.FalloffMax);
            var list = KVObject.Array();
            foreach (var f in e.Files) list.Add(new KVObject(f));
            ev["vsnd_files"] = list;
            ev["vsnd_duration"] = new KVObject((float)e.Duration);
            evRoot[e.Name] = ev;
        }
        using var evStream = new MemoryStream();
        evRes.DataBlock!.Serialize(evStream);
        outFiles[DonorEvents] = Reassemble(evDonor, 0x41544144 /* DATA */, evStream.ToArray(), null);
        return report.ToString();
    }
}
