using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

// 0.8.8 feedback release: defaults, F1 grouping, street-light budget, airframe glare
// occlusion and the Enhanced/Shader NVG style switch.
public sealed partial class MetDriver
{
    private const string ShaderGuid = "byt0rpilot.ShaderNightVision";

    private static object Member(object o, string name)
    {
        var field = o.GetType().GetField(name, F);
        if (field != null) return field.GetValue(o);
        var property = o.GetType().GetProperty(name, F) ?? throw new Exception("Missing member " + name);
        return property.GetValue(o, null);
    }

    private static ConfigEntryBase ModuleEntry(string id, string section, string key)
    {
        var config = ModuleInfos()[id].Instance.Config;
        var definition = new ConfigDefinition(section, key);
        return config.ContainsKey(definition) ? config[definition] : null;
    }

    private void TestFeedbackDefaults()
    {
        void Default(string id, string section, string key, object expected)
        {
            var entry = ModuleEntry(id, section, key);
            Need(entry != null && Equals(entry.DefaultValue, expected), "0.8.8 default " + section + "/" + key + " = " + expected);
        }
        Default("aaron.boscali.unified", "Lighting", "Compact street lighting", false);
        Default("aaron.boscali.unified", "Lighting", "Reduce street glow at altitude", false);
        Default("aaron.boscali.unified", "Lighting", "Reduce street glow above clouds", true);
        Default("aaron.boscali.unified", "Lighting", "Street pool radius", 35f);
        Default("aaron.boscali.unified", "Lighting", "Street pool brightness", 1f);
        Default("aaron.boscali.unified", "Lighting", "Street light performance budget", true);
        Default("aaron.boscali.unified", "Lighting", "Street glow draw distance km", 30f);
        Default("aaron.boscali.unified", "Lighting", "Street ground pools", 1024);
        Default("aaron.boscali.unified", "Immersion", "SunGlare", false);
        Default("aaron.boscali.cockpit-audio", "Cockpit Audio", "Harness strain", false);
        var style = ModuleEntry("aaron.boscali.krop-unified", "09 Night vision", "NVG style");
        Need(style != null && style.SettingType.IsEnum && style.DefaultValue.ToString() == "Auto", "NVG style defaults to Auto");
        Need(string.Join(",", Enum.GetNames(style.SettingType)) == "Auto,Enhanced,Shader", "NVG style offers Auto, Enhanced and Shader");

        var radius = ModuleEntry("aaron.boscali.unified", "Lighting", "Street pool radius");
        var range = radius.Description.AcceptableValues as AcceptableValueRange<float>;
        Need(range != null && range.MinValue == 15f && range.MaxValue == 250f, "pool radius slider covers 15-250 m");
        var core = ModuleInfos()["aaron.boscali.unified"].Instance.GetType().Assembly;
        var compact = core.GetType("BoscaliClientExperimental.Immersion.StreetGlowCloudFade", true);
        var poolRadius = compact.GetMethod("PoolRadius", F);
        float Pool(float native, float slider, bool on) => (float)poolRadius.Invoke(null, new object[] { native, slider, on });
        Need(Pool(250f, 250f, false) == 250f && Pool(250f, 80f, false) == 80f && Pool(40f, 250f, false) == 40f,
            "pool radius applies without compact lighting and never exceeds Better Night's range");
        Need(Pool(250f, 250f, true) == 60f && Pool(250f, 35f, true) == 35f, "compact lighting caps pools at 60 m and still honours the slider");

        var budget = core.GetType("BoscaliClientExperimental.Immersion.StreetLightBudget", true);
        var select = budget.GetMethod("PartialSelect", F);
        var random = new System.Random(88);
        for (int trial = 0; trial < 40; trial++)
        {
            int length = 1 + random.Next(3000), keep = 1 + random.Next(length);
            var distance = new float[length]; var index = new int[length];
            for (int i = 0; i < length; i++) { distance[i] = random.Next(500) * 1.5f; index[i] = i; }
            var original = (float[])distance.Clone();
            select.Invoke(null, new object[] { index, distance, length, keep });
            float worstKept = Enumerable.Range(0, keep).Max(i => distance[i]);
            float bestDropped = keep < length ? Enumerable.Range(keep, length - keep).Min(i => distance[i]) : float.MaxValue;
            bool permutation = index.OrderBy(x => x).SequenceEqual(Enumerable.Range(0, length)) &&
                Enumerable.Range(0, length).All(i => distance[i] == original[index[i]]);
            Need(worstKept <= bestDropped && permutation, "nearest-lamp selection keeps exactly the nearest set (trial " + trial + ")");
        }

        var weather = Chainloader.PluginInfos["aaron.boscali.weather-unified"].Instance.GetType().Assembly;
        var desk = weather.GetType("BoscaliSummer.Modules.Weather.Presentation.MetOfficeWindow", false)?.GetMethod("SimpleNamesLabel", F);
        if (desk == null) desk = weather.GetTypes().Select(t => t.GetMethod("SimpleNamesLabel", F | BindingFlags.DeclaredOnly)).FirstOrDefault(m => m != null);
        Need(desk != null && (string)desk.Invoke(null, new object[] { true }) == "[ X ]  SIMPLE NAMES" &&
            (string)desk.Invoke(null, new object[] { false }) == "[   ]  SIMPLE NAMES", "MET OFFICE simple names reads as a checkbox toggle");

        var bridge = weather.GetType("UnifiedEffects.ConfigurationManagerBridge", true);
        var category = bridge.GetMethod("DisplayCategory", F);
        string Cat(string owner, string section, string key) => (string)category.Invoke(null, new object[] { owner, section, key });
        Need(Cat("aaron.boscali.weather-unified", "Weather", "OceanWavesEnabled") == "Environment - Ocean" &&
            Cat("aaron.boscali.weather-unified", "Weather", "RainVisualsEnabled") == "Weather - Rain & storms" &&
            Cat("aaron.boscali.weather-unified", "Weather", "DarkNightsEnabled") == "Environment - Sky & night",
            "F1 separates weather from ocean and sky settings");
        Need(Cat("aaron.boscali.unified", "Lighting", "Compact street lighting") == "Lighting - Street lights" &&
            Cat("aaron.boscali.unified", "Audio", "Pull up warning") == "Audio - Voice warnings" &&
            Cat("aaron.boscali.unified", "Immersion", "SunGlare") == "Cockpit - Sun glare & visor",
            "F1 groups the mixed Pilot/Lighting/Warnings module by subject");
    }

