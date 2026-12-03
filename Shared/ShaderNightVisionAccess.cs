using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace UnifiedEffects.ControlsCatalog
{
    // Compiled into both menus. Reads ShaderNightVision's own ConfigEntry objects; edits go
    // through them, so its change handlers update the live goggles and its .cfg as usual.
    // With aircraft profiles enabled, the profile in use for the current aircraft is edited.
    internal static class ShaderNightVisionAccess
    {
        internal const string Guid = "byt0rpilot.ShaderNightVision";
        internal const string KropGuid = "aaron.boscali.krop-unified", StyleSection = "09 Night vision", StyleKey = "NVG style";
        private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static Type configType;

        // The only plugin-registry read (packaging pins the number of registry consumers per module).
        private static PluginInfo Info() => Chainloader.PluginInfos.TryGetValue(Guid, out var info) ? info : null;
        internal static bool Installed => Info()?.Instance != null;
        internal static string Version => Info()?.Metadata.Version?.ToString() ?? "";

        private static Type ConfigType()
        {
            if (configType != null) return configType;
            var info = Info();
            if (info == null || info.Instance == null) return null;
            configType = info.Instance.GetType().Assembly.GetType("ShaderNightVision.PluginConfig", false);
            return configType;
        }

        /// <summary>A per-profile setting (for example "TubeType", "NoiseEnabled").</summary>
        internal static ConfigEntryBase Profile(string field)
        {
            Type type = ConfigType();
            object profile = type?.GetField("currentProfile", Static)?.GetValue(null);
            return profile?.GetType().GetField(field, Instance)?.GetValue(profile) as ConfigEntryBase;
        }

        /// <summary>A shared setting (for example "fullscreenOnCamSwitch", "aircraftProfiles").</summary>
        internal static ConfigEntryBase Global(string field) => ConfigType()?.GetField(field, Static)?.GetValue(null) as ConfigEntryBase;

        internal static bool AircraftProfiles => Global("aircraftProfiles")?.BoxedValue is bool on && on;

        /// <summary>Effective style from KROP's saved choice: "Shader" only while ShaderNightVision is installed.</summary>
        internal static bool ShaderSelected(ConfigEntryBase style)
        {
            string choice = style?.BoxedValue?.ToString() ?? "Auto";
            return choice != "Enhanced" && Installed;
        }

        internal static string StyleLabel(ConfigEntryBase style)
        {
            string choice = (style?.BoxedValue?.ToString() ?? "Auto").ToUpperInvariant();
            string effective = ShaderSelected(style) ? "SHADER" : "ENHANCED";
            if (choice == "SHADER" && !Installed) return "SHADER (NOT INSTALLED - USING ENHANCED)";
            return choice == "AUTO" ? "AUTO (" + effective + ")" : choice;
        }

        internal static readonly string[] Phosphors = { "GREEN", "WHITE", "AMBER" };
        private static readonly Color[] PhosphorColours = { new Color(0f, 1f, 0f, 1f), new Color(.86f, .93f, 1f, 1f), new Color(1f, .72f, .22f, 1f) };

        internal static int PhosphorIndex(Color value)
        {
            for (int i = 0; i < PhosphorColours.Length; i++)
            {
                Color c = PhosphorColours[i];
                if (Mathf.Abs(c.r - value.r) < .02f && Mathf.Abs(c.g - value.g) < .02f && Mathf.Abs(c.b - value.b) < .02f) return i;
            }
            return -1;
        }

        internal static string PhosphorName(Color value) { int i = PhosphorIndex(value); return i < 0 ? "CUSTOM" : Phosphors[i]; }

        internal static Color NextPhosphor(Color value, int direction)
        {
            int i = PhosphorIndex(value);
            int next = i < 0 ? (direction >= 0 ? 0 : PhosphorColours.Length - 1) : (i + (direction >= 0 ? 1 : -1) + PhosphorColours.Length) % PhosphorColours.Length;
            return PhosphorColours[next];
        }
    }
}
