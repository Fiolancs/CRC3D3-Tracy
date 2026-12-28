using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;

namespace CRC3D3_Tracy;

/// <summary>
/// Gets Tracy's Direct3D 11 zones, which are in TracyClient.dll (native/client.cpp), called on Unity's render thread
/// through plugin events in command buffers.
/// </summary>
static class GpuTimer
{
    // What a plugin event asks for, same as in client.cpp
    private const int CollectEvent = 0, BeginEvent = 1, EndEvent = 2;

    [DllImport("TracyClient", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GpuRenderEvent();

    [DllImport("TracyClient", CallingConvention = CallingConvention.Cdecl)]
    private static extern void GpuOpen(IntPtr resource);

    // Asked for at the first use, which is after the plugin has loaded the DLL
    private static class Native
    {
        public static readonly IntPtr RenderEvent = GpuRenderEvent();
    }

    private static readonly ConcurrentDictionary<string, IntPtr> locations = new();

    private static bool failed;
    private static CommandBuffer collect;
    private static readonly CommandBuffer zoneCommands = new() { name = "Tracy zone" };
    private static ManualLogSource log;

    public static bool Available { get; private set; }

    public static void Configure(ManualLogSource logger) => log = logger;

    // Not IssuePluginEvent, anywhere in here: Unity resets its state around that, and the game's reflections lose their
    // flipped triangles
    public static void Begin(CommandBuffer commands, string name) =>
        commands.IssuePluginEventAndData(Native.RenderEvent, BeginEvent, locations.GetOrAdd(name, TracyApi.CreateLocation));

    public static void End(CommandBuffer commands) =>
        commands.IssuePluginEventAndData(Native.RenderEvent, EndEvent, IntPtr.Zero);

    /// <summary>Straight into what the cameras render, between two passes for example.</summary>
    public static void Begin(ScriptableRenderContext context, string name)
    {
        zoneCommands.Clear();
        Begin(zoneCommands, name);
        context.ExecuteCommandBuffer(zoneCommands);
    }

    public static void End(ScriptableRenderContext context)
    {
        zoneCommands.Clear();
        End(zoneCommands);
        context.ExecuteCommandBuffer(zoneCommands);
    }

    /// <summary>Once a frame, on the main thread.</summary>
    public static void Tick()
    {
        if (failed)
            return;
        if (!Available && !Create())
            return;
        Graphics.ExecuteCommandBuffer(collect);
    }

    // Not from Awake: the graphics device may not exist yet then
    private static bool Create()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
                throw new NotSupportedException($"GPU zones need Direct3D 11, the game uses {SystemInfo.graphicsDeviceType}");
            var texture = new Texture2D(1, 1);
            GpuOpen(texture.GetNativeTexturePtr());
            UnityEngine.Object.Destroy(texture);
            collect = new CommandBuffer { name = "Tracy collect" };
            collect.IssuePluginEventAndData(Native.RenderEvent, CollectEvent, IntPtr.Zero);
            return Available = true;
        }
        catch (Exception exception)
        {
            failed = true;
            log.LogError($"GPU zones are off: {exception}");
            return false;
        }
    }
}
