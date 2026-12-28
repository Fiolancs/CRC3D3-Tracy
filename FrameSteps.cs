using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using UnityEngine.LowLevel;

namespace CRC3D3_Tracy;

/// <summary>A zone around every step of Unity's frame: scripts, physics, animation, rendering, waiting for the GPU.</summary>
static class FrameSteps
{
    private struct Marker { }

    private static readonly Dictionary<string, IntPtr> locations = [];

    // Steps run one after another on the main thread, so at most one is open.
    private static TracyZone open;

    /// <summary>Adds the zones to every phase that has none yet.</summary>
    /// <returns>True if the loop was changed.</returns>
    public static bool Add(ref PlayerLoopSystem loop)
    {
        PlayerLoopSystem[] phases = loop.subSystemList ?? [];
        bool changed = false;
        for (int i = 0; i < phases.Length; i++)
        {
            PlayerLoopSystem[] steps = phases[i].subSystemList ?? [];
            if (steps.Any(step => step.type == typeof(Marker)) || !steps.Any(CanHaveZone))
                continue;
            string phase = phases[i].type?.Name;
            phases[i].subSystemList = [.. steps.SelectMany(step => WithZone(phase, step))];
            changed = true;
        }
        return changed;
    }

    // The frame mark must not be inside a zone
    private static bool CanHaveZone(PlayerLoopSystem step) => step.type != null && step.type != typeof(FrameCounter.Marker);

    // Beside the step, not around it, so that whoever looks for a step by its type still finds it
    private static PlayerLoopSystem[] WithZone(string phase, PlayerLoopSystem step)
    {
        if (!CanHaveZone(step))
            return [step];
        string name = $"{OwnerOf(CodeOf(step))}.{phase}.{step.type.Name}";
        if (!locations.TryGetValue(name, out IntPtr location))
            locations[name] = location = TracyApi.CreateLocation(name);
        return [Beside(() => Begin(location)), step, Beside(End)];
    }

    // Whose code runs: a mod can put its own in place of a step and keep the type. Unity's own steps have no delegate.
    private static Assembly CodeOf(PlayerLoopSystem step) =>
        step.updateDelegate?.Method.DeclaringType?.Assembly ?? step.type.Assembly;

    /// <summary>Unity, CRC3D3 for the game, or else the name of the mod's DLL.</summary>
    public static string OwnerOf(Assembly assembly)
    {
        string name = assembly.GetName().Name;
        // By name, not by path: a DLL that was patched before it was loaded has no path
        if (!File.Exists(Path.Combine(Paths.ManagedPath, name + ".dll")))
            return name;
        return name.StartsWith("Unity", StringComparison.Ordinal) ? "Unity" : "CRC3D3";
    }

    private static PlayerLoopSystem Beside(PlayerLoopSystem.UpdateFunction function) =>
        new() { type = typeof(Marker), updateDelegate = function };

    private static void Begin(IntPtr location)
    {
        // Still open if someone removed its end from the loop
        open.Dispose();
        open = new TracyZone(Tracy.Begin(location, 1));
    }

    // Does nothing without a begin: the loop can change in the middle of a frame, so that an end comes first
    private static void End() => open.Dispose();
}
