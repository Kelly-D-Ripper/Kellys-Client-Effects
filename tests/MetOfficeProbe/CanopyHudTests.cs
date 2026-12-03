using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

// Canopy rain seen from the cockpit, captured with the native HUD composited the way the
// game draws it (after the cockpit camera), so rain and HUD legibility can be inspected.
public sealed partial class MetDriver
{
    private async UniTask TestCanopyRainHud()
    {
        var cams = SceneSingleton<CameraStateManager>.i;
        Need(GameManager.GetLocalAircraft(out Aircraft own) && own != null, "local aircraft for canopy rain capture");
        if (cams.currentState != cams.cockpitState) cams.SwitchState(cams.cockpitState);
        await UniTask.Delay(300, ignoreTimeScale: true);
        object forced = Field(manager, "forcedRainIntensity"), point = Field(manager, "localWeather"), exposure = Field(manager, "rainExposure"),
            shelter = Field(manager, "sheltered"), next = Field(manager, "nextShelterCheck");
        try
        {
            float altitude = own.transform.position.y - Datum.LocalSeaY;
            FI(manager, "forcedRainIntensity").SetValue(manager, (float?)1f); FI(manager, "rainExposure").SetValue(manager, 1f);
            FI(manager, "sheltered").SetValue(manager, false); FI(manager, "nextShelterCheck").SetValue(manager, float.MaxValue);
            object synthetic = Field(manager, "localWeather");
            FI(synthetic, "RainBase").SetValue(synthetic, Mathf.Max(LevelInfo.i.cloudHeight, altitude + 800f));
            FI(synthetic, "RainTop").SetValue(synthetic, altitude + 6000f);
            FI(synthetic, "RainRate").SetValue(synthetic, 20f);
            FI(manager, "localWeather").SetValue(manager, synthetic);
            await UniTask.Delay(6000, ignoreTimeScale: true);
            var surfaces = Field(manager, "canopySurfaces") as System.Collections.ICollection;
            if (surfaces != null)
                foreach (object pane in surfaces)
                {
                    var r = pane.GetType().GetField("Renderer", F).GetValue(pane) as Renderer;
                    Note("INFO canopy pane " + (r != null ? r.name : "null") + " submesh=" + pane.GetType().GetField("Submesh", F).GetValue(pane) +
                        " score=" + pane.GetType().GetField("Score", F).GetValue(pane) + " size=" + ((float)pane.GetType().GetField("Diameter", F).GetValue(pane)).ToString("0.00"));
                }
            Note("INFO canopy rain: aircraft=" + own.name + " panes=" + (surfaces != null ? surfaces.Count : 0) +
                " wetness=" + Field(manager, "canopyWetness") + " shaderActive=" + Field(manager, "canopyShaderActive") + " ias=" + own.speed);
            CaptureWithHud("canopy-rain-hud.png");
            await ProfilePack("rain-cockpit", 5000);
        }
        finally
        {
            FI(manager, "forcedRainIntensity").SetValue(manager, forced); FI(manager, "localWeather").SetValue(manager, point);
            FI(manager, "rainExposure").SetValue(manager, exposure); FI(manager, "sheltered").SetValue(manager, shelter);
            FI(manager, "nextShelterCheck").SetValue(manager, next);
        }
    }

    // The HUD is a Screen Space Overlay canvas, which render requests do not include. For the
    // capture only, draw it on the last overlay camera of the stack (after the cockpit camera).
    private void CaptureWithHud(string name)
    {
        var hud = AccessTools.Field(typeof(FlightHud), "canvas").GetValue(SceneSingleton<FlightHud>.i) as Canvas;
        Camera last = Camera.allCameras.FirstOrDefault(c => c.name == "postProcessingRenderer");
        if (hud == null || last == null) { Note("INFO HUD capture unavailable; capturing without HUD"); Capture(name); return; }
        int layer = 0;
        while (layer < 31 && (last.cullingMask & (1 << layer)) == 0) layer++;
        var layers = new List<(GameObject obj, int layer)>();
        RenderMode mode = hud.renderMode; Camera world = hud.worldCamera; float distance = hud.planeDistance;
        try
        {
            foreach (Transform item in hud.GetComponentsInChildren<Transform>(true)) { layers.Add((item.gameObject, item.gameObject.layer)); item.gameObject.layer = layer; }
            hud.renderMode = RenderMode.ScreenSpaceCamera; hud.worldCamera = last; hud.planeDistance = Mathf.Max(last.nearClipPlane * 2f, .5f);
            Canvas.ForceUpdateCanvases();
            Capture(name);
        }
        finally
        {
            hud.renderMode = mode; hud.worldCamera = world; hud.planeDistance = distance;
            foreach (var l in layers) l.obj.layer = l.layer;
        }
    }

