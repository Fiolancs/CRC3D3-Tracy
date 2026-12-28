using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine.Rendering;

namespace CRC3D3_Tracy;

/// <summary>
/// For other mods. It can be used from a plugin's Awake onwards, unless Tracy's Mode is Off, if
/// that plugin has <c>[BepInDependency("fiolancs.crc3d3.tracy", BepInDependency.DependencyFlags.SoftDependency)]</c>.
/// </summary>
/// <remarks>
/// Without a reference to this assembly:
/// <code>
/// if (!Chainloader.PluginInfos.TryGetValue("fiolancs.crc3d3.tracy", out var plugin))
///     return; // not installed
/// var api = plugin.Instance.GetType().Assembly.GetType("CRC3D3_Tracy.TracyApi");
/// AccessTools.Method(api, "Instrument", [typeof(Assembly)])?.Invoke(null, [typeof(MyPlugin).Assembly]);
/// </code>
/// </remarks>
public static class TracyApi
{
    /// <summary>Raised when a member changes or goes away.</summary>
    public const int Version = 3;

    private static readonly ConcurrentDictionary<string, IntPtr> zones = new();

    [ThreadStatic] private static Stack<TracyZone> openZones;

    private static readonly ConcurrentDictionary<string, IntPtr> plots = new();

    /// <summary>False if Tracy's Mode is Off or TracyClient.dll could not be loaded. Everything here then does nothing.</summary>
    public static bool Available { get; internal set; }

    /// <summary>Puts a zone around every call of the method.</summary>
    /// <returns>True if the method now has a zone, also if it had one already.</returns>
    public static bool Instrument(MethodBase method) => Available && method != null && Profiler.Instrument(method);

    /// <summary>Instruments every method declared in the type.</summary>
    /// <returns>How many of them have a zone.</returns>
    public static int Instrument(Type type) =>
        type == null || type.ContainsGenericParameters ? 0 : AccessTools.GetDeclaredMethods(type).Count(Instrument);

    /// <summary>Instruments every method of every type in the assembly.</summary>
    /// <returns>How many of them have a zone.</returns>
    public static int Instrument(Assembly assembly) =>
        assembly == null ? 0 : AccessTools.GetTypesFromAssembly(assembly).Sum(Instrument);

    /// <summary>
    /// A zone for a part of a method: <c>using (TracyApi.Zone("MyMod.Sort")) { ... }</c>. Dispose it on the thread
    /// that made it. Each name is kept for the life of the process, so do not put changing values in it.
    /// </summary>
    public static TracyZone Zone(string name) =>
        !Available || name == null ? default : new TracyZone(Tracy.Begin(zones.GetOrAdd(name, CreateLocation), 1));

    /// <summary>
    /// The same without any type of this assembly, for mods that do not reference it. Every begin needs one
    /// <see cref="EndZone"/> on the same thread, properly nested.
    /// </summary>
    public static void BeginZone(string name) => (openZones ??= new()).Push(Zone(name));

    public static void EndZone()
    {
        if (openZones != null && openZones.TryPop(out TracyZone zone))
            zone.Dispose();
    }

    /// <summary>
    /// True once GPU zones are being recorded: from the end of the first frame, on Direct3D 11.
    /// The GPU methods can be called before that, and record nothing until then.
    /// </summary>
    public static bool GpuAvailable => GpuTimer.Available;

    /// <summary>
    /// A GPU zone around the commands added to the buffer until it is disposed:
    /// <c>using (TracyApi.GpuZone(cmd, "MyMod.Blur")) { cmd.Blit(...); }</c>.
    /// The buffer is timed every time it is executed.
    /// </summary>
    public static TracyGpuZone GpuZone(CommandBuffer commands, string name)
    {
        BeginGpuZone(commands, name);
        return new TracyGpuZone(name != null ? commands : null);
    }

    /// <summary>
    /// For a zone that starts in one command buffer and ends in another. Every begin needs one
    /// <see cref="EndGpuZone"/>, executed in the same frame and properly nested.
    /// </summary>
    public static void BeginGpuZone(CommandBuffer commands, string name)
    {
        if (Available && commands != null && name != null)
            GpuTimer.Begin(commands, name);
    }

    public static void EndGpuZone(CommandBuffer commands)
    {
        if (Available && commands != null)
            GpuTimer.End(commands);
    }

    /// <summary>Adds a value to the graph of that name.</summary>
    public static void Plot(string name, double value)
    {
        if (Available && name != null)
            Tracy.Plot(plots.GetOrAdd(name, Marshal.StringToHGlobalAnsi), value);
    }

    // Never freed: Tracy reads these for the life of the process.
    internal static IntPtr CreateLocation(string name)
    {
        IntPtr text = Marshal.StringToHGlobalAnsi(name);
        var location = new SourceLocation
        {
            name = text,
            function = text,
            file = Marshal.StringToHGlobalAnsi(""),
        };
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<SourceLocation>());
        Marshal.StructureToPtr(location, pointer, false);
        return pointer;
    }
}

/// <summary>From <see cref="TracyApi.Zone"/>. A struct, so that a <c>using</c> allocates nothing.</summary>
public struct TracyZone : IDisposable
{
    private readonly ZoneContext context;
    private bool open;

    internal TracyZone(ZoneContext context)
    {
        this.context = context;
        open = true;
    }

    public void Dispose()
    {
        if (!open)
            return;
        open = false;
        Tracy.End(context);
    }
}

/// <summary>From <see cref="TracyApi.GpuZone"/>. A struct, so that a <c>using</c> allocates nothing.</summary>
public struct TracyGpuZone : IDisposable
{
    private CommandBuffer commands;

    internal TracyGpuZone(CommandBuffer commands) => this.commands = commands;

    public void Dispose()
    {
        TracyApi.EndGpuZone(commands);
        commands = null;
    }
}
