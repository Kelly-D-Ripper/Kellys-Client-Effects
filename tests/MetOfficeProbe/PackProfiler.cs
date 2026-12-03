using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

// Probe-only CPU profile of every pack module: Unity Update/LateUpdate/FixedUpdate methods,
// render-pipeline camera callbacks and each Harmony patch method the modules own. Nested
// calls are counted in both methods; the module total counts outermost scopes only.
public sealed partial class MetDriver
{
    private static class PackProfiler
    {
        private sealed class Slot { public string Name, Module; public long Ticks, Max; public int Calls; }
        private static readonly Dictionary<MethodBase, Slot> Slots = new Dictionary<MethodBase, Slot>();
        private static readonly Dictionary<string, long> Outer = new Dictionary<string, long>();
        private static Harmony harmony;
        private static int depth;
        private static int frames;

        internal static int Install(IEnumerable<Assembly> assemblies)
        {
            harmony = new Harmony("probe.pack-profiler");
            var set = new HashSet<Assembly>(assemblies);
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var targets = new Dictionary<MethodBase, string>();
            foreach (var assembly in set)
            {
                Type[] types;
                try { types = assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var type in types)
                {
                    if (type.ContainsGenericParameters) continue;
                    bool behaviour = typeof(MonoBehaviour).IsAssignableFrom(type);
                    MethodInfo[] methods;
                    try { methods = type.GetMethods(all); } catch { continue; }
                    foreach (var m in methods)
                    {
                        if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody() == null) continue;
                        bool unity = behaviour && !m.IsStatic && m.GetParameters().Length == 0 && (m.Name == "Update" || m.Name == "LateUpdate" || m.Name == "FixedUpdate");
                        var p = m.GetParameters();
                        bool camera = p.Length == 2 && p[0].ParameterType.Name == "ScriptableRenderContext" && p[1].ParameterType == typeof(Camera);
                        if (unity || camera) targets[m] = type.Name + "." + m.Name;
                    }
                }
            }
            foreach (var original in Harmony.GetAllPatchedMethods().ToList())
            {
                var info = Harmony.GetPatchInfo(original);
                if (info == null) continue;
                foreach (var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers).Concat(info.Transpilers.Take(0)))
                {
                    var m = patch.PatchMethod;
                    if (m?.DeclaringType == null || !set.Contains(m.DeclaringType.Assembly) || m.ContainsGenericParameters) continue;
                    targets[m] = m.DeclaringType.Name + "." + m.Name + " @ " + original.DeclaringType?.Name + "." + original.Name;
                }
            }
            var pre = new HarmonyMethod(typeof(PackProfiler).GetMethod(nameof(Pre), BindingFlags.Static | BindingFlags.NonPublic));
            var fin = new HarmonyMethod(typeof(PackProfiler).GetMethod(nameof(Fin), BindingFlags.Static | BindingFlags.NonPublic));
            int patched = 0;
            foreach (var pair in targets)
            {
                Slots[pair.Key] = new Slot { Name = pair.Value, Module = pair.Key.DeclaringType.Assembly.GetName().Name };
                try { harmony.Patch(pair.Key, prefix: pre, finalizer: fin); patched++; }
                catch (Exception) { Slots.Remove(pair.Key); }
            }
            return patched;
        }

        private static void Pre(out long __state) { depth++; __state = Stopwatch.GetTimestamp(); }

        private static Exception Fin(MethodBase __originalMethod, long __state, Exception __exception)
        {
            long spent = Stopwatch.GetTimestamp() - __state;
            depth = Math.Max(0, depth - 1);
            if (Slots.TryGetValue(__originalMethod, out var slot))
            {
                slot.Ticks += spent; slot.Calls++; if (spent > slot.Max) slot.Max = spent;
                if (depth == 0) { Outer.TryGetValue(slot.Module, out long t); Outer[slot.Module] = t + spent; }
            }
            return __exception;
        }

        internal static void Reset() { foreach (var s in Slots.Values) { s.Ticks = 0; s.Calls = 0; s.Max = 0; } Outer.Clear(); frames = Time.frameCount; }

        internal static IEnumerable<string> Report(string label)
        {
            int n = Math.Max(1, Time.frameCount - frames);
            double ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency / n;
            yield return "PROFILE " + label + " frames=" + n + " total=" + ms(Outer.Values.Sum()).ToString("0.000") + " ms/frame";
            foreach (var pair in Outer.OrderByDescending(p => p.Value)) yield return "PROFILE " + label + " module " + pair.Key + " " + ms(pair.Value).ToString("0.000") + " ms/frame";
            foreach (var slot in Slots.Values.Where(s => s.Calls > 0).OrderByDescending(s => s.Ticks).Take(25))
                yield return "PROFILE " + label + "   " + ms(slot.Ticks).ToString("0.0000") + " ms/frame  max=" + (slot.Max * 1000.0 / Stopwatch.Frequency).ToString("0.000") + " ms  calls/frame=" + (slot.Calls / (double)n).ToString("0.0") + "  " + slot.Module + " " + slot.Name;
        }

        internal static void Uninstall() { harmony?.UnpatchSelf(); harmony = null; Slots.Clear(); Outer.Clear(); }
    }

    private async UniTask ProfilePack(string label, int milliseconds)
    {
        var assemblies = ModuleInfos().Values.Where(i => i.Instance != null).Select(i => i.Instance.GetType().Assembly).Distinct().ToList();
        int count = PackProfiler.Install(assemblies);
        try
        {
            PackProfiler.Reset();
            await UniTask.Delay(milliseconds, ignoreTimeScale: true);
            Note("INFO profiler instrumented " + count + " methods in " + assemblies.Count + " module assemblies");
            foreach (string line in PackProfiler.Report(label)) Note(line);
        }
        finally { PackProfiler.Uninstall(); }
    }
}
