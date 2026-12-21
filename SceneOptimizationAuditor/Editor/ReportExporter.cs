using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    // Writes the audit result as JSON or CSV, from the window or from the command line.
    public static class ReportExporter
    {
        [Serializable]
        public sealed class XrDto
        {
            public string system;
            public string loader;
            public string stereoMode;
        }

        [Serializable]
        public sealed class SummaryDto
        {
            public int critical;
            public int warning;
            public int info;
            public int accepted;
            // What fixing every problem that is not acceptable would free (rough sums).
            public double gainMB;
            public long gainDrawCalls;
            public long gainTris;
        }

        // Triangles and draw calls per frame at the worst viewpoints (2.8.0).
        [Serializable]
        public sealed class FrameDto
        {
            public int viewpoints;
            public long tris;
            public string trisViewpoint = "";
            public int drawCalls;
            public string drawCallsViewpoint = "";
            // Viewpoints left out of these maxima for being outside the active zone (fixes F9).
            public int excludedZone;
            public bool reusedEstimate;
        }

        [Serializable]
        public sealed class BudgetsDto
        {
            public bool isEstimate = true;
            public long totalTris;
            public int trisLimit;
            public long estimatedDrawCalls;
            public int drawCallLimit;
            public double textureMemoryMB;
            public int textureMemoryLimitMB;
        }

        [Serializable]
        public sealed class IssueDto
        {
            public string checkId;
            public string category;
            public string severity;
            public string scene;
            public string scenePath;
            public string objectPath;
            public string assetPath;
            public string message;
            public string suggestion;
            public bool autoFixable;
            public bool accepted;
            public double gainMB;
            public long gainDrawCalls;
            public long gainTris;
            public bool gainApprox;
        }

        // One scene of a check of several scenes; budgets are -1 for scenes checked together with other open scenes.
        [Serializable]
        public sealed class SceneDto
        {
            public string path;
            public int critical;
            public int warning;
            public int info;
            public long tris;
            public long drawCalls;
            public double textureMB;
        }

        [Serializable]
        public sealed class ViewpointDto
        {
            public string name;
            public string kind;
            public float x;
            public float y;
            public float z;
            public float worstYaw;
            public float worstPitch;
            public long tris;
            public int drawCalls;
            public float transparentPercent;
            // Separate maxima over all directions (3.1.0).
            public long maxTris;
            public int maxDrawCalls;
            public float maxTransparentPercent;
            public bool overBudget;
            public bool outsideZone;
            // This viewpoint was covered by a partial (selected-only) estimate (fixes F6).
            public bool partial;
            // Diagnostics of the worst direction; the object stays empty and hasDiagnostics false without them.
            public bool hasDiagnostics;
            public DiagnosticsDto diagnostics = new DiagnosticsDto();
            public bool hasPrevious;
            public PreviousDto previous = new PreviousDto();
        }

        [Serializable]
        public sealed class DiagnosticsDto
        {
            public int counted;
            public int excludedFrustum;
            public int excludedLod;
            public int excludedLayer;
            public int excludedWalls;
            public int excludedInactive;
            public bool wallsApprox;
        }

        [Serializable]
        public sealed class PreviousDto
        {
            public float yaw;
            public float pitch;
            public long tris;
            public int drawCalls;
            public float transparentPercent;
        }

        [Serializable]
        public sealed class ViewpointsDto
        {
            public string estimatedAt = "";
            public string toolVersion = "";
            public bool wallsCounted;
            // Estimate provenance (3.1.0): which model produced these numbers.
            public string headset = "";
            public float fieldOfView;
            public string camera = "";
            public string fallbackWarning = "";
            public string qualityLevel = "";
            public string scenes = "";
            // The last partial estimate, when there was one (fixes F6): the global fields above still
            // describe the last full estimate, these describe the selected-only one.
            public bool hasPartial;
            public string partialAt = "";
            public int partialCount;
            public bool partialWallsCounted;
            public int trisLimit;
            public int drawCallLimit;
            public int transparentLimitPercent;
            public ViewpointDto[] points = new ViewpointDto[0];
        }

        // Worst direction of a viewpoint measured in Play Mode. Times in milliseconds; GPU and dropped frames -1 when unknown.
        [Serializable]
        public sealed class TourPointDto
        {
            public string name;
            public float worstYaw;
            public float frameMs;
            public float peakFrameMs;
            public float cpuMs;
            public float gpuMs;
            public int dropped;
            public int drawCalls;
            public int batches;
            public int setPassCalls;
            public long tris;
            public bool slow;
            public bool movedByGame;
        }

        [Serializable]
        public sealed class TourDto
        {
            public string time = "";
            public string toolVersion = "";
            public bool interrupted;
            public bool headset;
            // Dropped frames are unverified until a real headset confirms the counter semantics (3.1.0);
            // droppedAvailable is false when no XR reading exists at all (3.1.1) — points then carry -1, not 0.
            public bool droppedAvailable;
            public bool droppedUnverified;
            public int frames;
            public int warmup;
            public int directions;
            public string mover = "";
            public float frameTimeLimitMs;
            public TourPointDto[] points = new TourPointDto[0];
        }

        // Lightmaps, the objects in them and the light probes of the audited scenes.
        [Serializable]
        public sealed class LightingDto
        {
            public int lightmaps;
            public double lightmapMB;
            public int lightmapLimitMB;
            public bool directional;
            public bool compressed;
            public int objectsInLightmaps;
            public int withoutLightmap;
            public int probes;
            public int probeGroups;
            public int outsideProbes;
            public int reflectionProbes;
            public double reflectionMB;
            public int outsideReflection;
        }

        // One of the sources with the most triangles (Heaviest tab).
        [Serializable]
        public sealed class HeavyDto
        {
            public string name;
            public string kind;
            public string assetPath;
            public int copies;
            public long tris;
            public int drawCalls;
            public double textureMB;
        }

        // One applied (or proposed) optimization of the session (3.2.0); realized -1 = not measured.
        [Serializable]
        public sealed class OptimizationOpDto
        {
            public string id;
            public string kind;
            public bool applied;
            public bool prepOnly;
            public double gainMB;
            public long gainDrawCalls;
            public long gainTris;
            public bool gainApprox;
            public double realizedMB = -1;
            public long realizedDrawCalls = -1;
            public long realizedTris = -1;
        }

        [Serializable]
        public sealed class OptimizationMaximaDto
        {
            // tris/drawCalls are always the SCENE totals; frame maxima live in frameTris/frameDrawCalls.
            // A before/after pair therefore never mixes families even when hasFrame differs (7.3 follow-up).
            public long tris;
            public long drawCalls;
            public double textureMB;
            public bool hasFrame;
            public long frameTris;
            public int frameDrawCalls;
            public long sceneTris;
            public long sceneDrawCalls;
        }

        [Serializable]
        public sealed class OptimizationDto
        {
            public string copyPath = "";
            public string profile = "";
            public bool failed;
            public string error = "";
            public string occlusionProbe = "";
            public OptimizationMaximaDto before = new OptimizationMaximaDto();
            public OptimizationMaximaDto after = new OptimizationMaximaDto();
            public OptimizationOpDto[] operations = new OptimizationOpDto[0];
        }

        [Serializable]
        public sealed class ReportDto
        {
            public string[] scenes;
            public string timestamp;
            public string toolVersion = ToolVersion.Full;
            // Filled from the target headset by ToJson.
            public string platform = "PC VR - HTC Vive Pro";
            public int targetFPS = VRBudgets.TargetFps;
            // Id of the target headset, its refresh rate and the SteamVR render resolution in percent.
            public string headset;
            public int refreshRate;
            public int renderScale;
            // Id of the target GPU, or "Custom" when the thresholds differ from its set.
            public string targetGpu;
            public XrDto xr;
            public string qualityLevel;
            public SummaryDto summary;
            public BudgetsDto sceneBudgets;
            public bool hasFrame;
            public FrameDto frame;
            public bool hasProfilerSnapshot;
            public ProfilerSnapshot profilerSnapshot;
            public bool hasViewpoints;
            public ViewpointsDto viewpoints;
            public bool hasViewpointTour;
            public TourDto viewpointTour;
            public bool hasLighting;
            public LightingDto lighting;
            public HeavyDto[] heavy;
            // What was checked: loaded, selection, buildScenes, scenes or folder; the folder; every scene of a check of
            // several scenes (sceneBudgets then hold the worst scene).
            public string scope;
            public string folder;
            // Optimization session (3.2.0): present only with a session; stripped from the text otherwise.
            public bool hasOptimization;
            public OptimizationDto optimization;
            public SceneDto[] sceneDetails;
            public IssueDto[] issues;
        }

        public static void Save(AuditResult result, string path, AutoOptimizeSession session = null)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            string text;
            if (ext == ".csv") text = ToCsv(result);
            else
            {
                var set = ViewpointSet.Load(result.scenePaths);
                try { text = ToJson(result, ProfilerCapture.LoadLast(result.activeScenePath), set, session); }
                finally { UnityEngine.Object.DestroyImmediate(set); }
            }
            File.WriteAllText(path, text, new UTF8Encoding(ext == ".csv"));
            Debug.Log("[SceneAudit] Scene audit report saved: " + path);
        }

        // The last viewpoint estimate and tour of the audited scenes go into the report when there are any.
        public static string ToJson(AuditResult result, ProfilerSnapshot snapshot)
        {
            var set = ViewpointSet.Load(result.scenePaths);
            try
            {
                return ToJson(result, snapshot, set, null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(set);
            }
        }

        public static string ToJson(AuditResult result, ProfilerSnapshot snapshot, ViewpointSet viewpoints)
        {
            return ToJson(result, snapshot, viewpoints, null);
        }

        public static string ToJson(AuditResult result, ProfilerSnapshot snapshot, ViewpointSet viewpoints, AutoOptimizeSession session)
        {
            var report = new ReportDto
            {
                scenes = result.sceneNames,
                timestamp = result.time.ToString("o", CultureInfo.InvariantCulture),
                targetGpu = result.budgets.GpuReportName,
                platform = "PC VR - " + result.budgets.Headset.name,
                targetFPS = result.budgets.refreshRate,
                headset = result.budgets.Headset.id,
                refreshRate = result.budgets.refreshRate,
                renderScale = result.budgets.renderScale,
                xr = new XrDto
                {
                    system = result.xr.SystemName,
                    loader = result.xr.DeviceName,
                    stereoMode = result.xr.stereoMode.ToString()
                },
                qualityLevel = result.quality.name,
                summary = new SummaryDto
                {
                    critical = result.Count(Severity.Critical),
                    warning = result.Count(Severity.Warning),
                    info = result.Count(Severity.Info),
                    accepted = result.AcceptedCount,
                    gainMB = Math.Round(FixGain.Sum(result.issues).mb, 1),
                    gainDrawCalls = FixGain.Sum(result.issues).drawCalls,
                    gainTris = FixGain.Sum(result.issues).tris
                },
                sceneBudgets = new BudgetsDto
                {
                    totalTris = result.sceneTris,
                    trisLimit = result.budgets.sceneTrisWarning,
                    estimatedDrawCalls = result.drawCallEstimate,
                    drawCallLimit = result.budgets.drawCallsWarning,
                    textureMemoryMB = Math.Round(result.textureMemoryMB, 1),
                    textureMemoryLimitMB = result.budgets.textureMemoryWarningMB
                },
                // JsonUtility cannot write null for a nested class, hence the flag.
                hasFrame = result.frame != null,
                frame = result.frame != null
                    ? new FrameDto { viewpoints = result.frame.points, tris = result.frame.tris, trisViewpoint = result.frame.trisPoint,
                                     drawCalls = result.frame.drawCalls, drawCallsViewpoint = result.frame.drawCallsPoint,
                                     excludedZone = result.frame.excludedZone, reusedEstimate = result.frame.reused }
                    : new FrameDto(),
                hasProfilerSnapshot = snapshot != null,
                profilerSnapshot = snapshot ?? new ProfilerSnapshot(),
                hasViewpoints = viewpoints != null && viewpoints.HasEstimate,
                viewpoints = viewpoints != null && viewpoints.HasEstimate ? ViewpointsOf(viewpoints, result.budgets) : new ViewpointsDto(),
                hasViewpointTour = HasTour(viewpoints),
                viewpointTour = HasTour(viewpoints) ? TourOf(viewpoints, result.budgets) : new TourDto(),
                hasLighting = result.lighting != null,
                lighting = result.lighting != null ? LightingOf(result.lighting, result.budgets) : new LightingDto(),
                heavy = result.heavy != null ? result.heavy.Sorted(0).Take(HeavyInReport).Select(s => new HeavyDto
                {
                    name = s.label,
                    kind = s.kind.ToString(),
                    assetPath = s.assetPath,
                    copies = s.Copies,
                    tris = s.tris,
                    drawCalls = s.drawCalls,
                    textureMB = Math.Round(s.TextureMB, 1)
                }).ToArray() : new HeavyDto[0],
                scope = ScopeName(result.scope),
                folder = result.folder,
                hasOptimization = session != null,
                optimization = session != null ? OptimizationOf(session) : null,
                sceneDetails = result.scenes.Select(s => new SceneDto
                {
                    path = s.path,
                    critical = s.critical,
                    warning = s.warning,
                    info = s.info,
                    tris = s.tris,
                    drawCalls = s.drawCalls,
                    textureMB = s.textureMB < 0 ? -1 : Math.Round(s.textureMB, 1)
                }).ToArray(),
                issues = new IssueDto[result.issues.Count]
            };
            for (int i = 0; i < result.issues.Count; i++)
            {
                var issue = result.issues[i];
                report.issues[i] = new IssueDto
                {
                    checkId = issue.checkId,
                    category = issue.category.ToString(),
                    severity = issue.severity.ToString(),
                    scene = issue.scene,
                    scenePath = issue.scenePath,
                    objectPath = issue.objectPath,
                    assetPath = !string.IsNullOrEmpty(issue.assetPath) ? issue.assetPath : issue.settingsPath,
                    message = issue.Message,
                    suggestion = issue.Suggestion,
                    autoFixable = issue.AutoFixable,
                    accepted = issue.accepted,
                    gainMB = Math.Round(issue.gainMB, 1),
                    gainDrawCalls = issue.gainDrawCalls,
                    gainTris = issue.gainTris,
                    gainApprox = issue.gainApprox
                };
            }
            var json = JsonUtility.ToJson(report, true);
            // Diagnostics/previous blocks of points without them are removed from the text entirely
            // (fixes F6): absent fields, not zero-filled ones. The has* flags stay.
            json = StripAbsent(json, "diagnostics", "hasDiagnostics");
            json = StripAbsent(json, "previous", "hasPrevious");
            if (!report.hasOptimization) json = StripNullOptimization(json);
            return json;
        }

        // Without a session the optimization block is absent from the text, not null (3.2.0 spec):
        // JsonUtility writes an empty object for a null nested DTO, so the whole block goes.
        static string StripNullOptimization(string json)
        {
            const string needle = "\"optimization\":";
            int start = json.IndexOf(needle, StringComparison.Ordinal);
            if (start < 0) return json;
            int lineStart = json.LastIndexOf('\n', start) + 1;
            int brace = json.IndexOf('{', start);
            int nullEnd = start + needle.Length;
            while (nullEnd < json.Length && (json[nullEnd] == ' ' || json[nullEnd] == '\t')) nullEnd++;
            int end;
            if (brace < 0 || brace > nullEnd + 2)
            {
                // A null literal: remove just the property.
                end = json.IndexOf('\n', start);
                if (end < 0) return json;
                end++;
                return json.Substring(0, lineStart) + json.Substring(end);
            }
            int depth = 0;
            int i = brace;
            bool inString = false;
            for (; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                }
                else if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) { i++; break; }
            }
            end = i;
            if (end < json.Length && json[end] == ',') end++;
            if (end < json.Length && json[end] == '\r') end++;
            if (end < json.Length && json[end] == '\n') end++;
            return json.Substring(0, lineStart) + json.Substring(end);
        }

        static OptimizationDto OptimizationOf(AutoOptimizeSession session)
        {
            return new OptimizationDto
            {
                copyPath = session.copyFolder ?? "",
                profile = session.profile.ToString(),
                failed = session.failed,
                error = session.failError ?? "",
                occlusionProbe = session.occlusionProbe ?? "",
                before = MaximaOf(session.before),
                after = MaximaOf(session.hasAfter ? session.after : new AutoMaxima()),
                operations = session.ops.Select(op => new OptimizationOpDto
                {
                    id = op.id,
                    kind = op.kind.ToString(),
                    applied = session.appliedIds.Contains(op.id),
                    prepOnly = op.prepOnly,
                    gainMB = Math.Round(op.gainMB, 1),
                    gainDrawCalls = op.gainDrawCalls,
                    gainTris = op.gainTris,
                    gainApprox = op.gainApprox,
                    realizedMB = op.realizedMB < 0 ? -1 : Math.Round(op.realizedMB, 1),
                    realizedDrawCalls = op.realizedDrawCalls,
                    realizedTris = op.realizedTris
                }).ToArray()
            };
        }

        static OptimizationMaximaDto MaximaOf(AutoMaxima maxima)
        {
            if (maxima == null) return new OptimizationMaximaDto();
            return new OptimizationMaximaDto
            {
                tris = maxima.sceneTris,
                drawCalls = maxima.drawCalls,
                textureMB = Math.Round(maxima.textureMB, 1),
                hasFrame = maxima.hasFrame,
                frameTris = maxima.frameTris,
                frameDrawCalls = maxima.frameDrawCalls,
                sceneTris = maxima.sceneTris,
                sceneDrawCalls = maxima.drawCalls
            };
        }

        // Removes every `"field": { ... },` block whose own object's `"flag"` is false. The flag is the
        // nearest preceding `"flag":` property of this object (field order is fixed by the DTO), searched
        // without any distance heuristic; the blocks are flat, so the next closing brace ends the block.
        // The first index of needle at or after pos that is not inside a JSON string (9.3):
        // an object name containing the needle text is escaped string content, never a block.
        static int IndexOutsideString(string json, string needle, int pos)
        {
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"')
                {
                    if (i >= pos && i + needle.Length <= json.Length &&
                        string.CompareOrdinal(json, i, needle, 0, needle.Length) == 0) return i;
                    inString = true;
                }
            }
            return -1;
        }

        // The index just past the matching close brace, string-aware (blocks are flat in the DTO,
        // but a string inside may still hold a brace).
        static int BlockEnd(string json, int brace)
        {
            int depth = 0;
            bool inString = false;
            for (int i = brace; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return i + 1;
            }
            return -1;
        }

        static string StripAbsent(string json, string field, string flag)
        {
            var needle = "\"" + field + "\": {";
            int pos = 0;
            while (true)
            {
                int start = IndexOutsideString(json, needle, pos);
                if (start < 0) return json;
                int close = BlockEnd(json, start + needle.Length - 1) - 1;
                if (close < 0) return json;
                if (!FlagIsFalseBefore(json, flag, start))
                {
                    pos = close + 1;
                    continue;
                }
                int lineStart = json.LastIndexOf('\n', start) + 1;
                int end = close + 1;
                bool hadComma = end < json.Length && json[end] == ',';
                if (hadComma) end++;
                if (end < json.Length && json[end] == '\n') end++;
                if (end < json.Length && json[end] == '\r') end++;
                if (!hadComma)
                {
                    // The block was the last property: the comma after the preceding flag line must go too,
                    // or the JSON ends in a trailing comma.
                    int comma = lineStart - 1;
                    while (comma > 0 && (json[comma] == '\n' || json[comma] == '\r')) comma--;
                    if (comma > 0 && json[comma] == ',')
                    {
                        json = json.Substring(0, comma) + json.Substring(comma + 1, lineStart - comma - 1) + json.Substring(end);
                        pos = comma;
                        continue;
                    }
                }
                json = json.Substring(0, lineStart) + json.Substring(end);
                pos = lineStart;
            }
        }

        // The value of the nearest `"flag": true|false` before `before`, requiring the quote to start a
        // property (preceded by whitespace, '{' or ',' — not by a backslash escape inside a string).
        static bool FlagIsFalseBefore(string json, string flag, int before)
        {
            var needle = "\"" + flag + "\"";
            int idx = before > 0 ? json.LastIndexOf(needle, before - 1, StringComparison.Ordinal) : -1;
            while (idx >= 0)
            {
                char prev = idx > 0 ? json[idx - 1] : '{';
                if (prev == ' ' || prev == '\t' || prev == '\r' || prev == '\n' || prev == '{' || prev == ',')
                {
                    int i = idx + needle.Length;
                    while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
                    if (i >= json.Length || json[i] != ':') return false;
                    i++;
                    while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
                    if (i + 5 <= json.Length && json.Substring(i, 5) == "false") return true;
                    return i + 4 <= json.Length && json.Substring(i, 4) == "true" ? false : false;
                }
                idx = idx > 0 ? json.LastIndexOf(needle, idx - 1, StringComparison.Ordinal) : -1;
            }
            return false;
        }

        static string ScopeName(ScopeKind kind)
        {
            switch (kind)
            {
                case ScopeKind.Selection: return "selection";
                case ScopeKind.BuildScenes: return "buildScenes";
                case ScopeKind.Scenes: return "scenes";
                case ScopeKind.Folder: return "folder";
                default: return "loaded";
            }
        }

        static ViewpointsDto ViewpointsOf(ViewpointSet set, VRBudgets b)
        {
            return new ViewpointsDto
            {
                estimatedAt = set.estimatedAt,
                toolVersion = set.estimateVersion,
                wallsCounted = set.estimateWalls,
                headset = set.estimateHeadsetId,
                fieldOfView = set.estimateFov,
                camera = set.estimateCamera,
                fallbackWarning = set.estimateFallback
                    ? "No VR camera: the estimate assumes all layers and a " + VRBudgets.ViewFar.ToString("0", CultureInfo.InvariantCulture) + " m far plane."
                    : "",
                qualityLevel = set.estimateQuality,
                scenes = set.estimateScenes,
                hasPartial = set.partialAt.Length > 0 && set.partialIds.Count > 0,
                partialAt = set.partialAt,
                partialCount = set.partialIds.Count,
                partialWallsCounted = set.partialWalls,
                trisLimit = b.sceneTrisWarning,
                drawCallLimit = b.drawCallsWarning,
                transparentLimitPercent = b.transparentWarningPercent,
                points = set.points.Where(p => p.Estimated).Select(p => new ViewpointDto
                {
                    name = p.Name,
                    kind = p.kind.ToString(),
                    x = p.position.x,
                    y = p.position.y,
                    z = p.position.z,
                    worstYaw = p.Worst.yaw,
                    worstPitch = Viewpoint.NormalizePitch(p.Worst.pitch),
                    tris = p.Worst.tris,
                    drawCalls = p.Worst.drawCalls,
                    transparentPercent = p.Worst.transparentPercent,
                    maxTris = ViewpointEstimator.MaxTris(p),
                    maxDrawCalls = ViewpointEstimator.MaxDrawCalls(p),
                    maxTransparentPercent = ViewpointEstimator.MaxTransparent(p),
                    overBudget = ViewpointEstimator.LevelOfPoint(p, b) != null,
                    outsideZone = set.OutsideZone(p),
                    partial = set.partialIds.Contains(p.id),
                    hasDiagnostics = p.HasDiagnostics,
                    diagnostics = p.HasDiagnostics ? new DiagnosticsDto
                    {
                        counted = p.Worst.countedItems,
                        excludedFrustum = p.Worst.exclFrustum,
                        excludedLod = p.Worst.exclLod,
                        excludedLayer = p.Worst.exclLayer,
                        excludedWalls = p.Worst.exclWalls,
                        excludedInactive = p.Worst.exclInactive,
                        wallsApprox = p.Worst.wallsApprox
                    } : new DiagnosticsDto(),
                    hasPrevious = p.hasPrev,
                    previous = p.hasPrev ? new PreviousDto
                    {
                        yaw = p.prevYaw,
                        pitch = Viewpoint.NormalizePitch(p.prevPitch),
                        tris = p.prevTris,
                        drawCalls = p.prevDrawCalls,
                        transparentPercent = p.prevTransparentPercent
                    } : new PreviousDto()
                }).ToArray()
            };
        }

        // Sources in the report: the ones with the most triangles.
        const int HeavyInReport = 20;

        static LightingDto LightingOf(LightReport r, VRBudgets b)
        {
            return new LightingDto
            {
                lightmaps = r.atlases.Count,
                lightmapMB = Math.Round(r.MB, 1),
                lightmapLimitMB = b.lightmapMemoryWarningMB,
                directional = r.directional,
                compressed = r.compressed,
                objectsInLightmaps = r.objects.Count,
                withoutLightmap = r.NoLightmap,
                probes = r.probes,
                probeGroups = r.groups.Count,
                outsideProbes = r.outside.Count,
                reflectionProbes = r.reflections.Count,
                reflectionMB = Math.Round(r.ReflectionMB, 1),
                outsideReflection = r.outsideReflection.Count
            };
        }

        // A tour whose viewpoints were all removed since is no tour.
        static bool HasTour(ViewpointSet set)
        {
            return set != null && set.HasTour && set.MeasuredPoints().Count > 0;
        }

        static TourDto TourOf(ViewpointSet set, VRBudgets b)
        {
            var tour = set.tour;
            return new TourDto
            {
                time = tour.time,
                toolVersion = tour.toolVersion,
                interrupted = tour.interrupted,
                headset = tour.headset,
                droppedAvailable = TourMath.DroppedKnown(tour),
                droppedUnverified = TourMath.DroppedKnown(tour) && !TourMath.DroppedVerified,
                frames = tour.frames,
                warmup = tour.warmup,
                directions = tour.directions,
                mover = tour.mover.ToString(),
                frameTimeLimitMs = b.frameTimeCriticalMs,
                points = set.MeasuredPoints().Select(m => new TourPointDto
                {
                    name = m.name,
                    worstYaw = m.Worst.yaw,
                    frameMs = m.Worst.frameMs,
                    peakFrameMs = m.Worst.peakFrameMs,
                    cpuMs = m.Worst.cpuMs,
                    gpuMs = m.Worst.gpuMs,
                    dropped = m.Worst.dropped,
                    drawCalls = m.Worst.drawCalls,
                    batches = m.Worst.batches,
                    setPassCalls = m.Worst.setPassCalls,
                    tris = m.Worst.tris,
                    slow = TourMath.IsSlow(m.Worst, tour.headset, b),
                    movedByGame = m.displaced > TourMath.MovedMetres
                }).ToArray()
            };
        }

        public static string ToCsv(AuditResult result)
        {
            var sb = new StringBuilder();
            sb.Append("CheckId,Category,Severity,Scene,ObjectPath,AssetPath,Message,Suggestion,AutoFixable,Accepted,ScenePath,GainMB,GainDrawCalls,GainTris\r\n");
            foreach (var issue in result.issues)
            {
                var assetPath = !string.IsNullOrEmpty(issue.assetPath) ? issue.assetPath : issue.settingsPath;
                sb.Append(Csv(issue.checkId)).Append(',')
                  .Append(Csv(issue.category.ToString())).Append(',')
                  .Append(Csv(issue.severity.ToString())).Append(',')
                  .Append(Csv(issue.scene)).Append(',')
                  .Append(Csv(issue.objectPath)).Append(',')
                  .Append(Csv(assetPath)).Append(',')
                  .Append(Csv(issue.Message)).Append(',')
                  .Append(Csv(issue.Suggestion)).Append(',')
                  .Append(issue.AutoFixable ? "true" : "false").Append(',')
                  .Append(issue.accepted ? "true" : "false").Append(',')
                  .Append(Csv(issue.scenePath)).Append(',')
                  .Append(Math.Round(issue.gainMB, 1).ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(issue.gainDrawCalls.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(issue.gainTris.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            }
            return sb.ToString();
        }

        // RFC 4180: quote fields with commas, quotes or line breaks; double inner quotes.
        public static string Csv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            bool quote = value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
            var escaped = value.Replace("\"", "\"\"");
            return quote ? "\"" + escaped + "\"" : escaped;
        }

        // Unity.exe -batchmode -quit -projectPath <project> -executeMethod
        //   UnityTools.SceneOptimization.ReportExporter.RunFromCommandLine
        //   -auditScene Assets/Scenes/Main.unity[,Assets/Scenes/Other.unity…] | -auditBuildScenes | -auditFolder Assets/Art
        //   -auditReport E:/reports/main.json [-auditLang en|ru] [-auditHistory [-auditNote "text"]] [-auditViewpoints]
        // -auditScene may repeat; several scenes are checked one by one into one report.
        public static void RunFromCommandLine()
        {
            EditorApplication.Exit(RunWithArgs(Environment.GetCommandLineArgs()));
        }

        // The export behind RunFromCommandLine for callers inside a running editor: the same arguments,
        // the exit code is returned instead of quitting the editor.
        public static int RunWithArgs(string[] args)
        {
            int code = 1;
            try
            {
                var scenes = Arguments(args, "-auditScene").SelectMany(a => a.Split(',', ';')).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                bool build = Array.IndexOf(args, "-auditBuildScenes") >= 0;
                var folder = Argument(args, "-auditFolder");
                var report = Argument(args, "-auditReport");
                var lang = Argument(args, "-auditLang");
                if (!string.IsNullOrEmpty(lang)) Strings.Current = lang.ToLowerInvariant() == "ru" ? Lang.Ru : Lang.En;
                bool conflict = !string.IsNullOrEmpty(folder) && (scenes.Count > 0 || build);
                if (build && !conflict) scenes = AuditScope.BuildScenePaths();
                if (conflict)
                {
                    Debug.LogError("[SceneAudit] Conflicting arguments: -auditFolder cannot be combined with -auditScene or -auditBuildScenes. No report was written.");
                }
                else if ((scenes.Count == 0 && string.IsNullOrEmpty(folder)) || string.IsNullOrEmpty(report))
                {
                    Debug.LogError("[SceneAudit] Usage: -auditScene <Assets/...unity>[,<more>] | -auditBuildScenes | -auditFolder <Assets/...> -auditReport <file.json|file.csv> [-auditLang en|ru] [-auditHistory [-auditNote <text>]] [-auditViewpoints]");
                }
                else
                {
                    bool viewpoints = Array.IndexOf(args, "-auditViewpoints") >= 0;
                    bool history = Array.IndexOf(args, "-auditHistory") >= 0;
                    var note = Argument(args, "-auditNote");
                    var budgets = VRBudgets.Load();
                    AuditResult result;
                    if (!string.IsNullOrEmpty(folder))
                    {
                        if (viewpoints)
                            Debug.LogWarning("[SceneAudit] -auditViewpoints does not apply to a folder check: viewpoints are not placed or estimated for a folder.");
                        result = AuditScope.RunFolder(folder, budgets, false);
                    }
                    else
                    {
                        // Every scene on its own, while it is open: history points per scene. Viewpoints are
                        // placed and estimated BEFORE the audit of that scene, so the same report's frame
                        // budget already names a placed viewpoint (3.1.0).
                        Action<AuditResult> afterEach = part =>
                        {
                            if (!history) return;
                            AuditHistory.Record(part, note);
                            Debug.Log("[SceneAudit] History point saved: " + AuditHistory.FileFor(part.scenePaths));
                        };
                        Action<string> beforeEach = path =>
                        {
                            if (viewpoints) EnsureViewpoints(new[] { path }, budgets);
                        };
                        result = AuditScope.RunScenes(scenes, budgets, false, build ? ScopeKind.BuildScenes : ScopeKind.Scenes, afterEach, beforeEach);
                        // One scene stays a plain report of the open scene, as before.
                        if (result != null && result.parts != null && result.parts.Count == 1 && !build) result = result.parts[0];
                    }
                    if (result == null) Debug.LogError("[SceneAudit] Audit returned no result.");
                    else
                    {
                        Save(result, report);
                        code = 0;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneAudit] Command-line export failed: " + e);
            }
            return code;
        }

        // -auditViewpoints: estimates the saved viewpoints of the scenes; without viewpoints they are placed from the NavMesh
        // and teleports first (rays down when there are neither), inside the player zone when the file has one (3.0.0).
        // Saved placement settings are reused as they are — step, eye height and sources are never reset (3.1.0).
        static void EstimateViewpoints(string[] scenePaths)
        {
            EnsureViewpoints(scenePaths, null);
        }

        static void EnsureViewpoints(string[] scenePaths, VRBudgets budgets)
        {
            var set = ViewpointSet.Load(scenePaths);
            try
            {
                if (set.points.Count == 0)
                {
                    float step;
                    // Saved settings as they are; the rays source only joins when the scene has neither a
                    // NavMesh nor teleports (the panel's own rule), without rewriting the saved choices.
                    var settings = JsonUtility.FromJson<PlacementSettings>(JsonUtility.ToJson(set.placement));
                    var survey = ViewpointPlacer.Look();
                    if (!survey.navMesh && !survey.HasTeleports) settings.rays = true;
                    set.ReplaceAuto(ViewpointPlacer.Place(settings, set.ActiveZone, out step), step);
                }
                if (set.points.Count == 0)
                {
                    Debug.LogWarning("[SceneAudit] No viewpoints: the scene has no NavMesh, teleports or surfaces to stand on.");
                    set.Save();
                    return;
                }
                ViewpointEstimator.Estimate(set, set.points, set.walls, null, budgets);
                set.Save();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(set);
            }
        }

        // Every value of an argument that may repeat.
        static System.Collections.Generic.List<string> Arguments(string[] args, string name)
        {
            var values = new System.Collections.Generic.List<string>();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) values.Add(args[i + 1]);
            return values;
        }

        static string Argument(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
