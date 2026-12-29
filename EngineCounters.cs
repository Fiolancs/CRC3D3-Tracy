using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using Unity.Profiling;

namespace CRC3D3_Tracy;

/// <summary>
/// Graphs of Unity's own counters. Not its frame times: they come four frames late, and Tracy has zones for that.
/// </summary>
static class EngineCounters
{
    private static readonly List<(ProfilerRecorder Recorder, IntPtr Name)> counters = [];

    public static void Start(ManualLogSource logger)
    {
        // Which of them a released game has is only known when it runs
        List<string> available =
        [
            .. Add(ProfilerCategory.Render, PlotFormat.Number, "SetPass Calls Count", "Draw Calls Count", "Shadow Casters Count",
                "Visible Skinned Meshes Count", "Triangles Count"),
            .. Add(ProfilerCategory.Memory, PlotFormat.Memory, "GC Used Memory", "Total Used Memory"),
        ];
        logger.LogInfo($"Counters: {string.Join(", ", available)}");
    }

    /// <summary>Once a frame, on the main thread.</summary>
    public static void Plot()
    {
        foreach ((ProfilerRecorder recorder, IntPtr name) in counters)
            Tracy.Plot(name, recorder.LastValue);
    }

    private static List<string> Add(ProfilerCategory category, PlotFormat format, params string[] names)
    {
        List<string> available = [];
        foreach (string name in names)
        {
            ProfilerRecorder recorder = ProfilerRecorder.StartNew(category, name);
            if (!recorder.Valid)
            {
                recorder.Dispose();
                continue;
            }
            // Never freed: Tracy reads it for the life of the process
            IntPtr text = Marshal.StringToHGlobalAnsi(name);
            Tracy.ConfigurePlot(text, format, step: 1, fill: 1, color: 0);
            counters.Add((recorder, text));
            available.Add(name);
        }
        return available;
    }
}