    // Runs after the F1 model is built: the private modules sort together under the family name.
    private void TestF1Family()
    {
        if (!Chainloader.PluginInfos.TryGetValue("com.bepis.bepinex.configurationmanager", out var cm) || cm.Instance == null)
        { Note("INFO F1 family check skipped: Configuration Manager not installed"); return; }
        var f1 = cm.Instance;
        var open = f1.GetType().GetProperty("DisplayingWindow", F); bool wasOpen = (bool)open.GetValue(f1, null);
        var search = f1.GetType().GetProperty("SearchString", F); string oldSearch = (string)search.GetValue(f1, null);
        try
        {
            search.SetValue(f1, "", null); open.SetValue(f1, true, null); Call(f1, "BuildSettingList");
            var groups = ((IEnumerable)Field(f1, "_filteredSetings")).Cast<object>().ToArray();
            var names = groups.Select(g => ((BepInPlugin)Member(g, "Info")).Name).ToArray();
            int[] family = names.Select((n, i) => n.StartsWith("Client Effects & Weather", StringComparison.Ordinal) ? i : -1).Where(i => i >= 0).ToArray();
            Note("INFO F1 plugin order: " + string.Join(" | ", names));
            Need(family.Length == 9, "F1 lists the public plugin and all eight private modules under one family name");
            Need(family.Length > 0 && family.Last() - family.First() == family.Length - 1, "F1 effects entries are adjacent");
            Need(names[family[0]] == "Client Effects & Weather", "public plugin heads the effects family");
            var weather = groups.First(g => ((BepInPlugin)Member(g, "Info")).GUID == "aaron.boscali.weather-unified");
            var categories = ((IEnumerable)Member(weather, "Categories")).Cast<object>().Select(c => (string)Member(c, "Name")).ToArray();
            Note("INFO F1 weather categories: " + string.Join(" | ", categories));
            Need(categories.Contains("Environment - Ocean") && categories.Contains("Weather - Rain & storms") && !categories.Contains("Weather"),
                "F1 weather plugin shows ocean separately from weather");
            var ocean = ((IEnumerable)Member(weather, "Categories")).Cast<object>().First(c => (string)Member(c, "Name") == "Environment - Ocean");
            var oceanKeys = ((IEnumerable)Member(ocean, "Settings")).Cast<object>().Select(s => ((ConfigEntryBase)Prop(s, "Entry")).Definition.Key).ToArray();
            Need(oceanKeys.Contains("OceanWavesEnabled") && oceanKeys.Contains("SeaSprayEnabled"), "ocean waves and spray appear under Environment - Ocean");
            var oceanEntry = ModuleEntryPublic("aaron.boscali.weather-unified", "Weather", "OceanWavesEnabled");
            Need(oceanEntry != null && oceanEntry.Definition.Section == "Weather", "regrouping keeps the original config section and key");
        }
        finally { search.SetValue(f1, oldSearch, null); open.SetValue(f1, wasOpen, null); }
    }

