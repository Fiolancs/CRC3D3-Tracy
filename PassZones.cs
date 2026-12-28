using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace CRC3D3_Tracy;

/// <summary>A GPU zone around every render pass, with the same names as in the RenderDoc plugin.</summary>
static class PassZones
{
    private static readonly Dictionary<(Type Pass, RenderPassEvent Event, bool Main), string> names = [];
    private static FieldInfo outlineQueue; // whether an outline pass is for opaque or transparent objects

    public static void Install(Harmony harmony)
    {
        outlineQueue = AccessTools.Field(AccessTools.Inner(typeof(OutlineRenderObjectsFeature), "OutlinePass"), "m_queueType")
            ?? throw new MissingFieldException("OutlinePass", "m_queueType");
        MethodInfo execute = AccessTools.DeclaredMethod(typeof(ScriptableRenderer), "ExecuteRenderPass")
            ?? throw new MissingMethodException(nameof(ScriptableRenderer), "ExecuteRenderPass");
        // A finalizer also runs when the game's code throws
        harmony.Patch(execute, prefix: new HarmonyMethod(typeof(PassZones), nameof(BeforePass)),
            finalizer: new HarmonyMethod(typeof(PassZones), nameof(AfterPass)));
    }

    private static void BeforePass(ScriptableRenderContext context, ScriptableRenderPass renderPass, ref RenderingData renderingData)
    {
        CameraMain mainCamera = GameMain.MainCamera;
        bool main = mainCamera != null && mainCamera.camera == renderingData.cameraData.camera;
        (Type, RenderPassEvent, bool) key = (renderPass.GetType(), renderPass.renderPassEvent, main);
        if (!names.TryGetValue(key, out string name))
            names[key] = name = $"{NameOf(renderPass)}{(main ? "" : ", other camera")}";
        GpuTimer.Begin(context, name);
    }

    private static void AfterPass(ScriptableRenderContext context) => GpuTimer.End(context);

    // The type's name, and which one it is if a camera has several of that type
    private static string NameOf(ScriptableRenderPass renderPass)
    {
        Type type = renderPass.GetType();
        // Unity's template for a new feature calls its pass that, and the game has many of them
        Type named = type is { Name: "CustomRenderPass", DeclaringType: { } feature } ? feature : type;
        string name = $"{FrameSteps.OwnerOf(type.Assembly)}.{named.Name}";
        return renderPass switch
        {
            DrawObjectsPass => name + (renderPass.renderPassEvent < RenderPassEvent.BeforeRenderingTransparents ? ", Opaques" : ", Transparents"),
            CopyDepthPass when renderPass.renderPassEvent < RenderPassEvent.BeforeRenderingOpaques => $"{name}, Decals",
            _ when type.DeclaringType == typeof(OutlineRenderObjectsFeature) => $"{name}, {outlineQueue.GetValue(renderPass)}s",
            _ => name,
        };
    }
}
