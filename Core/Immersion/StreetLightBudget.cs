using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BoscaliClientExperimental.Immersion
{
    // Better Night places every street lamp as its own static renderer. Its two periodic
    // passes (renderer LOD every 0.2 s and ground-pool selection every 0.1 s) read the
    // world position of every lamp through native transform calls; large road networks
    // produce tens of thousands of lamps. Lamps never move after a build, so this budget
    // caches their container-local positions once and replaces both passes with
    // equivalent arithmetic. It can also limit how far lamp glows are drawn and how many
    // of the nearest lamps feed the full-screen ground-pool pass. With the budget off,
    // Better Night's original methods run unchanged.
    internal static class StreetLightBudget
    {
        internal const int GroundCapacity = 8192;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<float> GlowDistanceKm;
        internal static ConfigEntry<int> GroundPools;

        private static bool installed, failed;
        private static float nextAttempt;
        private static ManualLogSource log;

        private static FieldInfo containerField, markersField, renderersField, poleRendsField, lampWarmField, nextLodField, nextGroundField;
        private static PropertyInfo ballsOnProperty, groundOnProperty;
        private static FieldInfo maxDistanceField, poleDistanceField;
        private static MethodInfo setLampsMethod, applyMethod;

        private static readonly LampCache cache = new LampCache();
        private static Vector4[] groundBuffer;
        private static float[] groundDistance;
        private static int[] groundIndex;
        internal static int LastGroundCount { get; private set; }
        internal static int LastCachedLamps => cache.Count;
        internal static int Rebuilds => cache.Rebuilds;

        internal static void Bind(ConfigFile config, ManualLogSource logger)
        {
            log = logger;
            Enabled = config.Bind("Lighting", "Street light performance budget", true,
                "Caches street-lamp positions and limits Better Night's street-light work: glow distance and the number of nearby ground pools. Turn off to use Better Night's original per-lamp passes.");
            GlowDistanceKm = config.Bind("Lighting", "Street glow draw distance km", 30f,
                new ConfigDescription("Street-lamp glows beyond this distance are not drawn while the performance budget is on. Better Night's own maximum still applies when smaller.", new AcceptableValueRange<float>(2f, 80f)));
            GroundPools = config.Bind("Lighting", "Street ground pools", 1024,
                new ConfigDescription("Maximum number of the nearest lamps that light the ground while the performance budget is on. Better Night allows up to 8192.", new AcceptableValueRange<int>(64, GroundCapacity)));
        }

        // Better Night's module may initialise after this one; retry cheaply until its types exist.
        internal static void TryInstall(Harmony harmony)
        {
            if (installed || failed || harmony == null || Time.unscaledTime < nextAttempt) return;
            nextAttempt = Time.unscaledTime + 5f;
            Type streets = AccessTools.TypeByName("RealisticNight.StreetLights");
            Type fx = AccessTools.TypeByName("RealisticNight.StreetLightFX");
            Type plugin = AccessTools.TypeByName("RealisticNight.RealisticNightPlugin");
            if (streets == null || fx == null || plugin == null) return;
            try
            {
                containerField = AccessTools.Field(streets, "container");
                markersField = AccessTools.Field(streets, "markers");
                renderersField = AccessTools.Field(streets, "renderers");
                poleRendsField = AccessTools.Field(streets, "poleRends");
                lampWarmField = AccessTools.Field(streets, "lampWarm");
                nextLodField = AccessTools.Field(streets, "nextLod");
                nextGroundField = AccessTools.Field(streets, "nextGround");
                ballsOnProperty = AccessTools.Property(plugin, "StreetBallsOn");
                groundOnProperty = AccessTools.Property(plugin, "StreetGroundOn");
                maxDistanceField = AccessTools.Field(plugin, "StreetMaxRenderDist");
                poleDistanceField = AccessTools.Field(plugin, "StreetPoleDrawDist");
                setLampsMethod = AccessTools.Method(fx, "SetLamps", new[] { typeof(Vector4[]), typeof(int) });
                applyMethod = AccessTools.Method(fx, "Apply", new[] { typeof(bool) });
                MethodInfo lod = AccessTools.Method(streets, "LodPass", new[] { typeof(Vector3), typeof(float), typeof(bool) });
                MethodInfo ground = AccessTools.Method(streets, "UpdateGroundLight", new[] { typeof(Vector3), typeof(bool) });
                if (containerField?.FieldType != typeof(GameObject) || markersField?.FieldType != typeof(List<Transform>) ||
                    renderersField?.FieldType != typeof(List<MeshRenderer>) || poleRendsField?.FieldType != typeof(List<MeshRenderer>) ||
                    lampWarmField?.FieldType != typeof(List<float>) || nextLodField?.FieldType != typeof(float) || nextGroundField?.FieldType != typeof(float) ||
                    ballsOnProperty?.PropertyType != typeof(bool) || groundOnProperty?.PropertyType != typeof(bool) ||
                    maxDistanceField?.FieldType != typeof(ConfigEntry<float>) || poleDistanceField?.FieldType != typeof(ConfigEntry<float>) ||
                    setLampsMethod == null || applyMethod == null || lod == null || ground == null)
                {
                    failed = true;
                    log?.LogWarning("Street light performance budget unavailable: Better Night's street-light layout changed. Original behaviour retained.");
                    return;
                }
                harmony.Patch(lod, prefix: new HarmonyMethod(typeof(StreetLightBudget), nameof(LodPrefix)));
                harmony.Patch(ground, prefix: new HarmonyMethod(typeof(StreetLightBudget), nameof(GroundPrefix)));
                installed = true;
                log?.LogInfo("Street light performance budget attached to Better Night.");
            }
            catch (Exception error)
            {
                failed = true;
                log?.LogWarning("Street light performance budget could not attach: " + error.Message + ". Original behaviour retained.");
            }
        }

        internal static bool Installed => installed;

        // Equivalent of Better Night's LodPass over cached positions; glow distance optionally capped.
        private static bool budgetWasActive;
        private static bool LodPrefix(Vector3 camPos, float maxDist, bool lightsActive)
        {
            if (Enabled == null || !Enabled.Value) { budgetWasActive = false; return true; }
            try
            {
                // While off, Better Night's original pass owned renderer visibility.
                if (!budgetWasActive) { cache.Invalidate(); budgetWasActive = true; }
                if (Time.realtimeSinceStartup < (float)nextLodField.GetValue(null)) return false;
                nextLodField.SetValue(null, Time.realtimeSinceStartup + 0.2f);
                if (!cache.Refresh(containerField, markersField)) return false;
                Vector3 eye = cache.ToLocal(camPos);
                float glow = Mathf.Min(maxDist, Mathf.Clamp(GlowDistanceKm.Value, 2f, 80f) * 1000f);
                float glowSq = glow * glow;
                float pole = ((ConfigEntry<float>)poleDistanceField.GetValue(null)).Value;
                float poleSq = pole * pole;
                bool balls = lightsActive && (bool)ballsOnProperty.GetValue(null, null);
                var renderers = (List<MeshRenderer>)renderersField.GetValue(null);
                var poles = (List<MeshRenderer>)poleRendsField.GetValue(null);
                int count = Mathf.Min(cache.Count, renderers.Count);
                for (int i = 0; i < count; i++)
                {
                    if (!cache.Alive(i)) continue;
                    float d = cache.SqrDistance(i, eye);
                    cache.Show(i, renderers[i], balls && d <= glowSq, false);
                    if (i < poles.Count) cache.Show(i, poles[i], d <= poleSq, true);
                }
            }
            catch (Exception error) { Disable("renderer LOD", error); return true; }
            return false;
        }

        // Equivalent of Better Night's UpdateGroundLight: nearest lamps within its maximum
        // distance feed the pool pass, limited to the configured count.
        private static bool GroundPrefix(Vector3 camPos, bool lightsActive)
        {
            if (Enabled == null || !Enabled.Value) return true;
            try
            {
                if (!lightsActive || !(bool)groundOnProperty.GetValue(null, null))
                {
                    applyMethod.Invoke(null, new object[] { false });
                    LastGroundCount = 0;
                    return false;
                }
                if (Time.realtimeSinceStartup >= (float)nextGroundField.GetValue(null))
                {
                    nextGroundField.SetValue(null, Time.realtimeSinceStartup + 0.1f);
                    if (cache.Refresh(containerField, markersField))
                    {
                        float max = ((ConfigEntry<float>)maxDistanceField.GetValue(null)).Value;
                        int limit = Mathf.Clamp(GroundPools.Value, 64, GroundCapacity);
                        var warm = (List<float>)lampWarmField.GetValue(null);
                        int selected = SelectNearest(cache, cache.ToLocal(camPos), max * max, limit, warm);
                        LastGroundCount = selected;
                        setLampsMethod.Invoke(null, new object[] { groundBuffer, selected });
                    }
                }
                applyMethod.Invoke(null, new object[] { true });
            }
            catch (Exception error) { Disable("ground pools", error); return true; }
            return false;
        }

        private static int SelectNearest(LampCache lamps, Vector3 eye, float maxSq, int limit, List<float> warm)
        {
            if (groundIndex == null || groundIndex.Length < lamps.Count)
            {
                int size = Mathf.NextPowerOfTwo(Mathf.Max(1024, lamps.Count));
                groundIndex = new int[size];
                groundDistance = new float[size];
            }
            if (groundBuffer == null) groundBuffer = new Vector4[GroundCapacity];
            int n = 0;
            for (int i = 0; i < lamps.Count; i++)
            {
                if (!lamps.Alive(i)) continue;
                float d = lamps.SqrDistance(i, eye);
                if (d > maxSq) continue;
                groundIndex[n] = i; groundDistance[n] = d; n++;
            }
            if (n > limit) PartialSelect(groundIndex, groundDistance, n, limit);
            int count = Mathf.Min(n, limit);
            for (int k = 0; k < count; k++)
            {
                int i = groundIndex[k];
                Vector3 p = lamps.Local(i);
                groundBuffer[k] = new Vector4(p.x, p.y, p.z, i < warm.Count ? warm[i] : 0f);
            }
            return count;
        }

        // Quickselect: afterwards the first `keep` entries are the smallest distances (unordered).
        internal static void PartialSelect(int[] index, float[] distance, int length, int keep)
        {
            int left = 0, right = length - 1, target = keep - 1;
            while (left < right)
            {
                float pivot = distance[(left + right) >> 1];
                int i = left, j = right;
                while (i <= j)
                {
                    while (distance[i] < pivot) i++;
                    while (distance[j] > pivot) j--;
                    if (i <= j)
                    {
                        float td = distance[i]; distance[i] = distance[j]; distance[j] = td;
                        int ti = index[i]; index[i] = index[j]; index[j] = ti;
                        i++; j--;
                    }
                }
                if (target <= j) right = j;
                else if (target >= i) left = i;
                else break;
            }
        }

        private static void Disable(string pass, Exception error)
        {
            failed = true;
            if (Enabled != null) Enabled.Value = false;
            log?.LogWarning("Street light performance budget stopped (" + pass + "): " + error.Message + ". Better Night's original passes resume.");
        }

        private sealed class LampCache
        {
            private Vector3[] positions = new Vector3[0];
            private Transform[] owners = new Transform[0];
            // Last state written per renderer: 0 unknown, 1 hidden, 2 shown. Avoids a native
            // enabled query per lamp; reset whenever the lamp set is rebuilt.
            private byte[] lampState = new byte[0], poleState = new byte[0];
            private GameObject container;
            private Transform root;
            private int count;
            internal int Count => count;
            internal int Rebuilds { get; private set; }

            internal bool Refresh(FieldInfo containerField, FieldInfo markersField)
            {
                var host = containerField.GetValue(null) as GameObject;
                var markers = markersField.GetValue(null) as List<Transform>;
                if (host == null || markers == null) { count = 0; container = null; return false; }
                if (host == container && markers.Count == count && (count == 0 || ReferenceEquals(markers[0], owners[0]) && ReferenceEquals(markers[count - 1], owners[count - 1])))
                    return true;
                container = host; root = host.transform; count = markers.Count;
                if (positions.Length < count) { positions = new Vector3[count]; owners = new Transform[count]; lampState = new byte[count]; poleState = new byte[count]; }
                Array.Clear(lampState, 0, lampState.Length);
                Array.Clear(poleState, 0, poleState.Length);
                for (int i = 0; i < count; i++)
                {
                    Transform marker = markers[i];
                    owners[i] = marker;
                    // Better Night parents lamps directly to the container and feeds localPosition.
                    positions[i] = marker == null ? new Vector3(float.NaN, float.NaN, float.NaN) :
                        marker.parent == root ? marker.localPosition : root.InverseTransformPoint(marker.position);
                }
                Rebuilds++;
                return true;
            }

            internal Vector3 ToLocal(Vector3 world) => root != null ? root.InverseTransformPoint(world) : world;
            internal Vector3 Local(int i) => positions[i];
            // A destroyed marker stays in Better Night's list as a Unity null; skip it like the original.
            internal bool Alive(int i) => (object)owners[i] != null && owners[i];
            internal void Show(int i, MeshRenderer renderer, bool show, bool pole)
            {
                if ((object)renderer == null || !renderer) return;
                byte[] state = pole ? poleState : lampState;
                byte wanted = show ? (byte)2 : (byte)1;
                if (state[i] == wanted) return;
                if (renderer.enabled != show) renderer.enabled = show;
                state[i] = wanted;
            }

            // Any external change to lamp visibility (rebuild, teardown) must be re-read.
            internal void Invalidate() { Array.Clear(lampState, 0, lampState.Length); Array.Clear(poleState, 0, poleState.Length); }

            internal float SqrDistance(int i, Vector3 eye)
            {
                Vector3 d = positions[i] - eye;
                return d.x * d.x + d.y * d.y + d.z * d.z;
            }
        }
    }
}