    private static ConfigEntryBase ModuleEntryPublic(string id, string section, string key)
    {
        var config = Chainloader.PluginInfos[id].Instance.Config;
        var definition = new ConfigDefinition(section, key);
        return config.ContainsKey(definition) ? config[definition] : null;
    }

    private void TestStreetLightBudget()
    {
        var core = ModuleInfos()["aaron.boscali.unified"].Instance.GetType().Assembly;
        var budget = core.GetType("BoscaliClientExperimental.Immersion.StreetLightBudget", true);
        Type streets = AccessTools.TypeByName("RealisticNight.StreetLights"), fx = AccessTools.TypeByName("RealisticNight.StreetLightFX"),
            plugin = AccessTools.TypeByName("RealisticNight.RealisticNightPlugin");
        Need(streets != null && fx != null && plugin != null, "Better Night street-light types present");
        Need((bool)budget.GetProperty("Installed", F).GetValue(null, null), "street-light budget attached to Better Night");
        var markers = (List<Transform>)AccessTools.Field(streets, "markers").GetValue(null);
        var renderers = (List<MeshRenderer>)AccessTools.Field(streets, "renderers").GetValue(null);
        var poles = (List<MeshRenderer>)AccessTools.Field(streets, "poleRends").GetValue(null);
        Note("INFO street lamps on this map: " + markers.Count + ", poles " + poles.Count);
        if (markers.Count == 0) { Note("INFO street-light budget equivalence skipped: no lamps built on this map"); return; }
        var enabled = (ConfigEntry<bool>)budget.GetField("Enabled", F).GetValue(null);
        var glow = (ConfigEntry<float>)budget.GetField("GlowDistanceKm", F).GetValue(null);
        var pools = (ConfigEntry<int>)budget.GetField("GroundPools", F).GetValue(null);
        var nextLod = AccessTools.Field(streets, "nextLod"); var nextGround = AccessTools.Field(streets, "nextGround");
        var lod = AccessTools.Method(streets, "LodPass"); var ground = AccessTools.Method(streets, "UpdateGroundLight");
        var lamps = (Vector4[])AccessTools.Field(fx, "lamps").GetValue(null);
        var lampCount = AccessTools.Property(fx, "LampCount");
        float maxDistance = ((ConfigEntry<float>)AccessTools.Field(plugin, "StreetMaxRenderDist").GetValue(null)).Value;
        Vector3 eye = camera.transform.position;
        bool oldEnabled = enabled.Value; float oldGlow = glow.Value; int oldPools = pools.Value;
        var savedLamps = renderers.Select(r => r != null && r.enabled).ToArray();
        var savedPoles = poles.Select(r => r != null && r.enabled).ToArray();
        try
        {
            bool[] RunLod(bool useBudget)
            {
                enabled.Value = useBudget;
                nextLod.SetValue(null, 0f);
                lod.Invoke(null, new object[] { eye, maxDistance, true });
                return renderers.Select(r => r != null && r.enabled).Concat(poles.Select(r => r != null && r.enabled)).ToArray();
            }
            glow.Value = 80f;
            var original = RunLod(false);
            // Disturb visibility so the budget pass must rewrite it, not merely leave the original result.
            foreach (var r in renderers) if (r != null) r.enabled = !r.enabled;
            var budgeted = RunLod(true);
            Need(original.SequenceEqual(budgeted), "budget renderer LOD matches Better Night exactly at the uncapped glow distance (" + original.Count(x => x) + " visible)");
            glow.Value = 5f;
            RunLod(true);
            Vector3 local = ((GameObject)AccessTools.Field(streets, "container").GetValue(null)).transform.InverseTransformPoint(eye);
            bool capped = true;
            for (int i = 0; i < renderers.Count && i < markers.Count; i++)
                if (renderers[i] != null && renderers[i].enabled && (markers[i].localPosition - local).sqrMagnitude > 5000f * 5000f) capped = false;
            Need(capped, "glow draw distance cap hides lamps beyond 5 km");

            List<Vector4> RunGround(bool useBudget, int limit)
            {
                enabled.Value = useBudget; pools.Value = limit;
                nextGround.SetValue(null, 0f);
                ground.Invoke(null, new object[] { eye, true });
                int n = (int)lampCount.GetValue(null, null);
                return lamps.Take(n).ToList();
            }
            string Key(Vector4 v) => Mathf.RoundToInt(v.x * 10f) + "," + Mathf.RoundToInt(v.y * 10f) + "," + Mathf.RoundToInt(v.z * 10f) + "," + v.w;
            var nativeGround = RunGround(false, 8192);
            var budgetGround = RunGround(true, 8192);
            if (nativeGround.Count < 8192)
                Need(new HashSet<string>(nativeGround.Select(Key)).SetEquals(budgetGround.Select(Key)), "budget ground pools match Better Night's set (" + nativeGround.Count + " lamps)");
            else Note("INFO ground pool set comparison skipped: Better Night saturates its 8192 limit approximately");
            var limited = RunGround(true, 64);
            Need(limited.Count == Math.Min(64, budgetGround.Count), "ground pools limited to the configured count");
            float Far(IEnumerable<Vector4> set) => set.Select(v => (new Vector3(v.x, v.y, v.z) - local).sqrMagnitude).DefaultIfEmpty(0f).Max();
            float Near(IEnumerable<Vector4> set) => set.Select(v => (new Vector3(v.x, v.y, v.z) - local).sqrMagnitude).DefaultIfEmpty(float.MaxValue).Min();
            var dropped = budgetGround.Where(v => !limited.Select(Key).Contains(Key(v)));
            Need(Far(limited) <= Near(dropped) + .5f, "limited ground pools are the nearest lamps");

            // CPU timing of the two periodic passes (evidence only; GPU cost is not measured here).
            double Measure(Action pass, int runs) { pass(); var watch = Stopwatch.StartNew(); for (int i = 0; i < runs; i++) pass(); return watch.Elapsed.TotalMilliseconds / runs; }
            glow.Value = 80f; pools.Value = 8192;
            double lodNative = Measure(() => { enabled.Value = false; nextLod.SetValue(null, 0f); lod.Invoke(null, new object[] { eye, maxDistance, true }); }, 20);
            double lodBudget = Measure(() => { enabled.Value = true; nextLod.SetValue(null, 0f); lod.Invoke(null, new object[] { eye, maxDistance, true }); }, 20);
            double groundNative = Measure(() => { enabled.Value = false; nextGround.SetValue(null, 0f); ground.Invoke(null, new object[] { eye, true }); }, 20);
            double groundBudget = Measure(() => { enabled.Value = true; nextGround.SetValue(null, 0f); ground.Invoke(null, new object[] { eye, true }); }, 20);
            Note("INFO street-light CPU per pass (" + markers.Count + " lamps): LOD native " + lodNative.ToString("0.000") + " ms, budget " + lodBudget.ToString("0.000") +
                " ms; ground native " + groundNative.ToString("0.000") + " ms, budget " + groundBudget.ToString("0.000") + " ms");
            Need(lodBudget <= lodNative * 1.25 + .05 && groundBudget <= groundNative * 1.25 + .05, "budget passes are not slower than Better Night's originals");
        }
        finally
        {
            enabled.Value = oldEnabled; glow.Value = oldGlow; pools.Value = oldPools;
            for (int i = 0; i < renderers.Count && i < savedLamps.Length; i++) if (renderers[i] != null) renderers[i].enabled = savedLamps[i];
            for (int i = 0; i < poles.Count && i < savedPoles.Length; i++) if (poles[i] != null) poles[i].enabled = savedPoles[i];
            nextLod.SetValue(null, 0f); nextGround.SetValue(null, 0f);
        }
    }

