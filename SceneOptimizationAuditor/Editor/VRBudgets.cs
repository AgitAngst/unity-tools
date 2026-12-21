using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    // Starting thresholds of one target GPU: only triangles and texture memory differ between GPUs.
    public sealed class GpuPreset
    {
        public string id;
        public string name;
        public int memoryGB;
        public int trisWarning;
        public int trisCritical;
        public int textureMemoryWarningMB;
        public int textureMemoryCriticalMB;
    }

    // A target headset: panels and refresh rates as the maker gives them, field of view of one eye.
    public sealed class HeadsetPreset
    {
        public string id;
        public string name;
        public int panelWidth;
        public int panelHeight;
        public int[] rates;
        public int defaultRate;
        // Vertical, degrees; aspect — width / height of one eye.
        public float fieldOfView;
        public float aspect;
        public bool wireless;
    }

    // Thresholds of the audit. Defaults are starting values for the target headset (HTC Vive Pro 2 Wireless) on the target
    // GPU (RTX 2070 unless the project picks another); projects override them in ProjectSettings/SceneOptimizationAuditor.json.
    [Serializable]
    public sealed class VRBudgets
    {
        // Texture memory takes the share of GPU memory the old GTX 1070 defaults took (19 % / 25 % of 8 GB),
        // triangles follow the GPU speed against the GTX 1070 (2 / 4 million). Owner, 24.10.2026.
        public static readonly GpuPreset[] Gpus =
        {
            new GpuPreset { id = "RTX2060", name = "RTX 2060", memoryGB = 6, trisWarning = 2500000, trisCritical = 5000000, textureMemoryWarningMB = 1152, textureMemoryCriticalMB = 1536 },
            new GpuPreset { id = "RTX2070", name = "RTX 2070", memoryGB = 8, trisWarning = 3000000, trisCritical = 6000000, textureMemoryWarningMB = 1536, textureMemoryCriticalMB = 2048 },
            new GpuPreset { id = "RTX2080", name = "RTX 2080", memoryGB = 8, trisWarning = 3500000, trisCritical = 7000000, textureMemoryWarningMB = 1536, textureMemoryCriticalMB = 2048 },
            new GpuPreset { id = "RTX3060", name = "RTX 3060", memoryGB = 12, trisWarning = 3000000, trisCritical = 6000000, textureMemoryWarningMB = 2304, textureMemoryCriticalMB = 3072 },
            // About as fast as an RTX 2080 (owner, 27.10.2026: "add 2070 and 4060, 2070 by default").
            new GpuPreset { id = "RTX4060", name = "RTX 4060", memoryGB = 8, trisWarning = 3500000, trisCritical = 7000000, textureMemoryWarningMB = 1536, textureMemoryCriticalMB = 2048 },
        };
        public const string DefaultGpu = "RTX2070";

        // Owner, 27.10.2026: "the project has a Vive Pro 2 Wireless; add a choice and settings of the headset".
        public static readonly HeadsetPreset[] Headsets =
        {
            new HeadsetPreset { id = "VivePro", name = "HTC Vive Pro", panelWidth = 1440, panelHeight = 1600, rates = new[] { 90 }, defaultRate = 90, fieldOfView = 110f, aspect = 0.9f },
            new HeadsetPreset { id = "VivePro2", name = "HTC Vive Pro 2", panelWidth = 2448, panelHeight = 2448, rates = new[] { 90, 120 }, defaultRate = 90, fieldOfView = 116f, aspect = 1f },
            // The wireless adapter carries 90 Hz.
            new HeadsetPreset { id = "VivePro2Wireless", name = "HTC Vive Pro 2 Wireless", panelWidth = 2448, panelHeight = 2448, rates = new[] { 90 }, defaultRate = 90, fieldOfView = 116f, aspect = 1f, wireless = true },
            new HeadsetPreset { id = "Index", name = "Valve Index", panelWidth = 1440, panelHeight = 1600, rates = new[] { 80, 90, 120, 144 }, defaultRate = 90, fieldOfView = 110f, aspect = 0.9f },
        };
        public const string DefaultHeadset = "VivePro2Wireless";
        // A budget file from before headsets could be picked: the Vive Pro the audit was made for.
        public const string LegacyHeadset = "VivePro";
        // SteamVR at 100 % renders about 1.4 times the panel on each side, for the distortion of the lenses; the percent
        // scales the area.
        public const float RenderSupersample = 1.4f;
        public const int RenderScaleMin = 20;
        public const int RenderScaleMax = 500;
        // The transparent share was set for the Vive Pro at 90 Hz and 100 %; other headsets divide it by their pixel rate.
        public const int TransparentWarningBase = 100;
        public const int TransparentCriticalBase = 200;
        // Terrain (the owner asked for the check, 27.10.2026; the numbers are proposals of the session, not his).
        public const long TerrainDetailsWarning = 100000;
        public const long TerrainDetailsCritical = 300000;
        public const float TerrainDetailDistanceInfo = 60f;
        public const float TerrainPixelErrorInfo = 5f;

        // Id of the target GPU; empty in a budget file saved before GPUs could be picked.
        public string targetGpu = DefaultGpu;
        // Target headset, its refresh rate and the SteamVR render resolution in percent.
        public string targetHeadset = DefaultHeadset;
        public int refreshRate = 90;
        public int renderScale = 100;
        public int drawCallsWarning = 1000;
        public int drawCallsCritical = 2000;
        public int sceneTrisWarning = 3000000;
        public int sceneTrisCritical = 6000000;
        public int objectTrisWarning = 10000;
        public int objectTrisCritical = 25000;
        public int textureMemoryWarningMB = 1536;
        public int textureMemoryCriticalMB = 2048;
        public int textureSizeWarning = 2048;
        public int textureSizeCritical = 4096;
        public int shadowLightsWarning = 1;
        public int shadowLightsCritical = 2;
        public int animatorsWarning = 20;
        public int skinnedTrisWarning = 15000;
        public int audioSourcesWarning = 32;
        public int colliderTrisInfo = 5000;
        public float frameTimeWarningMs = 10f;
        public float frameTimeCriticalMs = 11.1f;
        // Share of the screen under transparent objects in one view, percent; above 100 means layers of overdraw.
        // The values of the default headset (Vive Pro 2 Wireless, 90 Hz, 100 %), as ApplyHeadset gives them.
        public int transparentWarningPercent = 38;
        public int transparentCriticalPercent = 77;
        // Memory of the lightmaps of the loaded scenes: color, direction and shadowmask textures.
        public int lightmapMemoryWarningMB = 128;
        public int lightmapMemoryCriticalMB = 256;
        [NonSerialized] public bool loadBroken;
        [NonSerialized] public string brokenBackup = "";
        [NonSerialized] public List<string> loadCorrections = new List<string>();
        [NonSerialized] public bool editsUnsaved;

        public static GpuPreset FindGpu(string id)
        {
            foreach (var gpu in Gpus) if (gpu.id == id) return gpu;
            return null;
        }

        public GpuPreset Gpu { get { return FindGpu(targetGpu); } }

        // Thresholds edited by hand, or a file saved before GPUs could be picked.
        public bool IsCustom
        {
            get
            {
                var gpu = Gpu;
                return gpu == null || sceneTrisWarning != gpu.trisWarning || sceneTrisCritical != gpu.trisCritical ||
                       textureMemoryWarningMB != gpu.textureMemoryWarningMB || textureMemoryCriticalMB != gpu.textureMemoryCriticalMB;
            }
        }

        // Id written to reports: the GPU, or "Custom" when the thresholds differ from its set.
        public string GpuReportName { get { return IsCustom ? "Custom" : targetGpu; } }

        public void ApplyGpu(string id)
        {
            var gpu = FindGpu(id);
            if (gpu == null) return;
            targetGpu = gpu.id;
            sceneTrisWarning = gpu.trisWarning;
            sceneTrisCritical = gpu.trisCritical;
            textureMemoryWarningMB = gpu.textureMemoryWarningMB;
            textureMemoryCriticalMB = gpu.textureMemoryCriticalMB;
        }

        // The other thresholds back to defaults, triangles and texture memory to the set of the target GPU.
        public static VRBudgets DefaultsFor(string id)
        {
            var budgets = new VRBudgets();
            budgets.ApplyGpu(FindGpu(id) != null ? id : DefaultGpu);
            return budgets;
        }

        // Defaults for the GPU, keeping the headset, its rate and percent.
        public static VRBudgets DefaultsFor(string gpu, string headset, int rate, int scale)
        {
            var budgets = DefaultsFor(gpu);
            budgets.ApplyHeadset(headset, rate, scale);
            return budgets;
        }

        public static HeadsetPreset FindHeadset(string id)
        {
            foreach (var h in Headsets) if (h.id == id) return h;
            return null;
        }

        public HeadsetPreset Headset { get { return FindHeadset(targetHeadset) ?? FindHeadset(LegacyHeadset); } }

        // Render target of one eye at the SteamVR percent.
        public int RenderWidth { get { return RenderSide(Headset.panelWidth, renderScale); } }
        public int RenderHeight { get { return RenderSide(Headset.panelHeight, renderScale); } }

        static int RenderSide(int panel, int scale)
        {
            return (int)Math.Round(panel * RenderSupersample * Math.Sqrt(scale / 100.0));
        }

        // Pixels of both eyes a second against the Vive Pro at 90 Hz and 100 %.
        public double PixelFactor
        {
            get
            {
                var reference = FindHeadset(LegacyHeadset);
                double baseRate = (double)RenderSide(reference.panelWidth, 100) * RenderSide(reference.panelHeight, 100) * reference.defaultRate;
                return (double)RenderWidth * RenderHeight * refreshRate / baseRate;
            }
        }

        public static float FrameCriticalFor(int rate) { return Round1(1000.0 / rate); }
        public static float FrameWarningFor(int rate) { return Round1(1000.0 / rate * 0.9); }

        static float Round1(double v) { return (float)Math.Round(v, 1, MidpointRounding.AwayFromZero); }

        // FPS of the profiler: green from one below the rate, yellow from 89 % of it (89 and 80 at 90 Hz).
        public int FpsWarning { get { return refreshRate - 1; } }
        public int FpsCritical { get { return (int)Math.Round(refreshRate * 0.89); } }

        // Fills the frame time and the transparent share for the headset; a rate it has not goes to its default.
        public void ApplyHeadset(string id, int rate, int scale)
        {
            var h = FindHeadset(id);
            if (h == null) return;
            targetHeadset = h.id;
            refreshRate = Array.IndexOf(h.rates, rate) >= 0 ? rate : h.defaultRate;
            renderScale = Math.Max(RenderScaleMin, Math.Min(RenderScaleMax, scale));
            frameTimeWarningMs = FrameWarningFor(refreshRate);
            frameTimeCriticalMs = FrameCriticalFor(refreshRate);
            transparentWarningPercent = TransparentFor(TransparentWarningBase);
            transparentCriticalPercent = TransparentFor(TransparentCriticalBase);
        }

        int TransparentFor(int baseValue)
        {
            return Math.Max(1, (int)Math.Round(baseValue / PixelFactor));
        }

        // Frame time or transparent share edited by hand.
        public bool HeadsetCustom
        {
            get
            {
                return Math.Abs(frameTimeWarningMs - FrameWarningFor(refreshRate)) > 0.01f || Math.Abs(frameTimeCriticalMs - FrameCriticalFor(refreshRate)) > 0.01f ||
                       transparentWarningPercent != TransparentFor(TransparentWarningBase) || transparentCriticalPercent != TransparentFor(TransparentCriticalBase);
            }
        }

        // Fixed limits, kept here so every number of the audit lives in one place.
        // Frames a second when the headset is not known (a tour plan without one); the thresholds follow the headset rate.
        public const int TargetFps = 90;
        public const int MultiMaterialWarning = 4;
        public const int InstancingMinInstances = 3;
        public const int MaxBonesPerVertex = 4;
        public const float DecompressOnLoadMaxSeconds = 10f;
        public const float StreamingFromSeconds = 60f;
        public const long PcmMaxBytes = 1024 * 1024;
        public const float PreloadMaxSeconds = 30f;
        public const int PriorityZeroMax = 5;
        // 20–40 m is enough in VR (owner, 27.10.2026: thresholds by the advice for RTX 2070).
        public const float ShadowDistanceInfo = 40f;
        public const int SolverIterationsInfo = 6;
        public const float FixedStepTolerance = 0.0002f;
        public const float FarClipInfo = 1000f;
        // Unity clamps the near plane to 0.01, so the check looks at values close to that minimum (owner, 22.10.2026).
        public const float NearClipInfo = 0.05f;
        public const int OcclusionStaticRenderers = 100;
        public const float LightmapUvTolerance = 0.001f;
        public const int LightmapUvOverlapGrid = 256;
        public const float LightmapUvOverlapMinShare = 0.01f;
        public const int HierarchyDepthInfo = 10;
        // 3D assets.
        public const int SplitMeshMinTris = 500;
        public const float SplitVerticesPerTriangle = 1.5f;
        public const float DegenerateShareInfo = 0.01f;
        public const float PivotFarMinMeters = 1f;
        public const float PivotFarExtents = 3f;
        public const float ExtremeScaleMax = 50f;
        public const float ExtremeScaleMin = 0.02f;
        public const float DenseSmallMaxMeters = 0.3f;
        public const int DenseSmallMinTris = 2000;
        public const float WeakLodShare = 0.7f;
        public const float LateLodTransition = 0.15f;
        public const int DensityHighMinSide = 1024;
        public const float DensityHighPxPerMeter = 4096f;
        public const float DensityLowMinMeters = 4f;
        public const float DensityLowPxPerMeter = 64f;
        public const float LargeFlatMinMeters = 4f;
        public const float LargeFlatThinShare = 0.1f;
        public const int AnisoLevelFix = 4;
        public const int StreamingMinSide = 2048;
        public const long AlphaScanMaxBytes = 16 * 1024 * 1024;
        public const int TransparentQueue = 2501;
        public const float TransparentLargeMeters = 2f;
        // MSAA: off is a warning, 2x is the usual setting, 4x when the frame has headroom, 8x costs more than a higher
        // render resolution would (owner, 27.10.2026).
        public const int MinAntiAliasing = 2;
        public const int MaxAntiAliasing = 4;
        // Viewpoints: one view frustum for both eyes (its field of view is the headset's), placement grid and limits.
        public const float ViewNear = 0.05f;
        public const float ViewFar = 1000f;
        public const int ViewDirections = 8;
        public const float EyeHeight = 1.7f;
        public const float GridStep = 4f;
        public const float GridStepMin = 1f;
        public const float GridStepMax = 20f;
        public const int MaxViewpoints = 500;
        public const float GridStepGrowth = 1.25f;
        public const float RayMaxSlope = 45f;
        public const int HeavyTop = 10;
        // Marks of "What is heavy here".
        public const float FarLod0ScreenShare = 0.05f;
        public const int FarLod0MinTris = 2000;
        public const float SmallShadowMeters = 0.3f;
        public const float LargeTransparentShare = 0.25f;
        // Lighting tab: a lightmapped object smaller than this is cheaper and seamless on light probes.
        public const float SmallLightmapMeters = 0.5f;
        public const float LightmapShareWarning = 0.2f;
        // A realtime point or spot light reaching more renderers than this costs a pass on each of them.
        public const int WideLightRenderers = 50;
        // The probe area is the box of all probes grown by this much on every side.
        public const float ProbeAreaMargin = 1f;
        // Particles: alive at once per system and in the scene, and the size of a large transparent particle.
        public const int ParticlesWarning = 1000;
        public const int ParticlesCritical = 5000;
        public const int ParticlesTotalWarning = 20000;
        public const float LargeParticleMeters = 1f;
        public const int LargeParticleMinCount = 20;
        // Reflection probes: face resolution, memory of all probes, a room-sized probe and the overlap of a duplicate.
        public const int ReflectionResolutionWarning = 256;
        public const int ReflectionResolutionCritical = 1024;
        public const int ReflectionMemoryWarningMB = 64;
        public const float RoomProbeMeters = 30f;
        public const float ReflectionDuplicateShare = 0.8f;
        // Gains: a texture denser than needed comes down to this many pixels per metre of its smallest object; a clip
        // compressed in memory takes about this part of its PCM; compressed lightmaps this part of uncompressed ones;
        // a LOD level this part of the mesh.
        public const float DensityGainPxPerMeter = 1024f;
        public const double CompressedAudioShare = 0.15;
        public const double CompressedLightmapShare = 0.25;
        public const double LodTrisShare = 0.5;
        // A shader of the project with more variants than this builds and loads slowly.
        public const int ShaderVariantsInfo = 512;

        public const string FileName = "SceneOptimizationAuditor.json";

        public static string FilePath
        {
            get
            {
                var projectRoot = Path.GetDirectoryName(Application.dataPath);
                return Path.Combine(Path.Combine(projectRoot, "ProjectSettings"), FileName);
            }
        }

        public static bool FileExists { get { return File.Exists(FilePath); } }

        // Thresholds from a hand-edited file must not be zero/negative or critical below warning,
        // and the render scale must stay in its range; every correction is named for the window (3.3.0).
        public List<string> Validate()
        {
            var notes = new List<string>();
            FixPair(ref drawCallsWarning, ref drawCallsCritical, "drawCalls", notes);
            FixPair(ref sceneTrisWarning, ref sceneTrisCritical, "sceneTris", notes);
            FixPair(ref objectTrisWarning, ref objectTrisCritical, "objectTris", notes);
            FixPair(ref textureMemoryWarningMB, ref textureMemoryCriticalMB, "textureMemory", notes);
            FixPair(ref textureSizeWarning, ref textureSizeCritical, "textureSize", notes);
            FixPair(ref shadowLightsWarning, ref shadowLightsCritical, "shadowLights", notes);
            FixPair(ref frameTimeWarningMs, ref frameTimeCriticalMs, "frameTime", notes);
            FixPair(ref transparentWarningPercent, ref transparentCriticalPercent, "transparent", notes);
            FixPair(ref lightmapMemoryWarningMB, ref lightmapMemoryCriticalMB, "lightmapMemory", notes);
            FixSingle(ref animatorsWarning, "animators", notes);
            FixSingle(ref skinnedTrisWarning, "skinnedTris", notes);
            FixSingle(ref audioSourcesWarning, "audioSources", notes);
            FixSingle(ref colliderTrisInfo, "colliderTris", notes);
            if (renderScale < RenderScaleMin || renderScale > RenderScaleMax)
            {
                renderScale = Math.Max(RenderScaleMin, Math.Min(RenderScaleMax, renderScale));
                notes.Add("renderScale");
            }
            return notes;
        }

        static void FixPair(ref int warning, ref int critical, string name, List<string> notes)
        {
            bool bad = false;
            if (warning <= 0) { warning = 1; bad = true; }
            if (critical < warning) { critical = warning; bad = true; }
            if (bad) notes.Add(name);
        }
        static void FixPair(ref float warning, ref float critical, string name, List<string> notes)
        {
            bool bad = false;
            if (warning <= 0f) { warning = 0.1f; bad = true; }
            if (critical < warning) { critical = warning; bad = true; }
            if (bad) notes.Add(name);
        }
        static void FixSingle(ref int value, string name, List<string> notes)
        {
            if (value <= 0) { value = 1; notes.Add(name); }
        }

        public static VRBudgets Load()
        {
            var budgets = new VRBudgets();
            if (!File.Exists(FilePath)) return budgets;
            try
            {
                var json = File.ReadAllText(FilePath);
                // A file from before headsets could be picked was made for the Vive Pro at 90 Hz: what it lacks is the Vive Pro's.
                if (json.IndexOf("\"targetHeadset\"", StringComparison.Ordinal) < 0) budgets.ApplyHeadset(LegacyHeadset, 90, 100);
                JsonUtility.FromJsonOverwrite(json, budgets);
                // A file from before GPUs could be picked keeps its thresholds as custom ones.
                if (json.IndexOf("\"targetGpu\"", StringComparison.Ordinal) < 0) budgets.targetGpu = "";
            }
            catch (Exception e)
            {
                budgets.loadBroken = true;
                Debug.LogWarning("[SceneAudit] Could not read budgets from " + FilePath + ": " + e.Message);
            }
            budgets.loadCorrections = budgets.Validate();
            if (budgets.loadCorrections.Count > 0)
                Debug.LogWarning("[SceneAudit] Budgets corrected on load: " + string.Join(", ", budgets.loadCorrections.ToArray()));
            return budgets;
        }

        public bool Save()
        {
            var backup = StateFile.BackupBroken(FilePath, ref loadBroken);
            if (backup == null) return false;
            if (backup.Length > 0) brokenBackup = backup;
            loadCorrections = Validate();
            if (StateFile.WriteAtomic(FilePath, JsonUtility.ToJson(this, true)))
            {
                editsUnsaved = false;
                loadCorrections.Clear();
                Debug.Log("[SceneAudit] Budgets saved to " + FilePath);
                return true;
            }
            return false;
        }
    }
}