    // Every aircraft prefab: which cockpit glass the canopy-rain resolver would accept, and
    // every other transparent pane near the eye it rejects (HUD combiners must be rejected).
    private void InventoryCanopyGlass()
    {
        var scoring = assembly.GetType("BoscaliSummer.Modules.Weather.Domain.CanopyScoring", true);
        var score = scoring.GetMethod("ScoreSurface", F);
        var plausible = scoring.GetMethod("PlausibleBounds", F);
        var owned = AccessTools.Field(typeof(Aircraft), "cockpitRenderers");
        var materials = new List<Material>();
        var cams = SceneSingleton<CameraStateManager>.i;
        int cockpitMask = cams != null && cams.cockpitCamRender != null ? cams.cockpitCamRender.cullingMask : -1;
        foreach (var def in Encyclopedia.i.aircraft)
        {
            var aircraft = def != null && def.unitPrefab != null ? def.unitPrefab.GetComponent<Aircraft>() : null;
            if (aircraft == null || aircraft.cockpit == null) continue;
            Transform eyeTransform = aircraft.cockpitViewPoint != null ? aircraft.cockpitViewPoint : aircraft.cockpit.transform;
            Vector3 eye = eyeTransform.position;
            var renderers = new HashSet<MeshRenderer>(aircraft.cockpit.GetComponentsInChildren<MeshRenderer>(true));
            if (owned.GetValue(aircraft) is Renderer[] list) foreach (var r in list) if (r is MeshRenderer m) renderers.Add(m);
            int accepted = 0;
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                Bounds local = mesh.bounds; Matrix4x4 world = renderer.transform.localToWorldMatrix;
                var bounds = new Bounds(world.MultiplyPoint3x4(local.center), Vector3.zero);
                for (int c = 0; c < 8; c++)
                    bounds.Encapsulate(world.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
                float distance = Vector3.Distance(bounds.ClosestPoint(eye), eye), diameter = bounds.size.magnitude;
                renderer.GetSharedMaterials(materials);
                for (int slot = 0; slot < Math.Min(materials.Count, mesh.subMeshCount); slot++)
                {
                    Material mat = materials[slot];
                    if (mat == null || mat.shader == null) continue;
                    bool transparent = mat.renderQueue >= 2501 || mat.GetTag("RenderType", false) == "Transparent" || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") > .5f);
                    int value = (int)score.Invoke(null, new object[] { renderer.name, mat.name, mat.shader.name, transparent, distance, diameter });
                    bool near = (bool)plausible.Invoke(null, new object[] { distance, diameter });
                    if (value > 0) accepted++;
                    if (value > 0 || (transparent && near))
                        Note("INFO glass " + def.unitPrefab.name + " | " + renderer.name + " | " + mat.name + " | " + mat.shader.name + " | q=" + mat.renderQueue +
                            " layer=" + renderer.gameObject.layer + " cockpitCam=" + ((cockpitMask & (1 << renderer.gameObject.layer)) != 0) +
                            " dist=" + distance.ToString("0.00") + " size=" + diameter.ToString("0.00") + " score=" + value);
                }
            }
            Note("INFO glass " + def.unitPrefab.name + " accepted panes=" + accepted);
        }
    }

    // KROP vehicle audio and missile booms now discover units through UnitRegistry instead of
    // scene-wide searches; the registry must contain every live vehicle and missile the search found.
    private void TestUnitRegistryDiscovery()
    {
        var registry = new HashSet<Unit>(UnitRegistry.allUnits.Where(u => u != null));
        var vehicles = UnityEngine.Object.FindObjectsOfType<GroundVehicle>().Where(v => !v.disabled).ToList();
        var missiles = UnityEngine.Object.FindObjectsOfType<Missile>().Where(m => !m.disabled).ToList();
        Note("INFO unit registry: units=" + registry.Count + " vehicles found by search=" + vehicles.Count + " missiles=" + missiles.Count);
        Need(vehicles.All(registry.Contains), "every live ground vehicle is in the unit registry");
        Need(missiles.All(registry.Contains), "every live missile is in the unit registry");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        UnityEngine.Object.FindObjectsOfType<GroundVehicle>();
        double search = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        int count = 0; foreach (var unit in UnitRegistry.allUnits) if (unit is GroundVehicle) count++;
        Note("INFO ground-vehicle discovery: scene search " + search.ToString("0.000") + " ms, registry walk " + watch.Elapsed.TotalMilliseconds.ToString("0.000") + " ms");
    }
}
