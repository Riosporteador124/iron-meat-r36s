using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

public static class IronMeatLocal
{
    [StructLayout(LayoutKind.Sequential)]
    private struct IronMeatPad
    {
        public uint buttons;
        public int connected;
        public float lx, ly, rx, rz, hatX, hatY, lTrig, rTrig;
    }

    [DllImport("ironmeat_input", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ironmeat_input_snapshot(IntPtr pads);

    private static bool s_initialized;
    private static IntPtr s_padBuf;
    private static IronMeatPad[] s_pads = new IronMeatPad[4];
    private static Gamepad s_virtualPad;
    private static uint s_lastButtons;
    private static float s_lastLx, s_lastLy, s_lastRx, s_lastRz, s_lastLt, s_lastRt;
    private static bool s_sentOnce;
    private static bool s_loggedNative;
    private static bool s_loggedRect;
    private static bool s_loggedCam;

    private static void Log(string msg)
    {
        if (ShouldEnableLogs())
            Debug.Log(msg);
    }

    public static void Initialize()
    {
        if (s_initialized) return;
        s_initialized = true;
        try
        {
            Application.targetFrameRate = 60;
            QualitySettings.antiAliasing = 0;
            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.vSyncCount = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.pixelLightCount = 0;
            QualitySettings.softParticles = false;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.particleRaycastBudget = 16;
            QualitySettings.skinWeights = SkinWeights.OneBone;
            int wantWorkers = 1;
            string jwEnv = Environment.GetEnvironmentVariable("IRONMEAT_JOB_WORKERS");
            int parsedJw;
            if (!string.IsNullOrEmpty(jwEnv) && int.TryParse(jwEnv, out parsedJw) && parsedJw >= 1 && parsedJw <= 4)
                wantWorkers = parsedJw;
            try
            {
                if (JobsUtility.JobWorkerCount > wantWorkers)
                    JobsUtility.JobWorkerCount = wantWorkers;
            }
            catch { }
            try
            {
                if (GarbageCollector.isIncremental)
                    GarbageCollector.incrementalTimeSliceNanoseconds = 2000000UL;
            }
            catch { }
            s_padBuf = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(IronMeatPad)) * 4);
            InputSystem.onBeforeUpdate += PumpInput;
            InputSystem.onDeviceChange += OnDeviceChange;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.lowMemory += OnLowMemory;
            Log("[IronMeatLocal] Initialized PC->Console v2.3 optimized bridge (60 FPS, jobWorkers=" + JobsUtility.JobWorkerCount + ", incGC=" + GarbageCollector.isIncremental + ")");
        }
        catch (Exception ex)
        {
            Debug.LogError("[IronMeatLocal] Initialize error: " + ex);
        }
    }

    public static bool ShouldEnableLogs()
    {
        return Environment.GetEnvironmentVariable("UA_KEEP_LOGS") == "1";
    }

    private static void OnLowMemory()
    {
        Resources.UnloadUnusedAssets();
    }

