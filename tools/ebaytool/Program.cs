// Deadlock eBay tool
//   items : read the shop items from the game (abilities.vdata + English names) -> tools/ebayplugin/Items.g.cs
//   pack  : GameBanana zip: client/ = Deadworks UI VPK (for the HUD panel), server/ = plugin + server files, README.
//           --install also copies the UI VPK into game\citadel\addons and the plugin into Deadworks' plugins folder
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

var root = Directory.GetCurrentDirectory();
var jsonOpts = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
var cfg = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "config.json")), null, jsonOpts)!.AsObject();
var gameDir = (string?)cfg["game_dir"] ?? @"D:\Steam\steamapps\common\Deadlock\game\citadel";
var uiVpkName = (string?)cfg["ui_vpk_name"] ?? "pak92_dir.vpk";
var outDir = Path.Combine(root, "out");
Directory.CreateDirectory(outDir);

if (args.Length == 0) { Console.WriteLine("usage: ebaytool items | pack [--install]"); return 1; }
return args[0] switch {
	"items" => Items(),
	"pack" => Pack(args.Contains("--install")),
	_ => 1,
};

int Items()
{
	using var gamePak = new Package();
	gamePak.Read(Path.Combine(gameDir, "pak01_dir.vpk"));
	ValveKeyValue.KVObject LoadVData(string path)
	{
		var entry = gamePak.FindEntry(path) ?? throw new FileNotFoundException(path);
		gamePak.ReadEntry(entry, out var bytes);
		var res = new Resource { FileName = path };
		res.Read(new MemoryStream(bytes));
		return ((BinaryKV3)res.DataBlock!).Data.Root;
	}
	var data = LoadVData("scripts/abilities.vdata_c");
	var heroData = LoadVData("scripts/heroes.vdata_c");

	// English item names: "upgrade_endurance"  "Extra Regen"
	var names = new Dictionary<string, string>();
	var locFile = Path.Combine(gameDir, "resource", "localization", "citadel_gc_mod_names", "citadel_gc_mod_names_english.txt");
	foreach (var line in File.ReadLines(locFile))
		if (Regex.Match(line, "^\\s*\"([^\"]+)\"\\s+\"([^\"]*)\"") is { Success: true } m) names[m.Groups[1].Value] = m.Groups[2].Value;

	string? Str(ValveKeyValue.KVObject o, string key) => o.TryGetValue(key, out var v) ? (string)v : null;
	// some items store their flags as text ("true"), others as bools
	bool Flag(ValveKeyValue.KVObject o, string key) => o.TryGetValue(key, out var v) && v.ToString(null) is "true" or "True" or "1";
	// panorama:"file://{images}/items/vitality/extra_regen.psd"  ->  file://{images}/items/vitality/extra_regen.psd
	string Image(string? s) => (s ?? "").Replace("panorama:", "").Trim('"');
	var slots = new Dictionary<string, string> { ["EItemSlotType_WeaponMod"] = "Weapon", ["EItemSlotType_Armor"] = "Vitality", ["EItemSlotType_Tech"] = "Spirit" };

	var items = new List<(string id, string name, int tier, string slot, string icon, bool imbue, string need, List<string> parts)>();
	var skipped = new List<string>();
	foreach (var (id, item) in data.Children)
	{
		if (!item.IsCollection || Str(item, "m_eAbilityType") != "EAbilityType_Item") continue;
		if (Flag(item, "m_bDisabled") || Flag(item, "m_bInDevelopment") || !names.TryGetValue(id, out var name)) { skipped.Add(id); continue; }
		if (Str(item, "m_iItemTier") is not { } tierStr || !int.TryParse(tierStr.Replace("EModTier_", ""), out var tier)) { skipped.Add(id); continue; }
		if (Str(item, "m_eItemSlotType") is not { } slotType || !slots.TryGetValue(slotType, out var slot)) { skipped.Add(id); continue; }
		var icon = Image(Str(item, "m_strShopIconLarge") ?? Str(item, "m_strAbilityImage"));
		// imbue = goes on one skill the player picks (CITADEL_TARGET_ABILITY_BEHAVIOR_IMBUE_*);
		// need = what the hero must have, e.g. ERequirementChargedAbility (Extra Charge), ERequirementStreetBrawl
		var imbue = (Str(item, "m_TargetAbilityEffectsToApply") ?? "").Contains("IMBUE");
		var need = Str(item, "m_eAbilityRequirements") ?? "";
		// parts = the items this one is upgraded from (Improved Spirit <- Extra Spirit); the upgrade replaces them
		var parts = new List<string>();
		if (item.TryGetValue("m_vecComponentItems", out var comps))
			foreach (var (_, c) in comps.Children) parts.Add((string)c);
		items.Add((id, name, tier, slot, icon, imbue, need, parts));
	}
	items.Sort((a, b) => a.tier != b.tier ? a.tier.CompareTo(b.tier) : string.CompareOrdinal(a.name, b.name));
	var known = items.Select(i => i.id).ToHashSet();

	// hero skill icons, for the imbue picker: the 4 signature skills of every hero
	var skillIcons = new SortedDictionary<string, string>();
	foreach (var (heroId, hero) in heroData.Children)
	{
		if (!heroId.StartsWith("hero_") || !hero.IsCollection || !hero.TryGetValue("m_mapBoundAbilities", out var bound)) continue;
		for (var n = 1; n <= 4; n++)
			if (bound.TryGetValue($"ESlot_Signature_{n}", out var a) && (string)a is { } ability
				&& data.TryGetValue(ability, out var ad) && Image(Str(ad, "m_strAbilityImage")) is { Length: > 0 } img)
				skillIcons[ability] = img;
	}

	string Lit(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
	var sb = new StringBuilder();
	sb.AppendLine("// Generated by tools/ebaytool (\"build.bat\") from the game's abilities.vdata, heroes.vdata and English item names.");
	sb.AppendLine("// Don't edit: rebuild after a game update instead. Items that should never come up go in the plugin config's ExcludedItems.");
	sb.AppendLine("namespace EBayPlugin;");
	sb.AppendLine();
	sb.AppendLine("internal static class GameItems {");
	sb.AppendLine("	public static readonly ItemInfo[] All = [");
	foreach (var i in items)
	{
		var parts = i.parts.Where(known.Contains).ToList();
		sb.Append($"		new({Lit(i.id)}, {Lit(i.name)}, {i.tier}, {Lit(i.slot)}, {Lit(i.icon)}");
		if (i.imbue || i.need != "" || parts.Count > 0) sb.Append($", {(i.imbue ? "true" : "false")}, {Lit(i.need)}");
		if (parts.Count > 0) sb.Append($", [{string.Join(", ", parts.Select(Lit))}]");
		sb.AppendLine("),");
	}
	sb.AppendLine("	];");
	sb.AppendLine();
	sb.AppendLine("	// hero skill -> icon (the imbue picker)");
	sb.AppendLine("	public static readonly Dictionary<string, string> SkillIcons = new() {");
	foreach (var (ability, img) in skillIcons) sb.AppendLine($"		[{Lit(ability)}] = {Lit(img)},");
	sb.AppendLine("	};");
	sb.AppendLine("}");
	var outFile = Path.Combine(root, "tools", "ebayplugin", "Items.g.cs");
	File.WriteAllText(outFile, sb.ToString().Replace("\r\n", "\n"));

	foreach (var g in items.GroupBy(i => i.tier)) Console.WriteLine($"T{g.Key}: {g.Count()} items");
	Console.WriteLine($"{items.Count} items ({items.Count(i => i.parts.Count > 0)} upgrades), {skillIcons.Count} skill icons -> {outFile} ({skipped.Count} disabled/unnamed skipped)");
	return 0;
}

int Pack(bool install)
{
	var dll = Path.Combine(root, "tools", "ebayplugin", "bin", "Release", "net10.0", "EBayPlugin.dll");
	if (!File.Exists(dll)) { Console.WriteLine($"plugin not built: {dll}"); return 1; }

	var uiVpk = DeadworksUi();

	// GameBanana zip
	var zipPath = Path.Combine(outDir, "Deadlock_eBay.zip");
	File.Delete(zipPath);
	using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
	{
		if (uiVpk != null)
		{
			zip.CreateEntryFromFile(uiVpk, "client/" + uiVpkName);
			zip.CreateEntryFromFile(Path.Combine(root, "server_kit", "DEADWORKS_UI_LICENSE.txt"), "client/DEADWORKS_UI_LICENSE.txt");
		}
		zip.CreateEntryFromFile(dll, "server/EBayPlugin.dll");
		zip.CreateEntryFromFile(Path.Combine(root, "server.cfg"), "server/server.cfg");
		zip.CreateEntryFromFile(Path.Combine(root, "server_kit", "start_ebay_server.bat"), "server/start_ebay_server.bat");
		zip.CreateEntryFromFile(Path.Combine(root, "server_kit", "README.txt"), "README.txt");
	}
	Console.WriteLine($"zip:    {zipPath}");

	if (install)
	{
		if (uiVpk != null)
		{
			var dest = Path.Combine(gameDir, "addons", uiVpkName);
			try { File.Copy(uiVpk, dest, true); Console.WriteLine($"installed -> {dest}"); }
			catch (IOException e) { Console.WriteLine($"could not install {dest} (close the game first): {e.Message}"); }
		}
		var plugins = Path.GetFullPath(Path.Combine(gameDir, "..", "bin", "win64", "managed", "plugins"));
		// x10 mode (mode_x10.bat) parks the eBay plugin in plugins_disabled: update it there instead of switching modes
		var parked = Path.Combine(Path.GetDirectoryName(plugins)!, "plugins_disabled", "EBayPlugin.dll");
		if (File.Exists(parked) && !File.Exists(Path.Combine(plugins, "EBayPlugin.dll"))) plugins = Path.GetDirectoryName(parked)!;
		if (Directory.Exists(plugins))
		{
			File.Copy(dll, Path.Combine(plugins, "EBayPlugin.dll"), true);
			Console.WriteLine($"installed -> {Path.Combine(plugins, "EBayPlugin.dll")}");
		}
		else Console.WriteLine($"Deadworks not found ({plugins}): plugin not installed");
	}
	return 0;
}

// Deadworks' client UI addon (the "bootstrap" the Deadworks launcher installs): without it players get no HUD panel.
// Downloaded from the Deadworks API and kept in out\deadworks_ui\, so an offline build reuses the last one.
// Its scripts are GPLv3 (server_kit\DEADWORKS_UI_LICENSE.txt, source: github.com/Deadworks-net/deadworks/tree/main/client-bootstrap).
string? DeadworksUi()
{
	var cacheDir = Path.Combine(outDir, "deadworks_ui");
	Directory.CreateDirectory(cacheDir);
	string? Cached() => Directory.GetFiles(cacheDir, "v*.vpk").OrderBy(f => int.TryParse(Path.GetFileNameWithoutExtension(f)[1..], out var v) ? v : 0).LastOrDefault();
	try
	{
		using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
		var manifest = JsonNode.Parse(http.GetStringAsync("https://api.deadworks.net/api/bootstrap").Result)!;
		var version = (int)manifest["version"]!;
		var sha256 = (string)manifest["sha256"]!; // of the decompressed VPK
		var file = Path.Combine(cacheDir, $"v{version}.vpk");
		if (!File.Exists(file))
		{
			var compressed = http.GetByteArrayAsync((string)manifest["download_url"]!).Result;
			using var output = new MemoryStream();
			ICSharpCode.SharpZipLib.BZip2.BZip2.Decompress(new MemoryStream(compressed), output, false);
			var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(output.ToArray()));
			if (!actual.Equals(sha256, StringComparison.OrdinalIgnoreCase))
				throw new InvalidDataException($"Deadworks UI v{version} failed its integrity check");
			File.WriteAllBytes(file, output.ToArray());
		}
		Console.WriteLine($"deadworks ui: v{version}");
		return file;
	}
	catch (Exception e)
	{
		var cached = Cached();
		Console.WriteLine($"deadworks ui: download failed ({e.GetBaseException().Message}), " + (cached != null ? $"using {Path.GetFileName(cached)}" : "zip has no client VPK"));
		return cached;
	}
}