    private void TestSunGlareAirframe()
    {
        var core = ModuleInfos()["aaron.boscali.unified"].Instance.GetType().Assembly;
        var glare = core.GetType("BoscaliSummer.Modules.Immersion.Visuals.SunGlare", true);
        var blocks = glare.GetMethod("OwnAirframeBlocks", F);
        Need(GameManager.GetLocalAircraft(out Aircraft own) && own != null, "local aircraft for glare occlusion");
        Vector3 eye = own.cockpit != null ? own.cockpit.transform.position : own.transform.position;
        var solid = own.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger &&
            !(bool)glare.GetMethod("IsGlass", F).Invoke(null, new object[] { c.transform, own.transform })).ToArray();
        Note("INFO own-airframe colliders: " + solid.Length);
        Need(solid.Length > 0, "local aircraft has solid colliders");
        var far = solid.OrderByDescending(c => (c.bounds.center - eye).sqrMagnitude).First();
        Vector3 toPart = (far.bounds.center - eye).normalized;
        Need((bool)blocks.Invoke(null, new object[] { eye, toPart }), "own airframe (" + far.name + ") blocks sun glare behind it");
        bool upward = (bool)blocks.Invoke(null, new object[] { eye, own.transform.up });
        Note("INFO glare straight up through the canopy blocked=" + upward);
        Need(!(bool)blocks.Invoke(null, new object[] { eye + own.transform.up * 200f, own.transform.up }), "glare away from the airframe is not blocked");
    }

    private void ForceEnhancedNightVision(out object previous)
    {
        var style = ModuleEntry("aaron.boscali.krop-unified", "09 Night vision", "NVG style");
        previous = style.BoxedValue;
        style.BoxedValue = Enum.Parse(style.SettingType, "Enhanced");
    }

    private async UniTask TestNightVisionStyle(object restore)
    {
        var krop = ModuleInfos()["aaron.boscali.krop-unified"].Instance.GetType().Assembly;
        var styleType = krop.GetType("KropClientEffects.NightVisionStyle", true);
        bool ShaderActive() => (bool)styleType.GetProperty("ShaderActive", F).GetValue(null, null);
        var style = ModuleEntry("aaron.boscali.krop-unified", "09 Night vision", "NVG style");
        var update = AccessTools.Method(typeof(NightVision), "Update");
        bool ShaderPrefix() => Harmony.GetPatchInfo(update)?.Prefixes?.Any(p => p.owner == ShaderGuid) == true;
        var selected = AccessTools.Field(typeof(NightVision), "nightVisSelected");
        var active = AccessTools.Field(typeof(NightVision), "nightVisActive");
        var volume = AccessTools.Field(typeof(NightVision), "postProcessing");
        async UniTask Settle() { for (int i = 0; i < 4; i++) await UniTask.Yield(); }
        bool installed = Chainloader.PluginInfos.TryGetValue(ShaderGuid, out var shader) && shader.Instance != null;
        Note("INFO ShaderNightVision installed=" + installed + (installed ? " version " + shader.Metadata.Version : ""));
        await Until(() => NightVision.i != null, 20, "native night vision present");
        var native = NightVision.i;
        bool selectedBefore = (bool)selected.GetValue(native);
        try
        {
            if (!installed)
            {
                style.BoxedValue = Enum.Parse(style.SettingType, "Auto"); await Settle();
                Need(!ShaderActive() && !ShaderPrefix(), "without ShaderNightVision, Auto uses Enhanced");
                style.BoxedValue = Enum.Parse(style.SettingType, "Shader"); await Settle();
                Need(!ShaderActive(), "Shader choice falls back to Enhanced while ShaderNightVision is absent");
                selected.SetValue(native, true); await Settle();
                if ((bool)AccessTools.Method(typeof(NightVision), "BlockToggle").Invoke(native, null)) Note("INFO native NVG activation not observable: input block active");
                else Need((bool)active.GetValue(native), "native NVG still activates when Shader is unavailable");
                return;
            }
            var assembly = shader.Instance.GetType().Assembly;
            var handler = assembly.GetType("ShaderNightVision.NVGHandler", true);
            var hook = assembly.GetType("ShaderNightVision.MonoBehaviour.CameraHook", true);
            GameObject Canvas() => AccessTools.Field(handler, "nvgCanvas").GetValue(null) as GameObject;
            GameObject Goggles() => AccessTools.Field(handler, "nvgGameObject").GetValue(null) as GameObject;

            style.BoxedValue = Enum.Parse(style.SettingType, "Auto"); await Settle();
            Need(ShaderActive() && ShaderPrefix(), "Auto selects Shader when ShaderNightVision is installed");
            Need(Canvas() == null || Canvas().activeSelf, "ShaderNightVision canvas visible in Shader style");

            style.BoxedValue = Enum.Parse(style.SettingType, "Enhanced"); await Settle();
            Need(!ShaderActive() && !ShaderPrefix(), "Enhanced removes only ShaderNightVision's NightVision.Update prefix");
            Need(Canvas() == null || !Canvas().activeSelf, "ShaderNightVision goggles hidden in Enhanced style");
            Need(UnityEngine.Object.FindObjectsOfType(hook).Length == 0, "ShaderNightVision screen-copy hook removed in Enhanced style");
            selected.SetValue(native, true); await Settle();
            var nativeVolume = volume.GetValue(native) as Volume;
            bool blocked = (bool)AccessTools.Method(typeof(NightVision), "BlockToggle").Invoke(native, null);
            if (blocked) Note("INFO native NVG activation not observable: the game's input block is active in this fixture");
            else Need((bool)active.GetValue(native) && nativeVolume != null && nativeVolume.enabled, "Enhanced style runs the game's own NVG");

            style.BoxedValue = Enum.Parse(style.SettingType, "Shader"); await Settle();
            Need(ShaderActive() && ShaderPrefix(), "Shader style restores ShaderNightVision's prefix");
            Need(!(bool)active.GetValue(native) && (nativeVolume == null || !nativeVolume.enabled), "switching to Shader releases the game's NVG post-processing");
            if (Canvas() == null) Note("INFO ShaderNightVision built no canvas in this fixture; goggle visibility not observable");
            else Need(Canvas().activeSelf && Goggles() != null && Goggles().activeSelf, "Shader goggles shown while NVG is selected");
            Need(UnityEngine.Object.FindObjectsOfType(hook).Length >= 1, "ShaderNightVision screen-copy hook present in Shader style");
            Need(Harmony.GetPatchInfo(update).Prefixes.Count(p => p.owner == ShaderGuid) == 1, "ShaderNightVision prefix is never duplicated");

            selected.SetValue(native, false); await Settle();
            style.BoxedValue = Enum.Parse(style.SettingType, "Enhanced"); await Settle();
            style.BoxedValue = Enum.Parse(style.SettingType, "Shader"); await Settle();
            Need(Harmony.GetPatchInfo(update).Prefixes.Count(p => p.owner == ShaderGuid) == 1, "repeated style switches keep exactly one ShaderNightVision prefix");
        }
        finally
        {
            selected.SetValue(native, selectedBefore);
            style.BoxedValue = restore;
            await Settle();
        }
    }

    // Rain on the canopy must never draw over the HUD symbology.
    private void TestHudCanvasDiagnostics()
    {
        var cams = SceneSingleton<CameraStateManager>.i;
        Note("INFO camera mode=" + CameraStateManager.cameraMode + " cockpitState=" + (cams.currentState == cams.cockpitState) +
            " cockpitCam=" + (cams.cockpitCamRender != null ? cams.cockpitCamRender.name + " enabled=" + cams.cockpitCamRender.enabled + " mask=" + cams.cockpitCamRender.cullingMask : "none"));
        foreach (var c in Camera.allCameras)
        {
            var data = c.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            Note("INFO camera " + c.name + " depth=" + c.depth + " type=" + (data != null ? data.renderType.ToString() : "?") + " mask=" + c.cullingMask +
                " stack=" + (data != null && data.renderType == UnityEngine.Rendering.Universal.CameraRenderType.Base && data.cameraStack != null ? string.Join("|", data.cameraStack.Where(x => x != null).Select(x => x.name)) : ""));
        }
        foreach (var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
        {
            if (!canvas.isRootCanvas || !canvas.isActiveAndEnabled) continue;
            var graphic = canvas.GetComponentInChildren<UnityEngine.UI.Graphic>();
            Note("INFO canvas " + canvas.name + " mode=" + canvas.renderMode + " cam=" + (canvas.worldCamera != null ? canvas.worldCamera.name : "none") +
                " plane=" + canvas.planeDistance + " layer=" + LayerMask.LayerToName(canvas.gameObject.layer) + " sorting=" + canvas.sortingLayerName + "/" + canvas.sortingOrder +
                " queue=" + (graphic != null && graphic.materialForRendering != null ? graphic.materialForRendering.renderQueue : -1));
        }
        var hud = AccessTools.Field(typeof(FlightHud), "canvas").GetValue(SceneSingleton<FlightHud>.i) as Canvas;
        Note("INFO FlightHud canvas=" + (hud != null ? hud.name + " mode=" + hud.renderMode + " cam=" + (hud.worldCamera != null ? hud.worldCamera.name : "none") + " root=" + hud.rootCanvas.name : "none"));
    }
}
