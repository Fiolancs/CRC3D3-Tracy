using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CRC3D3_Tracy;

/// <summary>A GPU zone around everything each camera renders, with the same names as in the RenderDoc plugin.</summary>
static class CameraZones
{
    // By instance id, so that no strings are made every frame
    private static readonly Dictionary<int, string> names = [];

    public static void Install(Harmony harmony)
    {
        // Not Unity's camera events: the game renders its reflections inside the one of the main camera.
        // Not RenderSingleCamera: it submits before it returns, so that a zone would last until the next camera's work.
        MethodInfo execute = AccessTools.DeclaredMethod(typeof(ScriptableRenderer), "Execute")
            ?? throw new MissingMethodException(nameof(ScriptableRenderer), "Execute");
        // A finalizer also runs when the game's code throws
        harmony.Patch(execute, prefix: new HarmonyMethod(typeof(CameraZones), nameof(BeforeCamera)),
            finalizer: new HarmonyMethod(typeof(CameraZones), nameof(AfterCamera)));
    }

    private static void BeforeCamera(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;
        int key = camera.GetInstanceID();
        if (!names.TryGetValue(key, out string name))
            names[key] = name = "Unity.Camera " + camera.name;
        GpuTimer.Begin(context, name);
    }

    private static void AfterCamera(ScriptableRenderContext context) => GpuTimer.End(context);
}