    private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        Log("[IronMeatLocal] InputDeviceChange " + change + ": " + device.name + " (" + device.GetType().Name + ")");
    }

    private static void PumpInput()
    {
        if (s_padBuf == IntPtr.Zero) return;
        try
        {
            ironmeat_input_snapshot(s_padBuf);
            s_pads[0] = (IronMeatPad)Marshal.PtrToStructure(s_padBuf, typeof(IronMeatPad));
        }
        catch (Exception ex)
        {
            if (!s_loggedNative)
            {
                s_loggedNative = true;
                Debug.LogWarning("[IronMeatLocal] ironmeat_input_snapshot failed: " + ex.Message);
            }
            return;
        }

        // Ensure Mouse.current and Keyboard.current exist so PC cursor/UI code never hits NRE.
        if (Mouse.current == null)
        {
            var vmouse = InputSystem.AddDevice<Mouse>("VirtualMouse");
            if (vmouse != null)
            {
                vmouse.MakeCurrent();
                Log("[IronMeatLocal] Registered fallback InputSystem Mouse: " + vmouse.name);
            }
        }
        if (Keyboard.current == null)
        {
            var vkbd = InputSystem.AddDevice<Keyboard>("VirtualKeyboard");
            if (vkbd != null)
                vkbd.MakeCurrent();
        }

        bool hasNativeGamepad = false;
        var allPads = Gamepad.all;
        for (int i = 0; i < allPads.Count; i++)
        {
            if (allPads[i] != s_virtualPad)
            {
                hasNativeGamepad = true;
                break;
            }
        }
        if (!s_loggedNative)
        {
            s_loggedNative = true;
            Log("[IronMeatLocal] Native gamepads=" + (hasNativeGamepad ? "yes" : "none") + ", host pad0 connected=" + s_pads[0].connected);
        }
        if (hasNativeGamepad || s_pads[0].connected == 0)
            return;

        if (s_virtualPad == null)
        {
            s_virtualPad = InputSystem.AddDevice<Gamepad>("RK3326 Gamepad");
            Log("[IronMeatLocal] Registered fallback InputSystem Gamepad: " + (s_virtualPad != null ? s_virtualPad.name : "null"));
            if (s_virtualPad == null) return;
        }

        IronMeatPad p = s_pads[0];
        uint b = p.buttons;
        if (p.hatY < -0.5f) b |= 1u << 12;
        if (p.hatY > 0.5f)  b |= 1u << 13;
        if (p.hatX < -0.5f) b |= 1u << 14;
        if (p.hatX > 0.5f)  b |= 1u << 15;
        if (p.lTrig > 0.5f) b |= 1u << 6;
        if (p.rTrig > 0.5f) b |= 1u << 7;

        float lx = p.lx;
        float ly = -p.ly;
        float rx = p.rx;
        float ry = -p.rz;
        float lt = p.lTrig;
        float rt = p.rTrig;

        if (s_sentOnce && b == s_lastButtons &&
            Mathf.Approximately(lx, s_lastLx) && Mathf.Approximately(ly, s_lastLy) &&
            Mathf.Approximately(rx, s_lastRx) && Mathf.Approximately(ry, s_lastRz) &&
            Mathf.Approximately(lt, s_lastLt) && Mathf.Approximately(rt, s_lastRt))
            return;

        s_sentOnce = true;
        s_lastButtons = b;
        s_lastLx = lx; s_lastLy = ly;
        s_lastRx = rx; s_lastRz = ry;
        s_lastLt = lt; s_lastRt = rt;

        GamepadState state = new GamepadState();
        state = state
            .WithButton(GamepadButton.South,        (b & (1u << 0)) != 0)
            .WithButton(GamepadButton.East,         (b & (1u << 1)) != 0)
            .WithButton(GamepadButton.West,         (b & (1u << 2)) != 0)
            .WithButton(GamepadButton.North,        (b & (1u << 3)) != 0)
            .WithButton(GamepadButton.LeftShoulder, (b & (1u << 4)) != 0)
            .WithButton(GamepadButton.RightShoulder,(b & (1u << 5)) != 0)
            .WithButton(GamepadButton.LeftTrigger,  (b & (1u << 6)) != 0)
            .WithButton(GamepadButton.RightTrigger, (b & (1u << 7)) != 0)
            .WithButton(GamepadButton.Start,        (b & (1u << 8)) != 0)
            .WithButton(GamepadButton.Select,       (b & (1u << 9)) != 0)
            .WithButton(GamepadButton.LeftStick,    (b & (1u << 10)) != 0)
            .WithButton(GamepadButton.DpadUp,       (b & (1u << 12)) != 0)
            .WithButton(GamepadButton.DpadDown,     (b & (1u << 13)) != 0)
            .WithButton(GamepadButton.DpadLeft,     (b & (1u << 14)) != 0)
            .WithButton(GamepadButton.DpadRight,    (b & (1u << 15)) != 0);
        state.leftStick = new Vector2(lx, ly);
        state.rightStick = new Vector2(rx, ry);
        state.leftTrigger = lt;
        state.rightTrigger = rt;

        InputSystem.QueueStateEvent(s_virtualPad, state);
    }

    // ---- Scene layout + performance optimization state (zero per-frame allocations) ----
    private struct AmbientEmitter
    {
        public ParticleSystem ps;
        public ParticleSystemRenderer psr;
        public Transform tr;
        public bool culled;
    }

    private struct DecorativeCullItem
    {
        public Behaviour beh;
        public Renderer rend;
        public Transform tr;
        public bool culled;
    }

    private struct AlphaGroupCull
    {
        public CanvasGroup group;
        public CanvasRenderer[] renderers;
        public bool culled;
    }

    private static GameObject s_layoutMonitorGo;
    private static IronMeatLayoutMonitor s_layoutMonitor;
    private static string s_activeScene = "";
    private static bool s_activeIsMenu = true;
    private static string s_lastFixScene = "";
    private static float s_nextPeriodicFix = 0f;
    private static int s_fixPassesRemaining = 0;
    private static MonoBehaviour s_cachedGameplayCam;
    private static Camera s_gameplayCameraObj;
    private static Transform s_gameplayCamTr;
    private static bool s_optDisabled;
    private static bool s_optChecked;

    private static AmbientEmitter[] s_ambientEmitters = new AmbientEmitter[0];
    private static int s_ambientCount = 0;
    private static DecorativeCullItem[] s_decorCull = new DecorativeCullItem[0];
    private static int s_decorCount = 0;
    private static AlphaGroupCull[] s_alphaGroups = new AlphaGroupCull[0];
    private static int s_alphaGroupCount = 0;
    private static MonoBehaviour[] s_musicPauses = new MonoBehaviour[0];
    private static MethodInfo s_musicPauseCheckMethod;
    private static bool s_lastPausedState = false;
    private static HashSet<int> s_tunedPsIds = new HashSet<int>();
    private static float s_nextCullTick = 0f;

    private static bool IsOptEnabled()
    {
        if (!s_optChecked)
        {
            s_optChecked = true;
            s_optDisabled = (Environment.GetEnvironmentVariable("IRONMEAT_OPT") == "0");
        }
        return !s_optDisabled;
    }

    private sealed class IronMeatLayoutMonitor : MonoBehaviour
    {
        private void LateUpdate()
        {
            float now = Time.unscaledTime;

            // 1. Run finite light layout fixups right after scene load (NO heavy FindObjectsByType scene-opt sweeps after curtain opens!).
            if (s_fixPassesRemaining > 0 && now >= s_nextPeriodicFix)
            {
                s_nextPeriodicFix = now + 0.75f;
                s_fixPassesRemaining--;
                ApplyLayoutFixups(s_activeScene, false);
            }

            if (s_activeIsMenu || !IsOptEnabled())
                return;

            // 2. Event-driven MusicPause: only invoke CheckPause() when Time.timeScale crosses 0 (eliminates 200-304 Update() calls/frame).
            bool paused = (Time.timeScale < 0.01f);
            if (paused != s_lastPausedState)
            {
                s_lastPausedState = paused;
                SyncMusicPauses();
            }

            // 3. 4 Hz spatial distance culling for looping ambient ParticleSystems, decorative PVO LineRenderers, and invisible alpha=0 CanvasGroups.
            if ((s_ambientCount > 0 || s_decorCount > 0 || s_alphaGroupCount > 0) && now >= s_nextCullTick)
            {
                s_nextCullTick = now + 0.25f;
                TickAmbientParticleCulling();
                TickAlphaGroupCulling();
            }
        }
    }

    private static void SyncMusicPauses()
    {
        if (s_musicPauseCheckMethod == null || s_musicPauses == null || s_musicPauses.Length == 0)
            return;
        for (int i = 0; i < s_musicPauses.Length; i++)
        {
            var mp = s_musicPauses[i];
            if (mp == null) continue;
            try
            {
                s_musicPauseCheckMethod.Invoke(mp, null);
            }
            catch { }
        }
    }

    private static void TickAlphaGroupCulling()
    {
        for (int i = 0; i < s_alphaGroupCount; i++)
        {
            var ag = s_alphaGroups[i];
            if (ag.group == null || ag.renderers == null) continue;
            bool wantCull = (ag.group.alpha <= 0.002f);
            if (wantCull != ag.culled)
            {
                ag.culled = wantCull;
                for (int j = 0; j < ag.renderers.Length; j++)
                {
                    if (ag.renderers[j] != null)
                        ag.renderers[j].cull = wantCull;
                }
                s_alphaGroups[i] = ag;
            }
        }
    }

    private static void TickAmbientParticleCulling()
    {
        if (s_gameplayCamTr == null)
        {
            if (s_gameplayCameraObj != null)
                s_gameplayCamTr = s_gameplayCameraObj.transform;
            else
                return;
        }
        Vector3 camPos = s_gameplayCamTr.position;
        float halfH = (s_gameplayCameraObj != null && s_gameplayCameraObj.orthographicSize > 1f) ? s_gameplayCameraObj.orthographicSize : 6.75f;
        float halfW = halfH * Mathf.Max(1.0f, ActiveTargetAspectValue());
        bool dense = (s_ambientCount > 100);
        float marginOff = dense ? 3.5f : 5.5f;
        float marginOn = dense ? 2.0f : 3.5f;
        float offX = halfW + marginOff;
        float offY = halfH + marginOff;
        float onX = halfW + marginOn;
        float onY = halfH + marginOn;

        for (int i = 0; i < s_ambientCount; i++)
        {
            var e = s_ambientEmitters[i];
            if (e.ps == null || e.tr == null) continue;
            if (!e.ps.gameObject.activeInHierarchy) continue;

            Vector3 p = e.tr.position;
            float dx = Mathf.Abs(p.x - camPos.x);
            float dy = Mathf.Abs(p.y - camPos.y);

            if (!e.culled)
            {
                if (dx > offX || dy > offY)
                {
                    e.ps.Pause(false);
                    if (e.psr != null) e.psr.enabled = false;
                    e.culled = true;
                    s_ambientEmitters[i] = e;
                }
            }
            else
            {
                if (dx <= onX && dy <= onY)
                {
                    if (e.psr != null) e.psr.enabled = true;
                    if (!e.ps.isPlaying) e.ps.Play(false);
                    e.culled = false;
                    s_ambientEmitters[i] = e;
                }
            }
        }

        for (int i = 0; i < s_decorCount; i++)
        {
            var d = s_decorCull[i];
            if (d.tr == null) continue;
            Vector3 p = d.tr.position;
            float dx = Mathf.Abs(p.x - camPos.x);
            float dy = Mathf.Abs(p.y - camPos.y);
            if (!d.culled)
            {
                if (dx > offX + 2f || dy > offY + 2f)
                {
                    if (d.rend != null) d.rend.enabled = false;
                    if (d.beh != null) d.beh.enabled = false;
                    d.culled = true;
                    s_decorCull[i] = d;
                }
            }
            else
            {
                if (dx <= onX + 1f && dy <= onY + 1f)
                {
                    if (d.rend != null) d.rend.enabled = true;
                    if (d.beh != null) d.beh.enabled = true;
                    d.culled = false;
                    s_decorCull[i] = d;
                }
            }
        }
    }

    private static bool IsProtectedAnimator(Animator a)
    {
        if (a == null) return true;
        var go = a.gameObject;
        string n = go.name;
        if (n == "Avatar" || n.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0 ||
            n.IndexOf("Cutscene", StringComparison.OrdinalIgnoreCase) >= 0 ||
            n.IndexOf("Curtain", StringComparison.OrdinalIgnoreCase) >= 0 ||
            n.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0 ||
            n.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        // Keep root/controller Animators that have no Renderer in self or children on AlwaysAnimate so triggers/doors never break.
        if (a.GetComponentInChildren<Renderer>(true) == null)
            return true;
        // Keep UI Canvas animators active so menus/HUD transitions always play cleanly.
        if (a.GetComponentInParent<Canvas>() != null)
            return true;
        return false;
    }

    private static bool IsProtectedEmitter(Transform tr)
    {
        Transform cur = tr;
        int depth = 0;
        while (cur != null && depth++ < 5)
        {
            string n = cur.name;
            if (n == "Avatar" || n.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Projection", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static void ApplySceneOptimizations(string sceneName, bool logSummary)
    {
        try
        {
            bool isMenu = IsMenuOrStartScene(sceneName);
            int animCulled = 0, animTotal = 0;
            int psTuned = 0, psCulledMode = 0, psTotal = 0;
            int tmTuned = 0, tmTotal = 0;
            int canvasFixed = 0, raycastersDisabled = 0, camsTuned = 0, musicPausedOpt = 0;
            bool blackCamDisabled = false;
            string camDiag = "";

            // 1. Cameras: disable HDR, MSAA, DynamicResolution, OcclusionCulling; skip redundant BlackCamera on full-rect gameplay.
            var cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Camera mainCam = null;
            Camera blackCam = null;
            for (int i = 0; i < cams.Length; i++)
            {
                var c = cams[i];
                if (c == null) continue;
                if (c.allowHDR) { c.allowHDR = false; camsTuned++; }
                if (c.allowMSAA) { c.allowMSAA = false; camsTuned++; }
                if (c.allowDynamicResolution) { c.allowDynamicResolution = false; }
                if (c.useOcclusionCulling) { c.useOcclusionCulling = false; }

                if (c.name.StartsWith("Camera_MainCamera", StringComparison.Ordinal))
                    mainCam = c;
                else if (c.name.StartsWith("BlackCamera", StringComparison.Ordinal))
                    blackCam = c;
                else if (c.name.StartsWith("Camera_Gameplay", StringComparison.Ordinal))
                {
                    s_gameplayCameraObj = c;
                    s_gameplayCamTr = c.transform;
                }
            }
            if (mainCam != null)
            {
                bool fullRect = (mainCam.rect.x <= 0.001f && mainCam.rect.y <= 0.001f &&
                                 mainCam.rect.width >= 0.999f && mainCam.rect.height >= 0.999f);
                if (fullRect && mainCam.clearFlags != CameraClearFlags.SolidColor)
                {
                    mainCam.clearFlags = CameraClearFlags.SolidColor;
                    mainCam.backgroundColor = Color.black;
                }
                if (blackCam != null)
                {
                    bool wantBlack = !fullRect;
                    if (blackCam.enabled != wantBlack)
                    {
                        blackCam.enabled = wantBlack;
                        if (!wantBlack) blackCamDisabled = true;
                    }
                }
                // Ensure MainCameraShader is disabled when CRT is off so OnRenderImage never allocates a 720x720 temporary RT.
                if (Environment.GetEnvironmentVariable("IRONMEAT_CRT") != "1")
                {
                    var mcs = mainCam.GetComponent("MainCameraShader") as Behaviour;
                    if (mcs != null && mcs.enabled)
                        mcs.enabled = false;
                }
            }
            if (logSummary)
            {
                for (int i = 0; i < cams.Length; i++)
                {
                    var c = cams[i];
                    if (c == null) continue;
                    camDiag += (camDiag.Length > 0 ? "," : "") + c.name + "(" + (c.enabled ? "on" : "off") + ":" + c.clearFlags + ":d" + c.depth + ":r" + c.rect.width.ToString("F2") + "x" + c.rect.height.ToString("F2") + ")";
                }
            }

            // 2. Canvases: disable pixelPerfect (costly per-vertex snap on every rebuild) & GraphicRaycaster (handheld has no mouse).
            var cvs = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cvs.Length; i++)
            {
                var cv = cvs[i];
                if (cv != null && cv.pixelPerfect)
                {
                    cv.pixelPerfect = false;
                    canvasFixed++;
                }
            }
            var raycasters = UnityEngine.Object.FindObjectsByType<GraphicRaycaster>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < raycasters.Length; i++)
            {
                var gr = raycasters[i];
                if (gr != null && gr.enabled)
                {
                    gr.enabled = false;
                    raycastersDisabled++;
                }
            }

            if (isMenu)
            {
                s_ambientEmitters = new AmbientEmitter[0];
                s_ambientCount = 0;
                s_decorCull = new DecorativeCullItem[0];
                s_decorCount = 0;
                s_alphaGroups = new AlphaGroupCull[0];
                s_alphaGroupCount = 0;
                s_musicPauses = new MonoBehaviour[0];
                if (logSummary)
                    Log("[IronMeatLocal] Opt(Menu) cams=" + camsTuned + " canvas=" + canvasFixed + " ray=" + raycastersDisabled);
                return;
            }

            // 3. Animators: CullCompletely on all off-screen renderable world/enemy/prop Animators (-8.66 ms/frame measured!).
            var anims = UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            animTotal = anims.Length;
            for (int i = 0; i < anims.Length; i++)
            {
                var a = anims[i];
                if (a == null || a.cullingMode == AnimatorCullingMode.CullCompletely) continue;
                if (!IsProtectedAnimator(a))
                {
                    a.cullingMode = AnimatorCullingMode.CullCompletely;
                    animCulled++;
                }
            }

            // 4. ParticleSystems: eliminate AlwaysSimulate (cull=3) + cap runaway 1000-particle ambient emitters + deduplicate stacked dense clusters + build spatial culler list!
            var pss = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            psTotal = pss.Length;
            bool densePsScene = (psTotal > 250);
            int maxLoopParticles = densePsScene ? 18 : 30;
            float maxLoopLife = densePsScene ? 2.5f : 3.5f;
            float maxLoopRate = densePsScene ? 7f : 10f;
            int psDeduped = 0;
            var parentLoopCounts = new Dictionary<int, int>(128);
            var ambientList = new List<AmbientEmitter>(128);
            for (int i = 0; i < pss.Length; i++)
            {
                var ps = pss[i];
                if (ps == null) continue;
                int id = ps.GetInstanceID();
                var main = ps.main;
                bool isLoop = main.loop;
                bool isProt = IsProtectedEmitter(ps.transform);

                // On dense scenes (City 449, Boss_Rush 533), deduplicate stacked decorative child emitters (keep first 1 per parent when >1 identical looping children share one parent).
                bool dedupOff = false;
                if (densePsScene && isLoop && !isProt && ps.transform.parent != null)
                {
                    string pName = ps.transform.parent.name;
                    bool isStackedDecor = (ps.name.StartsWith("Particle System", StringComparison.Ordinal) ||
                                           pName.StartsWith("Particles", StringComparison.Ordinal) ||
                                           pName.StartsWith("Houses_", StringComparison.Ordinal) ||
                                           pName == "Smoke" || pName == "Fire");
                    if (isStackedDecor)
                    {
                        int pid = ps.transform.parent.GetInstanceID();
                        int seen;
                        parentLoopCounts.TryGetValue(pid, out seen);
                        parentLoopCounts[pid] = seen + 1;
                        if (seen >= 1)
                        {
                            dedupOff = true;
                            psDeduped++;
                            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                            var psrOff = ps.GetComponent<ParticleSystemRenderer>();
                            if (psrOff != null) psrOff.enabled = false;
                        }
                    }
                }
                if (dedupOff)
                    continue;

                if (!s_tunedPsIds.Contains(id))
                {
                    s_tunedPsIds.Add(id);
                    // Switch AlwaysSimulate (3) to Pause (2) for looping ambient, Automatic (0) for bursts.
                    if (main.cullingMode == ParticleSystemCullingMode.AlwaysSimulate)
                    {
                        main.cullingMode = isLoop ? ParticleSystemCullingMode.Pause : ParticleSystemCullingMode.Automatic;
                        psCulledMode++;
                    }
                    if (isLoop)
                    {
                        if (main.maxParticles > maxLoopParticles)
                        {
                            main.maxParticles = maxLoopParticles;
                            psTuned++;
                        }
                        if (main.startLifetimeMultiplier > maxLoopLife)
                            main.startLifetimeMultiplier = maxLoopLife;
                        var em = ps.emission;
                        if (em.enabled && em.rateOverTimeMultiplier > maxLoopRate)
                            em.rateOverTimeMultiplier = Mathf.Max(densePsScene ? 4f : 6f, em.rateOverTimeMultiplier * 0.25f);
                    }
                    else
                    {
                        if (main.maxParticles > 64)
                        {
                            main.maxParticles = 64;
                            psTuned++;
                        }
                    }
                }

                if (isLoop && !isProt)
                {
                    var psr = ps.GetComponent<ParticleSystemRenderer>();
                    ambientList.Add(new AmbientEmitter
                    {
                        ps = ps,
                        psr = psr,
                        tr = ps.transform,
                        culled = (psr != null && !psr.enabled)
                    });
                }
            }
            s_ambientEmitters = ambientList.ToArray();
            s_ambientCount = s_ambientEmitters.Length;

            // 4a. Decorative background LineRenderers (e.g. 35 PVO anti-aircraft tracers in Level_City): spatially cull when off-screen!
            var lrs = UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var decorList = new List<DecorativeCullItem>(40);
            for (int i = 0; i < lrs.Length; i++)
            {
                var lr = lrs[i];
                if (lr == null) continue;
                if (lr.name.StartsWith("PVO", StringComparison.OrdinalIgnoreCase))
                {
                    Behaviour spawner = null;
                    var comps = lr.GetComponents<MonoBehaviour>();
                    for (int j = 0; j < comps.Length; j++)
                    {
                        if (comps[j] != null && comps[j].GetType().Name.IndexOf("PVO", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            spawner = comps[j];
                            break;
                        }
                    }
                    decorList.Add(new DecorativeCullItem { beh = spawner, rend = lr, tr = lr.transform, culled = !lr.enabled });
                }
            }
            s_decorCull = decorList.ToArray();
            s_decorCount = s_decorCull.Length;

            // 4b. Track UI CanvasGroups so alpha==0 cutscene/dialog overlays don't burn 2.6 ms GPU on 720x720 fb0!
            var cgs = UnityEngine.Object.FindObjectsByType<CanvasGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var agList = new List<AlphaGroupCull>(16);
            for (int i = 0; i < cgs.Length; i++)
            {
                var cg = cgs[i];
                if (cg == null) continue;
                var crs = cg.GetComponentsInChildren<CanvasRenderer>(true);
                if (crs != null && crs.Length > 0)
                    agList.Add(new AlphaGroupCull { group = cg, renderers = crs, culled = false });
            }
            s_alphaGroups = agList.ToArray();
            s_alphaGroupCount = s_alphaGroups.Length;

            s_nextCullTick = 0f;
            TickAmbientParticleCulling();
            TickAlphaGroupCulling();

            // 4c. TilemapRenderers: slice default 32x32 chunks into 8x8 chunks across all gameplay levels so frustum culling drops off-screen tiles!
            var tmrs = UnityEngine.Object.FindObjectsByType<TilemapRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            tmTotal = tmrs.Length;
            for (int i = 0; i < tmrs.Length; i++)
            {
                var tmr = tmrs[i];
                if (tmr == null) continue;
                var cs = tmr.chunkSize;
                if (cs.x > 8 || cs.y > 8)
                {
                    tmr.chunkSize = new Vector3Int(8, 8, 1);
                    tmTuned++;
                }
            }

            // 4d. Strip 3D lighting/shadow/probe/motion-vector state from all 2D Renderers (zero visual change in 2D pixel art).
            var allRends = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allRends.Length; i++)
            {
                var r = allRends[i];
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }

            // 5. MusicPause: disable 200-304 per-frame Update() pollers and invoke CheckPause() strictly on pause/unpause transitions!
            var allBeh = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var mpList = new List<MonoBehaviour>(128);
            for (int i = 0; i < allBeh.Length; i++)
            {
                var b = allBeh[i];
                if (b == null) continue;
                if (b.GetType().Name == "MusicPause")
                {
                    if (s_musicPauseCheckMethod == null)
                        s_musicPauseCheckMethod = b.GetType().GetMethod("CheckPause", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (s_musicPauseCheckMethod != null)
                    {
                        if (b.enabled)
                        {
                            b.enabled = false;
                            musicPausedOpt++;
                        }
                        mpList.Add(b);
                    }
                }
            }
            s_musicPauses = mpList.ToArray();
            s_lastPausedState = (Time.timeScale < 0.01f);

            if (logSummary)
            {
                Log("[IronMeatLocal] Opt(" + sceneName + ") animCull=" + animCulled + "/" + animTotal +
                    " tmChunk=" + tmTuned + "/" + tmTotal +
                    " psTuned=" + psTuned + " psDedup=" + psDeduped + " psCullMode=" + psCulledMode + "/" + psTotal +
                    " ambientTracked=" + s_ambientCount + " decor=" + s_decorCount + " alphaGrp=" + s_alphaGroupCount +
                    " musicPause=" + musicPausedOpt + "/" + s_musicPauses.Length +
                    " cams=" + camsTuned + " blackOff=" + blackCamDisabled + " canvas=" + canvasFixed + " ray=" + raycastersDisabled +
                    " camList=[" + camDiag + "]");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[IronMeatLocal] ApplySceneOptimizations: " + ex.Message);
        }
    }

    private static void EnsureLayoutMonitor()
    {
        if (s_layoutMonitorGo != null) return;
        s_layoutMonitorGo = new GameObject("IronMeatLayoutMonitor");
        UnityEngine.Object.DontDestroyOnLoad(s_layoutMonitorGo);
        s_layoutMonitor = s_layoutMonitorGo.AddComponent<IronMeatLayoutMonitor>();
    }

    private static bool IsMenuOrStartScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return true;
        return string.Equals(sceneName, "Start", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(sceneName, "Init", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(sceneName, "ApplicationBoot", StringComparison.OrdinalIgnoreCase) ||
               sceneName.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0 ||
               sceneName.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) >= 0 ||
               sceneName.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
               sceneName.IndexOf("Credits", StringComparison.OrdinalIgnoreCase) >= 0 ||
               sceneName.IndexOf("GameOver", StringComparison.OrdinalIgnoreCase) >= 0 ||
               sceneName.IndexOf("PointsCounter", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void ComputeGameplayRtSpec(bool isMenu, float targetAspect, out Vector2 ratio, out int mult, out FilterMode filterMode)
    {
        if (isMenu || targetAspect > 1.55f)
        {
            ratio = new Vector2(16f, 9f);
            mult = 24;
        }
        else if (targetAspect < 1.12f)
        {
            // 1:1 (720x720 R36Max) -> 240x240 exact 3x integer upscale
            ratio = new Vector2(10f, 10f);
            mult = 24;
        }
        else
        {
            // 4:3 (640x480 R36S) -> 320x240 exact 2x integer upscale
            ratio = new Vector2(4f, 3f);
            mult = 80;
        }
        if (!isMenu)
        {
            string multEnv = Environment.GetEnvironmentVariable("IRONMEAT_RT_MULT");
            int parsedMult;
            if (!string.IsNullOrEmpty(multEnv) && int.TryParse(multEnv, out parsedMult) && parsedMult >= 12 && parsedMult <= 160)
                mult = parsedMult;
        }
        string filt = Environment.GetEnvironmentVariable("IRONMEAT_RT_FILTER");
        filterMode = (filt == "bilinear") ? FilterMode.Bilinear : FilterMode.Point;
    }

    private static void ApplyLayoutFixups(string sceneName, bool logSummary)
    {
        try
        {
            if (QualitySettings.vSyncCount != 0)
                QualitySettings.vSyncCount = 0;

            float ta = ActiveTargetAspectValue();
            bool narrow = (ta < 1.72f);
            bool isMenu = IsMenuOrStartScene(sceneName);

            var scalers = UnityEngine.Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < scalers.Length; i++)
            {
                var cs = scalers[i];
                if (cs == null || cs.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) continue;
                if (cs.referenceResolution.x > cs.referenceResolution.y)
                {
                    if (narrow)
                    {
                        cs.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                        cs.matchWidthOrHeight = 0f;
                    }
                    else
                    {
                        cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                        cs.matchWidthOrHeight = 1f;
                    }
                }
            }

            var worldCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < worldCanvases.Length; i++)
            {
                var cv = worldCanvases[i];
                if (cv == null || cv.renderMode != RenderMode.WorldSpace) continue;
                var rtCanvas = cv.GetComponent<RectTransform>();
                if (rtCanvas == null) continue;
                if (cv.name.StartsWith("Canvas-GameplayHUD", StringComparison.Ordinal))
                {
                    Vector2 wantHudSize = narrow ? new Vector2(648f * ta, 648f) : new Vector2(1151.728f, 648f);
                    if (Vector2.SqrMagnitude(rtCanvas.sizeDelta - wantHudSize) > 0.25f)
                    {
                        rtCanvas.pivot = new Vector2(0.5f, 0.5f);
                        rtCanvas.sizeDelta = wantHudSize;
                    }
                    var fitterTr = rtCanvas.Find("[Canvas] CameraRectFitter");
                    var dlgTr = (fitterTr != null ? fitterTr.Find("DialogBackground") : null) ?? rtCanvas.Find("DialogBackground");
                    if (dlgTr != null)
                    {
                        float s = narrow ? Mathf.Clamp((648f * ta - 32f) / 1024f, 0.55f, 1f) : 1f;
                        Vector3 wantDlgScale = new Vector3(s, s, 1f);
                        if (Vector3.SqrMagnitude(dlgTr.localScale - wantDlgScale) > 0.0001f)
                            dlgTr.localScale = wantDlgScale;
                    }
                }
                else if (cv.name == "ThreatDetectedCanvas" || cv.name == "BossOverlayNamePanel" || cv.name == "BossDescription")
                {
                    float s = narrow ? (0.02f * (ta / (16f / 9f))) : 0.02f;
                    Vector3 wantBossScale = new Vector3(s, s, s);
                    if (Vector3.SqrMagnitude(rtCanvas.localScale - wantBossScale) > 0.000001f)
                        rtCanvas.localScale = wantBossScale;
                }
            }

            MeshRenderer quadMr = null;
            var mrs = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < mrs.Length; i++)
            {
                var mr = mrs[i];
                if (mr != null && mr.name.StartsWith("ProjectionQuad_Gameplay", StringComparison.Ordinal))
                {
                    quadMr = mr;
                    break;
                }
            }
            if (quadMr != null)
            {
                Vector3 desiredScale = (narrow && !isMenu)
                    ? new Vector3(20.25f * ta, 20.25f, 2.25f)
                    : new Vector3(36.0f, 20.25f, 2.25f);
                if (Vector3.SqrMagnitude(quadMr.transform.localScale - desiredScale) > 0.0001f)
                    quadMr.transform.localScale = desiredScale;
            }

            var cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                var c = cams[i];
                if (c != null && c.name.StartsWith("Camera_MainCamera", StringComparison.Ordinal))
                {
                    float desiredOrtho = (narrow && isMenu) ? (10.1f * (16f / 9f) / ta) : 10.1f;
                    if (Mathf.Abs(c.orthographicSize - desiredOrtho) > 0.01f)
                        c.orthographicSize = desiredOrtho;
                }
            }

            if (s_cachedGameplayCam == null)
            {
                var behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < behaviours.Length; i++)
                {
                    var b = behaviours[i];
                    if (b != null && b.GetType().Name == "GameplayCamera")
                    {
                        s_cachedGameplayCam = b;
                        break;
                    }
                }
            }
            if (s_cachedGameplayCam != null)
            {
                var b = s_cachedGameplayCam;
                var tp = b.GetType();
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var fAspect = tp.GetField("_aspectRatio", BF);
                var fMult = tp.GetField("_aspectRatioMultiplier", BF);
                var fRt = tp.GetField("_cameraRenderTexture", BF);
                var fCam = tp.GetField("_gameplayCamera", BF);
                var fRef = tp.GetField("_referenceSize", BF);
                var mResize = tp.GetMethod("ResizeRenderTexture", BF);
                if (fAspect != null && fMult != null && fRt != null && fCam != null && mResize != null)
                {
                    Vector2 wantRatio;
                    int wantMult;
                    FilterMode wantFilt;
                    ComputeGameplayRtSpec(isMenu, ta, out wantRatio, out wantMult, out wantFilt);
                    Vector2 curRatio = (Vector2)fAspect.GetValue(b);
                    int curMult = (int)fMult.GetValue(b);
                    RenderTexture rt = fRt.GetValue(b) as RenderTexture;
                    Camera gCam = fCam.GetValue(b) as Camera;
                    if (gCam != null)
                    {
                        s_gameplayCameraObj = gCam;
                        s_gameplayCamTr = gCam.transform;
                    }
                    float refSize = (fRef != null) ? (float)fRef.GetValue(b) : 6.75f;

                    float wantOrtho = refSize;
                    string orthoEnv = Environment.GetEnvironmentVariable("IRONMEAT_GAME_ORTHO");
                    float parsedOrtho;
                    if (!isMenu && !string.IsNullOrEmpty(orthoEnv) && float.TryParse(orthoEnv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsedOrtho) && parsedOrtho >= 5.0f && parsedOrtho <= 14.0f)
                        wantOrtho = parsedOrtho;

                    bool changed = (Vector2.SqrMagnitude(curRatio - wantRatio) > 0.001f) || (curMult != wantMult);
                    if (!isMenu && gCam != null && Mathf.Abs(gCam.orthographicSize - wantOrtho) > 0.01f && Mathf.Abs(gCam.orthographicSize - refSize) < 0.05f)
                        gCam.orthographicSize = wantOrtho;

                    bool atTargetOrtho = (gCam != null && Mathf.Abs(gCam.orthographicSize - wantOrtho) < 0.05f);
                    // Cap off-screen gameplay RT at 1x native handheld scale (240x240 on 1:1, 320x240 on 4:3) even on zoomed-out
                    // levels like Level_City (ortho=10.13) so Mali-G31 doesn't jump to 2.25x pixels (360x360 / 480x360).
                    bool allowZoomRt = (Environment.GetEnvironmentVariable("IRONMEAT_ZOOM_RT") == "1");
                    float orthoScale = (allowZoomRt && gCam != null && !atTargetOrtho && refSize > 0.01f) ? (gCam.orthographicSize / refSize) : 1f;
                    int wantW = (int)(wantRatio.x * orthoScale * wantMult);
                    int wantH = (int)(wantRatio.y * orthoScale * wantMult);
                    if (changed || (rt != null && (Mathf.Abs(rt.width - wantW) > 2 || Mathf.Abs(rt.height - wantH) > 2)))
                    {
                        fAspect.SetValue(b, wantRatio);
                        fMult.SetValue(b, wantMult);
                        if (gCam != null)
                        {
                            float curOrtho = gCam.orthographicSize;
                            mResize.Invoke(b, new object[] { allowZoomRt ? (atTargetOrtho ? refSize : curOrtho) : refSize, false });
                            gCam.orthographicSize = curOrtho;
                        }
                        rt = fRt.GetValue(b) as RenderTexture;
                    }
                    if (rt != null && rt.filterMode != wantFilt)
                        rt.filterMode = wantFilt;

                    if (logSummary || !string.Equals(s_lastFixScene, sceneName, StringComparison.Ordinal))
                    {
                        s_lastFixScene = sceneName ?? "";
                        Log("[IronMeatLocal] Layout scene=" + s_lastFixScene + " menu=" + isMenu + " ta=" + ta.ToString("F3") +
                            " ortho=" + (gCam != null ? gCam.orthographicSize.ToString("F2") : "null") +
                            " quad=" + (quadMr != null ? quadMr.transform.localScale.ToString() : "none") +
                            " rt=" + (rt != null ? (rt.width + "x" + rt.height + ":" + rt.filterMode) : "null"));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[IronMeatLocal] ApplyLayoutFixups: " + ex.Message);
        }
    }

    private static Vector2 TargetAspect()
    {
        string a = Environment.GetEnvironmentVariable("IRONMEAT_ASPECT");
        if (a == "16:9") return new Vector2(16f, 9f);
        if (a == "1:1") return new Vector2(1f, 1f);
        if (a == "4:3") return new Vector2(4f, 3f);
        if (Screen.width > 0 && Screen.height > 0)
            return new Vector2((float)Screen.width, (float)Screen.height);
        return new Vector2(4f, 3f);
    }

    public static void ConfigureRectUpdater(ref Vector2 targetAspectRatio)
    {
        targetAspectRatio = TargetAspect();
        if (!s_loggedRect)
        {
            s_loggedRect = true;
            Log("[IronMeatLocal] CameraRectUpdater targetAspectRatio=" + targetAspectRatio.x + "x" + targetAspectRatio.y + " screen=" + Screen.width + "x" + Screen.height);
        }
    }

    private static float ActiveTargetAspectValue()
    {
        Vector2 ta = TargetAspect();
        return (ta.y > 0f) ? (ta.x / ta.y) : (4f / 3f);
    }

    public static void ConfigureGameplayCamera(ref Vector2 aspectRatio, ref int aspectMultiplier, RenderTexture rt)
    {
        float ta = ActiveTargetAspectValue();
        bool isMenu = IsMenuOrStartScene(SceneManager.GetActiveScene().name);
        FilterMode filt;
        ComputeGameplayRtSpec(isMenu, ta, out aspectRatio, out aspectMultiplier, out filt);

        EnsureLayoutMonitor();
        if (!isMenu)
        {
            if (s_fixPassesRemaining < 2)
                s_fixPassesRemaining = 2;
            s_nextPeriodicFix = 0f;
        }
        if (rt != null)
            rt.filterMode = filt;
        if (!s_loggedCam)
        {
            s_loggedCam = true;
            Log("[IronMeatLocal] GameplayCamera aspect=" + aspectRatio.x + ":" + aspectRatio.y + " mult=" + aspectMultiplier + " filter=" + (rt != null ? rt.filterMode.ToString() : "null"));
        }
    }

    public static bool FilterVfxToggle(bool requested)
    {
        string crt = Environment.GetEnvironmentVariable("IRONMEAT_CRT");
        if (crt == "0") return false;
        if (crt == "1") return requested;
        return false;
    }

    public static void ApplyDefaultSettings(ref bool isVsyncActive, ref bool retroFilter)
    {
        isVsyncActive = false;
        retroFilter = false;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        try
        {
            EnsureLayoutMonitor();
            s_activeScene = scene.name ?? "";
            s_activeIsMenu = IsMenuOrStartScene(s_activeScene);
            s_cachedGameplayCam = null;
            s_gameplayCameraObj = null;
            s_gameplayCamTr = null;
            s_ambientEmitters = new AmbientEmitter[0];
            s_ambientCount = 0;
            s_musicPauses = new MonoBehaviour[0];
            s_tunedPsIds.Clear();
            s_fixPassesRemaining = 4;
            s_nextPeriodicFix = Time.unscaledTime + 0.35f;

            ApplyLayoutFixups(s_activeScene, ShouldEnableLogs());
            if (IsOptEnabled())
                ApplySceneOptimizations(s_activeScene, ShouldEnableLogs());
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[IronMeatLocal] OnSceneLoaded: " + ex.Message);
        }
    }
}
