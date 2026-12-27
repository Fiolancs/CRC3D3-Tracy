using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using MonoMod.Cil;

namespace CRC3D3_Tracy;

static class Profiler
{
    static readonly ConcurrentDictionary<MethodBase, IntPtr> locations = new();
    static readonly HashSet<MethodBase> patched = [];
    static readonly Harmony harmony = new(Plugin.Guid);
    internal static ManualLogSource Log;

    public static void InstrumentAll(Assembly assembly, int minIlBytes)
    {
        Log.LogInfo("Starting method patching...");
        int skipped = 0;
        foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
        {
            if (type.ContainsGenericParameters)
                continue;
            foreach (var method in AccessTools.GetDeclaredMethods(type))
            {
                if (IsTrivial(method, minIlBytes))
                    skipped++;
                else
                    Instrument(method);
            }
        }
        Log.LogInfo($"{patched.Count} methods have a zone, {skipped} too small to be worth one");
    }

    private static bool IsTrivial(MethodBase method, int minIlBytes)
    {
        try
        {
            var body = method.GetMethodBody();
            return body != null && body.GetILAsByteArray().Length <= minIlBytes;
        }
        catch (Exception)
        {
            return false; // Instrument reports what is wrong with it
        }
    }

    public static bool Instrument(MethodBase method)
    {
        // Our own methods would call themselves without end
        if (method.DeclaringType == null || method.DeclaringType.Assembly == typeof(Profiler).Assembly ||
            method.ContainsGenericParameters || method.DeclaringType.ContainsGenericParameters)
            return false;

        lock (patched)
        {
            if (patched.Contains(method))
                return true;
            try
            {
                if (method.GetMethodBody() == null)
                    return false;
                string name = $"{method.DeclaringType.FullName}.{method.Name}";
                Log.LogInfo($"Patching {name}");
                locations.TryAdd(method, TracyApi.CreateLocation(name));
                harmony.Patch(method, ilmanipulator: new HarmonyMethod(typeof(Profiler), nameof(AddZone)));
                patched.Add(method);
                return true;
            }
            catch (Exception exception)
            {
                Log.LogError($"Failed to patch {method.DeclaringType.FullName}.{method.Name}: {exception}");
                return false;
            }
        }
    }

    // Run again by Harmony whenever anyone else patches the method
    static void AddZone(ILContext il, MethodBase original) =>
        ZoneWeaver.Wrap(il, locations[original],
            AccessTools.Method(typeof(Tracy), nameof(Tracy.Begin)), AccessTools.Method(typeof(Tracy), nameof(Tracy.End)));
}
