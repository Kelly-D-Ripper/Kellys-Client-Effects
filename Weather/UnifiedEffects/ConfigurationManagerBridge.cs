using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace UnifiedEffects
{
    // Configuration Manager's F1 search normally sees loader plugins and scene
    // objects. Our private modules are deliberately hidden from both inventories.
    // Add only their real owners to this optional menu's search result; their
    // original ConfigEntry objects remain the only source of setting values.
    internal static class ConfigurationManagerBridge
    {
        internal const string PluginId = "com.bepis.bepinex.configurationmanager";
        private static Harmony harmony;
        internal static bool IsActive => harmony != null;
        private static readonly FieldInfo DescriptionField = typeof(ConfigEntryBase).GetField("<Description>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly HashSet<string> DormantKeys = new HashSet<string>(StringComparer.Ordinal) {
            "aaron.boscali.weather-unified/Weather/CinematicCloudsEnabled",
            "aaron.boscali.weather-unified/Weather/CloudHalfResolution",
            "aaron.boscali.weather-unified/Weather/CloudTemporalUpdate",
            "aaron.boscali.unified/Immersion/Contrails",
            "aaron.boscali.unified/Immersion/DustWakes",
            "aaron.boscali.betternight/8. Street Lights - Range & Destruction/Destructible",
            "aaron.boscali.betternight/2. Night/Extra Ambient When NVG Active"
        };
        private static readonly Dictionary<ConfigEntryBase, HiddenEntry> HiddenEntries = new Dictionary<ConfigEntryBase, HiddenEntry>();
        // Configuration Manager copies public fields from any tag whose type is named ConfigurationManagerAttributes.
        // Only display metadata changes: config files, sections and keys keep their original identities.
        private sealed class ConfigurationManagerAttributes { public bool? Browsable; public string Category; }
        private sealed class HiddenEntry
        {
            internal readonly ConfigDescription Original, Decorated;
            internal readonly object Tag;
            internal HiddenEntry(ConfigEntryBase entry, bool hidden, string category)
            {
                Original = entry.Description;
                Tag = new ConfigurationManagerAttributes { Browsable = hidden ? false : (bool?)null, Category = category };
                Decorated = new ConfigDescription(Original?.Description ?? "", Original?.AcceptableValues,
                    (Original?.Tags ?? Array.Empty<object>()).Concat(new[] { Tag }).ToArray());
            }
        }

        // F1 lists plugins alphabetically by display name. Give the private modules one shared
        // prefix so the whole pack sits together under the public "Client Effects & Weather" entry.
        internal const string FamilyName = "Client Effects & Weather";
        internal static readonly Dictionary<string, string> ModuleNames = new Dictionary<string, string>(StringComparer.Ordinal) {
            ["aaron.boscali.unified"] = FamilyName + " - Pilot, Street Lights & Warnings",
            ["aaron.boscali.krop-unified"] = FamilyName + " - KROP Effects, Audio & NVG",
            ["aaron.boscali.betternight"] = FamilyName + " - Better Night",
            ["aaron.boscali.cockpit-audio"] = FamilyName + " - Cockpit Audio",
            ["aaron.boscali.cockpitfeel"] = FamilyName + " - Cockpit Feel",
            ["aaron.boscali.airfield-lighting"] = FamilyName + " - Airfield Lighting",
            ["aaron.boscali.missile-unified"] = FamilyName + " - Missile Booms",
            ["aaron.boscali.control-unified"] = FamilyName + " - Ctrl+F8 Panel",
        };
        private static readonly PropertyInfo NameProperty = typeof(BepInPlugin).GetProperty(nameof(BepInPlugin.Name));
        // BepInPlugin is an Attribute: its equality and hash follow field values, which a rename changes.
        private static readonly List<KeyValuePair<BepInPlugin, string>> OriginalNames = new List<KeyValuePair<BepInPlugin, string>>();

        // Display categories (F1 only). Keys are owner/section/key; unmatched entries keep their section.
        internal static string DisplayCategory(string owner, string section, string key)
        {
            if (owner == "aaron.boscali.weather-unified" && section == "Weather")
            {
                switch (key)
                {
                    case "Enabled": case "ConsoleKey": case "ConsoleKeyRequiresCtrl": case "ConsoleKeyOFallback":
                        return "Weather - General";
                    case "TapeMoves": case "Pace": case "SeedMode": case "FixedSeed": case "MinConditions":
                    case "MaxConditions": case "WindVariability": case "TurbulenceMultiplier":
                        return "Weather - Forecast";
                    case "SunShaftsEnabled": case "SunDiscEnabled": case "SkyPhenomenaEnabled": case "AuroraEnabled":
                    case "RedSpritesEnabled": case "BlueJetsEnabled": case "DarkNightsEnabled":
                    case "CinematicCloudsEnabled": case "CloudHalfResolution": case "CloudTemporalUpdate":
                        return "Environment - Sky & night";
                    case "OceanWavesEnabled": case "SeaSprayEnabled": case "SeaSprayParticlesEnabled":
                    case "SeaFoamWakeEnabled": case "SeaSurfaceWashEnabled":
                        return "Environment - Ocean";
                    default:
                        return "Weather - Rain & storms";
                }
            }
            if (owner == "aaron.boscali.unified")
            {
                switch (section)
                {
                    case "Immersion":
                        return key == "SunGlare" || key == "HelmetVisor" || key == "HelmetReflection" ? "Cockpit - Sun glare & visor" : "Cockpit - Pilot body";
                    case "Lighting": return "Lighting - Street lights";
                    case "Audio": return "Audio - Voice warnings";
                    case "Impact marks": return "Visual - Impact marks";
                }
            }
            if (owner == "aaron.boscali.krop-unified" && section == "09 Night vision") return "09 Night vision (Enhanced mode)";
            return null;
        }

        internal static void Shutdown()
        {
            NoAtmoConfigurationDrawers.DetachAll();
            RestoreDormantEntries();
            RestoreModuleNames();
            harmony?.UnpatchSelf();
            harmony = null;
        }

        private static void RenameModules()
        {
            if (NameProperty?.GetSetMethod(true) == null) return;
            foreach (var info in ModuleRegistry.PrivateModules)
            {
                var metadata = info?.Metadata;
                if (metadata == null || OriginalNames.Any(x => ReferenceEquals(x.Key, metadata)) || !ModuleNames.TryGetValue(metadata.GUID, out string name)) continue;
                OriginalNames.Add(new KeyValuePair<BepInPlugin, string>(metadata, metadata.Name));
                NameProperty.SetValue(metadata, name, null);
            }
        }

        private static void RestoreModuleNames()
        {
            foreach (var pair in OriginalNames)
                if (NameProperty?.GetSetMethod(true) != null) NameProperty.SetValue(pair.Key, pair.Value, null);
            OriginalNames.Clear();
        }

        internal static void Initialize(ManualLogSource log)
        {
            if (harmony != null || !Chainloader.PluginInfos.TryGetValue(PluginId, out var plugin) || plugin.Instance == null) return;
            try
            {
                var searcher = plugin.Instance.GetType().Assembly.GetType("ConfigurationManager.SettingSearcher", false);
                var find = searcher == null ? null : AccessTools.DeclaredMethod(searcher, "FindPlugins", Type.EmptyTypes);
                if (find == null || !find.IsStatic || find.ReturnType != typeof(BaseUnityPlugin[]))
                {
                    log.LogWarning("F1 compatibility unavailable: Configuration Manager's plugin search API changed. FX MFD controls remain available.");
                    return;
                }
                var patcher = new Harmony("aaron.boscali.weather-unified.configuration-manager");
                patcher.Patch(find, postfix: new HarmonyMethod(typeof(ConfigurationManagerBridge), nameof(IncludePrivateOwners)));
                harmony = patcher;
                log.LogInfo("F1 Configuration Manager can discover the eight private effects modules without adding DOORMAN entries.");
            }
            catch (Exception error)
            {
                log.LogWarning("F1 compatibility could not be enabled: " + error.Message + ". FX MFD controls remain available.");
            }
        }

        private static void IncludePrivateOwners(ref BaseUnityPlugin[] __result)
        {
            // This runs when F1 rebuilds its menu, not in a frame update.
            List<BaseUnityPlugin> expanded = null;
            foreach (var info in ModuleRegistry.PrivateModules)
            {
                var owner = info.Instance;
                if (owner == null || (__result != null && Array.IndexOf(__result, owner) >= 0)) continue;
                if (expanded == null) expanded = __result == null ? new List<BaseUnityPlugin>() : new List<BaseUnityPlugin>(__result);
                if (!expanded.Contains(owner)) expanded.Add(owner);
            }
            if (expanded != null) __result = expanded.ToArray();
            RenameModules();
            HideDormantEntries(__result);
        }

        private static void HideDormantEntries(BaseUnityPlugin[] owners)
        {
            if (DescriptionField == null || owners == null) return;
            foreach (var owner in owners)
            {
                if (owner == null || !owner.Info.Metadata.GUID.StartsWith("aaron.boscali.", StringComparison.Ordinal)) continue;
                foreach (var setting in owner.Config)
                {
                    var entry = setting.Value;
                    string guid = owner.Info.Metadata.GUID;
                    string identity = guid + "/" + setting.Key.Section + "/" + setting.Key.Key;
                    bool dormant = DormantKeys.Contains(identity);
                    string category = DisplayCategory(guid, setting.Key.Section, setting.Key.Key);
                    if ((!dormant && category == null) || HiddenEntries.ContainsKey(entry)) continue;
                    var hidden = new HiddenEntry(entry, dormant, category);
                    DescriptionField.SetValue(entry, hidden.Decorated);
                    HiddenEntries.Add(entry, hidden);
                }
            }
        }

        internal static void RestoreDormantEntries()
        {
            foreach (var pair in HiddenEntries)
            {
                if (ReferenceEquals(pair.Key.Description, pair.Value.Decorated)) DescriptionField.SetValue(pair.Key, pair.Value.Original);
                else if (pair.Key.Description?.Tags != null && pair.Key.Description.Tags.Any(x => ReferenceEquals(x, pair.Value.Tag)))
                {
                    var current = pair.Key.Description;
                    DescriptionField.SetValue(pair.Key, new ConfigDescription(current.Description, current.AcceptableValues,
                        current.Tags.Where(x => !ReferenceEquals(x, pair.Value.Tag)).ToArray()));
                }
            }
            HiddenEntries.Clear();
        }
    }
}
