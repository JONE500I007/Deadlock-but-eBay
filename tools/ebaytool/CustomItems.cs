// Custom items (custom_items/custom_items.json): a copy of an existing game item with new values, its texts and its icons.
// vdatatool puts the result into the mod VPK; item2tool reads the finished item back from it for the Broker.
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

static class CustomItems
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly JsonDocumentOptions JsonOpts = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static JsonArray? Load(string root)
    {
        var path = Path.Combine(root, "custom_items", "custom_items.json");
        if (!File.Exists(path)) return null;
        return JsonNode.Parse(File.ReadAllText(path), null, JsonOpts)?["items"] as JsonArray;
    }

    // ---- a deep copy (the game's data has no clone)
    public static KVObject Clone(KVObject o)
    {
        KVObject copy;
        switch (o.ValueType)
        {
            case KVValueType.Collection:
                copy = KVObject.Collection();
                foreach (var (k, v) in o.Children) copy.Add(k, Clone(v));
                break;
            case KVValueType.Array:
                copy = KVObject.Array();
                foreach (var v in o.Values) copy.Add(Clone(v));
                break;
            case KVValueType.Null: copy = KVObject.Null(); break;
            case KVValueType.BinaryBlob: copy = KVObject.Blob(o.AsBlob()); break;
            case KVValueType.Boolean: copy = new KVObject((bool)o); break;
            case KVValueType.String: copy = new KVObject((string)o); break;
            case KVValueType.Int16: copy = new KVObject((short)o); break;
            case KVValueType.Int32: copy = new KVObject((int)o); break;
            case KVValueType.Int64: copy = new KVObject((long)o); break;
            case KVValueType.UInt16: copy = new KVObject((ushort)o); break;
            case KVValueType.UInt32: copy = new KVObject((uint)o); break;
            case KVValueType.UInt64: copy = new KVObject((ulong)o); break;
            case KVValueType.FloatingPoint: copy = new KVObject((float)o); break;
            case KVValueType.FloatingPoint64: copy = new KVObject((double)o); break;
            default: throw new NotSupportedException($"can't copy a {o.ValueType} value");
        }
        copy.Flag = o.Flag;
        return copy;
    }

    // a number, or text with a unit ("3m") kept as written
    static string Num(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : ((double)n!).ToString("0.####", Inv);

    static KVObject Property(string value)
    {
        var p = KVObject.Collection();
        p["m_strValue"] = new KVObject(value);
        return p;
    }

    // a stat the game applies: copied from an item that has it (the same property name and MODIFIER_VALUE_* type),
    // so its look (css class, display type) is the game's own
    static KVObject? FindStatDonor(KVObject abilities, string name)
    {
        // only shop items count (a hero skill can have a property of the same name that gives something else), and when
        // items disagree on the stat the one most of them use wins
        var found = new List<(string Type, KVObject Node)>();
        foreach (var (id, item) in abilities.Children)
            if (id.StartsWith("upgrade_") && item.IsCollection && item.TryGetValue("m_mapAbilityProperties", out var props) && props.IsCollection
                && props.TryGetValue(name, out var p) && p.IsCollection && p.TryGetValue("m_eProvidedPropertyType", out var type))
                found.Add(((string)type, p));
        if (found.Count == 0) return null;
        var best = found.GroupBy(f => f.Type).OrderByDescending(g => g.Count()).First().Key;
        return Clone(found.First(f => f.Type == best).Node);
    }

    // any item's property of that name (for ones like BuffDuration, whose value scales with the hero's stats)
    static KVObject? FindAnyDonor(KVObject abilities, string name)
    {
        foreach (var (_, item) in abilities.Children)
            if (item.IsCollection && item.TryGetValue("m_mapAbilityProperties", out var props) && props.IsCollection
                && props.TryGetValue(name, out var p) && p.IsCollection && p.ContainsKey("m_subclassScaleFunction"))
                return Clone(p);
        return null;
    }

    static readonly Dictionary<string, string> SlotTypes = new() { ["Weapon"] = "EItemSlotType_WeaponMod", ["Vitality"] = "EItemSlotType_Armor", ["Spirit"] = "EItemSlotType_Tech" };
    static readonly Dictionary<string, string> SlotBases = new() { ["Weapon"] = "weapon", ["Vitality"] = "armor", ["Spirit"] = "tech" };

    // adds the item to abilities.vdata; powerups = the 4 powerup modifiers of misc.vdata (for items that hand them out)
    public static string AddItem(KVObject abilities, JsonObject def, KVObject? misc)
    {
        var id = (string)def["id"]!;
        var templateId = (string)def["template"]!;
        if (!abilities.TryGetValue(templateId, out var template)) throw new InvalidOperationException($"custom item {id}: template {templateId} not found");
        var item = Clone(template);
        var tier = (int)def["tier"]!;
        var slot = (string)def["slot"]!;

        // stats the game applies (MODIFIER_VALUE_*)
        var props = item["m_mapAbilityProperties"];
        // "keep_template": the template stays what it is (its own passive and tooltip: Perfect Deflection keeps Rebuttal's parry passive);
        // the values below are set on its properties and a second Passive section is added
        var keepTemplate = def["keep_template"]?.GetValue<bool>() == true;
        var activeDef = def["active"] as JsonObject; // an item you press (Hollow Point ...): copied from an active item, its own effects zeroed
        var stats = new List<string>();
        foreach (var (name, value) in def["properties"]!.AsObject())
        {
            if (keepTemplate && props.TryGetValue(name, out var existingStat) && existingStat.IsCollection)
            {
                existingStat["m_strValue"] = new KVObject(Num(value));
                continue;
            }
            stats.Add(name);
            // "stat_types": a stat no shop item has yet (Headshot Resist) names its MODIFIER_VALUE_* type itself
            var explicitType = def["stat_types"]?[name]?.GetValue<string>();
            var node = explicitType != null ? Property("0") : FindStatDonor(abilities, name) ?? throw new InvalidOperationException($"custom item {id}: no game item has the stat {name}");
            if (explicitType != null) node["m_eProvidedPropertyType"] = new KVObject(explicitType);
            node["m_strValue"] = new KVObject(Num(value));
            props[name] = node;
        }
        // the template's own stats go (unless this item has them too)
        if (!keepTemplate)
            foreach (var name in new[] { "Stamina", "AirMoveIncreasePercent", "StaminaCooldownReduction" })
                if (!stats.Contains(name)) props.Remove(name);
        // "clone_properties": a new property copied from one the game has (so its icon / look comes with it): "item_or_ability/Property"
        if (def["clone_properties"] is JsonObject clones)
            foreach (var (name, spec) in clones)
            {
                var from = ((string)spec!["from"]!).Split('/');
                var node = Clone(abilities[from[0]]["m_mapAbilityProperties"][from[1]]);
                foreach (var drop in (spec["remove"] as JsonArray) ?? []) node.Remove((string)drop!);
                if (spec["scale"] != null) node["m_subclassScaleFunction"]["m_flStatScale"] = new KVObject(spec["scale"]!.GetValue<double>());
                if (spec["type"] != null) node["m_eProvidedPropertyType"] = new KVObject((string)spec["type"]!);
                props[name] = node;
            }
        if (activeDef != null)
            foreach (var name in new[] { "BonusFireRate", "ActiveRadius", "ActiveBonusMoveSpeed", "BulletResist", "NonHeroMult", "BonusSprintSpeed", "Radius" })
                if (!stats.Contains(name) && props.TryGetValue(name, out var own) && own.IsCollection) own["m_strValue"] = new KVObject("0");
        // plain values: set on the property the template already has (keeps its cooldown / duration scaling), else added
        var plain = new List<string>();
        if (def["values"] is JsonObject values)
            foreach (var (name, value) in values)
            {
                plain.Add(name);
                if (props.TryGetValue(name, out var existing)) existing["m_strValue"] = new KVObject(Num(value));
                else
                {
                    // a property the game has (BuffDuration ...) keeps its look and its scaling; a new one is a plain number
                    var node = FindAnyDonor(abilities, name) ?? Property(Num(value));
                    node["m_strValue"] = new KVObject(Num(value));
                    props[name] = node;
                }
            }
        // "css": the icon of a value on the card (the game picks it by the property's css class: souls, melee_damage, damage, cooldown ...)
        if (def["css"] is JsonObject cssMap)
            foreach (var (name, cls) in cssMap)
                if (props.TryGetValue(name, out var cssProp) && cssProp.IsCollection) cssProp["m_strCSSClass"] = new KVObject((string)cls!);
        var tileNames = ((def["passive_tiles"] as JsonArray) ?? []).Select(n => (string)n!).ToHashSet();
        var shown = stats.Where(s => !tileNames.Contains(s)).ToList(); // a stat shown as a big Passive box is not a line under Innate too
        if (def["display_only"] is JsonObject only)
            foreach (var (name, value) in only)
            {
                props[name] = Property(Num(value)); // no m_eProvidedPropertyType: the plugin applies it
                shown.Add(name);
            }

        // "negative": stats that are a downside show in red on the card (the game's m_bIsNegativeAttribute)
        if (def["negative"] is JsonArray negatives)
            foreach (var n in negatives)
                if (props.TryGetValue((string)n!, out var negProp) && negProp.IsCollection) negProp["m_bIsNegativeAttribute"] = new KVObject(true);
        // it is a normal, enabled item of its own
        item["m_bDisabled"] = new KVObject(false);
        item.Remove("m_eAbilityRequirements");
        item["m_iItemTier"] = new KVObject($"EModTier_{tier}");
        item["m_eItemSlotType"] = new KVObject(SlotTypes[slot]);
        var multibase = KVObject.Array();
        multibase.Add(new KVObject($"{SlotBases[slot]}_upgrade_t{tier}")); // the game's cost / tier base for that slot
        item["_multibase"] = multibase;
        var components = KVObject.Array();
        foreach (var n in (def["components"] as JsonArray) ?? []) components.Add(new KVObject((string)n!)); // the items it is upgraded from
        item["m_vecComponentItems"] = components;

        // icons (panorama:"file://{images}/...psd")
        KVObject Image(string path) { var s = new KVObject($"file://{{images}}/{path}.psd"); s.Flag = KVFlag.Panorama; return s; }
        item["m_strShopIconLarge"] = Image((string)def["shop_icon"]!);
        item["m_strAbilityImage"] = Image((string)def["inventory_icon"]!);

        // the card, laid out like the game's own: the stats as plain lines under "Innate", then "Passive" (its cooldown is
        // shown in the header bar by the game) with the text, big boxes for the important values and plain lines for the rest
        KVObject Names(IEnumerable<string> list) { var a = KVObject.Array(); foreach (var n in list) a.Add(new KVObject(n)); return a; }
        var sections = item["m_vecTooltipSectionInfo"];
        var innate = sections.Values.First()["m_vecSectionAttributes"].Values.First();
        if (!keepTemplate)
        {
            innate["m_vecElevatedAbilityProperties"] = KVObject.Array();
            innate["m_vecAbilityProperties"] = def["innate"] is JsonArray innateOrder ? Names(innateOrder.Select(n => (string)n!)) : Names(shown); // "innate" = the order of the stat lines
            innate.Remove("m_bRemoveAttributesBackgroundColor");
        }
        else if (def["innate"] is JsonArray innateNames)
            innate["m_vecAbilityProperties"] = Names(innateNames.Select(n => (string)n!)); // the template's stats line, with other stats
        KVObject Tiles(JsonArray? names)
        {
            var list = KVObject.Array();
            foreach (var n in names ?? [])
            {
                var tile = KVObject.Collection();
                tile["m_strImportantProperty"] = new KVObject((string)n!);
                list.Add(tile);
            }
            return list;
        }
        if (keepTemplate)
        {
            // the template's Passive stays; a second Passive section (the new text, big boxes, rows) is added after it.
            // "passive_replace": the template's Passive itself gets the new text, boxes and rows (its counting and label stay)
            var replace = def["passive_replace"]?.GetValue<bool>() == true;
            var second = replace ? sections.Values.Skip(1).First() : Clone(sections.Values.Skip(1).First());
            var secondAttr = second["m_vecSectionAttributes"].Values.First();
            secondAttr["m_strLocString"] = new KVObject($"#{id}_passive");
            secondAttr["m_vecImportantAbilityProperties"] = Tiles(def["passive_tiles"] as JsonArray);
            secondAttr["m_vecAbilityProperties"] = Names(((def["passive_rows"] as JsonArray) ?? []).Select(n => (string)n!));
            secondAttr.Remove("m_bRemoveAttributesBackgroundColor");
            if (!replace) sections.Add(second);
        }
        else if (activeDef == null && def["passives"] is JsonArray passiveList && passiveList.Count > 0)
        {
            // "passives": a Passive section for each entry ("tiles", "rows"); the first uses "passive" for its text, the next ones "passive2", "passive3" ...
            // (only the section that lists AbilityCooldown in its rows shows the cooldown)
            var template1 = sections.Values.Skip(1).First();
            var rebuilt = KVObject.Array();
            rebuilt.Add(sections.Values.First());
            for (var n = 0; n < passiveList.Count; n++)
            {
                var section = n == 0 ? template1 : Clone(template1);
                var attr = section["m_vecSectionAttributes"].Values.First();
                attr["m_strLocString"] = new KVObject(n == 0 ? $"#{id}_passive" : $"#{id}_passive{n + 1}");
                attr["m_vecImportantAbilityProperties"] = Tiles(passiveList[n]!["tiles"] as JsonArray);
                attr["m_vecAbilityProperties"] = Names(((passiveList[n]!["rows"] as JsonArray) ?? []).Select(x => (string)x!));
                attr.Remove("m_bRemoveAttributesBackgroundColor");
                rebuilt.Add(section);
            }
            foreach (var rest in sections.Values.Skip(2)) rebuilt.Add(rest);
            item["m_vecTooltipSectionInfo"] = rebuilt;
        }
        else if (activeDef == null)
        {
            var passive = sections.Values.Skip(1).First()["m_vecSectionAttributes"].Values.First();
            passive["m_strLocString"] = new KVObject($"#{id}_passive");
            passive["m_vecImportantAbilityProperties"] = Tiles(def["passive_tiles"] as JsonArray);
            passive["m_vecAbilityProperties"] = Names(((def["passive_rows"] as JsonArray) ?? []).Select(n => (string)n!));
            passive.Remove("m_bRemoveAttributesBackgroundColor");
        }
        else
        {
            // Innate (the stats) + Active (text, big boxes, duration / cooldown rows); the template's Passive section goes
            var activeSection = sections.Values.Skip(2).First();
            var attr = activeSection["m_vecSectionAttributes"].Values.First();
            attr["m_strLocString"] = new KVObject($"#{id}_active");
            attr["m_vecImportantAbilityProperties"] = Tiles(activeDef["tiles"] as JsonArray);
            attr["m_vecAbilityProperties"] = Names(((activeDef["rows"] as JsonArray) ?? []).Select(n => (string)n!));
            var keep = KVObject.Array();
            keep.Add(sections.Values.First());
            // "with_passive": the card has a Passive section (text "passive", no boxes or rows) before the Active one
            if (def["with_passive"]?.GetValue<bool>() == true)
            {
                var passiveSection = sections.Values.Skip(1).First();
                var pAttr = passiveSection["m_vecSectionAttributes"].Values.First();
                pAttr["m_strLocString"] = new KVObject($"#{id}_passive");
                pAttr["m_vecImportantAbilityProperties"] = Tiles(def["passive_tiles"] as JsonArray);
                pAttr["m_vecAbilityProperties"] = Names(((def["passive_rows"] as JsonArray) ?? []).Select(n => (string)n!));
                pAttr.Remove("m_bRemoveAttributesBackgroundColor");
                keep.Add(passiveSection);
            }
            keep.Add(activeSection);
            item["m_vecTooltipSectionInfo"] = keep;
        }

        // the stats are given by the item itself; the template's unlimited air jump / dash passive is dropped
        if (!keepTemplate)
        {
            var modifier = item["m_AutoIntrinsicModifiers"].Values.First();
            var onlyModifier = KVObject.Array();
            onlyModifier.Add(modifier);
            item["m_AutoIntrinsicModifiers"] = onlyModifier; // (the template's aura / other modifiers go)
            modifier.Remove("m_nEnabledStateMask");
            var registered = modifier["m_vecAutoRegisterModifierValueFromAbilityPropertyName"];
            registered.Clear();
            foreach (var name in stats) registered.Add(new KVObject(name));
        }
        else
        {
            // new stats (not on the template) are registered with the template's own modifier, or the game would not apply them
            if (stats.Count > 0 && item["m_AutoIntrinsicModifiers"].Values.First().TryGetValue("m_vecAutoRegisterModifierValueFromAbilityPropertyName", out var keepRegistered))
                foreach (var name in stats) keepRegistered.Add(new KVObject(name));
            // a name of its own for the modifier the parry hands out, so the plugin can tell when a parry worked
            if (def["parry_modifier_name"] != null)
                item["m_AutoIntrinsicModifiers"].Values.First()["m_BuffModifier"]["_my_subclass_name"] = new KVObject((string)def["parry_modifier_name"]!);
            // a barrier the plugin hands out (AddModifier "<item>/<name>"): copied from Reactive Barrier's, its stat registered
            if (def["barrier_modifier"] is JsonObject bm)
            {
                var barrier = Clone(abilities["upgrade_vex_barrier"]["m_BarrierModifier"]);
                barrier["_my_subclass_name"] = new KVObject((string)bm["name"]!);
                var list = barrier["m_vecAutoRegisterModifierValueFromAbilityPropertyName"];
                list.Clear();
                list.Add(new KVObject((string)bm["property"]!));
                item["m_BarrierModifier"] = barrier;
            }
        }

        // Enhanced: what it adds
        if (keepTemplate)
        {
            var onlyUpgrade = KVObject.Collection();
            onlyUpgrade["m_vecPropertyUpgrades"] = KVObject.Array();
            var all = KVObject.Array();
            all.Add(onlyUpgrade);
            item["m_vecAbilityUpgrades"] = all;
        }
        var upgrades = item["m_vecAbilityUpgrades"].Values.First()["m_vecPropertyUpgrades"];
        upgrades.Clear();
        if (def["enhanced_bonus"] is JsonObject bonus)
            foreach (var (name, value) in bonus)
            {
                var up = KVObject.Collection();
                up["m_strPropertyName"] = new KVObject(name);
                up["m_strBonus"] = new KVObject(Num(value));
                upgrades.Add(up);
            }

        // Corrupted: the stronger stats (the game adds its random downside); no "corrupted_bonus" = the item can't be Corrupted
        item.Remove("m_CorruptedItemInfo");
        if (def["corrupted_bonus"] is JsonObject corrupted)
        {
            var list = KVObject.Array();
            foreach (var (name, value) in corrupted)
            {
                var up = KVObject.Collection();
                up["m_strPropertyName"] = new KVObject(name);
                up["m_strBonus"] = new KVObject(Num(value));
                list.Add(up);
            }
            var upgrade = KVObject.Collection();
            upgrade["m_vecPropertyUpgrades"] = list;
            var info = KVObject.Collection();
            info["m_Upgrade"] = upgrade;
            item["m_CorruptedItemInfo"] = info;
        }

        // the 4 powerup modifiers (Casting, Gun, Movement, Survival), copied from the game's pickups so the plugin can
        // hand them out with AddModifier("<item>/<subclass>"): casting_powerup_pickup ... survival_powerup_pickup
        var powerups = "";
        if (def["embed_powerups"]?.GetValue<bool>() == true)
        {
            if (misc == null) throw new InvalidOperationException($"custom item {id}: misc.vdata is needed for the powerups");
            var list = KVObject.Array();
            foreach (var key in new[] { "casting_powerup_pickup", "gun_powerup_pickup", "movement_powerup_pickup", "survival_powerup_pickup" })
                list.Add(Clone(misc[key]["m_sModifer"]));
            item["m_PowerupModifiers"] = list;
            powerups = " + 4 powerup modifiers";
        }

        // an active item's effect shows like Infuser's: a buff icon with its timer on the health bar while it lasts
        if (activeDef != null && activeDef["buff_display"]?.GetValue<bool>() == true && item.TryGetValue("m_ActiveModifier", out var buff))
        {
            buff["m_bIsHidden"] = new KVObject(false);
            buff["m_eModifierDisplayLocaiton"] = new KVObject("MODIFIER_DISPLAY_HEALTHBAR");
            buff["m_eHudDisplayLocation"] = new KVObject("DISPLAY_HUD_NONE");
            buff["m_strHudIcon"] = Image((string)def["inventory_icon"]!);
            buff["m_sLocalizationName"] = new KVObject(id);
            buff["m_strHintText"] = new KVObject(id);
        }

        // "buff_modifier": a buff of the item's own that shows its icon and a timer on the health bar like Infuser's, for the plugin to hand out
        // with AddModifier("<item>/<name>"): copied from the active items' own modifier (the one Arcane Devourer's effect shows with), without its effects
        if (def["buff_modifier"] is JsonObject buffDef)
        {
            // the game finds a modifier by "<entry>/<name>" through the fields of the entry's class (a plain item has no such field), so the buff
            // lives in an entry of its own with Arcane Devourer's class (nobody holds it, it is not in the shop): AddModifier "<item>_buff/<name>"
            var helper = Clone(abilities["upgrade_dps_aura"]);
            var buffMod = helper["m_ActiveModifier"];
            buffMod["_my_subclass_name"] = new KVObject((string)buffDef["name"]!);
            if (buffMod.TryGetValue("m_vecAutoRegisterModifierValueFromAbilityPropertyName", out var noEffects)) noEffects.Clear();
            else { noEffects = KVObject.Array(); buffMod["m_vecAutoRegisterModifierValueFromAbilityPropertyName"] = noEffects; }
            // "stats": stats the buff gives; their values come from the plugin per instance (AddModifier with ability values), so they start at 0
            if (buffDef["stats"] is JsonArray buffStats)
                foreach (var s in buffStats)
                {
                    var statName = (string)s!;
                    var donor = FindStatDonor(abilities, statName) ?? throw new InvalidOperationException($"custom item {id}: no game item has the stat {statName}");
                    donor["m_strValue"] = new KVObject("0");
                    helper["m_mapAbilityProperties"][statName] = donor;
                    // the item has them too (value 0, nothing registers them): the buff is given with the item as its ability, which is where the game
                    // reads each stat's type from
                    var itemStat = FindStatDonor(abilities, statName)!;
                    itemStat["m_strValue"] = new KVObject("0");
                    props[statName] = itemStat;
                    noEffects.Add(new KVObject(statName));
                }
            // "per_stamina": the buff's game stats as fixed values, the way the game's own pickups give stats (m_vecScriptValues on a plain modifier_base):
            // a modifier for every max Stamina from 1 to max_stamina, plain ("s<n>") and Enhanced ("e<n>", x enhanced_multiplier), each a copy of the
            // helper's Heroic Aura ally buff, which the plugin finds as AddModifier "<item>_buff/<prefix>_aura_s6/<prefix>_s6".
            // (Values handed over with AddModifier never took: the Deadworks log said "ModifierOverride", the stats stayed 0, on either modifier.)
            // "fixed": one such modifier with these values ("<prefix>_aura_fixed/<prefix>_fixed"), for a buff that is the same every time (Ether Runners)
            // "fixed_enhanced" / "fixed_corrupted": the same buff with other values for an Enhanced / Corrupted item ("<prefix>_aura_enhanced/<prefix>_enhanced" ...)
            foreach (var (variant, fixedStats) in new[] { ("fixed", buffDef["fixed"] as JsonObject), ("enhanced", buffDef["fixed_enhanced"] as JsonObject), ("corrupted", buffDef["fixed_corrupted"] as JsonObject) })
            {
                if (fixedStats == null) continue;
                var fixedAuras = helper["m_AutoIntrinsicModifiers"];
                var aura = Clone(fixedAuras.Values.First(a => a.ContainsKey("m_modifierProvidedByAura")));
                var fixedPrefix = (string?)buffDef["prefix"] ?? "boundless";
                aura["_my_subclass_name"] = new KVObject($"{fixedPrefix}_aura_{variant}");
                var mod = aura["m_modifierProvidedByAura"];
                mod["_my_subclass_name"] = new KVObject($"{fixedPrefix}_{variant}");
                mod.Remove("m_vecAutoRegisterModifierValueFromAbilityPropertyName");
                var scriptValues = KVObject.Array();
                foreach (var (stat, value) in fixedStats)
                {
                    var v = KVObject.Collection();
                    v["m_eModifierValue"] = new KVObject((string)(FindStatDonor(abilities, stat) ?? throw new InvalidOperationException($"custom item {id}: no game item has the stat {stat}"))["m_eProvidedPropertyType"]);
                    v["m_value"] = new KVObject((float)(double)value!);
                    scriptValues.Add(v);
                }
                mod["m_vecScriptValues"] = scriptValues;
                fixedAuras.Add(aura);
            }
            if (buffDef["per_stamina"] is JsonObject perStamina)
            {
                var auras = helper["m_AutoIntrinsicModifiers"];
                var plainAura = Clone(auras.Values.First(a => a.ContainsKey("m_modifierProvidedByAura")));
                var prefix = (string?)buffDef["prefix"] ?? "boundless";
                var maxStamina = buffDef["max_stamina"]?.GetValue<int>() ?? 40;
                var enhancedMultiplier = buffDef["enhanced_multiplier"]?.GetValue<double>() ?? 1.5;
                var types = perStamina.Select(p => (Type: (string)(FindStatDonor(abilities, p.Key) ?? throw new InvalidOperationException($"custom item {id}: no game item has the stat {p.Key}"))["m_eProvidedPropertyType"],
                    PerStamina: (double)p.Value!)).ToList();
                foreach (var (tag, multiplier) in new[] { ("s", 1.0), ("e", enhancedMultiplier) })
                    for (var n = 1; n <= maxStamina; n++)
                    {
                        var aura = Clone(plainAura);
                        aura["_my_subclass_name"] = new KVObject($"{prefix}_aura_{tag}{n}");
                        var mod = aura["m_modifierProvidedByAura"];
                        mod["_my_subclass_name"] = new KVObject($"{prefix}_{tag}{n}");
                        mod.Remove("m_vecAutoRegisterModifierValueFromAbilityPropertyName");
                        var scriptValues = KVObject.Array();
                        foreach (var (type, per) in types)
                        {
                            var v = KVObject.Collection();
                            v["m_eModifierValue"] = new KVObject(type);
                            v["m_value"] = new KVObject((float)(n * per * multiplier));
                            scriptValues.Add(v);
                        }
                        mod["m_vecScriptValues"] = scriptValues;
                        auras.Add(aura);
                    }
            }
            var buffHidden = buffDef["hidden"]?.GetValue<bool>() == true; // a buff with no icon of its own (the item's own effect shows)
            buffMod["m_bIsHidden"] = new KVObject(buffHidden);
            buffMod["m_eModifierDisplayLocaiton"] = new KVObject("MODIFIER_DISPLAY_HEALTHBAR");
            buffMod["m_eHudDisplayLocation"] = new KVObject("DISPLAY_HUD_NONE");
            buffMod["m_strHudIcon"] = Image((string)def["inventory_icon"]!);
            buffMod["m_sLocalizationName"] = new KVObject(id);
            buffMod["m_strHintText"] = new KVObject(id);
            // the small icon over the ammo is a CSS class (unit_status_icons.vcss) with a fixed image: the class of a disabled item is used and its image
            // is replaced by the item's icon (Program.cs), so the buff shows the item's own icon
            if (buffDef["status_icon_class"] != null) buffMod["m_strSmallIconCssClass"] = new KVObject((string)buffDef["status_icon_class"]!);
            // nobody holds the helper and the shop must not list it (it is a copy of a Tier 3 shop item): Legendary tier, which the shop never lists
            helper["m_iItemTier"] = new KVObject("EModTier_5");
            abilities[id + "_buff"] = helper;
        }

        // "cast_sound" / "cast_effect": the sound and the effect when the item is pressed; "active_effect": what the item's own buff shows and plays
        // while it lasts (particle, looping sound, end sound): all names of an item that has them (Fury Trance: Mods.Armor.Fury.Trance.*, particles/upgrades/fury_trance*)
        KVObject Named(string value, KVFlag flag) { var n = new KVObject(value); n.Flag = flag; return n; }
        if (def["cast_sound"] != null) item["m_strCastSound"] = Named((string)def["cast_sound"]!, KVFlag.SoundEvent);
        if (def["cast_effect"] != null) item["m_CastTargetEffect"] = Named((string)def["cast_effect"]!, KVFlag.ResourceName);
        if (def["active_effect"] is JsonObject activeFx && item.TryGetValue("m_ActiveModifier", out var activeMod))
        {
            if (activeFx["particle"] != null) activeMod["m_strParticleEffect"] = Named((string)activeFx["particle"]!, KVFlag.ResourceName);
            if (activeFx["loop_sound"] != null) activeMod["m_sAmbientLoopingSound"] = Named((string)activeFx["loop_sound"]!, KVFlag.SoundEvent);
            if (activeFx["end_sound"] != null) activeMod["m_sExpiredSound"] = Named((string)activeFx["end_sound"]!, KVFlag.SoundEvent);
        }

        // a passive item with a cooldown (Melee Charge, Crushing Fists ...) shows in the passive items area with its cooldown timer
        if (def["show_in_passive_area"]?.GetValue<bool>() == true) item["m_bShowInPassiveItemsArea"] = new KVObject(true);

        abilities[id] = item;
        return $"== custom item {id} (from {templateId}, {slot} T{tier}): {string.Join(", ", shown.Concat(plain))}{powerups}\n";
    }

    // ---- the shop: an item is only listed when it is in one of generic_data's shop groups ("shop_group", e.g. EMoreHealth)
    static readonly Dictionary<string, string> GroupLists = new() { ["Weapon"] = "m_vecWeaponGroups", ["Vitality"] = "m_vecArmorGroups", ["Spirit"] = "m_vecSpiritGroups" };
    public static string AddToShop(KVObject generic, JsonObject def)
    {
        var id = (string)def["id"]!;
        var group = def["shop_group"]?.GetValue<string>();
        if (group == null) return "";
        var list = GroupLists[(string)def["slot"]!];
        foreach (var g in generic[list].Values)
            if (g.TryGetValue("m_eShopGroup", out var name) && (string)name == group)
            {
                g["m_vecUpgrades"].Add(new KVObject(id));
                return $"== shop: {id} added to {list} / {group}\n";
            }
        throw new InvalidOperationException($"custom item {id}: shop group {group} not found in {list}");
    }

    // ---- texts: tokens added to a localization file (before the closing brace of "Tokens")
    public static string AddTokens(string text, Dictionary<string, string> tokens)
    {
        foreach (var (token, value) in tokens)
        {
            if (text.Contains($"\"{token}\"")) continue;
            var end = text.LastIndexOf('}', text.LastIndexOf('}') - 1);
            end = text.LastIndexOf('\n', end) + 1;
            text = text[..end] + $"\t\t\"{token}\"\t\t\"{value.Replace("\"", "\\\"")}\"\r\n" + text[end..];
        }
        return text;
    }

    // ---- icons: a game icon with the same size and format is the template of the file; only the pixels are replaced
    // (BGRA8888, uncompressed, mips from the smallest to the full size)
    public static byte[] BuildIcon(byte[] donor, string pngPath, int size, int mips)
    {
        using var source = SKBitmap.Decode(pngPath) ?? throw new InvalidDataException($"can't read {pngPath}");
        var sizes = Enumerable.Range(0, mips).Select(m => Math.Max(1, size >> m)).ToArray();
        var pixels = new List<byte[]>();
        foreach (var s in sizes)
        {
            var info = new SKImageInfo(s, s, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            using var scaled = source.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)) ?? throw new InvalidDataException("resize failed");
            pixels.Add(scaled.Bytes.ToArray());
        }
        var dataSize = pixels.Sum(p => p.Length);
        if (donor.Length <= dataSize) throw new InvalidDataException("the template icon is too small");
        using var ms = new MemoryStream();
        ms.Write(donor, 0, donor.Length - dataSize);
        for (var m = mips - 1; m >= 0; m--) ms.Write(pixels[m]);
        var bytes = ms.ToArray();
        // check: it must read back as the picture
        var res = new Resource();
        res.Read(new MemoryStream(bytes));
        var t = (Texture)res.DataBlock!;
        if (t.Width != size || t.Height != size || t.NumMipLevels != mips) throw new InvalidDataException("the icon doesn't read back as expected");
        using var back = t.GenerateBitmap();
        if (!back.Bytes.SequenceEqual(pixels[0])) throw new InvalidDataException("the icon's pixels don't read back");
        return bytes;
    }
}
