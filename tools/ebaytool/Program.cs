// Deadlock eBay tool
//   items : read the shop items from the game (abilities.vdata + English names) -> tools/ebayplugin/Items.g.cs
//           (+ the custom items of custom_items/custom_items.json)
//   pack  : GameBanana zips: Deadlock_eBay.zip (players: Deadworks UI VPK for the HUD panel + README)
//           and Deadlock_eBay_ServerKit.zip (hosts: setup + start scripts that install Deadworks and the plugin, README)
//   dev   : dump <entry|reqs>, list <vpk> <text>, extract <vpk> <dir> [text] - look inside the game's files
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
// the Deadlock folder: DEADLOCK_DIR (set by the .bat files from local.bat), else game_dir in config.json
var gameDir = Environment.GetEnvironmentVariable("DEADLOCK_DIR") is { Length: > 0 } deadlockDir
	? Path.Combine(deadlockDir, "game", "citadel")
	: (string?)cfg["game_dir"] ?? @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel";
var uiVpkName = (string?)cfg["ui_vpk_name"] ?? "pak92_dir.vpk";
var outDir = Path.Combine(root, "out");
Directory.CreateDirectory(outDir);

if (args.Length == 0) { Console.WriteLine("usage: ebaytool items | pack [--install]"); return 1; }
return args[0] switch {
	"items" => Items(),
	"pack" => Pack(args.Contains("--install")),
	"dump" => Dump(args[1]),
	"extract" => Extract(args[1], args[2], args.Length > 3 ? args[3] : ""),
	"list" => ListVpk(args[1], args[2]),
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

	// custom items (custom_items/custom_items.json: Boundless Stamina, Ether Runners, Full Counter ...): added to the item data here, so they come up
	// for auction (Custom: true; the plugin's CustomItems turns them off). The same items go into the players' VPK in "pack", see CustomItemFiles().
	var customDefs = new List<JsonObject>();
	if (CustomItems.Load(root) is { Count: > 0 } customArray)
	{
		var miscRoot = customArray.Any(n => n!["embed_powerups"] != null) ? LoadVData("scripts/misc.vdata_c") : null;
		foreach (var node in customArray)
		{
			var def = node!.AsObject();
			CustomItems.AddItem(data, def, miscRoot);
			names[(string)def["id"]!] = (string)def["name"]!["english"]!;
			customDefs.Add(def);
		}
	}
	var customIds = customDefs.Select(d => (string)d["id"]!).ToHashSet();

	string? Str(ValveKeyValue.KVObject o, string key) => o.TryGetValue(key, out var v) ? (string)v : null;
	// some items store their flags as text ("true"), others as bools
	bool Flag(ValveKeyValue.KVObject o, string key) => o.TryGetValue(key, out var v) && v.ToString(null) is "true" or "True" or "1";
	// panorama:"file://{images}/items/vitality/extra_regen.psd"  ->  file://{images}/items/vitality/extra_regen.psd
	string Image(string? s) => (s ?? "").Replace("panorama:", "").Trim('"');
	var slots = new Dictionary<string, string> { ["EItemSlotType_WeaponMod"] = "Weapon", ["EItemSlotType_Armor"] = "Vitality", ["EItemSlotType_Tech"] = "Spirit" };

	var items = new List<(string id, string name, int tier, string slot, string icon, bool imbue, string need, List<string> parts, bool corruptible, bool active)>();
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
		// corruptible = the game has a Corrupted version of it (m_CorruptedItemInfo)
		var corruptible = item.TryGetValue("m_CorruptedItemInfo", out _);
		// active = takes one of the 4 active item slots (anything not CITADEL_ABILITY_ACTIVATION_PASSIVE)
		var active = (Str(item, "m_eAbilityActivation") ?? "CITADEL_ABILITY_ACTIVATION_PASSIVE") != "CITADEL_ABILITY_ACTIVATION_PASSIVE";
		items.Add((id, name, tier, slot, icon, imbue, need, parts, corruptible, active));
	}
	items.Sort((a, b) => a.tier != b.tier ? a.tier.CompareTo(b.tier) : string.CompareOrdinal(a.name, b.name));
	var known = items.Select(i => i.id).ToHashSet();

	// what each item does to item cooldowns and ability durations (Transcendent Cooldown, Superior Duration ...), plain and Enhanced:
	// the custom items' effects (Powerups Paradox, Perfect Deflection ...) count them like the game does for its own cooldown / duration stats
	var scaling = new SortedDictionary<string, (double Cdr, double CdrEnhanced, double Dur, double DurEnhanced)>();
	foreach (var i in items)
	{
		var node = data[i.id];
		if (!node.TryGetValue("m_mapAbilityProperties", out var pm)) continue;
		double cdr = 0, dur = 0, cdrE = 0, durE = 0;
		var cdrNames = new HashSet<string>();
		var durNames = new HashSet<string>();
		foreach (var (pname, p) in pm.Children)
		{
			if (!p.IsCollection) continue;
			var type = Str(p, "m_eProvidedPropertyType");
			var v = Num(Str(p, "m_strValue")).Item1;
			if (type == "MODIFIER_VALUE_ITEM_COOLDOWN_REDUCTION_PERCENTAGE") { cdr += v; cdrNames.Add(pname); }
			else if (type == "MODIFIER_VALUE_BONUS_ABILITY_DURATION_PERCENTAGE") { dur += v; durNames.Add(pname); }
		}
		if (node.TryGetValue("m_vecAbilityUpgrades", out var ups) && ups.Children.FirstOrDefault().Value is { } first && first.TryGetValue("m_vecPropertyUpgrades", out var pu))
			foreach (var (_, b) in pu.Children)
			{
				var n = Str(b, "m_strPropertyName") ?? "";
				var add = Num(Str(b, "m_strBonus")).Item1;
				if (cdrNames.Contains(n)) cdrE += add;
				if (durNames.Contains(n)) durE += add;
			}
		if (cdr != 0 || dur != 0) scaling[i.id] = (cdr, cdrE, dur, durE);
	}

	// ---- item cards (hover on the auction icon): stats and text like the shop's tooltip, for the plain,
	// Enhanced and Corrupted versions, in each card language (the game's own strings; English where a language lacks one).
	var downside = new Dictionary<string, string> {
		["english"] = "Corrupted: also comes with 1 random downside.",
		["thai"] = "Corrupted: ได้ข้อเสียแบบสุ่มมาด้วย 1 อย่าง",
	};
	var loc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	var cards = new Dictionary<string, Dictionary<string, string[]>>();
	foreach (var lang in downside.Keys)
	{
		loc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var l in new[] { "english", lang }.Distinct())
			foreach (var file in new[] { "citadel_attributes", "citadel_mods", "citadel_main", "citadel_gc_mod_names" })
			{
				var path = Path.Combine(gameDir, "resource", "localization", file, $"{file}_{l}.txt");
				if (!File.Exists(path)) continue;
				foreach (var line in File.ReadLines(path))
					if (Regex.Match(line, @"^\s*""([^""]+)""\s+""((?:[^""\\]|\\.)*)""") is { Success: true } m)
						loc[m.Groups[1].Value] = m.Groups[2].Value.Replace("\\\"", "\"").Replace("\\n", "\n");
			}
		// the custom items' texts (custom_items.json), the same strings the VPK gets
		foreach (var def in customDefs)
		{
			var cid = (string)def["id"]!;
			loc[cid] = (string)def["name"]![lang]!;
			loc[cid + "_passive"] = (string)def["passive"]![lang]!;
			for (var n = 2; def[$"passive{n}"] is JsonObject more; n++) loc[$"{cid}_passive{n}"] = (string)more[lang]!;
			if (def["active_text"] is JsonObject activeText) loc[cid + "_active"] = (string)activeText[lang]!;
			if (def["labels"] is JsonObject labels)
				foreach (var (prop, l) in labels)
				{
					loc[prop + "_label"] = (string)l![lang]!;
					if (l["prefix"] != null) loc[prop + "_prefix"] = (string)l["prefix"]!;
					if (l["postfix"] != null) loc[prop + "_postfix"] = (string)l["postfix"]!;
				}
		}
		// first line "@name" (the item's name in that language)
		cards[lang] = items.ToDictionary(i => i.id, i => Enumerable.Range(0, 3)
			.Select(v => $"@{loc.GetValueOrDefault(i.id) ?? i.name}\n{ItemCard(data[i.id], v, lang)}").ToArray());
	}

	// "4m" -> (4, "m")
	(double, string) Num(string? s)
	{
		var m = Regex.Match(s ?? "", @"^\s*(-?[0-9]*\.?[0-9]+)\s*([a-z%]*)");
		return m.Success ? (double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups[2].Value) : (0, "");
	}
	string Fmt(double v) => Math.Round(v, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
	string Clean(string s) => Regex.Replace(Regex.Replace(s, @"\{[^}]*\}", ""), @"\s+", " ").Trim();

	// one item, variant 0 = plain, 1 = Enhanced, 2 = Corrupted. Lines: "#Passive" header, "~text" description,
	// "*stat" changed by the variant, "stat" otherwise.
	string ItemCard(ValveKeyValue.KVObject item, int variant, string lang)
	{
		var values = new Dictionary<string, (double V, string Unit)>();
		var tokens = new Dictionary<string, string>();
		if (item.TryGetValue("m_mapAbilityProperties", out var props))
			foreach (var (name, p) in props.Children)
				if (p.IsCollection)
				{
					values[name] = Num(Str(p, "m_strValue"));
					// the shop names some stats by another string ("+4 Charged Ability" on Omnicharge Signet)
					if (Str(p, "m_strLocTokenOverride") is { Length: > 0 } token) tokens[name] = token;
				}
		var changed = new List<string>();
		ValveKeyValue.KVObject? bonuses = null;
		if (variant == 1 && item.TryGetValue("m_vecAbilityUpgrades", out var ups)) bonuses = ups.Children.FirstOrDefault().Value;
		if (variant == 2 && item.TryGetValue("m_CorruptedItemInfo", out var corr) && corr.TryGetValue("m_Upgrade", out var cu)) bonuses = cu;
		if (bonuses != null && bonuses.TryGetValue("m_vecPropertyUpgrades", out var pu))
			foreach (var (_, b) in pu.Children)
				if (Str(b, "m_strPropertyName") is { } name)
				{
					var (add, unit) = Num(Str(b, "m_strBonus"));
					var (old, oldUnit) = values.GetValueOrDefault(name);
					values[name] = (old + add, oldUnit != "" ? oldUnit : unit);
					changed.Add(name);
				}

		var lines = new List<string>();
		var shown = new HashSet<string>();
		void Stat(string name)
		{
			var key = tokens.GetValueOrDefault(name) is { } t && loc.ContainsKey($"{t}_label") ? t : name;
			if (!shown.Add(name) || !values.TryGetValue(name, out var val) || val.V == 0 || !loc.TryGetValue($"{key}_label", out var label)) return;
			var prefix = loc.GetValueOrDefault($"{key}_prefix") ?? "";
			var v = val.V;
			if (prefix.Contains("{s:sign}")) { prefix = v < 0 ? "-" : "+"; v = Math.Abs(v); }
			var postfix = Clean(loc.GetValueOrDefault($"{key}_postfix") ?? "");
			if (postfix == "") postfix = val.Unit;
			lines.Add($"{(changed.Contains(name) ? "*" : "")}{Clean(prefix)}{Fmt(v)}{postfix} {Clean(label)}");
		}
		IEnumerable<string> Names(ValveKeyValue.KVObject attr, string key)
		{
			if (!attr.TryGetValue(key, out var list)) yield break;
			foreach (var (_, e) in list.Children)
				if ((e.IsCollection ? Str(e, "m_strImportantProperty") : (string)e) is { Length: > 0 } n) yield return n;
		}
		if (item.TryGetValue("m_vecTooltipSectionInfo", out var sections))
			foreach (var (_, section) in sections.Children)
			{
				var type = Str(section, "m_eAbilitySectionType") ?? "";
				if (type.EndsWith("Passive")) lines.Add("#" + (loc.GetValueOrDefault("Citadel_Mod_Tooltip_Passive") ?? "Passive"));
				else if (type.EndsWith("Active")) lines.Add("#" + (loc.GetValueOrDefault("Citadel_Mod_Tooltip_Active") ?? "Active"));
				if (!section.TryGetValue("m_vecSectionAttributes", out var attrs)) continue;
				foreach (var (_, attr) in attrs.Children)
				{
					if (Str(attr, "m_strLocString") is { } key && loc.TryGetValue(key.TrimStart('#'), out var text))
					{
						text = Regex.Replace(text, @"\{s:([A-Za-z0-9_]+)\}", m => values.TryGetValue(m.Groups[1].Value, out var val) ? Fmt(Math.Abs(val.V)) : "");
						text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
						// {g:citadel_inline_attribute:'WeaponDamage'} -> "Weapon Damage" (the game shows an icon and the word)
						text = Regex.Replace(text, @"\{g:citadel_inline_attribute:'([A-Za-z_]+)'\}", m => loc.GetValueOrDefault($"InlineAttribute_{m.Groups[1].Value}") ?? "");
						foreach (var para in Regex.Replace(text, "<[^>]+>", "").Split('\n').Select(Clean).Where(p => p.Length > 0))
							lines.Add("~" + para);
					}
					foreach (var n in Names(attr, "m_vecImportantAbilityProperties").Concat(Names(attr, "m_vecElevatedAbilityProperties")).Concat(Names(attr, "m_vecAbilityProperties")))
						Stat(n);
				}
			}
		foreach (var n in changed) Stat(n); // stats only the variant has
		if (variant == 2) lines.Add("!" + downside[lang]); // "!" = shown in red
		return string.Join("\n", lines);
	}

	// hero skill icons, for the imbue picker: the 4 signature skills of every hero
	var skillIcons = new SortedDictionary<string, string>();
	// skills with charges, now or after one of their upgrades (Haze's Smoke Bomb at T2): what Extra Charge needs
	var chargedSkills = new SortedSet<string>();
	bool Charged(ValveKeyValue.KVObject ability)
	{
		if (ability.TryGetValue("m_mapAbilityProperties", out var props) && props.TryGetValue("AbilityCharges", out var charges)
			&& double.TryParse(Str(charges, "m_strValue"), System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0) return true;
		if (!ability.TryGetValue("m_vecAbilityUpgrades", out var upgrades)) return false;
		foreach (var (_, up) in upgrades.Children)
			if (up.TryGetValue("m_vecPropertyUpgrades", out var pu))
				foreach (var (_, p) in pu.Children)
					if (Str(p, "m_strPropertyName") == "AbilityCharges") return true;
		return false;
	}
	foreach (var (heroId, hero) in heroData.Children)
	{
		if (!heroId.StartsWith("hero_") || !hero.IsCollection || !hero.TryGetValue("m_mapBoundAbilities", out var bound)) continue;
		for (var n = 1; n <= 4; n++)
			if (bound.TryGetValue($"ESlot_Signature_{n}", out var a) && (string)a is { } ability && data.TryGetValue(ability, out var ad))
			{
				if (Image(Str(ad, "m_strAbilityImage")) is { Length: > 0 } img) skillIcons[ability] = img;
				if (Charged(ad)) chargedSkills.Add(ability);
			}
	}

	string Lit(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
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
		if (i.imbue) sb.Append(", Imbue: true");
		if (i.need != "") sb.Append($", Need: {Lit(i.need)}");
		if (parts.Count > 0) sb.Append($", Parts: [{string.Join(", ", parts.Select(Lit))}]");
		if (i.corruptible) sb.Append(", Corruptible: true");
		if (i.active) sb.Append(", Active: true");
		if (customIds.Contains(i.id)) sb.Append(", Custom: true");
		sb.AppendLine("),");
	}
	sb.AppendLine("	];");
	sb.AppendLine();
	sb.AppendLine("	// hero skill -> icon (the imbue picker)");
	sb.AppendLine("	public static readonly Dictionary<string, string> SkillIcons = new() {");
	foreach (var (ability, img) in skillIcons) sb.AppendLine($"		[{Lit(ability)}] = {Lit(img)},");
	sb.AppendLine("	};");
	sb.AppendLine();
	sb.AppendLine("	// item -> its Cooldown / Duration bonus % (plain, Enhanced): the custom items' effects count them");
	sb.AppendLine("	public static readonly Dictionary<string, (double Cdr, double CdrEnhanced, double Dur, double DurEnhanced)> Scaling = new() {");
	var inv = System.Globalization.CultureInfo.InvariantCulture;
	foreach (var (sid, s) in scaling)
		sb.AppendLine($"		[{Lit(sid)}] = ({s.Cdr.ToString(inv)}, {s.CdrEnhanced.ToString(inv)}, {s.Dur.ToString(inv)}, {s.DurEnhanced.ToString(inv)}),");
	sb.AppendLine("	};");
	sb.AppendLine();
	// modifiers that slow, named the way the game names them at runtime ("<entry>/<subclass>/<subclass>..."): a modifier that registers a
	// MOVEMENT_SPEED_SLOW_PERCENT property of its skill / item, or has it as a fixed value, or has a slow class (modifier_slow_base ...; not the
	// slow immunity, not the rope climb). Ether Runners removes them when it is pressed.
	var slowModifiers = new SortedSet<string>();
	foreach (var (entryId, entry) in data.Children)
	{
		if (!entry.IsCollection) continue;
		var slowProps = entry.TryGetValue("m_mapAbilityProperties", out var sp) && sp.IsCollection
			? sp.Children.Where(p => p.Value.IsCollection && Str(p.Value, "m_eProvidedPropertyType") == "MODIFIER_VALUE_MOVEMENT_SPEED_SLOW_PERCENT").Select(p => p.Key).ToHashSet()
			: [];
		void Walk(ValveKeyValue.KVObject node, string path)
		{
			if (node.IsCollection && node.TryGetValue("_class", out var clsNode) && (string)clsNode is { } cls && cls.StartsWith("modifier")
				&& node.TryGetValue("_my_subclass_name", out var subNode) && (string)subNode is { Length: > 0 } sub)
			{
				path += "/" + sub;
				var slow = (cls.Contains("slow") && !cls.Contains("immunity") && !cls.Contains("rope"))
					|| (node.TryGetValue("m_vecAutoRegisterModifierValueFromAbilityPropertyName", out var reg) && reg.Children.Any(r => !r.Value.IsCollection && slowProps.Contains((string)r.Value)))
					|| (node.TryGetValue("m_vecScriptValues", out var sv) && sv.Children.Any(v => v.Value.IsCollection && Str(v.Value, "m_eModifierValue") == "MODIFIER_VALUE_MOVEMENT_SPEED_SLOW_PERCENT"));
				if (slow) slowModifiers.Add(path);
			}
			foreach (var (_, child) in node.Children) Walk(child, path);
		}
		Walk(entry, entryId);
	}
	sb.AppendLine("	// modifiers that slow (\"<entry>/<subclass>...\", the game's runtime names): Ether Runners removes them when it is pressed");
	sb.AppendLine("	public static readonly HashSet<string> SlowModifiers = [");
	foreach (var name in slowModifiers) sb.AppendLine($"		{Lit(name)},");
	sb.AppendLine("	];");
	sb.AppendLine();
	// debuffs the Purifier removes, by kind, named the way the game names modifiers at runtime ("<entry>/<subclass>/..."): Bleed (a bleeding sound or a
	// "bleed" name), Burn (a damage-over-time modifier with a burn / fire name or particle), Disarm (a disarmed class or the DISARMED state),
	// Immobilize (the IMMOBILIZED state or an "immobilize" name). Never an immunity / resist / buff.
	var debuffKinds = new SortedDictionary<string, SortedSet<string>> { ["Bleed"] = [], ["Burn"] = [], ["Disarm"] = [], ["Immobilize"] = [] };
	foreach (var (entryId, entry) in data.Children)
	{
		if (!entry.IsCollection) continue;
		void WalkDebuffs(ValveKeyValue.KVObject node, string path)
		{
			if (node.IsCollection && node.TryGetValue("_class", out var clsNode) && (string)clsNode is { } cls && cls.StartsWith("modifier")
				&& node.TryGetValue("_my_subclass_name", out var subNode) && (string)subNode is { Length: > 0 } sub)
			{
				path += "/" + sub;
				string S(string key) => node.TryGetValue(key, out var v) && !v.IsCollection ? (string)v : "";
				var name = (cls + " " + sub).ToLowerInvariant();
				var look = (name + " " + S("m_sDOTParticle") + " " + S("m_strParticleStatusEffect") + " " + S("m_sLocalizationName") + " " + S("m_sAmbientLoopingSound")).ToLowerInvariant();
				var states = S("m_nEnabledStateMask");
				var friendly = name.Contains("immun") || name.Contains("resist") || name.Contains("buff") && !name.Contains("debuff");
				// watchers / trackers / intrinsics / auras are the holder's own passive machinery (Afterburn, Disarm procs ...): removing one breaks it
				var machinery = sub.Contains("watcher") || sub.Contains("tracker") || sub.Contains("intrinsic") || sub.Contains("aura");
				if (!friendly && !machinery)
				{
					if (look.Contains("bleed")) debuffKinds["Bleed"].Add(path);
					// a state flag alone also marks the caster's own channels (Mend, Rocket Barrage): only modifiers the game marks as debuffs count for those
					var debuff = S("m_eDebuffType") is "MODIFIER_DEBUFF_YES" or "MODIFIER_DEBUFF_ENEMY_TEAM_ONLY";
					if (name.Contains("burn") || (cls.Contains("dot") && (look.Contains("fire") || look.Contains("flame") || look.Contains("ignite")))) debuffKinds["Burn"].Add(path);
					if (name.Contains("disarm") || (debuff && states.Contains("MODIFIER_STATE_DISARMED"))) debuffKinds["Disarm"].Add(path);
					if (name.Contains("immobiliz") || (debuff && states.Contains("MODIFIER_STATE_IMMOBILIZED"))) debuffKinds["Immobilize"].Add(path);
				}
			}
			foreach (var (_, child) in node.Children) WalkDebuffs(child, path);
		}
		WalkDebuffs(entry, entryId);
	}
	sb.AppendLine("	// debuff modifiers by kind (Bleed, Burn, Disarm, Immobilize; \"<entry>/<subclass>...\", the game's runtime names): the Purifier removes them when it is pressed");
	sb.AppendLine("	public static readonly Dictionary<string, HashSet<string>> DebuffModifiers = new() {");
	foreach (var (kind, set) in debuffKinds)
	{
		sb.AppendLine($"		[{Lit(kind)}] = [");
		foreach (var name in set) sb.AppendLine($"			{Lit(name)},");
		sb.AppendLine("		],");
		Console.WriteLine($"debuff modifiers {kind}: {set.Count}");
	}
	sb.AppendLine("	};");
	sb.AppendLine();
	sb.AppendLine("	// hero skills that have charges, or get them from an upgrade (Extra Charge, Rapid Recharge ... need one)");
	sb.AppendLine("	public static readonly HashSet<string> ChargedSkills = [");
	foreach (var ability in chargedSkills) sb.AppendLine($"		{Lit(ability)},");
	sb.AppendLine("	];");
	sb.AppendLine();
	sb.AppendLine("	// language -> item -> hover card text [plain, Enhanced, Corrupted]:");
	sb.AppendLine("	// \"@\" name, \"#\" section, \"~\" description, \"*\" stat the version changes, else a stat");
	sb.AppendLine("	public static readonly Dictionary<string, Dictionary<string, string[]>> Cards = new() {");
	foreach (var (lang, byItem) in cards)
	{
		sb.AppendLine($"		[{Lit(lang)}] = new() {{");
		foreach (var (id, card) in byItem) sb.AppendLine($"			[{Lit(id)}] = [{string.Join(", ", card.Select(Lit))}],");
		sb.AppendLine("		},");
	}
	sb.AppendLine("	};");
	sb.AppendLine("}");
	var outFile = Path.Combine(root, "tools", "ebayplugin", "Items.g.cs");
	File.WriteAllText(outFile, sb.ToString().Replace("\r\n", "\n"));

	foreach (var g in items.GroupBy(i => i.tier)) Console.WriteLine($"T{g.Key}: {g.Count()} items");
	Console.WriteLine($"{items.Count} items ({items.Count(i => customIds.Contains(i.id))} custom, {items.Count(i => i.parts.Count > 0)} upgrades, {items.Count(i => i.corruptible)} corruptible, {items.Count(i => i.active)} active), {skillIcons.Count} skill icons, {chargedSkills.Count} charged skills -> {outFile} ({skipped.Count} disabled/unnamed skipped)");
	return 0;
}

// debug: list a VPK's files whose path contains a text
int ListVpk(string vpk, string filter)
{
	using var pak = new Package();
	pak.Read(vpk);
	foreach (var group in pak.Entries)
		foreach (var e in group.Value)
			if (e.GetFullPath().Contains(filter, StringComparison.OrdinalIgnoreCase)) Console.WriteLine(e.GetFullPath());
	return 0;
}

// debug: unpack a VPK (text files decompiled) into a folder; only paths containing the filter, if given
int Extract(string vpk, string dir, string filter = "")
{
	using var pak = new Package();
	pak.Read(vpk);
	foreach (var group in pak.Entries)
		foreach (var e in group.Value)
		{
			if (!e.GetFullPath().Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
			pak.ReadEntry(e, out var bytes);
			var path = Path.Combine(dir, e.GetFullPath());
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			if (e.TypeName.EndsWith("_c"))
				try
				{
					var res = new Resource { FileName = path };
					res.Read(new MemoryStream(bytes));
					File.WriteAllText(path[..^2], res.DataBlock?.ToString() ?? "");
					continue;
				}
				catch { }
			File.WriteAllBytes(path, bytes);
		}
	return 0;
}

// debug: print one entry of abilities.vdata (or "reqs": every item's requirement)
int Dump(string key)
{
	using var gamePak = new Package();
	gamePak.Read(Path.Combine(gameDir, "pak01_dir.vpk"));
	var entry = gamePak.FindEntry("scripts/abilities.vdata_c")!;
	gamePak.ReadEntry(entry, out var bytes);
	var res = new Resource { FileName = "abilities" };
	res.Read(new MemoryStream(bytes));
	var data = ((BinaryKV3)res.DataBlock!).Data.Root;
	if (key == "reqs")
	{
		foreach (var (id, item) in data.Children)
			if (item.IsCollection && item.TryGetValue("m_eAbilityRequirements", out var r)) Console.WriteLine($"{id}: {r}");
		return 0;
	}
	void Print(ValveKeyValue.KVObject o, string indent)
	{
		foreach (var (k, v) in o.Children)
			if (v.IsCollection || v.Children.Any()) { Console.WriteLine($"{indent}{k}:"); Print(v, indent + "  "); }
			else Console.WriteLine($"{indent}{k} = {v}");
	}
	Print(data[key], "");
	return 0;
}

int Pack(bool install)
{
	var dll = Path.Combine(root, "tools", "ebayplugin", "bin", "Release", "net10.0", "EBayPlugin.dll");
	if (!File.Exists(dll)) { Console.WriteLine($"plugin not built: {dll}"); return 1; }

	// the players' VPK: the Deadworks UI + the custom items (one file to install)
	var uiVpk = PlayerVpk(DeadworksUi());

	// Two GameBanana downloads. Players' mod managers (Deadlock Mod Manager) read every .vpk / .cfg in a download,
	// so the player zip has only the client VPK: no server.cfg for them to offer as the player's own settings.
	var readme = Path.Combine(root, "server_kit", "README.txt");
	var zipPath = Path.Combine(outDir, "Deadlock_eBay.zip");
	File.Delete(zipPath);
	using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
	{
		if (uiVpk != null)
		{
			zip.CreateEntryFromFile(uiVpk, uiVpkName);
			zip.CreateEntryFromFile(Path.Combine(root, "server_kit", "DEADWORKS_UI_LICENSE.txt"), "DEADWORKS_UI_LICENSE.txt");
		}
		zip.CreateEntryFromFile(readme, "README.txt");
	}
	// the server kit: extracted anywhere, setup_server.bat finds Deadlock, installs Deadworks + the plugin + the UI VPK,
	// start_ebay_server.bat starts the server (friends join over Steam)
	File.Delete(Path.Combine(outDir, "Deadlock_eBay_Server.zip")); // the old name
	var serverZipPath = Path.Combine(outDir, "Deadlock_eBay_ServerKit.zip");
	File.Delete(serverZipPath);
	using (var zip = ZipFile.Open(serverZipPath, ZipArchiveMode.Create))
	{
		zip.CreateEntryFromFile(dll, "EBayPlugin.dll");
		zip.CreateEntryFromFile(Path.Combine(root, "server.cfg"), "server.cfg");
		foreach (var file in new[] { "README_SERVER.txt", "README.txt", "setup_server.bat", "setup_server.ps1",
			"start_ebay_server.bat", "start_ebay_server.ps1", "ebay_common.ps1", "DEADWORKS_UI_LICENSE.txt" })
			zip.CreateEntryFromFile(Path.Combine(root, "server_kit", file), file);
		if (uiVpk != null) zip.CreateEntryFromFile(uiVpk, uiVpkName);
	}
	Console.WriteLine($"zip:    {zipPath} (players)");
	Console.WriteLine($"zip:    {serverZipPath} (hosts)");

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

// the players' VPK (out\<ui_vpk_name>): the Deadworks UI addon's files and the custom items of custom_items/custom_items.json (abilities.vdata with
// the items, the shop groups, their names / texts / value names in english and thai, their icons, the custom sounds), made from this PC's game
// files so it matches the installed game version. Without custom items it is the Deadworks UI VPK as it came.
string? PlayerVpk(string? uiVpk)
{
	if (CustomItems.Load(root) is not { Count: > 0 } customItems) return uiVpk;
	using var gamePak = new Package();
	gamePak.Read(Path.Combine(gameDir, "pak01_dir.vpk"));
	byte[] GameFile(string path)
	{
		gamePak.ReadEntry(gamePak.FindEntry(path) ?? throw new FileNotFoundException(path), out var b);
		return b;
	}
	var outFiles = new Dictionary<string, byte[]>();
	if (uiVpk != null)
	{
		using var ui = new Package();
		ui.Read(uiVpk);
		foreach (var group in ui.Entries)
			foreach (var e in group.Value)
			{
				ui.ReadEntry(e, out var bytes);
				outFiles.TryAdd(e.GetFullPath(), bytes);
			}
	}
	// Black Flash's buff icon keeps its own colours, on the purple of the Spirit buffs (same-length edits of the compiled CSS keep its offsets valid)
	foreach (var (path, find, replace) in new[] {
		("panorama/styles/unit_status_icons.vcss_c", ".silencer_proc_active #StatusEffectInner{wash-color: WeaponBuffColor;}", ".silencer_proc_active #StatusEffectInner{wash-color: SpiritBuffColor;}"),
		("panorama/styles/unit_status_icons.vcss_c", ".silencer_proc_active .statusEffectImage{background-image: url(\"s2r://panorama/images/upgrades/mods_weapon/emp_bullets_psd.vtex\");wash-color: StatusIconColor;}", ".silencer_proc_active .statusEffectImage{background-image: url(\"s2r://panorama/images/upgrades/mods_weapon/emp_bullets_psd.vtex\");opacity: 1.0;               }"),
	})
	{
		if (!outFiles.TryGetValue(path, out var bytes)) bytes = GameFile(path);
		var at = IndexOf(bytes, Encoding.ASCII.GetBytes(find));
		if (at < 0) { Console.WriteLine($"!! {path}: \"{find}\" not found (game update?), left as it is"); continue; }
		Encoding.ASCII.GetBytes(replace).CopyTo(bytes, at);
		outFiles[path] = bytes;
	}
	var abilBytes = GameFile("scripts/abilities.vdata_c");
	var abilRes = new Resource { FileName = "scripts/abilities.vdata_c" };
	abilRes.Read(new MemoryStream(abilBytes));
	var abilRoot = ((BinaryKV3)abilRes.DataBlock!).Data.Root;
	Resource? miscRes = null;
	Resource? genericRes = null;
	byte[]? genericBytes = null;
	if (customItems.Any(n => n!["embed_powerups"] != null))
	{
		miscRes = new Resource { FileName = "scripts/misc.vdata_c" };
		miscRes.Read(new MemoryStream(GameFile("scripts/misc.vdata_c")));
	}
	foreach (var node in customItems)
	{
		var d = node!.AsObject();
		var id = (string)d["id"]!;
		Console.Write(CustomItems.AddItem(abilRoot, d, miscRes == null ? null : ((BinaryKV3)miscRes.DataBlock!).Data.Root));
		if (d["shop_group"] != null)
		{
			genericRes ??= new Resource { FileName = "scripts/generic_data.vdata_c" };
			if (genericBytes == null) { genericBytes = GameFile("scripts/generic_data.vdata_c"); genericRes.Read(new MemoryStream(genericBytes)); }
			Console.Write(CustomItems.AddToShop(((BinaryKV3)genericRes.DataBlock!).Data.Root, d));
		}
		foreach (var lang in new[] { "english", "thai" })
		{
			var groups = new Dictionary<string, Dictionary<string, string>>
			{
				["citadel_gc_mod_names"] = new() { [id] = (string)d["name"]![lang]! },
				["citadel_mods"] = new() { [id + "_passive"] = (string)d["passive"]![lang]! },
			};
			if (d["active_text"] is JsonObject activeText) groups["citadel_mods"][id + "_active"] = (string)activeText[lang]!;
			for (var n = 2; d[$"passive{n}"] is JsonObject more; n++) groups["citadel_mods"][$"{id}_passive{n}"] = (string)more[lang]!;
			if (d["labels"] is JsonObject labels)
			{
				var attr = new Dictionary<string, string>();
				foreach (var (prop, l) in labels)
				{
					var text = (string)l![lang]!;
					attr[prop + "_label"] = text;
					attr[prop + "_postvalue_label"] = text;
					if (l["prefix"] != null) attr[prop + "_prefix"] = (string)l["prefix"]!;
					if (l["postfix"] != null) attr[prop + "_postfix"] = (string)l["postfix"]!;
				}
				groups["citadel_attributes"] = attr;
			}
			foreach (var (group, tokens) in groups)
			{
				var rel = $"resource/localization/{group}/{group}_{lang}.txt";
				var text = outFiles.TryGetValue(rel, out var already)
					? Encoding.UTF8.GetString(already).TrimStart('\uFEFF')
					: File.ReadAllText(Path.Combine(gameDir, rel.Replace('/', Path.DirectorySeparatorChar)));
				outFiles[rel] = [.. new UTF8Encoding(true).GetPreamble(), .. Encoding.UTF8.GetBytes(CustomItems.AddTokens(text, tokens))];
			}
		}
		var png = Path.Combine(root, ((string)d["icon_png"]!).Replace('/', Path.DirectorySeparatorChar));
		outFiles[$"panorama/images/{(string)d["shop_icon"]!}_psd.vtex_c"] =
			CustomItems.BuildIcon(GameFile("panorama/images/items/weapon/close_quarters_psd.vtex_c"), png, 200, 8);
		outFiles[$"panorama/images/{(string)d["inventory_icon"]!}_psd.vtex_c"] =
			CustomItems.BuildIcon(GameFile("panorama/images/upgrades/mods_armor/superior_stamina_psd.vtex_c"), png, 128, 1);
		if (d["buff_modifier"]?["status_icon_image"] is { } statusImage && d["buff_modifier"]?["status_icon_png"] is { } statusPng)
			outFiles[$"panorama/images/{(string)statusImage!}_psd.vtex_c"] =
				CustomItems.BuildIcon(GameFile("panorama/images/upgrades/mods_armor/superior_stamina_psd.vtex_c"), Path.Combine(root, ((string)statusPng!).Replace('/', Path.DirectorySeparatorChar)), 128, 1);
	}
	var dataStream = new MemoryStream();
	abilRes.DataBlock!.Serialize(dataStream);
	outFiles["scripts/abilities.vdata_c"] = RewriteDataBlock(abilBytes, dataStream.ToArray());
	if (genericRes != null)
	{
		var genericStream = new MemoryStream();
		genericRes.DataBlock!.Serialize(genericStream);
		outFiles["scripts/generic_data.vdata_c"] = RewriteDataBlock(genericBytes!, genericStream.ToArray());
	}
	if (CustomSounds.Load(root) is { Count: > 0 } customSounds) Console.Write(CustomSounds.Build(customSounds, root, gamePak, outFiles));

	var outVpk = Path.Combine(outDir, uiVpkName);
	using (var pak = new Package())
	{
		foreach (var (path, bytes) in outFiles) pak.AddFile(path, bytes);
		pak.Write(outVpk);
	}
	Console.WriteLine($"vpk:    {outVpk} (Deadworks UI + {customItems.Count} custom items)");
	return outVpk;
}

static int IndexOf(byte[] haystack, byte[] needle)
{
	for (var i = 0; i <= haystack.Length - needle.Length; i++)
	{
		var j = 0;
		while (j < needle.Length && haystack[i + j] == needle[j]) j++;
		if (j == needle.Length) return i;
	}
	return -1;
}

static byte[] RewriteDataBlock(byte[] file, byte[] newData)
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
		var isData = type == 0x41544144; // "DATA"
		blocks.Add((type, isData ? newData : file.AsSpan(off, size).ToArray()));
	}
	using var ms = new MemoryStream();
	using var w = new BinaryWriter(ms);
	w.Write(0u);
	w.Write(BitConverter.ToUInt16(file, 4)); // header version
	w.Write(BitConverter.ToUInt16(file, 6)); // resource version
	w.Write(8u);
	w.Write(blockCount);
	var table = ms.Position;
	foreach (var b in blocks) { w.Write(b.type); w.Write(0u); w.Write(0u); }
	for (var i = 0; i < blocks.Count; i++)
	{
		while (ms.Position % 16 != 0) w.Write((byte)0);
		var start = ms.Position;
		w.Write(blocks[i].data);
		var end = ms.Position;
		var fieldPos = table + i * 12 + 4;
		ms.Position = fieldPos;
		w.Write((uint)(start - fieldPos));
		w.Write((uint)blocks[i].data.Length);
		ms.Position = end;
	}
	ms.Position = 0;
	w.Write((uint)ms.Length);
	return ms.ToArray();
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
