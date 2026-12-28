using System;
using System.Runtime.InteropServices;
using UnityEngine.Rendering;

namespace CRC3D3_Tracy;

/// <summary>
/// A zone on Unity's render thread, from its first to its last command for the cameras of a frame. Between two of them it
/// draws the UI, shows the image, or has nothing to do.
/// </summary>
static class RenderThread
{
    private const int BeginEvent = 0, EndEvent = 1;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void RenderEventFunction(int renderEvent, IntPtr data);

    // Kept for good: recorded commands point at it
    private static readonly RenderEventFunction onRenderEvent = OnRenderEvent;
    private static readonly CommandBuffer commands = new() { name = "Tracy render thread" };
    private static IntPtr callback, location;

    // Only used on the render thread
    private static TracyZone open;

    public static void Install()
    {
        callback = Marshal.GetFunctionPointerForDelegate(onRenderEvent);
        location = TracyApi.CreateLocation("Unity.RenderThread.Frame");
        RenderPipelineManager.beginContextRendering += (context, _) => Issue(context, BeginEvent);
        RenderPipelineManager.endContextRendering += (context, _) =>
        {
            Issue(context, EndEvent);
            context.Submit(); // nothing else comes after the last camera
        };
    }

    private static void Issue(ScriptableRenderContext context, int renderEvent)
    {
        commands.Clear();
        // Not IssuePluginEvent, for the same reason as in GpuTimer
        commands.IssuePluginEventAndData(callback, renderEvent, IntPtr.Zero);
        context.ExecuteCommandBuffer(commands);
    }

    private static void OnRenderEvent(int renderEvent, IntPtr data)
    {
        // At a begin, still open if the game's code threw before the end
        open.Dispose();
        if (renderEvent == BeginEvent)
            open = new TracyZone(Tracy.Begin(location, 1));
    }
}
