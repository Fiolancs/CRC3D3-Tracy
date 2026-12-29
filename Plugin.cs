using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CRC3D3_Tracy;

[StructLayout(LayoutKind.Sequential)]
struct SourceLocation { public IntPtr name, function, file; public uint line, color; }

[StructLayout(LayoutKind.Sequential)]
struct ZoneContext { public uint id; public int active; public ulong connectionId; }

enum PlotFormat { Number, Memory, Percentage }

static class Tracy
{
    [DllImport("TracyClient", EntryPoint = "___tracy_emit_zone_begin", CallingConvention = CallingConvention.Cdecl)]
    public static extern ZoneContext Begin(IntPtr location, int active);

    [DllImport("TracyClient", EntryPoint = "___tracy_emit_zone_end", CallingConvention = CallingConvention.Cdecl)]
    public static extern void End(ZoneContext zone);

    [DllImport("TracyClient", EntryPoint = "___tracy_emit_frame_mark", CallingConvention = CallingConvention.Cdecl)]
    public static extern void FrameMark(IntPtr name);

    [DllImport("TracyClient", EntryPoint = "___tracy_emit_plot", CallingConvention = CallingConvention.Cdecl)]
    public static extern void Plot(IntPtr name, double value);

    [DllImport("TracyClient", EntryPoint = "___tracy_emit_plot_config", CallingConvention = CallingConvention.Cdecl)]
    public static extern void ConfigurePlot(IntPtr name, PlotFormat format, int step, int fill, uint color);
}

/// <summary>
/// Marks the end of every frame from Unity's player loop. No GameObject is involved, so destroying BepInEx's
/// manager object does not stop it.
/// </summary>
static class FrameCounter
{
    internal struct Marker { }

    private const float Interval = 1; // seconds between two checks

    private static float nextCheck;

    public static void Start(ManualLogSource logger, bool withSteps)
    {
        // The player loop may not be set up this early, and anyone can replace it later, so keep checking.
        // No zones for the steps yet when a scene loads: the game's cloth adds its own steps after that, right behind
        // Unity's, and their time would count as Unity's.
        SceneManager.sceneLoaded += (_, _) => Install(logger, false);
        // Not from our own step, which is gone if someone replaces the whole loop
        RenderPipelineManager.beginContextRendering += (_, _) =>
        {
            if (Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + Interval;
            Install(logger, withSteps);
        };
    }

    private static void Install(ManualLogSource logger, bool withSteps)
    {
        var loop = PlayerLoop.GetCurrentPlayerLoop();
        bool counter = Add(ref loop), steps = withSteps && FrameSteps.Add(ref loop);
        if (!counter && !steps)
            return;
        PlayerLoop.SetPlayerLoop(loop);
        if (counter)
            logger.LogInfo("Frame counter installed in the player loop");
        if (steps)
            logger.LogInfo("Zones for the steps of the frame installed in the player loop");
    }

    // At the end of Unity's last phase. Not next to the phases: Unity gives a system without children null instead of an
    // empty list, and the game's MagicaCloth goes through the children of every phase.
    private static bool Add(ref PlayerLoopSystem loop)
    {
        PlayerLoopSystem[] phases = loop.subSystemList ?? [];
        int last = Array.FindIndex(phases, phase => phase.type == typeof(PostLateUpdate));
        if (last < 0)
            return false;
        PlayerLoopSystem[] steps = phases[last].subSystemList ?? [];
        if (steps.Any(step => step.type == typeof(Marker)))
            return false;
        phases[last].subSystemList = [.. steps, new PlayerLoopSystem { type = typeof(Marker), updateDelegate = OnFrameEnd }];
        return true;
    }

    private static void OnFrameEnd()
    {
        GpuTimer.Tick();
        EngineCounters.Plot();
        Tracy.FrameMark(IntPtr.Zero);
    }
}

public enum TracyMode { Off, ApiOnly, Simple, All }

[BepInPlugin(Guid, "CRC3D3-Tracy", "0.0.8")]
public class Plugin : BaseUnityPlugin
{
    /// <summary>Mods that use the API in their Awake need a soft BepInDependency on this, so that Tracy loads first.</summary>
    public const string Guid = "fiolancs.crc3d3.tracy";

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryW(string lpFileName);

    // Nothing may depend on this component staying alive: BepInEx's manager object can be destroyed during startup.
    private void Awake()
    {
        Profiler.Log = Logger;

        // The file is created with the default values on first run
        TracyMode mode = Config.Bind("Tracy", "Mode", TracyMode.Off,
            "Each mode includes the one before it. Requires restart.\n" +
            "Off: Nothing.\n" +
            "ApiOnly: Provides an API for other mods to place zones through CRC3D3_Tracy.TracyApi\n" +
            "Simple: + zones for frame steps and render passes, and engine counters.\n" +
            "All: + a zone around every game method. Do not use unless you know what you're doing.").Value;

        int minIlBytes = Config.Bind("Tracy", "MinIlBytes", 16,
            "In All mode, leave out methods with at most this many bytes of IL: getters, setters and the like, where the " +
            "zone would cost more than the method. 0 instruments everything.").Value;

        bool cameras = Config.Bind("Tracy", "Cameras", true,
            "Put a default zone around each camera. Requires restart.").Value;

        // TracyApi.Available stays false, so calls from other mods do nothing
        if (mode == TracyMode.Off)
        {
            Logger.LogInfo("Tracy is off");
            return;
        }

        // TracyClient.dll sits next to this plugin, where the game would not look for it by itself
        string client = Path.Combine(Path.GetDirectoryName(Info.Location), "TracyClient.dll");
        if (LoadLibraryW(client) == IntPtr.Zero)
        {
            Logger.LogError($"Could not load '{client}' (Win32 error {Marshal.GetLastWin32Error()})");
            return;
        }
        TracyApi.Available = true;

        Logger.LogInfo($"Loading Tracy, mode {mode}");
        GpuTimer.Configure(Logger);
        FrameCounter.Start(Logger, mode >= TracyMode.Simple);
        if (mode >= TracyMode.Simple)
        {
            RenderThread.Install();
            EngineCounters.Start(Logger);
        }
#if NO_GAME
        Logger.LogInfo("Built without camera and pass zones");
#else
        Harmony harmony = new(Guid);
        if (cameras)
            CameraZones.Install(harmony);
        if (mode >= TracyMode.Simple)
            PassZones.Install(harmony);
#endif
        if (mode == TracyMode.All)
            Profiler.InstrumentAll(Assembly.Load("Assembly-CSharp"), minIlBytes);
    }
}
