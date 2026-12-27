using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    // By instance id, so that no strings are made every frame
    private static readonly Dictionary<int, string> cameraNames = new();

    private static bool failed;
    private static CommandBuffer collect, cameraCommands;
    private static ManualLogSource log;

    public static bool Available { get; private set; }

    public static void Configure(ManualLogSource logger) => log = logger;

    public static void Begin(CommandBuffer commands, string name) =>
        commands.IssuePluginEventAndData(Native.RenderEvent, BeginEvent, locations.GetOrAdd(name, TracyApi.CreateLocation));

    public static void End(CommandBuffer commands) => commands.IssuePluginEvent(Native.RenderEvent, EndEvent);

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
            collect.IssuePluginEvent(Native.RenderEvent, CollectEvent);
            return Available = true;
        }
        catch (Exception exception)
        {
            failed = true;
            log.LogError($"GPU zones are off: {exception}");
            return false;
        }
    }

    /// <summary>A GPU zone around everything each camera renders.</summary>
    public static void TimeCameras()
    {
        cameraCommands = new CommandBuffer { name = "Tracy camera" };
        RenderPipelineManager.beginCameraRendering += (context, camera) =>
        {
            cameraCommands.Clear();
            int key = camera.GetInstanceID();
            if (!cameraNames.TryGetValue(key, out string name))
                cameraNames[key] = name = "Camera " + camera.name;
            Begin(cameraCommands, name);
            context.ExecuteCommandBuffer(cameraCommands);
        };
        RenderPipelineManager.endCameraRendering += (context, _) =>
        {
            cameraCommands.Clear();
            End(cameraCommands);
            context.ExecuteCommandBuffer(cameraCommands);
        };
        // A camera's end goes out with the next camera's work. Only the last one needs a submit of its own.
        RenderPipelineManager.endContextRendering += (context, _) => context.Submit();
    }
}
