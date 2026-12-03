using System;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace KropClientEffects
{
    internal enum NightVisionStyleChoice { Auto, Enhanced, Shader }

    // Only one night-vision style runs at a time.
    //  Enhanced: the game's own NVG post-processing plus the optional KROP NVG effects.
    //  Shader:   the separately installed ShaderNightVision mod (byt0rpilot.ShaderNightVision).
    // ShaderNightVision replaces NightVision.Update with a prefix that never runs the original,
    // so Enhanced mode temporarily removes only that prefix, hides its goggle canvas and removes
    // its per-frame screen-copy camera hook. Shader mode restores exactly the same prefix.
    // Nothing is written to ShaderNightVision's settings or files.
    internal static class NightVisionStyle
    {
        internal const string ShaderGuid = "byt0rpilot.ShaderNightVision";
        internal static ConfigEntry<NightVisionStyleChoice> Choice;

        private static readonly MethodInfo NativeUpdate = AccessTools.Method(typeof(NightVision), "Update");
        private static readonly FieldInfo ActiveField = AccessTools.Field(typeof(NightVision), "nightVisActive");
        private static readonly FieldInfo SelectedField = AccessTools.Field(typeof(NightVision), "nightVisSelected");
        private static readonly FieldInfo VolumeField = AccessTools.Field(typeof(NightVision), "postProcessing");

        private static Assembly shader;
        private static string shaderVersion = "";
        private static MethodInfo shaderPrefix, shaderInitialize;
        private static int shaderPriority = Priority.Normal;
        private static Type hookType;
        private static FieldInfo canvasField, objectField;
        private static float nextProbe;
        private static bool applied, appliedShader, dirty = true;
        private static GameObject knownCanvas;

        internal static bool ShaderInstalled => Resolve();
        internal static string ShaderVersion => Resolve() ? shaderVersion : "";
        /// <summary>True while ShaderNightVision owns the NVG presentation.</summary>
        internal static bool ShaderActive => applied && appliedShader;
        internal static bool WantShader => Choice != null && Choice.Value != NightVisionStyleChoice.Enhanced && Resolve() && shaderPrefix != null;

        internal static void Initialize()
        {
            Choice = Settings.File.Bind(NightVisionEffects.Section, "NVG style", NightVisionStyleChoice.Auto,
                "Auto: Shader when the separately installed ShaderNightVision mod is present, otherwise Enhanced. " +
                "Enhanced: the game's NVG with the optional KROP NVG effects. Shader: ShaderNightVision's goggle mask and shader; KROP NVG effects pause. Only one style runs at a time. Client-local.");
            // Apply at once so menus and the next NVG keypress see the chosen style.
            Choice.SettingChanged += (_, __) => { dirty = true; if (Plugin.Running) Tick(); };
        }

        private static bool Resolve()
        {
            if (shader != null) return true;
            if (Time.unscaledTime < nextProbe) return false;
            nextProbe = Time.unscaledTime + 2f;
            if (!Chainloader.PluginInfos.TryGetValue(ShaderGuid, out var info) || info.Instance == null) return false;
            Assembly assembly = info.Instance.GetType().Assembly;
            Type handler = assembly.GetType("ShaderNightVision.NVGHandler", false);
            hookType = assembly.GetType("ShaderNightVision.MonoBehaviour.CameraHook", false);
            canvasField = handler == null ? null : AccessTools.Field(handler, "nvgCanvas");
            objectField = handler == null ? null : AccessTools.Field(handler, "nvgGameObject");
            shaderInitialize = handler == null ? null : AccessTools.Method(handler, "InitializeNVGObject");
            var prefix = Harmony.GetPatchInfo(NativeUpdate)?.Prefixes?.FirstOrDefault(p => p.owner == ShaderGuid);
            if (prefix != null) { shaderPrefix = prefix.PatchMethod; shaderPriority = prefix.priority; }
            shader = assembly;
            shaderVersion = info.Metadata.Version?.ToString() ?? "";
            if (shaderPrefix == null || canvasField?.FieldType != typeof(GameObject) || objectField?.FieldType != typeof(GameObject))
                Plugin.Log?.LogWarning("ShaderNightVision " + shaderVersion + " found, but its night-vision hooks are not the expected shape. Enhanced night vision stays in use.");
            else
                Plugin.Log?.LogInfo("ShaderNightVision " + shaderVersion + " found; NVG style selection is available.");
            dirty = true;
            return true;
        }

        /// <summary>Called every frame by the runtime driver, also while the KROP master is off.</summary>
        internal static void Tick()
        {
            if (Choice == null || !Resolve()) return;
            bool want = WantShader;
            GameObject canvas = canvasField?.GetValue(null) as GameObject;
            // ShaderNightVision builds a new canvas and camera hook with each combat HUD.
            if (canvas != knownCanvas) { knownCanvas = canvas; dirty = true; }
            if (!dirty && applied && want == appliedShader)
            {
                if (canvas != null && canvas.activeSelf != want) canvas.SetActive(want);
                return;
            }
            dirty = false;
            try { Apply(want, canvas); }
            catch (Exception error) { Plugin.Log?.LogWarning("NVG style switch incomplete: " + error.Message); }
        }

        internal static void SceneReady() { dirty = true; Tick(); }

        private static void Apply(bool want, GameObject canvas)
        {
            if (shaderPrefix != null)
            {
                bool patched = Harmony.GetPatchInfo(NativeUpdate)?.Prefixes?.Any(p => p.owner == ShaderGuid && p.PatchMethod == shaderPrefix) == true;
                var owner = new Harmony(ShaderGuid);
                if (want && !patched) owner.Patch(NativeUpdate, prefix: new HarmonyMethod(shaderPrefix) { priority = shaderPriority });
                else if (!want && patched) owner.Unpatch(NativeUpdate, shaderPrefix);
            }
            bool switching = !applied || want != appliedShader;
            if (want && switching)
            {
                // The native update stops running: return the game's post-processing to normal first.
                ReleaseNativeNightVision();
                NightVisionEffects.Clear();
                NightVisionOverlay.Clear();
            }
            if (canvas != null && canvas.activeSelf != want) canvas.SetActive(want);
            UpdateCameraHooks(want);
            if (want) SyncShaderGoggles(canvas);
            applied = true;
            appliedShader = want;
            if (switching) Plugin.Log?.LogInfo("NVG style: " + (want ? "Shader (ShaderNightVision " + shaderVersion + ")" : "Enhanced"));
        }

        private static void ReleaseNativeNightVision()
        {
            NightVision native = NightVision.i;
            if (native == null || ActiveField == null || !(bool)ActiveField.GetValue(native)) return;
            ActiveField.SetValue(native, false);
            if (VolumeField?.GetValue(native) is Volume volume && volume != null) volume.enabled = false;
            var level = NetworkSceneSingleton<LevelInfo>.i;
            if (level != null && level.PostProcessing != null) level.PostProcessing.enabled = true;
        }

        private static void UpdateCameraHooks(bool want)
        {
            if (hookType == null) return;
            Camera main = Camera.main;
            if (want)
            {
                if (main != null && knownCanvas != null && main.GetComponent(hookType) == null) main.gameObject.AddComponent(hookType);
                return;
            }
            // Its hook copies the full screen after every frame even while NVG is off.
            foreach (var hook in UnityEngine.Object.FindObjectsOfType(hookType)) UnityEngine.Object.Destroy(hook);
        }

        private static void SyncShaderGoggles(GameObject canvas)
        {
            NightVision native = NightVision.i;
            if (native == null || SelectedField == null || canvas == null) return;
            bool selected = (bool)SelectedField.GetValue(native);
            var goggles = objectField?.GetValue(null) as GameObject;
            if (goggles == null && shaderInitialize != null && shaderInitialize.GetParameters().Length == 2)
            {
                shaderInitialize.Invoke(null, new object[] { null, true });
                goggles = objectField.GetValue(null) as GameObject;
            }
            if (goggles != null && goggles.activeSelf != selected) goggles.SetActive(selected);
        }

        internal static void Clear() { knownCanvas = null; dirty = true; }
    }

    [HarmonyPatch(typeof(CombatHUD), "Awake")]
    internal static class NightVisionStyleScenePatch
    {
        // ShaderNightVision builds its canvas in a CombatHUD.Awake prefix; this runs after it.
        private static void Postfix() { NightVisionStyle.SceneReady(); }
    }
}
