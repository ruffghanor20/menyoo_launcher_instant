using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MenyooInstantLauncher
{
    internal sealed class LauncherService
    {
        public const int RT_AUTO = 0;
        public const int RT_NEXTENA = 1;
        public const int RT_DARNER = 2;
        public const int RT_LARPCITY = 3;
        public const int RT_LARP_AMD = 4;
        public const int RT_VODKA = 5;
        public const int RT_CUSTOM = 6;
        public const int RT_VICTORY_BOGDY = 7;
        public const int RT_KELVAROQ = 8;
        public const int RT_LMB = 9;
        public const int RT_CLANCY = 10;

        public const int MOD_MENYOO_ONLY = 0;
        public const int MOD_KEROSENE_ONLY = 1;
        public const int MOD_VISE_ONLY = 2;
        public const int MOD_MENYOO_PLUS_VISE_SCRIPTS = 3;
        public const int MOD_NONE = 4;

        private static readonly Regex AnsiEscapeRegex = new Regex(@"\x1B\[[0-9;]*m", RegexOptions.Compiled);
        private static readonly Regex OverlayEnabledRegex = new Regex(@"(?im)^\s*enable_overlay\s*=", RegexOptions.Compiled);
        private static readonly Regex OverlayReplaceRegex = new Regex(@"(?im)^(\s*enable_overlay\s*=\s*).*$", RegexOptions.Compiled);
        private static readonly Regex LuauWatchRegex = new Regex(@"(?im)^\s*enable_luau_watch\s*=", RegexOptions.Compiled);
        private static readonly Regex LuauWatchReplaceRegex = new Regex(@"(?im)^(\s*enable_luau_watch\s*=\s*).*$", RegexOptions.Compiled);
        private static readonly Regex FrameGenCompatRegex = new Regex(@"(?im)^\s*frame_gen_compat\s*=\s*([^\r\n;#]*)", RegexOptions.Compiled);
        private static readonly Regex MaxSourceBytesRegex = new Regex(@"(?im)^\s*max_source_bytes\s*=\s*(\d+)", RegexOptions.Compiled);

        private static readonly string[] AllowedGraphicKeys =
        {
            "resolution", "borderless", "sync_interval", "frame_rate", "frame_generation", "frame_generator",
            "upscaler", "upscaler_mode", "upscaler_sharpening", "antilag2", "reflex", "exposure", "taa",
            "motion_blur", "texture_detail", "first_person", "graphics_quality_preset", "texture_quality",
            "global_illumination_quality", "lighting_quality", "directional_shadow_quality",
            "local_shadow_quality", "reflection_quality", "water_quality", "volumetrics_quality",
            "particle_quality", "grass_lod", "async_compute_enabled",
            "bvh_quality", "rt_directional_shadows", "rt_local_shadows", "rt_lod_light_shadows",
            "shadow_particle_shadows", "directional_screen_space_shadow_quality", "ssro_sample_count",
            "tree_tessellation_enabled", "object_detail_distance", "small_cull_threshold",
            "mirror_quality", "subsurface_scatter_quality", "decal_quality", "deepsurface_quality",
            "fur_display_quality", "hair_simulation_quality", "pom_quality", "imposter_quality",
            "lens_flares_screen_res_div_exponent", "vrs_enabled"
        };

        private static readonly HashSet<string> PictureKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "resolution", "borderless", "sync_interval", "frame_rate", "frame_generation", "frame_generator",
            "upscaler", "upscaler_mode", "upscaler_sharpening", "antilag2", "reflex", "exposure", "taa",
            "motion_blur", "texture_detail", "first_person"
        };

        private readonly string _rootDir;
        private readonly string _binDir;
        private readonly string _nextenaExe;
        private readonly string _darnerExe;
        private readonly string _larpCityExe;
        private readonly string _larpAmdExe;
        private readonly string _vodkaExe;
        private readonly string _bogdyExe;
        private readonly string _kelvaroqExe;
        private readonly string _lmbExe;
        private readonly string _clancyExe;
        private readonly string _menyooConfigPath;
        private readonly string _gameDirFile;
        private readonly string _launcherIniPath;
        private readonly string _uiStatePath;
        private readonly string _marketEmpireExe;
        private readonly string _marketEmpireSensorSrc;
        private readonly string _mediaRadioExe;
        private readonly string _iconsInstallerExe;
        private readonly StreamModsService _streamMods;

        private HardwareInfo _hw;
        private Dictionary<string, object> _config;
        private Dictionary<string, object> _uiState;
        private readonly Dictionary<string, SaveEntry> _saveIndex = new Dictionary<string, SaveEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _logs = new List<string>();
        private readonly object _logLock = new object();
        private readonly object _playLock = new object();

        private Process _gameProcess;
        private StreamWriter _logWriter;
        private bool _starting;
        private GitHubReleaseInfo _latestRelease;
        private string _latestShaSumsUrl = "";

        public event Action<string> LogEmitted;
        public event Action<int, string> GameExited;
        public event Action<bool> UiSuspendChanged;
        public event Action<int, string> UpdateProgress;

        private sealed class SaveEntry
        {
            public string Id;
            public string Label;
            public string Origin;
            public string Path;
            public string TitleId;
            public int FileCount;
            public long SizeBytes;
            public DateTime ModifiedUtc;
            public bool IsCurrent;
            public bool IsBackup;
            public bool Deletable;
        }

        internal sealed class SaveFileSpec
        {
            public string RelativePath;
            public long Length;
        }

        internal Action<string> SaveImportTestHook;

        public LauncherService(string rootDir)
        {
            _rootDir = (rootDir ?? AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
            _binDir = Path.Combine(_rootDir, "bin");
            _nextenaExe = Path.Combine(_binDir, "nextena_victory.exe");
            _darnerExe = Path.Combine(_binDir, "darner.exe");

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string downloads = Path.Combine(userProfile, "Downloads");
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            _hw = HardwareInfo.Detect();

            _larpCityExe = DetectLarpExe(downloads, new[] { "Larp", "larp-v1.3.1-amd-windows-amd-FULL", "larp-v1.3.0-amd-windows-amd-FULL" }, Path.Combine(_binDir, "runtimes", "larpcity", "larp.exe"));
            _larpAmdExe = DetectLarpExe(downloads, new[] { "larp-amd-fix-4.7.3", "larp-amd-4.7.3", "larp-amd-fix-4.7.2", "larp-amd-4.7.2", "larp-amd-fix-4.6.1", "larp-amd-fix-4.5.1" }, Path.Combine(_binDir, "runtimes", "larp-amd", "larp.exe"));
            _vodkaExe = DetectVodkaExe(
                downloads,
                desktop,
                Path.Combine(_binDir, "runtimes", "vodka-rdna", "vodka.exe"),
                Path.Combine(_binDir, "runtimes", "vodka", "vodka.exe"),
                _hw.IsAmd);
            _bogdyExe = DetectBogdyExe(
                downloads,
                desktop,
                Path.Combine(_binDir, "runtimes", "victory-bogdy", "victory-amd.exe"));
            _kelvaroqExe = DetectKelvaroqExe(
                downloads,
                desktop,
                Path.Combine(_binDir, "runtimes", "kelvaroq", "kelvaroq-engine.exe"));
            _lmbExe = DetectLmbExe(
                downloads,
                desktop,
                Path.Combine(_binDir, "runtimes", "lmb", "larp.exe"));
            _clancyExe = DetectClancyExe(
                downloads,
                desktop,
                Path.Combine(_binDir, "runtimes", "clancy", "bin", "clancy.exe"));

            _menyooConfigPath = Path.Combine(_binDir, "menyooStuff", "menyooConfig.ini");
            _gameDirFile = Path.Combine(_rootDir, "game-dir.txt");
            _launcherIniPath = Path.Combine(_rootDir, "launcher.ini");
            _uiStatePath = Path.Combine(_rootDir, "launcher-ui.json");

            _marketEmpireExe = Path.Combine(desktop, "MarketEmpire_Mod", "MarketEmpire.exe");
            _marketEmpireSensorSrc = Path.Combine(desktop, "MarketEmpire_Mod", "sensor", "MarketEmpireSensor.dll");
            _mediaRadioExe = Path.Combine(_rootDir, "MediaRadio", "MediaRadio_Companion.exe");
            _iconsInstallerExe = Path.Combine(_rootDir, "tools", "GTA_VI_Button_Icons_Installer.exe");
            _streamMods = new StreamModsService(_rootDir);

            _config = BuildAutoConfig();
            LoadLauncherIni();
            _uiState = LoadUiState();

            EmitLog("Menyoo Instant Launcher v" + Program.AppVersion + " (Vice Neon 2.0) | GPU: " + _hw.GpuName + " (" + _hw.VramGb.ToString("0.0") + " GB VRAM) | RAM: " + _hw.RamGb.ToString("0.0") + " GB | TDR: " + _hw.TdrDelay + "s");
        }

        public string RootDir { get { return _rootDir; } }
        public HardwareInfo Hardware { get { return _hw; } }
        public StreamModsService StreamMods { get { return _streamMods; } }
        public bool IsGameRunning { get { lock (_playLock) { return _gameProcess != null && !_gameProcess.HasExited; } } }

        public Dictionary<string, object> SyncStreamToActiveRuntime()
        {
            bool d, n, l;
            string rtExe = ResolveRuntimeExe(out d, out n, out l);
            string rtDir = !string.IsNullOrEmpty(rtExe) && File.Exists(rtExe) ? (Path.GetDirectoryName(rtExe) ?? _binDir) : _binDir;
            string nativeModsDir = ResolveNativeModsDir(rtDir, _rootDir, l);
            string targetDir = IsClancyRuntimePath(rtExe) ? ResolveViseRootDir(rtDir, nativeModsDir) : rtDir;
            var res = _streamMods.SyncStreamModsToRuntimeDir(targetDir);
            EmitLog("[VISE VFS] " + GetStr(res, "message", "Sincronizado."));
            return res;
        }

        private static string DetectLarpExe(string downloadsDir, string[] folderCandidates, string bundledFallback)
        {
            foreach (string folder in folderCandidates)
            {
                string exe = Path.Combine(downloadsDir, folder, "bin", "larp.exe");
                if (File.Exists(exe)) return exe;
            }
            if (!string.IsNullOrEmpty(bundledFallback) && File.Exists(bundledFallback)) return bundledFallback;
            return !string.IsNullOrEmpty(bundledFallback) ? bundledFallback : Path.Combine(downloadsDir, folderCandidates[0], "bin", "larp.exe");
        }

        private static string DetectVodkaExe(string downloadsDir, string desktopDir, string bundledRdnaFallback, string bundledFallback, bool preferRdna)
        {
            var candidates = new List<string>();
            if (preferRdna)
            {
                candidates.Add(Path.Combine(downloadsDir, "Vodka-RDNA-1.5.0-pre.2", "extracted", "vodka.exe"));
                candidates.Add(Path.Combine(downloadsDir, "Vodka-RDNA-1.4.2", "extracted", "vodka.exe"));
                candidates.Add(Path.Combine(downloadsDir, "Vodka-RDNA-1.4.1", "extracted", "vodka.exe"));
                candidates.Add(Path.Combine(downloadsDir, "Vodka-RDNA-1.4.0", "extracted", "vodka.exe"));
                candidates.Add(Path.Combine(downloadsDir, "Vodka-RDNA", "vodka.exe"));
                candidates.Add(Path.Combine(desktopDir, "Vodka-RDNA", "vodka.exe"));
                candidates.Add(bundledRdnaFallback);
            }
            candidates.Add(Path.Combine(downloadsDir, "Vodka-0.7.7", "extracted", "vodka.exe"));
            candidates.Add(Path.Combine(downloadsDir, "Vodka", "vodka.exe"));
            candidates.Add(Path.Combine(downloadsDir, "Vodka", "bin", "vodka.exe"));
            candidates.Add(Path.Combine(downloadsDir, "vodka-win64", "vodka.exe"));
            candidates.Add(Path.Combine(desktopDir, "Vodka", "vodka.exe"));
            candidates.Add(bundledFallback);
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return preferRdna && !string.IsNullOrEmpty(bundledRdnaFallback) ? bundledRdnaFallback : (!string.IsNullOrEmpty(bundledFallback) ? bundledFallback : candidates[0]);
        }

        private static string DetectBogdyExe(string downloadsDir, string desktopDir, string bundledFallback)
        {
            var candidates = new[]
            {
                Path.Combine(downloadsDir, "VIctory-Bogdy-2.6.0", "extracted", "victory-amd.exe"),
                Path.Combine(downloadsDir, "VIctory-Bogdy-2.6.0", "victory-amd.exe"),
                Path.Combine(downloadsDir, "VIctory-Bogdy-2.5.0", "victory-amd.exe"),
                Path.Combine(downloadsDir, "VIctory-Bogdy", "victory-amd.exe"),
                Path.Combine(downloadsDir, "victory-bogdy", "victory-amd.exe"),
                Path.Combine(desktopDir, "VIctory-Bogdy-2.6.0", "victory-amd.exe"),
                Path.Combine(desktopDir, "VIctory-Bogdy-2.5.0", "victory-amd.exe"),
                Path.Combine(desktopDir, "VIctory-Bogdy", "victory-amd.exe"),
                bundledFallback
            };
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return !string.IsNullOrEmpty(bundledFallback) ? bundledFallback : candidates[0];
        }

        private static string DetectLmbExe(string downloadsDir, string desktopDir, string bundledFallback)
        {
            var candidates = new[]
            {
                Path.Combine(downloadsDir, "larp-more-better-0.8.1", "LarpMoreBetter-0.8.1", "bin", "larp.exe"),
                Path.Combine(downloadsDir, "larp-more-better-0.8.1", "bin", "larp.exe"),
                Path.Combine(downloadsDir, "larp-more-better-0.6.3", "extracted", "larp-more-better-v0.6.3-universal", "bin", "larp.exe"),
                Path.Combine(downloadsDir, "larp-more-better-0.6.3", "bin", "larp.exe"),
                Path.Combine(downloadsDir, "larp-more-better", "bin", "larp.exe"),
                Path.Combine(desktopDir, "larp-more-better", "bin", "larp.exe"),
                bundledFallback
            };
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return !string.IsNullOrEmpty(bundledFallback) ? bundledFallback : candidates[0];
        }

        private static string DetectKelvaroqExe(string downloadsDir, string desktopDir, string bundledFallback)
        {
            var candidates = new[]
            {
                Path.Combine(downloadsDir, "Kelvaroq-0.3.1-test.46", "Kelvaroq", "native", "kelvaroq-engine.exe"),
                Path.Combine(downloadsDir, "Kelvaroq-0.3.1-test.46", "native", "kelvaroq-engine.exe"),
                Path.Combine(downloadsDir, "Kelvaroq", "native", "kelvaroq-engine.exe"),
                Path.Combine(desktopDir, "Kelvaroq", "native", "kelvaroq-engine.exe"),
                bundledFallback
            };
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return !string.IsNullOrEmpty(bundledFallback) ? bundledFallback : candidates[0];
        }

        private static string DetectClancyExe(string downloadsDir, string desktopDir, string bundledFallback)
        {
            var candidates = new[]
            {
                Path.Combine(downloadsDir, "Clancy-2.1.0", "bin", "clancy.exe"),
                Path.Combine(downloadsDir, "Clancy-2.0.1", "bin", "clancy.exe"),
                Path.Combine(downloadsDir, "Clancy", "bin", "clancy.exe"),
                Path.Combine(desktopDir, "Clancy-2.1.0", "bin", "clancy.exe"),
                Path.Combine(desktopDir, "Clancy-2.0.1", "bin", "clancy.exe"),
                Path.Combine(desktopDir, "Clancy", "bin", "clancy.exe"),
                bundledFallback
            };
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return !string.IsNullOrEmpty(bundledFallback) ? bundledFallback : candidates[0];
        }

        private void EmitLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lock (_logLock)
            {
                _logs.Add(line);
                if (_logs.Count > 250) _logs.RemoveRange(0, 70);
            }
            var h = LogEmitted;
            if (h != null) h(line);
        }

        public Dictionary<string, object> GetBootstrapPayload()
        {
            var gfx = LoadGraphics();
            var uiPrefs = GetDict(_uiState, "uiPrefs");
            var profiles = GetList(_uiState, "profiles");
            var activeProfId = GetStr(_uiState, "activeProfileId", "");

            List<string> logCopy;
            lock (_logLock) { logCopy = new List<string>(_logs); }

            return new Dictionary<string, object>
            {
                { "version", Program.AppVersion },
                { "repo", Program.GitHubRepo },
                { "hardware", GetHardwareDto() },
                { "config", GetConfigDto() },
                { "runtimes", GetRuntimeCards() },
                { "modModes", GetModModeCards() },
                { "suite", GetSuiteStatus() },
                { "graphics", gfx["values"] },
                { "graphicsPath", gfx["path"] },
                { "graphicsExists", gfx["exists"] },
                { "profiles", profiles },
                { "activeProfileId", activeProfId },
                { "uiPrefs", uiPrefs },
                { "saves", new List<Dictionary<string, object>>() },
                { "caches", InspectCachesQuick() },
                { "streamMods", _streamMods.GetOverview() },
                { "logs", logCopy }
            };
        }

        public static readonly string[] AllowedCacheFolders = new[]
        {
            "cache",
            "cache_bogdy",
            "cache_clancy",
            "cache_kelvaroq",
            "cache_lmb",
            "cache_larp_amd",
            "cache_nextena",
            "cache_darner",
            "cache_vodka"
        };

        public static bool IsLarpAmdRuntimePath(string runtimeExe)
        {
            string full = (runtimeExe ?? "").Replace('/', '\\').ToLowerInvariant();
            return full.Contains("larp-amd") || full.Contains("larp_amd");
        }

        public static bool IsBogdyRuntimePath(string runtimeExe)
        {
            string full = (runtimeExe ?? "").Replace('/', '\\').ToLowerInvariant();
            string file = Path.GetFileName(full);
            return file.Contains("victory-amd") || full.Contains("victory-bogdy") || full.Contains("bogdy");
        }

        public static bool IsKelvaroqRuntimePath(string runtimeExe)
        {
            string full = (runtimeExe ?? "").Replace('/', '\\').ToLowerInvariant();
            string file = Path.GetFileName(full);
            return file.Contains("kelvaroq") || full.Contains("kelvaroq");
        }

        public static bool IsLmbRuntimePath(string runtimeExe)
        {
            string full = (runtimeExe ?? "").Replace('/', '\\').ToLowerInvariant();
            return full.Contains("larp-more-better") || full.Contains("\\runtimes\\lmb\\");
        }

        public static bool IsClancyRuntimePath(string runtimeExe)
        {
            string full = (runtimeExe ?? "").Replace('/', '\\').ToLowerInvariant();
            string file = Path.GetFileName(full);
            return file.Contains("clancy") || full.Contains("\\clancy\\") || full.Contains("\\clancy-");
        }

        public static string ResolveRuntimeCacheFolderName(string runtimeExe)
        {
            string full = (runtimeExe ?? "").Replace('/', '\\').ToLowerInvariant();
            string file = Path.GetFileName(full);
            if (IsClancyRuntimePath(full)) return "cache_clancy";
            if (IsBogdyRuntimePath(full)) return "cache_bogdy";
            if (IsKelvaroqRuntimePath(full)) return "cache_kelvaroq";
            if (IsLmbRuntimePath(full)) return "cache_lmb";
            if (file.Contains("vodka")) return "cache_vodka";
            if (file.Contains("darner")) return "cache_darner";
            if (file.Contains("nextena") || file.Contains("victory")) return "cache_nextena";
            if (IsLarpAmdRuntimePath(full)) return "cache_larp_amd";
            return "cache";
        }

        private static Dictionary<string, object> QuickCacheEntry(string fullPath)
        {
            return new Dictionary<string, object>
            {
                { "path", fullPath },
                { "exists", Directory.Exists(fullPath) },
                { "bytes", 0L },
                { "fileCount", 0 },
                { "scanned", false }
            };
        }

        public Dictionary<string, object> InspectCachesQuick()
        {
            return new Dictionary<string, object>
            {
                { "cache", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache"))) },
                { "cacheBogdy", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_bogdy"))) },
                { "cacheClancy", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_clancy"))) },
                { "cacheKelvaroq", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_kelvaroq"))) },
                { "cacheLmb", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_lmb"))) },
                { "cacheLarpAmd", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_larp_amd"))) },
                { "cacheNextena", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_nextena"))) },
                { "cacheDarner", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_darner"))) },
                { "cacheVodka", QuickCacheEntry(Path.GetFullPath(Path.Combine(_rootDir, "cache_vodka"))) }
            };
        }

        public Dictionary<string, object> GetHardwareDto()
        {
            bool hagsKnown = true;
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    hagsKnown = key != null && key.GetValue("HwSchMode") != null;
                }
            }
            catch { hagsKnown = false; }

            return new Dictionary<string, object>
            {
                { "gpuName", _hw.GpuName },
                { "vendorId", _hw.VendorId },
                { "vendorTag", _hw.VendorTag },
                { "gpuArch", _hw.GpuArch },
                { "vramGb", _hw.VramGb },
                { "ramGb", _hw.RamGb },
                { "commitLimitGb", _hw.CommitLimitGb },
                { "cpuThreads", _hw.CpuThreads },
                { "isAmd", _hw.IsAmd },
                { "isNvidia", _hw.IsNvidia },
                { "isIntel", _hw.IsIntel },
                { "isAmdRdna4", _hw.IsAmdRdna4 },
                { "isHybridMultiGpu", _hw.IsHybridMultiGpu },
                { "tdrDelay", _hw.TdrDelay },
                { "hagsEnabled", _hw.HagsEnabled },
                { "hagsKnown", hagsKnown },
                { "nvidiaHeapMb", _hw.RecommendNvidiaHeapMb() },
                { "recommendation", _hw.RecommendSummary() }
            };
        }

        public Dictionary<string, object> BuildAutoConfig()
        {
            int rt = RT_AUTO;
            if (_hw.IsAmd && File.Exists(_larpCityExe)) rt = RT_LARPCITY;
            else if (_hw.IsAmd && File.Exists(_larpAmdExe)) rt = RT_LARP_AMD;

            int pt = _hw.RecommendPreloadThreads();
            string workers = pt >= 6 ? "6" : (pt >= 4 ? "4" : "2");

            return new Dictionary<string, object>
            {
                { "titleExe", "" },
                { "runtime", rt },
                { "customRuntime", "" },
                { "console", _hw.RecommendSeriesX() ? "series-x" : "series-s" },
                { "display", "windowed" },
                { "psoBudget", "8" },
                { "workers", workers },
                { "vrs", "0" },
                { "skipIntro", true },
                { "amdWave32", _hw.IsAmd && !_hw.IsAmdRdna4 },
                { "rayTracing", _hw.IsNvidia && _hw.VramGb >= 12.0 },
                { "mfgSm86", _hw.IsNvidia && File.Exists(Path.Combine(_binDir, "sm86", "version.dll")) },
                { "streamBudget", "0" },
                { "modMenu", MOD_MENYOO_ONLY },
                { "pandaMart", false },
                { "hotkey", "119" },
                { "language", "pt-BR" }
            };
        }

        public Dictionary<string, object> ApplyAutoConfig()
        {
            string prevTitle = GetStr(_config, "titleExe", "");
            string prevCustom = GetStr(_config, "customRuntime", "");
            _config = BuildAutoConfig();
            _config["titleExe"] = prevTitle;
            _config["customRuntime"] = prevCustom;
            SaveLauncherIni();
            EmitLog("[Auto-Config] Aplicado perfil otimizado: " + _hw.RecommendSummary());
            return GetConfigDto();
        }

        public Dictionary<string, object> GetConfigDto()
        {
            var copy = new Dictionary<string, object>(_config);
            string titleDir;
            string resolved = ResolveTitleExe(GetStr(copy, "titleExe", ""), out titleDir);
            bool valid = !string.IsNullOrEmpty(resolved) && File.Exists(resolved);
            copy["gameValid"] = valid;
            copy["gameExeName"] = valid ? Path.GetFileName(resolved) : "";
            copy["gameDir"] = valid ? titleDir : "";
            copy["hasSm86"] = File.Exists(Path.Combine(_binDir, "sm86", "version.dll"));
            return copy;
        }

        public Dictionary<string, object> UpdateConfig(Dictionary<string, object> incoming)
        {
            if (incoming == null) throw new ArgumentException("Configuração ausente.");

            int rt = ClampInt(GetInt(incoming, "runtime", GetInt(_config, "runtime", RT_AUTO)), 0, RT_CLANCY);
            string console = GetStr(incoming, "console", "series-s") == "series-x" ? "series-x" : "series-s";
            string display = GetStr(incoming, "display", "windowed") == "borderless" ? "borderless" : "windowed";
            string pso = GetStr(incoming, "psoBudget", "8");
            if (pso != "8" && pso != "16" && pso != "0") pso = "8";
            string workers = GetStr(incoming, "workers", "2");
            if (workers != "2" && workers != "4" && workers != "6") workers = "2";
            string vrs = GetStr(incoming, "vrs", "0");
            if (vrs != "0" && vrs != "1" && vrs != "2") vrs = "0";
            int modMenu = ClampInt(GetInt(incoming, "modMenu", MOD_MENYOO_ONLY), 0, 4);
            string hk = GetStr(incoming, "hotkey", "119");
            if (hk != "119" && hk != "118" && hk != "115" && hk != "120" && hk != "45") hk = "119";
            string lang = GetStr(incoming, "language", "pt-BR");
            if (lang != "pt-BR" && lang != "en-US" && lang != "es-ES" && lang != "fr-FR" && lang != "it-IT" && lang != "tr-TR" && lang != "zh-CN") lang = "pt-BR";

            _config["titleExe"] = GetStr(incoming, "titleExe", GetStr(_config, "titleExe", "")).Trim().Trim('"');
            _config["runtime"] = rt;
            _config["customRuntime"] = GetStr(incoming, "customRuntime", GetStr(_config, "customRuntime", "")).Trim().Trim('"');
            _config["console"] = console;
            _config["display"] = display;
            _config["psoBudget"] = pso;
            _config["workers"] = workers;
            _config["vrs"] = vrs;
            _config["skipIntro"] = GetBool(incoming, "skipIntro", true);
            _config["amdWave32"] = GetBool(incoming, "amdWave32", false);
            _config["rayTracing"] = GetBool(incoming, "rayTracing", false);
            _config["mfgSm86"] = GetBool(incoming, "mfgSm86", false);
            string sbVal = GetStr(incoming, "streamBudget", "0");
            if (sbVal != "0" && sbVal != "2000" && sbVal != "2500" && sbVal != "3000" && sbVal != "3500" && sbVal != "4000") sbVal = "0";
            _config["streamBudget"] = sbVal;
            _config["modMenu"] = modMenu;
            _config["pandaMart"] = GetBool(incoming, "pandaMart", GetBool(_config, "pandaMart", false));
            _config["hotkey"] = hk;
            _config["language"] = lang;

            SaveLauncherIni();
            return GetConfigDto();
        }

        private void LoadLauncherIni()
        {
            if (File.Exists(_gameDirFile))
            {
                try
                {
                    string saved = File.ReadAllText(_gameDirFile).Trim().Trim('"');
                    if (!string.IsNullOrEmpty(saved)) _config["titleExe"] = saved;
                }
                catch { }
            }
            if (!File.Exists(_launcherIniPath)) return;
            try
            {
                foreach (string rawLine in File.ReadAllLines(_launcherIniPath))
                {
                    int eq = rawLine.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = rawLine.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = rawLine.Substring(eq + 1).Trim();
                    int num;
                    if (k == "runtime" && int.TryParse(v, out num)) _config["runtime"] = ClampInt(num, 0, RT_CLANCY);
                    else if (k == "title_exe" && !string.IsNullOrEmpty(v)) _config["titleExe"] = v;
                    else if (k == "custom_runtime") _config["customRuntime"] = v;
                    else if (k == "console") _config["console"] = (v == "series-x") ? "series-x" : "series-s";
                    else if (k == "display") _config["display"] = (v == "borderless") ? "borderless" : "windowed";
                    else if (k == "pso_budget") _config["psoBudget"] = (v == "16" || v == "0") ? v : "8";
                    else if (k == "workers") _config["workers"] = (v == "4" || v == "6") ? v : "2";
                    else if (k == "vrs") _config["vrs"] = (v == "1" || v == "2") ? v : "0";
                    else if (k == "skip_intro") _config["skipIntro"] = (v != "0");
                    else if (k == "amd_wave32") _config["amdWave32"] = (v == "1");
                    else if (k == "ray_tracing") _config["rayTracing"] = (v == "1");
                    else if (k == "mfg_sm86") _config["mfgSm86"] = (v == "1");
                    else if (k == "stream_budget") _config["streamBudget"] = (v == "2000" || v == "2500" || v == "3000" || v == "3500" || v == "4000") ? v : "0";
                    else if (k == "mod_menu" && int.TryParse(v, out num)) _config["modMenu"] = ClampInt(num, 0, 4);
                    else if (k == "pandamart") _config["pandaMart"] = (v == "1");
                    else if (k == "hotkey") _config["hotkey"] = v;
                    else if (k == "language") _config["language"] = v;
                }
            }
            catch { }
        }

        public void SaveLauncherIni()
        {
            string dir;
            string resolvedExe = ResolveTitleExe(GetStr(_config, "titleExe", ""), out dir);
            if (!string.IsNullOrEmpty(dir))
            {
                try { File.WriteAllText(_gameDirFile, dir + Environment.NewLine, Encoding.UTF8); } catch { }
            }

            var sb = new StringBuilder();
            sb.AppendLine("schema=2");
            if (!string.IsNullOrEmpty(resolvedExe)) sb.AppendLine("title_exe=" + resolvedExe);
            sb.AppendLine("runtime=" + GetInt(_config, "runtime", RT_AUTO));
            sb.AppendLine("custom_runtime=" + GetStr(_config, "customRuntime", ""));
            sb.AppendLine("console=" + GetStr(_config, "console", "series-s"));
            sb.AppendLine("display=" + GetStr(_config, "display", "windowed"));
            sb.AppendLine("pso_budget=" + GetStr(_config, "psoBudget", "8"));
            sb.AppendLine("workers=" + GetStr(_config, "workers", "2"));
            sb.AppendLine("vrs=" + GetStr(_config, "vrs", "0"));
            sb.AppendLine("skip_intro=" + (GetBool(_config, "skipIntro", true) ? "1" : "0"));
            sb.AppendLine("amd_wave32=" + (GetBool(_config, "amdWave32", false) ? "1" : "0"));
            sb.AppendLine("ray_tracing=" + (GetBool(_config, "rayTracing", false) ? "1" : "0"));
            sb.AppendLine("mfg_sm86=" + (GetBool(_config, "mfgSm86", false) ? "1" : "0"));
            sb.AppendLine("stream_budget=" + GetStr(_config, "streamBudget", "0"));
            sb.AppendLine("mod_menu=" + GetInt(_config, "modMenu", MOD_MENYOO_ONLY));
            sb.AppendLine("pandamart=" + (GetBool(_config, "pandaMart", false) ? "1" : "0"));
            sb.AppendLine("hotkey=" + GetStr(_config, "hotkey", "119"));
            sb.AppendLine("language=" + GetStr(_config, "language", "pt-BR"));
            AtomicWriteText(_launcherIniPath, sb.ToString());

            ApplyMenyooConfigFile(_menyooConfigPath);
        }

        private void ApplyMenyooConfigFile(string cfgPath)
        {
            if (!File.Exists(cfgPath)) return;
            try
            {
                string hk = GetStr(_config, "hotkey", "119");
                string lang = GetStr(_config, "language", "pt-BR");
                string ini = File.ReadAllText(cfgPath, Encoding.UTF8);
                ini = Regex.Replace(ini, @"(?m)^open_key\s*=.*$", "open_key = " + hk);
                if (Regex.IsMatch(ini, @"(?m)^language\s*="))
                    ini = Regex.Replace(ini, @"(?m)^language\s*=.*$", "language = " + lang);
                else
                    ini = ini.TrimEnd() + Environment.NewLine + Environment.NewLine + "[ui]" + Environment.NewLine + "language = " + lang + Environment.NewLine;
                AtomicWriteText(cfgPath, ini);
            }
            catch { }
        }

        public List<Dictionary<string, object>> GetRuntimeCards()
        {
            string customPath = GetStr(_config, "customRuntime", "");
            string autoPath = _hw.IsNvidia && File.Exists(_darnerExe) ? _darnerExe : _nextenaExe;
            var list = new List<Dictionary<string, object>>();

            list.Add(MakeRtCard(RT_AUTO, "Automático (GPU)", "Auto", "Seleciona Darner em NVIDIA RTX e Nextena em AMD/Intel.", "Dinâmico", "AMD / NVIDIA / Intel", autoPath, _hw.IsIntel || (!_hw.IsAmd && !_hw.IsNvidia)));
            list.Add(MakeRtCard(RT_NEXTENA, "Nextena v1.2.0", "Nextena v1.2.0", "Zero-Preload, Fast LIFO Texture Streaming, No-Wait, VRS Hardware e cache_nextena isolado.", "v1.2.0", "AMD / NVIDIA", _nextenaExe, false));
            list.Add(MakeRtCard(RT_DARNER, "Darner v2026.12.12.03", "Darner 12.12", "Zero-Preload portátil (DARNER_HOME), DLSS/FSR, DualSense, Heap NV e cache_darner isolado.", "v2026.12.12.03", "NVIDIA / AMD", _darnerExe, _hw.IsNvidia));
            list.Add(MakeRtCard(RT_LARPCITY, "LarpCity v1.3.1-amd", "LarpCity v1.3.1", "Estável com menu F10 PT-BR, FSR 4/3.1, MVFG 2x–4x, mods completos e cache\\ dedicado.", "v1.3.1-amd", "AMD / NVIDIA", _larpCityExe, false));
            list.Add(MakeRtCard(RT_VICTORY_BOGDY, "VIctory-Bogdy v2.6.0", "VIctory-Bogdy 2.6", "AMD Radeon: menos stutters ≥100ms, barreira noturna anti-flicker, rede pós-hang GPU e cache_bogdy isolado.", "v2.6.0", "AMD / NVIDIA", _bogdyExe, false));
            list.Add(MakeRtCard(RT_LMB, "larp-more-better v0.8.1", "LMB v0.8.1", "Reparo de texturas em streaming (12 GB+ VRAM), fix reflexos cromados/espelhos, sombras D16_S8, hdr-larp v1.6.0 e cache_lmb.", "v0.8.1", "AMD / NVIDIA", _lmbExe, false));
            list.Add(MakeRtCard(RT_KELVAROQ, "Kelvaroq v0.3.1-test.46", "Kelvaroq 0.3.1", "Engine Rust moderna (GPL-3.0) com AMD FPS Fix automático (INDIRECT_GUARD=0), FSR/DLSS/XeSS e cache_kelvaroq isolado.", "0.3.1-test.46", "AMD / NVIDIA / Arc", _kelvaroqExe, false));
            list.Add(MakeRtCard(RT_LARP_AMD, "larp-amd v4.7.3", "larp-amd 4.7.3", "Build dedicada AMD Radeon (iceboerg00) com cache_larp_amd isolado, wave_lanes nativo RDNA 3 e Anti-Lag 2.", "v4.7.3", "AMD Radeon", _larpAmdExe, false));
            bool isVodkaRdna = !string.IsNullOrEmpty(_vodkaExe) && _vodkaExe.ToLowerInvariant().Contains("rdna");
            list.Add(MakeRtCard(
                RT_VODKA,
                isVodkaRdna ? "VODKA-RDNA v1.5.0-pre.2" : "VODKA v0.7.7",
                isVodkaRdna ? "VODKA-RDNA 1.5.0" : "VODKA v0.7.7",
                isVodkaRdna
                    ? "Build AMD RDNA 2/3/4 (+33,5% FPS passes GPU, XeSS 6x FG, FSR 3.1/4, pool 40k, Even Pacing, cache_vodka)."
                    : "NVIDIA DLSS/FG + MFG sm86 (RTX 20/30), Ray Reconstruction, cache_vodka, Even Pacing, F9/F10 e FOV.",
                isVodkaRdna ? "v1.5.0-pre.2" : "v0.7.7",
                isVodkaRdna ? "AMD Radeon RDNA" : "NVIDIA / AMD",
                _vodkaExe,
                _hw.IsAmd && isVodkaRdna));
            list.Add(MakeRtCard(
                RT_CLANCY,
                "Clancy v2.1.0",
                "Clancy v2.1.0",
                "Clancy v2.1.0 (ka1qux): correção dos freezes da 2.0, FSR 4 Lite/INT8, XeSS FG 2x-4x, render neural RX 7000/9000, cache 2 GB texturas, VISE nativo (mods\\vise) e cache_clancy isolado.",
                "v2.1.0",
                "AMD / NVIDIA / Arc",
                _clancyExe,
                false));
            list.Add(MakeRtCard(RT_CUSTOM, "Personalizado (.exe)", "Personalizado", "Qualquer executável compatível externo escolhido manualmente.", "Externo", "Qualquer GPU", customPath, false));

            return list;
        }

        private Dictionary<string, object> MakeRtCard(int idx, string name, string shortName, string desc, string version, string compat, string path, bool rec)
        {
            bool exists = !string.IsNullOrEmpty(path) && File.Exists(path);
            string origin = "Não encontrado";
            if (exists)
            {
                origin = path.StartsWith(_binDir, StringComparison.OrdinalIgnoreCase) ? "Pacote embutido" : "Pasta do usuário";
            }
            return new Dictionary<string, object>
            {
                { "index", idx },
                { "name", name },
                { "shortName", shortName },
                { "description", desc },
                { "version", version },
                { "compatibility", compat },
                { "installed", exists },
                { "recommended", rec },
                { "resolvedPath", path ?? "" },
                { "origin", origin }
            };
        }

        public List<Dictionary<string, object>> GetModModeCards()
        {
            return new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { { "index", MOD_MENYOO_ONLY }, { "name", "Menyoo DX12 v4.1.2" }, { "shortName", "Menyoo v4.1.2" }, { "description", "Apenas Menyoo SDK v5 com MarketEmpireSensor v3.2 BuckMe $1B (Kerosene/VISE desativados)." }, { "shortcut", "F8 / RB + Baixo" } },
                new Dictionary<string, object> { { "index", MOD_KEROSENE_ONLY }, { "name", "Kerosene v0.10.1" }, { "shortName", "Kerosene" }, { "description", "Apenas Kerosene via ViceHook 0.3.2 (Menyoo desativado — zero conflito)." }, { "shortcut", "F4 / RB + Esq" } },
                new Dictionary<string, object> { { "index", MOD_VISE_ONLY }, { "name", "VISE v0.9.10 Menu" }, { "shortName", "VISE v0.9.10" }, { "description", "Menu VISE v0.9.10 (PT-BR) + ViceHook 0.30.0 + VFS XML/PSIN + Luau + Textures + DualSense." }, { "shortcut", "F4 / L1 + Dir" } },
                new Dictionary<string, object> { { "index", MOD_MENYOO_PLUS_VISE_SCRIPTS }, { "name", "Menyoo + VISE Scripts/VFS" }, { "shortName", "Menyoo + VISE" }, { "description", "Menyoo v4.1.2 como menu único + motor Luau/VFS do VISE (vise-menu.asi desativado)." }, { "shortcut", "F8 / RB + Baixo" } },
                new Dictionary<string, object> { { "index", MOD_NONE }, { "name", "Nenhum Mod Menu" }, { "shortName", "Jogo Limpo" }, { "description", "Todos os mod menus desativados (mantém apenas jogo e MediaRadio)." }, { "shortcut", "Mod Menu OFF" } }
            };
        }

        private static string FindPandaMartDllInDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";
            string v65 = Path.Combine(dir, "phonemod-v6.5.dll");
            if (File.Exists(v65)) return v65;
            string v6 = Path.Combine(dir, "phonemod-v6.dll");
            if (File.Exists(v6)) return v6;
            return "";
        }

        public Dictionary<string, object> GetSuiteStatus()
        {
            string pmSource = ResolvePandaMartSourceDir();
            bool hasPm = !string.IsNullOrEmpty(FindPandaMartDllInDir(pmSource)) || File.Exists(Path.Combine(_binDir, "pandamart", "phonemod-v6.5.dll"));
            bool d, n, l;
            string rtExe = ResolveRuntimeExe(out d, out n, out l);
            string rtDir = !string.IsNullOrEmpty(rtExe) && File.Exists(rtExe) ? (Path.GetDirectoryName(rtExe) ?? _binDir) : _binDir;
            string nativeModsDir = ResolveNativeModsDir(rtDir, _rootDir, l);
            string viseRootDir = IsClancyRuntimePath(rtExe) ? ResolveViseRootDir(rtDir, nativeModsDir) : rtDir;
            bool viEmotesInRt = IsViEmotesInstalledInDir(viseRootDir) || IsViEmotesInstalledInDir(rtDir);
            string viEmotesZip = ResolveViEmotesZipPath();
            bool hasViEmotes = viEmotesInRt || !string.IsNullOrEmpty(viEmotesZip);
            var communityMods = DetectCommunityMods(rtDir, nativeModsDir);
            return new Dictionary<string, object>
            {
                { "hasMarketEmpirePlugin", File.Exists(Path.Combine(_binDir, "menyooStuff", "plugins", "MarketEmpireSensor.dll")) || File.Exists(_marketEmpireSensorSrc) },
                { "hasMarketEmpireApp", File.Exists(_marketEmpireExe) },
                { "hasMediaRadioDll", File.Exists(Path.Combine(_rootDir, "mods", "MediaRadioSensor.dll")) },
                { "hasMediaRadioApp", File.Exists(_mediaRadioExe) },
                { "hasIcons", File.Exists(_iconsInstallerExe) },
                { "hasVise", File.Exists(Path.Combine(_binDir, "vise", "vise_core.dll")) },
                { "hasHdr", File.Exists(Path.Combine(_binDir, "reshade-addons", "larp-hdr.addon64")) },
                { "hasPandaMart", hasPm },
                { "pandaMartSource", hasPm ? pmSource : "" },
                { "pandaMartEnabled", GetBool(_config, "pandaMart", false) },
                { "hasViEmotes", hasViEmotes },
                { "viEmotesInActiveRuntime", viEmotesInRt },
                { "viEmotesSource", viEmotesInRt ? viseRootDir : viEmotesZip },
                { "communityMods", communityMods }
            };
        }

        public static string ResolveViseRootDir(string runtimeDir, string nativeModsDir)
        {
            if (!string.IsNullOrEmpty(nativeModsDir))
            {
                string nmVise = Path.Combine(nativeModsDir, "vise");
                if (Directory.Exists(nmVise)) return nmVise;
            }
            if (!string.IsNullOrEmpty(runtimeDir))
            {
                string clean = runtimeDir.TrimEnd('\\', '/');
                if (string.Equals(Path.GetFileName(clean), "bin", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(clean);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        string clancyVise = Path.Combine(parent, "mods", "vise");
                        if (Directory.Exists(clancyVise)) return clancyVise;
                    }
                }
            }
            return runtimeDir ?? "";
        }

        private sealed class CommunityModSpec
        {
            public string Id;
            public string Name;
            public string Version;
            public string Repo;
            public string Kind;
            public string Trigger;
            // Each entry: Item1 = scope ("vise" or "mods"), Item2 = relative path from that root
            public Tuple<string, string>[] Files;
            // Primary files required to consider the mod active (subset of Files; if empty, all Files)
            public Tuple<string, string>[] PrimaryFiles;
        }

        private static readonly CommunityModSpec[] CommunityModSpecs = new[]
        {
            new CommunityModSpec
            {
                Id = "focusLoot", Name = "FocusLoot", Version = "v3.1.3", Repo = "blakceyes/FocusLoot",
                Kind = "VISE/ViceHook ASI", Trigger = "WallQuery 20m + Foco",
                Files = new[] { Tuple.Create("vise", @"plugins\FocusLoot.asi") },
                PrimaryFiles = new[] { Tuple.Create("vise", @"plugins\FocusLoot.asi") }
            },
            new CommunityModSpec
            {
                Id = "larpBot", Name = "larp-bot", Version = "v1.8.4", Repo = "YeokiNoewChi/larp-bot",
                Kind = "VISE Luau", Trigger = "Tracker Hack + Exchange HUD + Clima Vivo",
                Files = new[] { Tuple.Create("vise", @"scripts\tracker_hack.luau"), Tuple.Create("vise", @"scripts\living_weather.luau"), Tuple.Create("vise", @"scripts\exchange_hud.luau") },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\tracker_hack.luau") }
            },
            new CommunityModSpec
            {
                Id = "homeSweetHome", Name = "Home Sweet Home", Version = "v0.4.1", Repo = "sjackp/Home-Sweet-Home",
                Kind = "Native DLL", Trigger = "Ctrl+Shift+F8 / F12",
                Files = new[] { Tuple.Create("mods", "HomeSweetHome.dll") },
                PrimaryFiles = new[] { Tuple.Create("mods", "HomeSweetHome.dll") }
            },
            new CommunityModSpec
            {
                Id = "fishMarket", Name = "Fish Market", Version = "v1.6.4", Repo = "dalthran/fish-market-simple",
                Kind = "VISE ASI", Trigger = "Pesca, guardar e vender em qualquer lugar",
                Files = new[] { Tuple.Create("vise", @"plugins\fish-market.asi") },
                PrimaryFiles = new[] { Tuple.Create("vise", @"plugins\fish-market.asi") }
            },
            new CommunityModSpec
            {
                Id = "webShooters", Name = "GTA-6-Webshooters", Version = "1.0.5", Repo = "dreddsy/GTA-6-Webshooters",
                Kind = "VISE Luau + Overlay RPF", Trigger = "F8 / LB+Dir + RT (Teia)",
                Files = new[] { Tuple.Create("vise", @"scripts\web_swing.luau") },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\web_swing.luau") }
            },
            new CommunityModSpec
            {
                Id = "helpMe", Name = "HelpMe 911", Version = "v1.1.0", Repo = "keiranross/HelpMe",
                Kind = "VISE Luau", Trigger = "Contato 911 no Celular",
                Files = new[] { Tuple.Create("vise", @"scripts\helpme.luau") },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\helpme.luau") }
            },
            new CommunityModSpec
            {
                Id = "fightClub", Name = "Fight Club VI", Version = "v0.3.13-beta", Repo = "eyedeuh/Fight-Club-VI",
                Kind = "Native DLL", Trigger = "3 Clubes após 22h (Abel)",
                Files = new[] { Tuple.Create("mods", "fight_club.dll") },
                PrimaryFiles = new[] { Tuple.Create("mods", "fight_club.dll") }
            },
            new CommunityModSpec
            {
                Id = "leonidaPatrol", Name = "Leonida Patrol", Version = "v1.1.13", Repo = "Winty-Fresh/leonida-patrol-reup",
                Kind = "VISE ASI + Luau", Trigger = "Alt+P / LB+Baixo (Polícia)",
                Files = new[]
                {
                    Tuple.Create("vise", @"scripts\leonida_patrol.luau"),
                    Tuple.Create("vise", @"plugins\leonida_native.asi"),
                    Tuple.Create("vise", @"plugins\leonida_rs.asi"),
                    Tuple.Create("vise", @"plugins\leonida_ui.asi")
                },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\leonida_patrol.luau"), Tuple.Create("vise", @"plugins\leonida_native.asi") }
            },
            new CommunityModSpec
            {
                Id = "spotifyRadio", Name = "Spotify Radio Nativo", Version = "v0.3.4", Repo = "c4k3ss/GTA-VI-Spotify-Radio",
                Kind = "Native ASI (mods\\)", Trigger = "Roda de Rádio · D-Pad Esq + B/X",
                Files = new[] { Tuple.Create("mods", "vi_radio.asi"), Tuple.Create("vise", @"plugins\vi_radio.asi") },
                PrimaryFiles = new[] { Tuple.Create("mods", "vi_radio.asi") }
            },
            new CommunityModSpec
            {
                Id = "theContractor", Name = "The Contractor", Version = "v2.0-beta.9.1", Repo = "ZazaTsar/the-contractor",
                Kind = "VISE ASI + Luau", Trigger = "Celular / RB / Q (Contratos & Disfarces)",
                Files = new[]
                {
                    Tuple.Create("vise", @"scripts\contractor.luau"),
                    Tuple.Create("vise", @"scripts\contractor_cover.luau"),
                    Tuple.Create("vise", @"scripts\contractor_moves.luau"),
                    Tuple.Create("vise", @"plugins\contractor-dress.asi"),
                    Tuple.Create("vise", @"plugins\contractor-helper.dll"),
                    Tuple.Create("vise", @"plugins\contractor-pay.asi"),
                    Tuple.Create("vise", @"plugins\contractor-prone.asi")
                },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\contractor.luau"), Tuple.Create("vise", @"plugins\contractor-pay.asi") }
            },
            new CommunityModSpec
            {
                Id = "enrageVi", Name = "enRAGE VI (Nêmesis)", Version = "v0.1.0-alpha.6", Repo = "peva3/enrage-vi",
                Kind = "VISE Luau + phone-kit v0.3.0", Trigger = "App GRUDGE + Recrutas · F9 Provocar",
                Files = new[]
                {
                    Tuple.Create("vise", @"scripts\enrage_vi.luau"),
                    Tuple.Create("vise", @"scripts\phone_kit_runtime.luau"),
                    Tuple.Create("vise", @"plugins\phone-kit.asi")
                },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\enrage_vi.luau"), Tuple.Create("vise", @"plugins\phone-kit.asi") }
            },
            new CommunityModSpec
            {
                Id = "viEmotes", Name = "VI-Emotes", Version = "v2.0.1", Repo = "skicarver522/VI-Emotes",
                Kind = "VISE ASI + Luau", Trigger = "Segurar B / D-Pad Esq · Y Party Mode",
                Files = new[] { Tuple.Create("vise", @"scripts\vi_emotes.luau"), Tuple.Create("vise", @"plugins\vi-emotes-pose.asi") },
                PrimaryFiles = new[] { Tuple.Create("vise", @"scripts\vi_emotes.luau"), Tuple.Create("vise", @"plugins\vi-emotes-pose.asi") }
            }
        };

        private static List<string> CollectViseRoots(string runtimeDir, string nativeModsDir)
        {
            string rt = runtimeDir ?? "";
            string nm = nativeModsDir ?? "";
            var viseRoots = new List<string>();
            if (!string.IsNullOrEmpty(nm))
            {
                string nmVise = Path.Combine(nm, "vise");
                if (Directory.Exists(nmVise)) viseRoots.Add(nmVise);
            }
            if (!string.IsNullOrEmpty(rt))
            {
                string cleanRt = rt.TrimEnd('\\', '/');
                if (string.Equals(Path.GetFileName(cleanRt), "bin", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(cleanRt);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        string clancyVise = Path.Combine(parent, "mods", "vise");
                        if (Directory.Exists(clancyVise) && !viseRoots.Contains(clancyVise)) viseRoots.Add(clancyVise);
                    }
                }
                if (!viseRoots.Contains(rt)) viseRoots.Add(rt);
            }
            return viseRoots;
        }

        private static List<string> CollectNativeModsRoots(string runtimeDir, string nativeModsDir)
        {
            var roots = new List<string>();
            if (!string.IsNullOrEmpty(nativeModsDir)) roots.Add(nativeModsDir);
            if (!string.IsNullOrEmpty(runtimeDir))
            {
                string sub = Path.Combine(runtimeDir, "mods");
                if (!roots.Contains(sub)) roots.Add(sub);
            }
            return roots;
        }

        public static Dictionary<string, object> DetectCommunityMods(string runtimeDir, string nativeModsDir)
        {
            string rt = runtimeDir ?? "";
            string nm = nativeModsDir ?? "";
            var viseRoots = CollectViseRoots(rt, nm);
            var modRoots = CollectNativeModsRoots(rt, nm);

            Func<string, string, bool, bool> hasSpecFile = (scope, relPath, checkDisabled) =>
            {
                string suffix = checkDisabled ? ".disabled" : "";
                var list = scope == "mods" ? modRoots : viseRoots;
                foreach (string root in list)
                {
                    if (!string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, relPath + suffix)))
                        return true;
                }
                return false;
            };

            var items = new List<Dictionary<string, object>>(CommunityModSpecs.Length);
            int enabledCount = 0;
            int installedCount = 0;

            foreach (var spec in CommunityModSpecs)
            {
                bool allActive = true;
                bool anyPresent = false;
                if (spec.Id == "spotifyRadio")
                {
                    bool actMods = hasSpecFile("mods", "vi_radio.asi", false);
                    bool actPlug = hasSpecFile("vise", @"plugins\vi_radio.asi", false);
                    bool disMods = hasSpecFile("mods", "vi_radio.asi", true);
                    bool disPlug = hasSpecFile("vise", @"plugins\vi_radio.asi", true);
                    allActive = actMods || actPlug;
                    anyPresent = allActive || disMods || disPlug;
                }
                else
                {
                    var primaries = (spec.PrimaryFiles != null && spec.PrimaryFiles.Length > 0) ? spec.PrimaryFiles : spec.Files;
                    foreach (var pf in primaries)
                    {
                        bool act = hasSpecFile(pf.Item1, pf.Item2, false);
                        bool dis = hasSpecFile(pf.Item1, pf.Item2, true);
                        if (!act) allActive = false;
                        if (act || dis) anyPresent = true;
                    }
                }

                string state = allActive ? "enabled" : (anyPresent ? "disabled" : "missing");
                if (allActive) enabledCount++;
                if (anyPresent) installedCount++;

                items.Add(new Dictionary<string, object>
                {
                    { "id", spec.Id },
                    { "name", spec.Name },
                    { "version", spec.Version },
                    { "repo", spec.Repo },
                    { "kind", spec.Kind },
                    { "trigger", spec.Trigger },
                    { "installed", anyPresent },
                    { "enabled", allActive },
                    { "state", state }
                });
            }

            return new Dictionary<string, object>
            {
                { "enabledCount", enabledCount },
                { "installedCount", installedCount },
                { "totalCount", items.Count },
                { "runtimeDir", rt },
                { "nativeModsDir", nm },
                { "items", items }
            };
        }

        public static bool ToggleCommunityModInDirs(string modId, bool enable, string runtimeDir, string nativeModsDir)
        {
            CommunityModSpec spec = null;
            foreach (var s in CommunityModSpecs)
            {
                if (string.Equals(s.Id, modId, StringComparison.Ordinal)) { spec = s; break; }
            }
            if (spec == null)
                throw new ArgumentException("Mod desconhecido: " + (modId ?? ""));

            var viseRoots = CollectViseRoots(runtimeDir, nativeModsDir);
            var modRoots = CollectNativeModsRoots(runtimeDir, nativeModsDir);
            bool touched = false;

            foreach (var f in spec.Files)
            {
                var roots = f.Item1 == "mods" ? modRoots : viseRoots;
                foreach (string root in roots)
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    string act = Path.Combine(root, f.Item2);
                    string dis = act + ".disabled";
                    if (enable)
                    {
                        if (!File.Exists(act) && File.Exists(dis))
                        {
                            File.Move(dis, act);
                            touched = true;
                        }
                        else if (File.Exists(act))
                        {
                            touched = true;
                        }
                    }
                    else
                    {
                        if (File.Exists(act))
                        {
                            if (File.Exists(dis)) File.Delete(dis);
                            File.Move(act, dis);
                            touched = true;
                        }
                        else if (File.Exists(dis))
                        {
                            touched = true;
                        }
                    }
                }
            }
            return touched;
        }

        public Dictionary<string, object> ToggleCommunityMod(string modId, bool enable)
        {
            // Refuse toggling while game/emulator holds locks on .dll/.asi files
            foreach (string procName in new[] { "vodka", "clancy", "larp", "game_scarlett_master" })
            {
                try
                {
                    if (Process.GetProcessesByName(procName).Length > 0)
                        throw new InvalidOperationException("Feche o jogo antes de ativar ou desativar mods.");
                }
                catch (InvalidOperationException) { throw; }
                catch { }
            }

            CommunityModSpec spec = null;
            foreach (var s in CommunityModSpecs)
            {
                if (string.Equals(s.Id, modId, StringComparison.Ordinal)) { spec = s; break; }
            }
            if (spec == null)
                throw new ArgumentException("Mod desconhecido: " + (modId ?? ""));

            // Apply consistently across active emulator + all detected user emulators (VODKA-RDNA, Clancy, LMB, Larp)
            var targets = new List<Tuple<string, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, bool> addExeTarget = (exePath, isLarpFamily) =>
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return;
                string rDir = Path.GetDirectoryName(exePath) ?? "";
                if (string.IsNullOrEmpty(rDir) || !seen.Add(rDir)) return;
                string nmDir = ResolveNativeModsDir(rDir, _rootDir, isLarpFamily);
                targets.Add(Tuple.Create(rDir, nmDir));
            };

            bool d, n, l;
            addExeTarget(ResolveRuntimeExe(out d, out n, out l), l);
            addExeTarget(_vodkaExe, true);
            addExeTarget(_clancyExe, true);
            addExeTarget(_lmbExe, true);
            addExeTarget(_larpCityExe, true);

            int synced = 0;
            foreach (var t in targets)
            {
                try
                {
                    if (ToggleCommunityModInDirs(modId, enable, t.Item1, t.Item2)) synced++;
                }
                catch (IOException)
                {
                    throw new InvalidOperationException("Arquivo em uso ao alterar " + spec.Name + ". Feche o jogo e tente novamente.");
                }
            }

            if (synced == 0)
                throw new InvalidOperationException(spec.Name + " não foi encontrado nos emuladores instalados.");

            string msg = spec.Name + (enable ? " ativado" : " desativado") + " em " + synced + " emulador(es).";
            EmitLog("[Mods] " + msg);
            return new Dictionary<string, object>
            {
                { "ok", true },
                { "id", spec.Id },
                { "enabled", enable },
                { "syncedEmulators", synced },
                { "message", msg },
                { "suite", GetSuiteStatus() }
            };
        }

        public static bool IsViEmotesInstalledInDir(string runtimeDir)
        {
            if (string.IsNullOrEmpty(runtimeDir)) return false;
            return File.Exists(Path.Combine(runtimeDir, "plugins", "vi-emotes-pose.asi")) &&
                   File.Exists(Path.Combine(runtimeDir, "scripts", "vi_emotes.luau"));
        }

        public string ResolveViEmotesZipPath()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string downloads = Path.Combine(userProfile, "Downloads");
            var candidates = new[]
            {
                Path.Combine(downloads, "VI-Emotes-v2.0.1", "VI-Emotes-v2.0.1.zip"),
                Path.Combine(downloads, "VI-Emotes-v2.0.1.zip"),
                Path.Combine(downloads, "VI-Emotes-v1.2.1", "VI-Emotes-v1.2.1.zip"),
                Path.Combine(downloads, "VI-Emotes-v1.2.1.zip"),
                Path.Combine(_rootDir, "mods", "VI-Emotes-v2.0.1.zip")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return "";
        }

        public static int ExtractViEmotesZipToRuntime(string zipPath, string runtimeDir)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                throw new FileNotFoundException("Pacote VI-Emotes ZIP não encontrado.", zipPath);
            if (string.IsNullOrEmpty(runtimeDir))
                throw new ArgumentException("Diretório do runtime inválido.");

            string rtFull = Path.GetFullPath(runtimeDir).TrimEnd('\\') + "\\";
            Directory.CreateDirectory(runtimeDir);

            int extracted = 0;
            bool sawPoseAsi = false;
            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string rel = entry.FullName.Replace('/', '\\').TrimStart('\\');
                    string dst = Path.GetFullPath(Path.Combine(runtimeDir, rel));
                    if (!dst.StartsWith(rtFull, StringComparison.OrdinalIgnoreCase))
                        throw new UnauthorizedAccessException("Caminho inválido detectado no pacote VI-Emotes: " + entry.FullName);

                    string parent = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    if (rel.Equals("plugins\\vi-emotes-pose.asi", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] hdr = new byte[2];
                        using (var es = entry.Open())
                        {
                            if (es.Read(hdr, 0, 2) != 2 || hdr[0] != 0x4D || hdr[1] != 0x5A)
                                throw new InvalidOperationException("vi-emotes-pose.asi falhou na verificação de cabeçalho PE (MZ).");
                        }
                        sawPoseAsi = true;
                    }

                    // Skip overwriting identical unmodified files to avoid unnecessary SSD writes
                    if (File.Exists(dst))
                    {
                        try
                        {
                            var fi = new FileInfo(dst);
                            if (fi.Length == entry.Length && Math.Abs((fi.LastWriteTimeUtc - entry.LastWriteTime.UtcDateTime).TotalSeconds) <= 2.0)
                            {
                                extracted++;
                                continue;
                            }
                        }
                        catch { }
                    }
                    System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, dst, true);
                    extracted++;
                }
            }

            if (!sawPoseAsi)
                throw new InvalidOperationException("Pacote VI-Emotes não contém plugins\\vi-emotes-pose.asi.");
            return extracted;
        }

        public Dictionary<string, object> InstallViEmotes()
        {
            if (IsGameRunning) throw new InvalidOperationException("Feche o jogo antes de instalar/sincronizar VI-Emotes.");
            bool d, n, l;
            string rtExe = ResolveRuntimeExe(out d, out n, out l);
            string rtDir = !string.IsNullOrEmpty(rtExe) && File.Exists(rtExe) ? (Path.GetDirectoryName(rtExe) ?? _binDir) : _binDir;
            string nativeModsDir = ResolveNativeModsDir(rtDir, _rootDir, l);
            string targetViseDir = IsClancyRuntimePath(rtExe) ? Path.Combine(nativeModsDir, "vise") : rtDir;
            if (!Directory.Exists(rtDir))
                throw new InvalidOperationException("Pasta do emulador ativo não encontrada: " + rtDir);

            string zipPath = ResolveViEmotesZipPath();
            bool downloaded = false;
            if (string.IsNullOrEmpty(zipPath))
            {
                string dlDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "VI-Emotes-v2.0.1");
                Directory.CreateDirectory(dlDir);
                zipPath = Path.Combine(dlDir, "VI-Emotes-v2.0.1.zip");
                string tmpZip = zipPath + ".part";
                EmitLog("[VI-Emotes v2.0.1] Baixando pacote oficial de github.com/skicarver522/VI-Emotes...");
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                    using (var wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "MenyooInstantLauncher/" + Program.AppVersion);
                        wc.DownloadFile("https://github.com/skicarver522/VI-Emotes/releases/download/v2.0.1/VI-Emotes-v2.0.1.zip", tmpZip);
                    }
                    if (File.Exists(zipPath)) File.Delete(zipPath);
                    File.Move(tmpZip, zipPath);
                    downloaded = true;
                }
                catch
                {
                    try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                    throw;
                }
            }

            int count = ExtractViEmotesZipToRuntime(zipPath, targetViseDir);
            EnsureViseOverlayEnabled(Path.Combine(targetViseDir, "vise.ini"));
            EmitLog(string.Format("[VI-Emotes v2.0.1] Sincronizado ({0} arquivos) em {1} (segure B no teclado ou D-Pad Esq no controle).", count, targetViseDir));
            return new Dictionary<string, object>
            {
                { "installed", true },
                { "downloaded", downloaded },
                { "files", count },
                { "targetDir", targetViseDir },
                { "suite", GetSuiteStatus() },
                { "message", string.Format("VI-Emotes v2.0.1 pronto em {0} ({1} arquivos verificados).", targetViseDir, count) }
            };
        }

        public string ResolvePandaMartSourceDir()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string downloads = Path.Combine(userProfile, "Downloads");
            var candidates = new[]
            {
                Path.Combine(_rootDir, "mods", "pandamart"),
                Path.Combine(downloads, "PandaMart-v6.5", "extracted", "mods"),
                Path.Combine(downloads, "PandaMart-v6.5", "mods"),
                Path.Combine(downloads, "PandaMart-v6", "mods"),
                Path.Combine(downloads, "PandaMart", "mods")
            };
            foreach (string c in candidates)
            {
                if (!string.IsNullOrEmpty(FindPandaMartDllInDir(c)))
                    return c;
            }
            return "";
        }

        public static string ResolveNativeModsDir(string runtimeDir, string rootDir, bool isLarp)
        {
            if (!isLarp) return Path.Combine(rootDir, "mods");
            string clean = (runtimeDir ?? "").TrimEnd('\\', '/');
            string leaf = Path.GetFileName(clean);
            if (string.Equals(leaf, "bin", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(clean);
                if (!string.IsNullOrEmpty(parent)) return Path.Combine(parent, "mods");
            }
            return Path.Combine(clean, "mods");
        }

        public string EnsurePandaMartSaveBackup()
        {
            string tid = DetectLocalTitleId();
            if (string.IsNullOrEmpty(tid)) tid = "7952987A";
            string tidDir = Path.Combine(_rootDir, "data", tid);
            string activeSaves = Path.Combine(tidDir, "saves");
            if (!HasCopyableSaveFiles(activeSaves)) return "";

            try
            {
                foreach (string d in Directory.GetDirectories(tidDir, "saves_backup_pandamart_*"))
                {
                    if (HasCopyableSaveFiles(d)) return d;
                }
            }
            catch { }

            string bkpDir = Path.Combine(tidDir, "saves_backup_pandamart_" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            CopyDirectoryPreserveExisting(activeSaves, bkpDir, true);
            EmitLog("[PandaMart v6.5] Backup automático do save criado em: " + bkpDir);
            return bkpDir;
        }

        public Dictionary<string, object> InstallPandaMartV6()
        {
            string managedDir = Path.Combine(_rootDir, "mods", "pandamart");
            Directory.CreateDirectory(managedDir);

            string existingSrc = ResolvePandaMartSourceDir();
            string existingDll = FindPandaMartDllInDir(existingSrc);
            if (!string.IsNullOrEmpty(existingSrc) && !string.IsNullOrEmpty(existingDll) &&
                !string.Equals(Path.GetFullPath(existingSrc).TrimEnd('\\'), Path.GetFullPath(managedDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                string dllName = Path.GetFileName(existingDll);
                File.Copy(existingDll, Path.Combine(managedDir, dllName), true);
                if (string.Equals(dllName, "phonemod-v6.5.dll", StringComparison.OrdinalIgnoreCase))
                {
                    ToggleFileState(Path.Combine(managedDir, "phonemod-v6.dll"), Path.Combine(managedDir, "phonemod-v6.dll.disabled"), false);
                }
                string srcIni = Path.Combine(existingSrc, "pandamart.ini");
                string dstIni = Path.Combine(managedDir, "pandamart.ini");
                if (File.Exists(srcIni) && !File.Exists(dstIni)) File.Copy(srcIni, dstIni, false);
                string srcCat = Path.Combine(existingSrc, "catalog");
                if (Directory.Exists(srcCat)) CopyDirectoryPreserveExisting(srcCat, Path.Combine(managedDir, "catalog"), true);
                string bkp = EnsurePandaMartSaveBackup();
                EmitLog("[PandaMart v6.5] Sincronizado (" + dllName + ") a partir de " + existingSrc + " para " + managedDir);
                return new Dictionary<string, object>
                {
                    { "installed", true },
                    { "source", managedDir },
                    { "backupPath", bkp },
                    { "suite", GetSuiteStatus() },
                    { "message", "PandaMart v6.5 pronto em mods\\pandamart (save protegido com backup)." }
                };
            }

            string managedDll = FindPandaMartDllInDir(managedDir);
            if (!string.IsNullOrEmpty(managedDll))
            {
                string bkp = EnsurePandaMartSaveBackup();
                return new Dictionary<string, object>
                {
                    { "installed", true },
                    { "source", managedDir },
                    { "backupPath", bkp },
                    { "suite", GetSuiteStatus() },
                    { "message", "PandaMart (" + Path.GetFileName(managedDll) + ") já está instalado em mods\\pandamart." }
                };
            }

            string tmpZip = Path.Combine(Path.GetTempPath(), "PandaMart-v6.5-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
            string tmpExtract = Path.Combine(Path.GetTempPath(), "PandaMart-v6.5-ext-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                EmitLog("[PandaMart v6.5] Baixando pacote oficial de github.com/Leering/PandaMart (v6.5)...");
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "MenyooInstantLauncher/" + Program.AppVersion);
                    wc.DownloadFile("https://github.com/Leering/PandaMart/releases/download/v6.5/PandaMart-v6.5.zip", tmpZip);
                }
                System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpExtract);
                string extMods = Path.Combine(tmpExtract, "mods");
                string extDll = FindPandaMartDllInDir(extMods);
                if (string.IsNullOrEmpty(extDll) || !File.Exists(extDll)) throw new InvalidOperationException("phonemod-v6.5.dll não encontrada no pacote baixado.");
                string extDllName = Path.GetFileName(extDll);
                byte[] hdr = new byte[2];
                using (var fs = File.OpenRead(extDll)) { fs.Read(hdr, 0, 2); }
                if (hdr[0] != 0x4D || hdr[1] != 0x5A) throw new InvalidOperationException(extDllName + " falhou na verificação de cabeçalho PE (MZ).");

                string sumsFile = Path.Combine(tmpExtract, "SHA256SUMS.txt");
                if (File.Exists(sumsFile))
                {
                    string actualSha;
                    using (var sha = SHA256.Create())
                    using (var fs = File.OpenRead(extDll))
                    {
                        actualSha = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                    }
                    string sumsText = File.ReadAllText(sumsFile, Encoding.UTF8);
                    if (!sumsText.ToLowerInvariant().Contains(actualSha))
                        throw new InvalidOperationException("SHA-256 de " + extDllName + " não conferiu com SHA256SUMS.txt.");
                }

                File.Copy(extDll, Path.Combine(managedDir, extDllName), true);
                if (string.Equals(extDllName, "phonemod-v6.5.dll", StringComparison.OrdinalIgnoreCase))
                {
                    ToggleFileState(Path.Combine(managedDir, "phonemod-v6.dll"), Path.Combine(managedDir, "phonemod-v6.dll.disabled"), false);
                }
                string extIni = Path.Combine(extMods, "pandamart.ini");
                string dstIni = Path.Combine(managedDir, "pandamart.ini");
                if (File.Exists(extIni) && !File.Exists(dstIni)) File.Copy(extIni, dstIni, false);
                string extCat = Path.Combine(extMods, "catalog");
                if (Directory.Exists(extCat)) CopyDirectoryPreserveExisting(extCat, Path.Combine(managedDir, "catalog"), true);

                string bkp = EnsurePandaMartSaveBackup();
                EmitLog("[PandaMart v6.5] Instalado e verificado com sucesso em: " + managedDir);
                return new Dictionary<string, object>
                {
                    { "installed", true },
                    { "source", managedDir },
                    { "backupPath", bkp },
                    { "suite", GetSuiteStatus() },
                    { "message", "PandaMart v6.5 baixado, verificado (SHA-256) e instalado com backup de save!" }
                };
            }
            finally
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                TryDeleteDirectoryQuiet(tmpExtract);
            }
        }

        public void SyncPandaMartToRuntime(string runtimeDir, bool isLarp, bool pandaMartOn, string explicitSourceDir)
        {
            string nativeModsDir = ResolveNativeModsDir(runtimeDir, _rootDir, isLarp);
            Directory.CreateDirectory(nativeModsDir);

            // Candidate directories where standalone ViceHook.dll conflicts with PandaMart
            var viceHookDirs = new List<string> { nativeModsDir };
            string rtMods = Path.Combine(runtimeDir, "mods");
            if (!string.Equals(Path.GetFullPath(rtMods).TrimEnd('\\'), Path.GetFullPath(nativeModsDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                viceHookDirs.Add(rtMods);
            string centralMods = Path.Combine(_rootDir, "mods");
            if (!string.Equals(Path.GetFullPath(centralMods).TrimEnd('\\'), Path.GetFullPath(nativeModsDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                viceHookDirs.Add(centralMods);

            if (pandaMartOn)
            {
                string srcDir = !string.IsNullOrEmpty(explicitSourceDir) ? explicitSourceDir : ResolvePandaMartSourceDir();
                string srcDll = FindPandaMartDllInDir(srcDir);
                string bundledPatchedDll = FindPandaMartDllInDir(Path.Combine(_binDir, "pandamart"));
                string dllToCopy = (string.IsNullOrEmpty(explicitSourceDir) && !string.IsNullOrEmpty(bundledPatchedDll))
                    ? bundledPatchedDll
                    : srcDll;

                if (string.IsNullOrEmpty(dllToCopy) || !File.Exists(dllToCopy))
                {
                    EmitLog("[PandaMart v6.5] Aviso: ativado na configuração, mas phonemod-v6.5.dll/v6.dll não foi encontrada. Use 'Sincronizar / Verificar PandaMart v6.5' em Mods & Suite.");
                    return;
                }

                string targetDllName = Path.GetFileName(dllToCopy);
                string dstDll = Path.Combine(nativeModsDir, targetDllName);
                string dstDllDis = dstDll + ".disabled";

                // 1) Always guarantee an isolated backup of the active save before running with PandaMart
                EnsurePandaMartSaveBackup();

                // 2) Disable any standalone ViceHook.dll in /mods folders (keep VISE's own <runtimeDir>\ViceHook.dll bridge untouched!)
                int disabledHooks = 0;
                foreach (string d in viceHookDirs)
                {
                    if (!Directory.Exists(d)) continue;
                    string vh = Path.Combine(d, "ViceHook.dll");
                    string vhDis = Path.Combine(d, "ViceHook.dll.pandamart_disabled");
                    if (File.Exists(vh))
                    {
                        ToggleFileState(vh, vhDis, false);
                        disabledHooks++;
                    }
                }

                // 3) Disable older/other PandaMart plugins so only targetDllName (e.g. phonemod-v6.5.dll) is ever active
                try
                {
                    foreach (string f in Directory.GetFiles(nativeModsDir, "phonemod*"))
                    {
                        string fn = Path.GetFileName(f);
                        if (string.Equals(fn, targetDllName, StringComparison.OrdinalIgnoreCase) ||
                            fn.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) ||
                            fn.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (fn.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || fn.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                            ToggleFileState(f, f + ".disabled", false);
                    }
                }
                catch { }

                // 4) Deploy targetDllName, catalog/ and pandamart.ini (preserving user custom pandamart.ini)
                if (File.Exists(dstDllDis)) { try { File.Delete(dstDllDis); } catch { } }
                if (!string.Equals(Path.GetFullPath(dllToCopy), Path.GetFullPath(dstDll), StringComparison.OrdinalIgnoreCase))
                {
                    CopyFileIfChanged(dllToCopy, dstDll);
                }
                string metaSrcDir = !string.IsNullOrEmpty(srcDir) ? srcDir : Path.GetDirectoryName(dllToCopy);
                if (!string.IsNullOrEmpty(metaSrcDir))
                {
                    string srcIni = Path.Combine(metaSrcDir, "pandamart.ini");
                    string dstIni = Path.Combine(nativeModsDir, "pandamart.ini");
                    if (File.Exists(srcIni) && !File.Exists(dstIni)) File.Copy(srcIni, dstIni, false);
                    string srcCat = Path.Combine(metaSrcDir, "catalog");
                    if (Directory.Exists(srcCat)) CopyDirectoryPreserveExisting(srcCat, Path.Combine(nativeModsDir, "catalog"), true);
                }

                EmitLog(string.Format("[PandaMart] Sincronizado {0} em {1} (ViceHook.dll standalone desativado em {2} pasta(s) /mods para evitar conflito).", targetDllName, nativeModsDir, disabledHooks));
            }
            else
            {
                ToggleFileState(Path.Combine(nativeModsDir, "phonemod-v6.5.dll"), Path.Combine(nativeModsDir, "phonemod-v6.5.dll.disabled"), false);
                ToggleFileState(Path.Combine(nativeModsDir, "phonemod-v6.dll"), Path.Combine(nativeModsDir, "phonemod-v6.dll.disabled"), false);
                foreach (string d in viceHookDirs)
                {
                    if (!Directory.Exists(d)) continue;
                    string vh = Path.Combine(d, "ViceHook.dll");
                    string vhDis = Path.Combine(d, "ViceHook.dll.pandamart_disabled");
                    if (!File.Exists(vh) && File.Exists(vhDis))
                        ToggleFileState(vh, vhDis, true);
                }
            }
        }

        /* =====================================================================
           GRAPHICS (settings.ini — 28 keys, preserves comments & unknown keys)
           ===================================================================== */
        public string ResolveSettingsIniPath()
        {
            string tid = DetectLocalTitleId();
            if (string.IsNullOrEmpty(tid)) tid = "7952987A";
            return Path.Combine(_rootDir, "data", tid, "settings.ini");
        }

        public Dictionary<string, object> LoadGraphics()
        {
            string path = ResolveSettingsIniPath();
            var raw = SettingsIniStore.Load(path);
            var clean = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in AllowedGraphicKeys)
            {
                string val;
                clean[key] = raw.TryGetValue(key, out val) ? val : "default";
            }
            return new Dictionary<string, object>
            {
                { "path", path },
                { "exists", File.Exists(path) },
                { "values", clean }
            };
        }

        public Dictionary<string, object> SaveGraphics(Dictionary<string, object> incoming)
        {
            if (incoming == null) throw new ArgumentException("Valores gráficos ausentes.");
            string path = ResolveSettingsIniPath();
            var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var secMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in AllowedGraphicKeys)
            {
                if (incoming.ContainsKey(key) && incoming[key] != null)
                {
                    string v = Convert.ToString(incoming[key]).Trim();
                    if (v.IndexOf('\r') >= 0 || v.IndexOf('\n') >= 0 || v.Length > 40)
                        throw new ArgumentException("Valor inválido para chave gráfica: " + key);
                    updates[key] = string.IsNullOrEmpty(v) ? "default" : v;
                    secMap[key] = PictureKeys.Contains(key) ? "[picture]" : "[untested]";
                }
            }
            SettingsIniStore.SaveMerging(path, updates, secMap);
            EmitLog("[Gráficos] settings.ini atualizado preservando comentários: " + path);
            return LoadGraphics();
        }

        public void OpenSettingsIni()
        {
            string path = ResolveSettingsIniPath();
            if (!File.Exists(path)) SaveGraphics(new Dictionary<string, object> { { "frame_rate", "default" } });
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        /* =====================================================================
           UI PREFERENCES & NAMED PROFILES (launcher-ui.json — Atomic + Schema v1)
           ===================================================================== */
        private Dictionary<string, object> DefaultUiState()
        {
            return new Dictionary<string, object>
            {
                { "schema", 1 },
                { "activeProfileId", "" },
                { "uiPrefs", new Dictionary<string, object>
                    {
                        { "theme", "vice-neon" },
                        { "accentColor", "#FF368F" },
                        { "effectIntensity", "medium" },
                        { "animations", true },
                        { "density", "comfortable" },
                        { "sidebarCollapsed", false },
                        { "lowPowerMode", false },
                        { "showBanner", true },
                        { "windowWidth", 1180 },
                        { "windowHeight", 760 },
                        { "windowMaximized", false }
                    }
                },
                { "profiles", new List<object>() }
            };
        }

        private Dictionary<string, object> LoadUiState()
        {
            var def = DefaultUiState();
            if (!File.Exists(_uiStatePath)) return def;
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var parsed = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(_uiStatePath, Encoding.UTF8));
                if (parsed == null) return def;
                int schema = GetInt(parsed, "schema", 0);
                if (schema != 1)
                {
                    try { File.Copy(_uiStatePath, _uiStatePath + ".schema" + schema + ".bak", true); } catch { }
                    parsed["schema"] = 1;
                }
                if (!parsed.ContainsKey("uiPrefs") || !(parsed["uiPrefs"] is Dictionary<string, object>))
                    parsed["uiPrefs"] = def["uiPrefs"];
                if (!parsed.ContainsKey("profiles"))
                    parsed["profiles"] = new List<object>();
                return parsed;
            }
            catch
            {
                return def;
            }
        }

        public void SaveUiState()
        {
            _uiState["schema"] = 1;
            var ser = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            string json = ser.Serialize(_uiState);
            AtomicWriteText(_uiStatePath, json);
        }

        public Dictionary<string, object> GetUiPrefs()
        {
            return GetDict(_uiState, "uiPrefs");
        }

        public Dictionary<string, object> SaveUiPrefs(Dictionary<string, object> incoming)
        {
            var cur = GetDict(_uiState, "uiPrefs");
            if (incoming != null)
            {
                string[] strKeys = { "theme", "accentColor", "effectIntensity", "density" };
                foreach (string k in strKeys)
                    if (incoming.ContainsKey(k) && incoming[k] != null) cur[k] = Convert.ToString(incoming[k]);
                string[] boolKeys = { "animations", "sidebarCollapsed", "lowPowerMode", "showBanner", "windowMaximized" };
                foreach (string k in boolKeys)
                    if (incoming.ContainsKey(k)) cur[k] = GetBool(incoming, k, false);
                string[] intKeys = { "windowWidth", "windowHeight", "windowX", "windowY" };
                foreach (string k in intKeys)
                    if (incoming.ContainsKey(k)) cur[k] = GetInt(incoming, k, 0);
            }
            _uiState["uiPrefs"] = cur;
            SaveUiState();
            return cur;
        }

        public Dictionary<string, object> SaveProfile(string name, Dictionary<string, object> cfg, Dictionary<string, object> gfx)
        {
            string clean = (name ?? "").Trim();
            if (clean.Length < 1 || clean.Length > 40) throw new ArgumentException("Nome do perfil deve ter entre 1 e 40 caracteres.");

            var profiles = GetList(_uiState, "profiles");
            foreach (object o in profiles)
            {
                var d = o as Dictionary<string, object>;
                if (d != null && string.Equals(GetStr(d, "name", ""), clean, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Já existe um perfil com o nome \"" + clean + "\".");
            }

            string id = "perfil-" + DateTime.UtcNow.Ticks;
            var entry = new Dictionary<string, object>
            {
                { "id", id },
                { "name", clean },
                { "createdAt", DateTime.Now.ToString("o") },
                { "config", cfg ?? new Dictionary<string, object>(_config) },
                { "graphics", gfx ?? LoadGraphics()["values"] }
            };
            profiles.Add(entry);
            _uiState["profiles"] = profiles;
            _uiState["activeProfileId"] = id;
            SaveUiState();
            EmitLog("[Perfil] Salvo perfil nomeado: " + clean);
            return new Dictionary<string, object> { { "profiles", profiles }, { "activeProfileId", id } };
        }

        public Dictionary<string, object> ApplyProfile(string id)
        {
            var profiles = GetList(_uiState, "profiles");
            Dictionary<string, object> target = null;
            foreach (object o in profiles)
            {
                var d = o as Dictionary<string, object>;
                if (d != null && GetStr(d, "id", "") == id) { target = d; break; }
            }
            if (target == null) throw new ArgumentException("Perfil não encontrado.");

            var pCfg = GetDict(target, "config");
            if (pCfg.Count > 0)
            {
                // Preserve current game titleExe if profile had none
                if (string.IsNullOrEmpty(GetStr(pCfg, "titleExe", "")))
                    pCfg["titleExe"] = GetStr(_config, "titleExe", "");
                UpdateConfig(pCfg);
            }
            Dictionary<string, object> pGfx = GetDict(target, "graphics");
            if (pGfx.Count > 0) SaveGraphics(pGfx);

            _uiState["activeProfileId"] = id;
            SaveUiState();
            string name = GetStr(target, "name", "Perfil");
            EmitLog("[Perfil] Aplicado perfil: " + name);
            return new Dictionary<string, object>
            {
                { "config", GetConfigDto() },
                { "graphics", LoadGraphics()["values"] },
                { "summary", "Perfil \"" + name + "\" aplicado com sucesso." }
            };
        }

        public Dictionary<string, object> RenameProfile(string id, string newName)
        {
            string clean = (newName ?? "").Trim();
            if (clean.Length < 1 || clean.Length > 40) throw new ArgumentException("Nome inválido.");
            var profiles = GetList(_uiState, "profiles");
            Dictionary<string, object> target = null;
            foreach (object o in profiles)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                if (GetStr(d, "id", "") == id) target = d;
                else if (string.Equals(GetStr(d, "name", ""), clean, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Já existe outro perfil com esse nome.");
            }
            if (target == null) throw new ArgumentException("Perfil não encontrado.");
            target["name"] = clean;
            SaveUiState();
            return new Dictionary<string, object> { { "profiles", profiles } };
        }

        public Dictionary<string, object> DeleteProfile(string id)
        {
            var profiles = GetList(_uiState, "profiles");
            var next = new List<object>();
            bool removed = false;
            foreach (object o in profiles)
            {
                var d = o as Dictionary<string, object>;
                if (d != null && GetStr(d, "id", "") == id) { removed = true; continue; }
                next.Add(o);
            }
            if (!removed) throw new ArgumentException("Perfil não encontrado.");
            _uiState["profiles"] = next;
            if (GetStr(_uiState, "activeProfileId", "") == id) _uiState["activeProfileId"] = "";
            SaveUiState();
            return new Dictionary<string, object> { { "profiles", next } };
        }

        /* =====================================================================
           VISUAL SAVE MANAGER (Automatic Pre-Backup + Canonical Path Guards)
           ===================================================================== */
        public List<Dictionary<string, object>> ListSaves()
        {
            _saveIndex.Clear();
            var entries = new List<SaveEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string localTid = DetectLocalTitleId();
            if (string.IsNullOrEmpty(localTid)) localTid = "7952987A";
            string localTidRoot = Path.Combine(_rootDir, "data", localTid);

            Action<string, string, string, bool, bool, bool> addIfValid = (path, label, origin, isCur, isBkp, del) =>
            {
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
                string norm = Path.GetFullPath(path).TrimEnd('\\');
                if (seen.Contains(norm)) return;
                try
                {
                    int validCount = 0;
                    long totalBytes = 0;
                    DateTime newest = DateTime.MinValue;
                    foreach (string f in Directory.EnumerateFiles(norm, "*", SearchOption.AllDirectories))
                    {
                        if (!IsCopyableSaveFile(f)) continue;
                        var fi = new FileInfo(f);
                        validCount++;
                        totalBytes += fi.Length;
                        if (fi.LastWriteTimeUtc > newest) newest = fi.LastWriteTimeUtc;
                    }
                    if (validCount == 0) return;
                    seen.Add(norm);
                    entries.Add(new SaveEntry
                    {
                        Label = label,
                        Origin = origin,
                        Path = norm,
                        TitleId = ExtractTitleIdFromPath(norm) ?? localTid,
                        FileCount = validCount,
                        SizeBytes = totalBytes,
                        ModifiedUtc = newest,
                        IsCurrent = isCur,
                        IsBackup = isBkp,
                        Deletable = del
                    });
                }
                catch { }
            };

            // 1) Current active save
            addIfValid(Path.Combine(localTidRoot, "saves"), "Save Ativo do Launcher", "data\\" + localTid + "\\saves", true, false, false);

            // 2) Local backups inside data\<TitleID>\saves_backup_*
            if (Directory.Exists(localTidRoot))
            {
                try
                {
                    foreach (string d in Directory.GetDirectories(localTidRoot, "saves_backup_*"))
                    {
                        string bn = Path.GetFileName(d);
                        addIfValid(d, "Backup (" + bn.Replace("saves_backup_", "") + ")", "data\\" + localTid + "\\" + bn, false, true, true);
                    }
                }
                catch { }
            }

            // 3) External detected save dirs
            Action<string, string> scanBase = (baseData, originTag) =>
            {
                if (string.IsNullOrEmpty(baseData) || !Directory.Exists(baseData)) return;
                try
                {
                    foreach (string tidDir in Directory.GetDirectories(baseData))
                    {
                        if (!IsHexTitleId(Path.GetFileName(tidDir))) continue;
                        string sp = Path.Combine(tidDir, "saves");
                        addIfValid(sp, "Save Detectado (" + originTag + ")", originTag, false, false, false);
                    }
                }
                catch { }
            };

            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localApp))
            {
                scanBase(Path.Combine(localApp, "larp", "data"), "AppData\\larp");
                scanBase(Path.Combine(localApp, "victory", "data"), "AppData\\victory");
                scanBase(Path.Combine(localApp, "darner", "data"), "AppData\\darner");
                scanBase(Path.Combine(localApp, "DexNom Runtime", "state"), "AppData\\DexNom");
            }
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            scanBase(Path.Combine(downloads, "Larp", "data"), "Downloads\\Larp");
            scanBase(Path.Combine(downloads, "larp-amd-fix-4.7.2", "data"), "Downloads\\larp-amd-4.7.2");
            scanBase(Path.Combine(downloads, "larp-amd-fix-4.6.1", "data"), "Downloads\\larp-amd-4.6.1");
            scanBase(Path.Combine(downloads, "data"), "Downloads\\data");

            entries.Sort((a, b) => b.ModifiedUtc.CompareTo(a.ModifiedUtc));
            DateTime maxUtc = entries.Count > 0 ? entries[0].ModifiedUtc : DateTime.MinValue;

            var result = new List<Dictionary<string, object>>();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                e.Id = "save-" + i;
                _saveIndex[e.Id] = e;
                result.Add(new Dictionary<string, object>
                {
                    { "id", e.Id },
                    { "label", e.Label },
                    { "origin", e.Origin },
                    { "path", e.Path },
                    { "titleId", e.TitleId },
                    { "fileCount", e.FileCount },
                    { "sizeBytes", e.SizeBytes },
                    { "modifiedDisplay", e.ModifiedUtc > DateTime.MinValue ? e.ModifiedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "Desconhecida" },
                    { "isCurrent", e.IsCurrent },
                    { "isBackup", e.IsBackup },
                    { "isNewest", maxUtc > DateTime.MinValue && e.ModifiedUtc == maxUtc },
                    { "deletable", e.Deletable }
                });
            }
            return result;
        }

        public static bool IsCopyableSaveFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string name = Path.GetFileName(filePath);
            if (string.IsNullOrEmpty(name)) return false;
            return !name.EndsWith(".log", StringComparison.OrdinalIgnoreCase);
        }

        public static bool HasCopyableSaveFiles(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (IsCopyableSaveFile(f)) return true;
                }
            }
            catch { }
            return false;
        }

        public static int CountCopyableSaveFiles(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
            int count = 0;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (IsCopyableSaveFile(f)) count++;
                }
            }
            catch { }
            return count;
        }

        internal static List<SaveFileSpec> CollectCopyableSaveFiles(string dir)
        {
            var list = new List<SaveFileSpec>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            string rootFull = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                if (!IsCopyableSaveFile(f)) continue;
                string full = Path.GetFullPath(f);
                if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
                var fi = new FileInfo(full);
                list.Add(new SaveFileSpec
                {
                    RelativePath = full.Substring(rootFull.Length),
                    Length = fi.Length
                });
            }
            list.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        public static string ResolveSaveSourceDirectory(string pickedPath, out string titleId)
        {
            titleId = null;
            if (string.IsNullOrWhiteSpace(pickedPath) || !Directory.Exists(pickedPath)) return null;
            string p = pickedPath.Trim().Trim('"').TrimEnd('\\');

            var nestedCandidates = new List<string>();
            foreach (string subRootName in new[] { "data", "state" })
            {
                string subRoot = Path.Combine(p, subRootName);
                if (Directory.Exists(subRoot))
                {
                    try
                    {
                        foreach (string tidDir in Directory.GetDirectories(subRoot))
                        {
                            if (IsHexTitleId(Path.GetFileName(tidDir)))
                                nestedCandidates.Add(Path.Combine(tidDir, "saves"));
                        }
                    }
                    catch { }
                }
            }
            try
            {
                foreach (string tidDir in Directory.GetDirectories(p))
                {
                    if (IsHexTitleId(Path.GetFileName(tidDir)))
                        nestedCandidates.Add(Path.Combine(tidDir, "saves"));
                }
            }
            catch { }

            nestedCandidates.Add(Path.Combine(p, "saves"));

            bool sawNestedSavesDir = false;
            foreach (string c in nestedCandidates)
            {
                if (!Directory.Exists(c)) continue;
                sawNestedSavesDir = true;
                if (HasCopyableSaveFiles(c))
                {
                    titleId = ExtractTitleIdFromPath(c);
                    return Path.GetFullPath(c).TrimEnd('\\');
                }
            }

            // If user selected a parent/emulator folder that already has a nested saves\ folder
            // (empty or .log-only), never fall back to copying sibling files from the parent folder.
            if (!sawNestedSavesDir && HasCopyableSaveFiles(p))
            {
                titleId = ExtractTitleIdFromPath(p);
                return Path.GetFullPath(p).TrimEnd('\\');
            }

            return null;
        }

        private static string DetectLocalTitleIdInRoot(string rootDir)
        {
            string dataDir = Path.Combine(rootDir, "data");
            if (Directory.Exists(dataDir))
            {
                try
                {
                    foreach (string d in Directory.GetDirectories(dataDir))
                    {
                        string name = Path.GetFileName(d);
                        if (IsHexTitleId(name)) return name.ToUpperInvariant();
                    }
                }
                catch { }
            }
            return null;
        }

        private static string BuildUniqueBackupPath(string tidDir)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string basePath = Path.Combine(tidDir, "saves_backup_" + stamp);
            if (!Directory.Exists(basePath) && !File.Exists(basePath)) return basePath;
            for (int i = 1; i <= 999; i++)
            {
                string cand = basePath + "_" + i.ToString("00");
                if (!Directory.Exists(cand) && !File.Exists(cand)) return cand;
            }
            return basePath + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        private static void TryDeleteDirectoryQuiet(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        FileAttributes attrs = File.GetAttributes(f);
                        if ((attrs & FileAttributes.ReadOnly) != 0)
                            File.SetAttributes(f, attrs & ~FileAttributes.ReadOnly);
                    }
                    catch { }
                }
                Directory.Delete(dir, true);
            }
            catch { }
        }

        private static bool IsSubPathOf(string candidateChild, string parentDir)
        {
            string childNorm = Path.GetFullPath(candidateChild).TrimEnd('\\');
            string parentNorm = Path.GetFullPath(parentDir).TrimEnd('\\') + "\\";
            return childNorm.StartsWith(parentNorm, StringComparison.OrdinalIgnoreCase);
        }

        public Dictionary<string, object> BackupCurrentSave(string overrideTitleId)
        {
            string tid = !string.IsNullOrEmpty(overrideTitleId) ? overrideTitleId : (DetectLocalTitleId() ?? "7952987A");
            string tidDir = Path.Combine(_rootDir, "data", tid);
            string curSaves = Path.Combine(tidDir, "saves");
            if (!Directory.Exists(curSaves) || !HasCopyableSaveFiles(curSaves))
                throw new InvalidOperationException("Não há save ativo em data\\" + tid + "\\saves para fazer backup.");

            string bkpDir = BuildUniqueBackupPath(tidDir);
            string bkpName = Path.GetFileName(bkpDir);
            string tmpBkp = Path.Combine(tidDir, ".saves_backup_tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                var files = CollectCopyableSaveFiles(curSaves);
                if (files.Count == 0)
                    throw new InvalidOperationException("Não há save ativo em data\\" + tid + "\\saves para fazer backup.");
                CopySaveFilesToStaging(curSaves, tmpBkp, files, null);
                VerifyStagedSaveFiles(tmpBkp, files, null);
                Directory.Move(tmpBkp, bkpDir);
            }
            catch
            {
                TryDeleteDirectoryQuiet(tmpBkp);
                throw;
            }
            EmitLog("[Save] Backup criado: " + bkpDir);
            return new Dictionary<string, object> { { "backupName", bkpName }, { "path", bkpDir } };
        }

        public Dictionary<string, object> RestoreSaveById(string saveId)
        {
            if (IsGameRunning) throw new InvalidOperationException("Feche o jogo antes de importar ou restaurar um save.");
            SaveEntry entry;
            if (!_saveIndex.TryGetValue(saveId ?? "", out entry))
                throw new ArgumentException("Save não encontrado. Atualize a lista e tente novamente.");
            if (entry.IsCurrent)
                throw new InvalidOperationException("Este já é o save ativo.");
            return ImportSaveFromDirectory(entry.Path, entry.TitleId);
        }

        public Dictionary<string, object> ImportSaveFromDirectory(string sourceDir, string titleId)
        {
            if (IsGameRunning) throw new InvalidOperationException("Feche o jogo antes de importar um save.");
            return ImportSaveFromDirectoryCore(_rootDir, sourceDir, titleId, false, EmitLog, SaveImportTestHook);
        }

        private static void CopySaveFilesToStaging(string sourceFull, string stagingDir, List<SaveFileSpec> expectedFiles, Action<string> faultHook)
        {
            Directory.CreateDirectory(stagingDir);
            for (int i = 0; i < expectedFiles.Count; i++)
            {
                if (faultHook != null && i == 0) faultHook("copy");
                SaveFileSpec spec = expectedFiles[i];
                string srcFile = Path.Combine(sourceFull, spec.RelativePath);
                string dstFile = Path.Combine(stagingDir, spec.RelativePath);
                string dstParent = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstParent)) Directory.CreateDirectory(dstParent);
                File.Copy(srcFile, dstFile, true);
            }
        }

        private static void VerifyStagedSaveFiles(string stagingDir, List<SaveFileSpec> expectedFiles, Action<string> faultHook)
        {
            if (faultHook != null) faultHook("verify");
            if (expectedFiles == null || expectedFiles.Count == 0)
                throw new InvalidOperationException("Nenhum arquivo válido foi copiado para a pasta temporária.");

            int stagedCount = 0;
            foreach (string f in Directory.EnumerateFiles(stagingDir, "*", SearchOption.AllDirectories))
            {
                if (!IsCopyableSaveFile(f))
                    throw new IOException("Arquivo não aceito pela regra de cópia encontrado no staging: " + Path.GetFileName(f));
                stagedCount++;
            }
            if (stagedCount != expectedFiles.Count)
                throw new IOException(string.Format("Verificação do staging falhou: esperados {0} arquivo(s), copiados {1}.", expectedFiles.Count, stagedCount));

            for (int i = 0; i < expectedFiles.Count; i++)
            {
                SaveFileSpec spec = expectedFiles[i];
                string stagedFile = Path.Combine(stagingDir, spec.RelativePath);
                if (!File.Exists(stagedFile))
                    throw new IOException("Arquivo esperado ausente após cópia temporária: " + spec.RelativePath);
                long actualLen = new FileInfo(stagedFile).Length;
                if (actualLen != spec.Length)
                    throw new IOException(string.Format("Tamanho divergente após cópia temporária em {0}: esperado {1} B, obtido {2} B.", spec.RelativePath, spec.Length, actualLen));
            }
        }

        public static Dictionary<string, object> ImportSaveFromDirectoryCore(
            string rootDir,
            string sourceDir,
            string titleId,
            bool requireExplicitOrLocalTitleId,
            Action<string> emitLog,
            Action<string> faultHook)
        {
            if (string.IsNullOrEmpty(rootDir))
                throw new ArgumentException("Diretório raiz do launcher inválido.");
            if (string.IsNullOrEmpty(sourceDir) || !Directory.Exists(sourceDir))
                throw new ArgumentException("Pasta de save inválida.");

            // 1) Resolve source directory and verify accepted (non-.log) files BEFORE touching active save
            string resolvedTid;
            string resolvedSource = ResolveSaveSourceDirectory(sourceDir, out resolvedTid);
            if (string.IsNullOrEmpty(resolvedSource))
                throw new InvalidOperationException("Nenhum arquivo de save válido encontrado na pasta selecionada (pastas vazias ou contendo apenas arquivos .log são recusadas). O save ativo não foi alterado.");

            string tid = !string.IsNullOrEmpty(titleId)
                ? titleId.Trim().ToUpperInvariant()
                : (resolvedTid ?? ExtractTitleIdFromPath(sourceDir) ?? DetectLocalTitleIdInRoot(rootDir));
            if (string.IsNullOrEmpty(tid))
            {
                if (requireExplicitOrLocalTitleId)
                    throw new InvalidOperationException("Não foi possível identificar o ID do título para este save.");
                tid = "7952987A";
            }

            string tidDir = Path.Combine(rootDir, "data", tid);
            string destSaves = Path.Combine(tidDir, "saves");
            string srcFull = Path.GetFullPath(resolvedSource).TrimEnd('\\');
            string destFull = Path.GetFullPath(destSaves).TrimEnd('\\');

            if (string.Equals(srcFull, destFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Origem e destino do save são iguais.");
            if (IsSubPathOf(destFull, srcFull) || IsSubPathOf(srcFull, destFull))
                throw new InvalidOperationException("A pasta de origem não pode conter nem estar dentro da pasta de save ativa.");

            List<SaveFileSpec> expectedFiles = CollectCopyableSaveFiles(srcFull);
            if (expectedFiles.Count == 0)
                throw new InvalidOperationException("Nenhum arquivo de save válido encontrado na pasta selecionada (pastas vazias ou contendo apenas arquivos .log são recusadas). O save ativo não foi alterado.");

            // 2) Copy to a temporary staging directory on the SAME volume and verify BEFORE touching active save
            Directory.CreateDirectory(tidDir);
            string stagingDir = Path.Combine(tidDir, ".saves_import_tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                CopySaveFilesToStaging(srcFull, stagingDir, expectedFiles, faultHook);
                VerifyStagedSaveFiles(stagingDir, expectedFiles, faultHook);
            }
            catch (Exception stageEx)
            {
                TryDeleteDirectoryQuiet(stagingDir);
                if (emitLog != null) emitLog("[Save] Importação cancelada na etapa de cópia/verificação (save ativo preservado): " + stageEx.Message);
                throw new IOException("Falha ao preparar a cópia do save (" + stageEx.Message + "). O save ativo não foi alterado.", stageEx);
            }

            // 3) Backup active save (same-volume atomic move) and swap staging into active saves\
            string backupDir = null;
            string backupName = "";
            string emptyOldDir = null;
            bool movedOriginal = false;

            try
            {
                if (Directory.Exists(destFull))
                {
                    bool hasExistingAnyFile = false;
                    foreach (string existingFile in Directory.EnumerateFiles(destFull, "*", SearchOption.AllDirectories))
                    {
                        hasExistingAnyFile = true;
                        break;
                    }

                    if (hasExistingAnyFile)
                    {
                        backupDir = BuildUniqueBackupPath(tidDir);
                        backupName = Path.GetFileName(backupDir);
                        Directory.Move(destFull, backupDir);
                        movedOriginal = true;
                        if (emitLog != null) emitLog("[Save] Backup do save ativo criado em: " + backupDir);
                    }
                    else
                    {
                        emptyOldDir = Path.Combine(tidDir, ".saves_empty_old_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                        Directory.Move(destFull, emptyOldDir);
                    }
                }
            }
            catch (Exception bkpEx)
            {
                TryDeleteDirectoryQuiet(stagingDir);
                if (emitLog != null) emitLog("[Save] Falha ao mover o save ativo para backup (save ativo preservado): " + bkpEx.Message);
                throw new IOException("Falha ao criar o backup do save ativo (" + bkpEx.Message + "). O save ativo permaneceu inalterado.", bkpEx);
            }

            try
            {
                if (faultHook != null) faultHook("swap");
                Directory.Move(stagingDir, destFull);
            }
            catch (Exception swapEx)
            {
                if (movedOriginal && !string.IsNullOrEmpty(backupDir) && Directory.Exists(backupDir))
                {
                    bool restored = false;
                    Exception rollbackErr = null;
                    try
                    {
                        if (faultHook != null) faultHook("rollback");
                        if (!Directory.Exists(destFull))
                        {
                            Directory.Move(backupDir, destFull);
                            restored = true;
                        }
                    }
                    catch (Exception rEx)
                    {
                        rollbackErr = rEx;
                    }

                    // Only clean staging when original is safely restored or preserved in backupDir
                    if (restored || Directory.Exists(backupDir))
                        TryDeleteDirectoryQuiet(stagingDir);

                    if (restored)
                    {
                        if (emitLog != null) emitLog("[Save] Falha na troca do save; original restaurado com sucesso (" + swapEx.Message + ").");
                        throw new IOException("Falha ao concluir a troca do save (" + swapEx.Message + "). O save ativo original foi restaurado sem perda.", swapEx);
                    }

                    if (emitLog != null) emitLog("[Save] ERRO CRÍTICO: falha ao restaurar save original; backup preservado em: " + backupDir);
                    throw new IOException(
                        "Falha ao concluir a troca do save (" + swapEx.Message + ") e falha ao restaurar automaticamente (" +
                        (rollbackErr != null ? rollbackErr.Message : "destino ocupado") + "). " +
                        "Seu save original foi preservado em: " + backupDir,
                        swapEx);
                }

                if (!string.IsNullOrEmpty(emptyOldDir) && Directory.Exists(emptyOldDir) && !Directory.Exists(destFull))
                {
                    try { Directory.Move(emptyOldDir, destFull); } catch { }
                }
                TryDeleteDirectoryQuiet(stagingDir);
                if (emitLog != null) emitLog("[Save] Falha na troca do save: " + swapEx.Message);
                throw new IOException("Falha ao concluir a troca do save (" + swapEx.Message + ").", swapEx);
            }

            if (!string.IsNullOrEmpty(emptyOldDir))
                TryDeleteDirectoryQuiet(emptyOldDir);

            int copied = CountCopyableSaveFiles(destFull);
            string msg = string.Format("Save importado ({0} arquivos){1}.", copied, string.IsNullOrEmpty(backupName) ? "" : (" · Backup criado: " + backupName));
            if (emitLog != null) emitLog("[Save] " + msg);
            return new Dictionary<string, object>
            {
                { "copiedFiles", copied },
                { "backupName", backupName },
                { "backupPath", backupDir ?? "" },
                { "sourcePath", srcFull },
                { "destPath", destFull },
                { "titleId", tid },
                { "message", msg }
            };
        }

        public void DeleteBackupById(string saveId)
        {
            if (IsGameRunning) throw new InvalidOperationException("Feche o jogo antes de excluir backups.");
            SaveEntry entry;
            if (!_saveIndex.TryGetValue(saveId ?? "", out entry) || !entry.Deletable || !entry.IsBackup)
                throw new UnauthorizedAccessException("Apenas backups locais saves_backup_* podem ser excluídos.");

            string dataRoot = Path.GetFullPath(Path.Combine(_rootDir, "data")).TrimEnd('\\') + "\\";
            string targetFull = Path.GetFullPath(entry.Path).TrimEnd('\\');
            string folderName = Path.GetFileName(targetFull) ?? "";
            if (!targetFull.StartsWith(dataRoot, StringComparison.OrdinalIgnoreCase) || !folderName.StartsWith("saves_backup_", StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Caminho fora da pasta autorizada de backups.");
            if (ContainsReparsePoint(targetFull))
                throw new UnauthorizedAccessException("Exclusão bloqueada: junction ou link simbólico detectado.");

            Directory.Delete(targetFull, true);
            EmitLog("[Save] Backup excluído: " + targetFull);
        }

        /* =====================================================================
           SELECTIVE CACHE MANAGER (Canonical Path + Symlink/Junction Guard)
           ===================================================================== */
        public Dictionary<string, object> InspectCaches()
        {
            return new Dictionary<string, object>
            {
                { "cache", InspectSingleDir(Path.Combine(_rootDir, "cache")) },
                { "cacheBogdy", InspectSingleDir(Path.Combine(_rootDir, "cache_bogdy")) },
                { "cacheClancy", InspectSingleDir(Path.Combine(_rootDir, "cache_clancy")) },
                { "cacheLmb", InspectSingleDir(Path.Combine(_rootDir, "cache_lmb")) },
                { "cacheKelvaroq", InspectSingleDir(Path.Combine(_rootDir, "cache_kelvaroq")) },
                { "cacheLarpAmd", InspectSingleDir(Path.Combine(_rootDir, "cache_larp_amd")) },
                { "cacheNextena", InspectSingleDir(Path.Combine(_rootDir, "cache_nextena")) },
                { "cacheDarner", InspectSingleDir(Path.Combine(_rootDir, "cache_darner")) },
                { "cacheVodka", InspectSingleDir(Path.Combine(_rootDir, "cache_vodka")) }
            };
        }

        private static Dictionary<string, object> InspectSingleDir(string dir)
        {
            string full = Path.GetFullPath(dir);
            bool exists = Directory.Exists(full);
            long bytes = 0;
            int count = 0;
            if (exists && !IsReparsePoint(full))
            {
                try
                {
                    var di = new DirectoryInfo(full);
                    foreach (FileInfo fi in di.EnumerateFiles("*", SearchOption.AllDirectories))
                    {
                        bytes += fi.Length;
                        count++;
                    }
                }
                catch { }
            }
            return new Dictionary<string, object>
            {
                { "path", full },
                { "exists", exists },
                { "bytes", bytes },
                { "fileCount", count },
                { "scanned", true }
            };
        }

        public Dictionary<string, object> ClearCacheTarget(string target)
        {
            if (IsGameRunning) throw new InvalidOperationException("Feche o jogo antes de limpar o cache.");
            string t = (target ?? "").Trim().ToLowerInvariant();
            var targets = new List<string>();
            if (t == "cache") targets.Add("cache");
            else if (t == "cache_bogdy") targets.Add("cache_bogdy");
            else if (t == "cache_clancy") targets.Add("cache_clancy");
            else if (t == "cache_lmb") targets.Add("cache_lmb");
            else if (t == "cache_kelvaroq") targets.Add("cache_kelvaroq");
            else if (t == "cache_larp_amd") targets.Add("cache_larp_amd");
            else if (t == "cache_nextena") targets.Add("cache_nextena");
            else if (t == "cache_darner") targets.Add("cache_darner");
            else if (t == "cache_vodka") targets.Add("cache_vodka");
            else if (t == "both") { targets.Add("cache"); targets.Add("cache_vodka"); }
            else if (t == "all") { targets.AddRange(AllowedCacheFolders); }
            else throw new UnauthorizedAccessException("Alvo de cache não autorizado: " + target);

            string canonicalRoot = Path.GetFullPath(_rootDir).TrimEnd('\\');
            int cleared = 0;
            foreach (string folder in targets)
            {
                string expected = Path.GetFullPath(Path.Combine(canonicalRoot, folder)).TrimEnd('\\');
                string parent = Path.GetDirectoryName(expected) ?? "";
                if (!string.Equals(parent.TrimEnd('\\'), canonicalRoot, StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("Caminho de cache inválido.");
                if (string.Equals(folder, "data", StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("Pasta data\\ protegida contra exclusão.");
                if (!Directory.Exists(expected)) continue;
                if (ContainsReparsePoint(expected))
                    throw new UnauthorizedAccessException("Limpeza bloqueada: junction ou link simbólico detectado em " + expected);

                Directory.Delete(expected, true);
                cleared++;
                EmitLog("[Cache] Limpo com segurança: " + expected);
            }

            return new Dictionary<string, object>
            {
                { "clearedCount", cleared },
                { "message", cleared > 0 ? "Cache limpo com segurança (saves em data\\ preservados)." : "Diretório(s) de cache selecionado(s) já estava(m) vazio(s)." }
            };
        }

        public static bool IsReparsePoint(string path)
        {
            try
            {
                var attrs = File.GetAttributes(path);
                return (attrs & FileAttributes.ReparsePoint) != 0;
            }
            catch { return false; }
        }

        public static bool ContainsReparsePoint(string rootPath)
        {
            if (IsReparsePoint(rootPath)) return true;
            try
            {
                foreach (string d in Directory.GetDirectories(rootPath, "*", SearchOption.AllDirectories))
                {
                    if (IsReparsePoint(d)) return true;
                }
            }
            catch { return true; }
            return false;
        }

        /* =====================================================================
           MAINTENANCE, SUITE APPS & PLAY EXECUTION
           ===================================================================== */
        public Dictionary<string, object> LaunchSuiteApp(string appKey)
        {
            string exe;
            string name;
            if (appKey == "market") { exe = _marketEmpireExe; name = "MarketEmpire v3.2"; }
            else if (appKey == "radio") { exe = _mediaRadioExe; name = "MediaRadio"; }
            else if (appKey == "icons") { exe = _iconsInstallerExe; name = "Controller Icons v0.8.11"; }
            else throw new ArgumentException("Aplicativo da suite desconhecido.");

            if (!File.Exists(exe)) throw new FileNotFoundException(name + " não encontrado em " + exe);
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
            EmitLog("[Suite] " + name + " iniciado.");
            return new Dictionary<string, object> { { "message", name + " iniciado." } };
        }

        public void OpenLogsFolder()
        {
            string logsDir = Path.Combine(_rootDir, "logs");
            Directory.CreateDirectory(logsDir);
            Process.Start("explorer.exe", logsDir);
        }

        public Dictionary<string, object> ApplyTdr15s()
        {
            string args = "/c reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrLevel /t REG_DWORD /d 3 /f && " +
                          "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrDelay /t REG_DWORD /d 15 /f && " +
                          "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrDdiDelay /t REG_DWORD /d 15 /f";
            var psi = new ProcessStartInfo("cmd.exe", args) { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            using (var p = Process.Start(psi))
            {
                if (p != null) p.WaitForExit();
                bool ok = p != null && p.ExitCode == 0;
                _hw.RefreshTdr();
                return new Dictionary<string, object>
                {
                    { "ok", ok },
                    { "hardware", GetHardwareDto() },
                    { "message", ok ? "TDR ajustado para 15s! Reinicie o Windows para entrar em vigor." : "Operação cancelada ou sem permissão de Administrador." }
                };
            }
        }

        public Dictionary<string, object> ApplyNvidiaHeap()
        {
            if (!_hw.IsNvidia) throw new InvalidOperationException("Heap NV é exclusivo para placas NVIDIA.");
            if (!File.Exists(_darnerExe)) throw new FileNotFoundException("bin\\darner.exe não encontrado.");
            int mb = _hw.RecommendNvidiaHeapMb();
            var psi = new ProcessStartInfo(_darnerExe, string.Format("nv-profile --mb {0} --exe nextena_victory.exe", mb))
            {
                Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = Process.Start(psi))
            {
                if (p != null) p.WaitForExit();
                bool ok = p != null && p.ExitCode == 0;
                return new Dictionary<string, object>
                {
                    { "ok", ok },
                    { "message", ok ? ("Perfil NVIDIA Shader Heap (" + mb + " MB) aplicado.") : "Operação cancelada ou falhou." }
                };
            }
        }

        public Dictionary<string, object> StartGame()
        {
            lock (_playLock)
            {
                if (_starting || (_gameProcess != null && !_gameProcess.HasExited))
                    return new Dictionary<string, object> { { "started", false }, { "message", "O jogo já está em execução ou iniciando." } };
                _starting = true;
            }

            try
            {
                string gameDir;
                string gameExe = ResolveTitleExe(GetStr(_config, "titleExe", ""), out gameDir);
                if (string.IsNullOrEmpty(gameExe) || !File.Exists(gameExe))
                    throw new InvalidOperationException("Selecione primeiro o executável principal (.exe) do título.");

                bool isDarner, isNextena, isLarp;
                string runtimeExe = ResolveRuntimeExe(out isDarner, out isNextena, out isLarp);
                if (string.IsNullOrEmpty(runtimeExe) || !File.Exists(runtimeExe))
                    throw new FileNotFoundException("Executável do emulador não encontrado: " + runtimeExe);

                SaveLauncherIni();
                EnsureHighPerformanceGpuPreference(runtimeExe);

                string runtimeDir = Path.GetDirectoryName(runtimeExe) ?? _binDir;
                bool isClancy = IsClancyRuntimePath(runtimeExe);
                int modMenu = GetInt(_config, "modMenu", MOD_MENYOO_ONLY);
                bool menyooOn = modMenu == MOD_MENYOO_ONLY || modMenu == MOD_MENYOO_PLUS_VISE_SCRIPTS;

                SyncMenyooAndMods(runtimeDir, modMenu, menyooOn, isLarp, isClancy);

                string logsDir = Path.Combine(_rootDir, "logs");
                Directory.CreateDirectory(logsDir);
                string mode = GetStr(_config, "console", "series-s");
                if (_hw.RamGb > 0 && _hw.RamGb <= 18.0 && string.Equals(mode, "series-x", StringComparison.OrdinalIgnoreCase))
                {
                    EmitLog("[Aviso RAM 16 GB] Xbox Series X consome 28+ GB de commit em ~45 min e pode causar crash 0xC0000005. Recomendado: trocar para Series S (1080p) em Emulador & Engine.");
                }
                string logPath = Path.Combine(logsDir, string.Format("instant-{0}-{1:yyyyMMdd-HHmmss}.log", mode, DateTime.Now));
                _logWriter = new StreamWriter(logPath, false, Encoding.UTF8) { AutoFlush = true };

                bool skipIntro = GetBool(_config, "skipIntro", true);
                string streamBudget = GetStr(_config, "streamBudget", "0");
                string cliArgs = isClancy
                    ? string.Format("run \"{0}\" --execute --console {1}", gameExe, mode)
                    : string.Format("run \"{0}\" --console {1} --execute", gameExe, mode);
                if (!isClancy && isLarp && !string.IsNullOrEmpty(streamBudget) && streamBudget != "0")
                    cliArgs += " --stream-budget " + streamBudget;
                if (!isClancy && isLarp && skipIntro) cliArgs += " -- -skipToIIS";

                var psi = new ProcessStartInfo
                {
                    FileName = runtimeExe,
                    Arguments = cliArgs,
                    WorkingDirectory = runtimeDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                PopulateEnvironmentVariables(psi, runtimeExe, runtimeDir, gameDir, menyooOn);

                _gameProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _gameProcess.OutputDataReceived += (s, ev) => HandleGameLogLine(ev.Data);
                _gameProcess.ErrorDataReceived += (s, ev) => HandleGameLogLine(ev.Data);
                _gameProcess.Exited += OnGameProcessExited;

                _gameProcess.Start();
                _gameProcess.BeginOutputReadLine();
                _gameProcess.BeginErrorReadLine();

                EmitLog(string.Format("[Play] Iniciado {0} ({1}) | Log: {2}", Path.GetFileName(runtimeExe), mode, logPath));
                var susp = UiSuspendChanged;
                if (susp != null) susp(true);

                return new Dictionary<string, object>
                {
                    { "started", true },
                    { "runtimeName", Path.GetFileName(runtimeExe) },
                    { "logPath", logPath }
                };
            }
            catch
            {
                CloseLogWriter();
                throw;
            }
            finally
            {
                lock (_playLock) { _starting = false; }
            }
        }

        private void PopulateEnvironmentVariables(ProcessStartInfo psi, string runtimeExe, string runtimeDir, string gameDir, bool menyooOn)
        {
            string cacheFolderName = ResolveRuntimeCacheFolderName(runtimeExe);
            string cacheDir = Path.Combine(_rootDir, cacheFolderName);
            Directory.CreateDirectory(cacheDir);
            bool isVodka = string.Equals(cacheFolderName, "cache_vodka", StringComparison.OrdinalIgnoreCase);
            bool isLarpAmd = string.Equals(cacheFolderName, "cache_larp_amd", StringComparison.OrdinalIgnoreCase);
            bool isBogdy = string.Equals(cacheFolderName, "cache_bogdy", StringComparison.OrdinalIgnoreCase);
            bool isClancy = string.Equals(cacheFolderName, "cache_clancy", StringComparison.OrdinalIgnoreCase);
            bool isKelvaroq = string.Equals(cacheFolderName, "cache_kelvaroq", StringComparison.OrdinalIgnoreCase);
            bool isLmb = string.Equals(cacheFolderName, "cache_lmb", StringComparison.OrdinalIgnoreCase);
            EmitLog(string.Format("[Cache] Diretório isolado ativo para {0}: {1}", Path.GetFileName(runtimeExe), cacheDir));
            string dataDir = Path.Combine(_rootDir, "data");
            string rtFsrDir = Path.Combine(runtimeDir, "fsr");
            string rtDlssDir = Path.Combine(runtimeDir, "dlss");
            string fsrDir = Directory.Exists(rtFsrDir) ? rtFsrDir : Path.Combine(_binDir, "fsr");
            string dlssDir = Directory.Exists(rtDlssDir) ? rtDlssDir : Path.Combine(_binDir, "dlss");

            string workers = GetStr(_config, "workers", "2");
            string psoBudget = GetStr(_config, "psoBudget", "8");
            string vrs = GetStr(_config, "vrs", "0");
            string winMode = GetStr(_config, "display", "windowed");
            bool skipIntro = GetBool(_config, "skipIntro", true);
            bool amdWave32 = GetBool(_config, "amdWave32", false);
            bool rayTracing = GetBool(_config, "rayTracing", false);
            string langCode = GetStr(_config, "language", "pt-BR");
            string larpLang = langCode.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" :
                              (langCode.StartsWith("es", StringComparison.OrdinalIgnoreCase) ? "es" :
                              (langCode.StartsWith("fr", StringComparison.OrdinalIgnoreCase) ? "fr" :
                              (langCode.StartsWith("tr", StringComparison.OrdinalIgnoreCase) ? "tr" :
                              (langCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "pt-BR"))));

            // Nextena / VIctory
            psi.EnvironmentVariables["VICTORY_GAME_DIR"] = gameDir;
            psi.EnvironmentVariables["VICTORY_CACHE_DIR"] = cacheDir;
            psi.EnvironmentVariables["VICTORY_DATA_DIR"] = dataDir;
            if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["VICTORY_FIDELITYFX_DIR"] = fsrDir;
            psi.EnvironmentVariables["VICTORY_PIPELINE_WARMUP_FRAMES"] = "300";
            psi.EnvironmentVariables["VICTORY_PIPELINE_WAIT_MS"] = psoBudget;
            psi.EnvironmentVariables["VICTORY_PIPELINE_WORKERS"] = workers;
            psi.EnvironmentVariables["VICTORY_PORT_PLACE_RETRY"] = "1";
            psi.EnvironmentVariables["VICTORY_FAST_TEX_STREAM"] = "1";
            psi.EnvironmentVariables["VICTORY_TEXTURE_NO_WAIT"] = "1";
            psi.EnvironmentVariables["VICTORY_DSTORAGE_COALESCE"] = "1";
            psi.EnvironmentVariables["VICTORY_DSTORAGE_STAGING_MB"] = "64";
            psi.EnvironmentVariables["VICTORY_WINDOW_MODE"] = winMode;
            psi.EnvironmentVariables["VICTORY_SKIP_INTRO"] = skipIntro ? "1" : "0";
            psi.EnvironmentVariables["VICTORY_VRS"] = vrs;
            psi.EnvironmentVariables["VICTORY_BVH_BUILDER"] = rayTracing ? "1" : "0";
            psi.EnvironmentVariables["VICTORY_AMBIENT"] = "0.55";
            psi.EnvironmentVariables["VICTORY_AMBIENT_AIR"] = "0.75";
            psi.EnvironmentVariables["VICTORY_AMBIENT_FLOOR"] = "0.14";
            psi.EnvironmentVariables["VICTORY_FSR_PC"] = "1";
            if (amdWave32)
            {
                psi.EnvironmentVariables["VICTORY_HOST_RDNA"] = "1";
                psi.EnvironmentVariables["VICTORY_HOST_WAVE"] = "32";
                psi.EnvironmentVariables["VICTORY_FSR_VERSION"] = "3";
            }
            else if (_hw.IsAmd)
            {
                psi.EnvironmentVariables["VICTORY_HOST_RDNA"] = "1";
                psi.EnvironmentVariables["VICTORY_FSR_VERSION"] = _hw.IsAmdRdna4 ? "4" : "3";
            }

            // Darner
            psi.EnvironmentVariables["DARNER_HOME"] = _rootDir;
            psi.EnvironmentVariables["DARNER_GAME_DIR"] = gameDir;
            psi.EnvironmentVariables["DARNER_CACHE_DIR"] = cacheDir;
            psi.EnvironmentVariables["DARNER_PIPELINE_CACHE_DIR"] = Path.Combine(cacheDir, "pipelines");
            psi.EnvironmentVariables["DARNER_DATA_DIR"] = dataDir;
            if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["DARNER_FSR_PATH"] = fsrDir;
            psi.EnvironmentVariables["DARNER_PIPELINE_WAIT_MS"] = psoBudget;
            psi.EnvironmentVariables["DARNER_PIPELINE_WORKERS"] = workers;

            // LarpCity / larp-amd / VODKA
            psi.EnvironmentVariables["LARP_GAME_DIR"] = gameDir;
            psi.EnvironmentVariables["LARP_CACHE_DIR"] = cacheDir;
            psi.EnvironmentVariables["LARP_PIPELINE_CACHE_DIR"] = Path.Combine(cacheDir, "pipelines");
            psi.EnvironmentVariables["LARP_DATA_DIR"] = dataDir;
            if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["LARP_FSR_PATH"] = fsrDir;
            if (Directory.Exists(dlssDir)) psi.EnvironmentVariables["LARP_DLSS_PATH"] = dlssDir;
            string rtShaderReplace = Path.Combine(runtimeDir, "shader-replace");
            if (!isLmb && Directory.Exists(rtShaderReplace)) psi.EnvironmentVariables["LARP_SHADER_REPLACE"] = rtShaderReplace;
            psi.EnvironmentVariables["LARP_PIPELINE_WAIT_MS"] = psoBudget;
            if (!isVodka) psi.EnvironmentVariables["LARP_PRELOAD_THREADS"] = workers;
            psi.EnvironmentVariables["LARP_DSTORAGE_WORKERS"] = _hw.RecommendDStorageWorkers().ToString();
            psi.EnvironmentVariables["LARP_DSTORAGE_STAGING_MB"] = "64";
            psi.EnvironmentVariables["LARP_DISPLAY_MODE"] = winMode;
            psi.EnvironmentVariables["LARP_TRAINER"] = "1";
            psi.EnvironmentVariables["LARP_DS_TRIGGERS"] = "1";
            psi.EnvironmentVariables["LARP_PROMPTS"] = "auto";
            psi.EnvironmentVariables["LARP_NO_MODS"] = "0";
            psi.EnvironmentVariables["LARP_LANGUAGE"] = larpLang;
            if (_hw.IsAmd)
            {
                psi.EnvironmentVariables["LARP_COMPILER_GUARD"] = "1";
                psi.EnvironmentVariables["LARP_BVH_FENCES"] = "1";
            }
            if (_hw.IsNvidia)
            {
                // DLSS Preset K offers smoother frame pacing on NVIDIA RTX 20/30/40/50
                psi.EnvironmentVariables["LARP_DLSS_PRESET"] = "K";
                bool mfgSm86 = GetBool(_config, "mfgSm86", false);
                string sm86Dll = Path.Combine(_binDir, "sm86", "version.dll");
                if (mfgSm86 && File.Exists(sm86Dll))
                {
                    psi.EnvironmentVariables["LARP_MFG_UNLOCKER"] = sm86Dll;
                }
                string streamlineDir = Path.Combine(_binDir, "streamline");
                if (Directory.Exists(streamlineDir))
                    psi.EnvironmentVariables["LARP_STREAMLINE_DIR"] = streamlineDir;
            }
            if (amdWave32)
            {
                if (_hw.IsAmd && !_hw.IsAmdRdna4)
                {
                    // Em GPUs AMD RDNA 2/3 (RX 6000/7000), wave_lanes=32 forçado é recomendado apenas para RX 9000 (RDNA 4) com tela preta;
                    // manter wave width nativo evita blocos pretos, overhead de tradução e instabilidade em RDNA 3.
                    EmitLog("[AMD RDNA 3] Perfil seguro: wave_lanes nativo mantido (Wave32 forçado reservado a RX 9000 / RDNA 4).");
                }
                else
                {
                    psi.EnvironmentVariables["LARP_HOST_MAX_WAVE"] = "32";
                }
                // Leave LARP_FSR_VERSION unset so LarpCity / VODKA auto-selects FSR 4.1.2 on supported AMD RDNA 3/4 drivers (fallback FSR 3.1.6).
            }
            if (isLmb)
            {
                // larp-more-better v0.6.3: native zero-HLSL translation + conservative FG/barrier defaults
                psi.EnvironmentVariables["LARP_HEAP_PASS_CLAIM"] = "0";
                psi.EnvironmentVariables["LARP_DEEP_BARRIERS"] = "0";
                psi.EnvironmentVariables["LARP_COPY_BATCH_BARRIERS"] = "0";
                EmitLog("[larp-more-better] Perfil v0.6.3 aplicado (tradução nativa zero-HLSL + cache_lmb isolado + barreiras FG seguras).");
            }
            if (isVodka)
            {
                // VODKA / VODKA-RDNA v1.4.0: keep full startup pipeline preload (avoid LARP_LAZY_PIPELINES=1 stalls/black vehicles),
                // enable even pacing + copy slab, and forward resolution explicitly via LARP_RESOLUTION.
                psi.EnvironmentVariables["LARP_EVEN_PACING"] = "1";
                psi.EnvironmentVariables["LARP_COPY_SLAB"] = "1";
                try
                {
                    var gfx = SettingsIniStore.Load(ResolveSettingsIniPath());
                    string resVal;
                    if (gfx.TryGetValue("resolution", out resVal) && !string.IsNullOrWhiteSpace(resVal) && !string.Equals(resVal, "default", StringComparison.OrdinalIgnoreCase))
                        psi.EnvironmentVariables["LARP_RESOLUTION"] = resVal.Trim();
                }
                catch { }
            }

            // VIctory-Bogdy v2.6.0 (official ENV_AMD.ps1 / BOGDY_* switches + BOGDY_AMD_NIGHT_BARRIER=1 + isolated cache_bogdy)
            if (isBogdy)
            {
                psi.EnvironmentVariables["BOGDY_GAME_DIR"] = gameDir;
                psi.EnvironmentVariables["BOGDY_CACHE_DIR"] = cacheDir;
                psi.EnvironmentVariables["BOGDY_DATA_DIR"] = dataDir;
                if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["BOGDY_FSR_PATH"] = fsrDir;
                if (Directory.Exists(dlssDir)) psi.EnvironmentVariables["BOGDY_DLSS_PATH"] = dlssDir;
                psi.EnvironmentVariables["BOGDY_DISPLAY_MODE"] = winMode;
                psi.EnvironmentVariables["BOGDY_PROMPTS"] = "auto";
                psi.EnvironmentVariables["BOGDY_PRELOAD_THREADS"] = "max";
                psi.EnvironmentVariables["BOGDY_GAME_LANGUAGE"] = larpLang;
                try
                {
                    var gfx = SettingsIniStore.Load(ResolveSettingsIniPath());
                    string resVal;
                    if (gfx.TryGetValue("resolution", out resVal) && !string.IsNullOrWhiteSpace(resVal) && !string.Equals(resVal, "default", StringComparison.OrdinalIgnoreCase))
                        psi.EnvironmentVariables["BOGDY_RESOLUTION"] = resVal.Trim();
                }
                catch { }

                if (_hw.IsAmd)
                {
                    psi.EnvironmentVariables["BOGDY_GPU_VENDOR"] = "AMD";
                    psi.EnvironmentVariables["BOGDY_HOST_MAX_WAVE"] = "32";
                    psi.EnvironmentVariables["BOGDY_DSTORAGE_STAGING_MB"] = "256";
                    psi.EnvironmentVariables["BOGDY_DSTORAGE_PRIORITY"] = "above";
                    psi.EnvironmentVariables["BOGDY_THIN_BOOST"] = "highest";
                    psi.EnvironmentVariables["BOGDY_THIN_REWRITE_BOOST"] = "1";
                    psi.EnvironmentVariables["BOGDY_DSTORAGE_YIELD_MS"] = "4";
                    psi.EnvironmentVariables["BOGDY_FSR_FG_PROXY"] = "0";
                    psi.EnvironmentVariables["BOGDY_OPT_VIEW_MIRROR"] = "1";
                    psi.EnvironmentVariables["BOGDY_OPT_RELEASE_HELD"] = "1";
                    psi.EnvironmentVariables["BOGDY_FEED_QUEUES"] = "1";
                    psi.EnvironmentVariables["BOGDY_CORE_THREADS"] = "main";
                    psi.EnvironmentVariables["BOGDY_COLD_SKIP"] = "1";
                    psi.EnvironmentVariables["BOGDY_FSR_FG_PACING_TUNING"] = "1";
                    psi.EnvironmentVariables["BOGDY_AMD_NIGHT_BARRIER"] = "1";
                    psi.EnvironmentVariables["BOGDY_VRAM_TARGET_PCT"] = "88";
                    if (_hw.CpuThreads <= 12) psi.EnvironmentVariables["BOGDY_SUBRENDER_WORKERS"] = "6";
                    bool smallVram = _hw.VramGb > 0 && _hw.VramGb <= 8.5;
                    if (!smallVram)
                    {
                        psi.EnvironmentVariables["BOGDY_KEPT_MIPS_MB"] = _hw.VramGb >= 15.0 ? "2048" : "1024";
                        if (_hw.RamGb >= 15.5)
                        {
                            psi.EnvironmentVariables["BOGDY_KEEP_DRAWN_PIPELINES"] = "1";
                            psi.EnvironmentVariables["BOGDY_PRELOAD_NO_DEPTH"] = "all";
                        }
                        if (_hw.RamGb >= 31.0)
                        {
                            psi.EnvironmentVariables["BOGDY_KEEP_QUAD"] = "all";
                        }
                    }
                    else
                    {
                        psi.EnvironmentVariables["BOGDY_PIPELINE_FAMILY"] = "1";
                        psi.EnvironmentVariables["BOGDY_PIPELINE_HOLD"] = "drawn";
                    }
                    EmitLog("[VIctory-Bogdy] Perfil AMD v2.6.0 aplicado (cache_bogdy + BOGDY_AMD_NIGHT_BARRIER=1 + BOGDY_THIN_BOOST + VRAM target 88% + kept_mips=" + (smallVram ? "auto" : (_hw.VramGb >= 15.0 ? "2048MB" : "1024MB")) + ").");
                }
                else if (_hw.IsNvidia)
                {
                    psi.EnvironmentVariables["BOGDY_GPU_VENDOR"] = "NVIDIA";
                    psi.EnvironmentVariables["BOGDY_DLSS_PRESET"] = "K";
                    if (GetBool(_config, "mfgSm86", false)) psi.EnvironmentVariables["BOGDY_MFG_UNLOCKER"] = "1";
                    EmitLog("[VIctory-Bogdy] Perfil NVIDIA v2.6.0 aplicado (cache_bogdy + DLSS Preset K).");
                }
            }

            // Kelvaroq v0.3.1-test.46 (KELVAROQ_* switches + AMD FPS fix KELVAROQ_INDIRECT_GUARD=0 + isolated cache_kelvaroq)
            if (isKelvaroq)
            {
                psi.EnvironmentVariables["KELVAROQ_GAME_DIR"] = gameDir;
                psi.EnvironmentVariables["KELVAROQ_CACHE_DIR"] = cacheDir;
                psi.EnvironmentVariables["KELVAROQ_DATA_DIR"] = dataDir;
                if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["KELVAROQ_FSR_PATH"] = fsrDir;
                if (Directory.Exists(dlssDir)) psi.EnvironmentVariables["KELVAROQ_DLSS_PATH"] = dlssDir;
                string rtXessDir = Path.Combine(runtimeDir, "xess");
                if (Directory.Exists(rtXessDir)) psi.EnvironmentVariables["KELVAROQ_XESS_PATH"] = rtXessDir;
                psi.EnvironmentVariables["KELVAROQ_VRAM_SPILL"] = "0";
                psi.EnvironmentVariables["KELVAROQ_LANGUAGE"] = larpLang;
                psi.EnvironmentVariables["KELVAROQ_PIPELINE_WORKERS"] = workers;
                try
                {
                    var gfx = SettingsIniStore.Load(ResolveSettingsIniPath());
                    string resVal;
                    if (gfx.TryGetValue("resolution", out resVal) && !string.IsNullOrWhiteSpace(resVal) && !string.Equals(resVal, "default", StringComparison.OrdinalIgnoreCase))
                        psi.EnvironmentVariables["KELVAROQ_RESOLUTION"] = resVal.Trim();
                }
                catch { }
                if (_hw.IsAmd)
                {
                    // Official amd-fps-fix.bat for Kelvaroq 0.3.1-test.46 (matches main commit 233b89f)
                    psi.EnvironmentVariables["KELVAROQ_INDIRECT_GUARD"] = "0";
                    EmitLog("[Kelvaroq] AMD FPS Fix ativo automaticamente: KELVAROQ_INDIRECT_GUARD=0 + KELVAROQ_VRAM_SPILL=0 + cache_kelvaroq isolado.");
                }
                else if (_hw.IsNvidia)
                {
                    psi.EnvironmentVariables["KELVAROQ_DLSS_PRESET"] = "K";
                    if (GetBool(_config, "mfgSm86", false)) psi.EnvironmentVariables["KELVAROQ_DLSS_FG_RTX2030"] = "1";
                    EmitLog("[Kelvaroq] Perfil NVIDIA ativo: KELVAROQ_VRAM_SPILL=0 + DLSS Preset K + cache_kelvaroq isolado.");
                }
            }

            // Clancy v2.0.1 (shared Story saves via CLANCY_DATA_DIR, isolated cache_clancy, native VISE via CLANCY_VISE)
            if (isClancy)
            {
                int modMenuVal = GetInt(_config, "modMenu", MOD_MENYOO_ONLY);
                bool clancyViseOn = modMenuVal == MOD_VISE_ONLY || modMenuVal == MOD_MENYOO_PLUS_VISE_SCRIPTS;
                psi.EnvironmentVariables["CLANCY_DATA_DIR"] = dataDir;
                psi.EnvironmentVariables["CLANCY_CACHE_DIR"] = cacheDir;
                psi.EnvironmentVariables["CLANCY_VISE"] = clancyViseOn ? "1" : "0";
                if (modMenuVal == MOD_NONE)
                {
                    psi.EnvironmentVariables["CLANCY_NO_MODS"] = "1";
                }
                EmitLog(string.Format("[Clancy v2.0.1] Perfil ativo: CLANCY_DATA_DIR={0} | CLANCY_CACHE_DIR={1} | CLANCY_VISE={2}{3}",
                    dataDir, cacheDir, clancyViseOn ? "1" : "0", modMenuVal == MOD_NONE ? " | CLANCY_NO_MODS=1" : ""));
            }

            // Menyoo DX12
            psi.EnvironmentVariables["MENYOO_DX12"] = menyooOn ? "1" : "0";
            psi.EnvironmentVariables["MENYOO_DX12_LIVE_HOOKS"] = menyooOn ? "1" : "0";
            psi.EnvironmentVariables["MENYOO_DX12_DIR"] = Path.Combine(runtimeDir, "menyooStuff");
        }

        private void HandleGameLogLine(string line)
        {
            if (line == null) return;
            string clean = line.IndexOf('\x1B') >= 0 ? AnsiEscapeRegex.Replace(line, "") : line;
            lock (_logLock)
            {
                try { if (_logWriter != null) _logWriter.WriteLine(clean); } catch { }
            }
            if (clean.Contains("build ") || clean.Contains("FSR:") || clean.Contains("DLSS") ||
                clean.Contains("wave lanes") || clean.Contains("ERROR") || clean.Contains("fps,") ||
                clean.Contains("pipelines:") || clean.Contains("AMD GPU") || clean.Contains("ViceHook") ||
                clean.Contains("Menyoo"))
            {
                EmitLog(clean);
            }
        }

        private void OnGameProcessExited(object sender, EventArgs e)
        {
            int code = 0;
            try { code = _gameProcess.ExitCode; } catch { }
            CloseLogWriter();
            EmitLog(string.Format("[Launcher] Jogo encerrado (código {0}).", code));

            string hint = "";
            if (code == -2005270523)
            {
                hint = _hw.IsNvidia
                    ? "Erro DXGI (-2005270523) em NVIDIA: aplique Heap NV em Saves & Manutenção."
                    : (_hw.TdrDelay < 10 ? "Timeout de GPU (-2005270523): aplique TDR 15s em Saves & Manutenção." : "Erro DXGI_ERROR_DEVICE_REMOVED (-2005270523). Verifique o log.");
            }
            else if (code == -1073741819 && _hw.RamGb > 0 && _hw.RamGb <= 18.0 && string.Equals(GetStr(_config, "console", "series-s"), "series-x", StringComparison.OrdinalIgnoreCase))
            {
                hint = "Crash 0xC0000005 (exaustão de memória) no modo Xbox Series X com 16 GB de RAM: altere o perfil de console para Series S (1080p) em Emulador & Engine.";
            }
            var susp = UiSuspendChanged;
            if (susp != null) susp(false);
            var h = GameExited;
            if (h != null) h(code, hint);
        }

        private void CloseLogWriter()
        {
            lock (_logLock)
            {
                try { if (_logWriter != null) { _logWriter.Flush(); _logWriter.Dispose(); _logWriter = null; } } catch { }
            }
        }

        private void EnsureHighPerformanceGpuPreference(string exePath)
        {
            if (!_hw.IsHybridMultiGpu || string.IsNullOrEmpty(exePath)) return;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (key != null) key.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String);
                }
            }
            catch { }
        }

        private string ResolveRuntimeExe(out bool isDarner, out bool isNextena, out bool isLarp)
        {
            isDarner = false; isNextena = false; isLarp = false;
            int idx = GetInt(_config, "runtime", RT_AUTO);
            if (idx == RT_LARPCITY) { isLarp = true; return _larpCityExe; }
            if (idx == RT_LARP_AMD) { isLarp = true; return _larpAmdExe; }
            if (idx == RT_VODKA) { isLarp = true; return _vodkaExe; }
            if (idx == RT_VICTORY_BOGDY) { isLarp = true; return _bogdyExe; }
            if (idx == RT_KELVAROQ) { isLarp = true; return _kelvaroqExe; }
            if (idx == RT_LMB) { isLarp = true; return _lmbExe; }
            if (idx == RT_CLANCY) { isLarp = true; return _clancyExe; }
            if (idx == RT_CUSTOM)
            {
                string custom = GetStr(_config, "customRuntime", "").Trim().Trim('"');
                string fn = Path.GetFileName(custom).ToLowerInvariant();
                isDarner = fn.Contains("darner");
                isNextena = (fn.Contains("victory") && !IsBogdyRuntimePath(custom)) || fn.Contains("nextena");
                isLarp = fn.Contains("larp") || fn.Contains("vodka") || IsBogdyRuntimePath(custom) || IsKelvaroqRuntimePath(custom) || IsLmbRuntimePath(custom) || IsClancyRuntimePath(custom);
                return custom;
            }
            bool pickDarner = (idx == RT_DARNER) || (idx == RT_AUTO && _hw.IsNvidia);
            if (pickDarner && File.Exists(_darnerExe)) { isDarner = true; return _darnerExe; }
            if (File.Exists(_nextenaExe)) { isNextena = true; return _nextenaExe; }
            if (File.Exists(_darnerExe)) { isDarner = true; return _darnerExe; }
            return _nextenaExe;
        }

        private void SyncMenyooAndMods(string runtimeDir, int modMenu, bool menyooOn, bool isLarp, bool isClancy)
        {
            string dstDll = Path.Combine(runtimeDir, "dxgi.dll");
            string dstDisabled = Path.Combine(runtimeDir, "dxgi.dll.menyoo_disabled");
            bool isExternal = !string.Equals(runtimeDir.TrimEnd('\\'), _binDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

            if (menyooOn)
            {
                if (!File.Exists(dstDll) && File.Exists(dstDisabled)) File.Move(dstDisabled, dstDll);
                if (isExternal)
                {
                    string[] chainFiles = { "dxgi.dll", "button-icons-chain.dll", "larp-button-icons.art", "larp-button-icons.ini" };
                    foreach (string cf in chainFiles)
                    {
                        string s = Path.Combine(_binDir, cf);
                        if (File.Exists(s))
                        {
                            try { CopyFileIfChanged(s, Path.Combine(runtimeDir, cf)); } catch { }
                        }
                    }
                    string srcStuff = Path.Combine(_binDir, "menyooStuff");
                    string dstStuff = Path.Combine(runtimeDir, "menyooStuff");
                    if (Directory.Exists(srcStuff)) CopyDirectoryPreserveExisting(srcStuff, dstStuff, false);
                    ApplyMenyooConfigFile(Path.Combine(dstStuff, "menyooConfig.ini"));
                }
                if (File.Exists(_marketEmpireSensorSrc))
                {
                    try
                    {
                        string pDir = Path.Combine(runtimeDir, "menyooStuff", "plugins");
                        Directory.CreateDirectory(pDir);
                        CopyFileIfChanged(_marketEmpireSensorSrc, Path.Combine(pDir, "MarketEmpireSensor.dll"));
                    }
                    catch { }
                }
            }
            else
            {
                bool chained = File.Exists(Path.Combine(runtimeDir, "button-icons-chain.dll"));
                if (!chained && File.Exists(dstDll))
                {
                    try
                    {
                        if (File.Exists(dstDisabled)) File.Delete(dstDisabled);
                        File.Move(dstDll, dstDisabled);
                    }
                    catch { }
                }
            }

            // Toggle Kerosene / VISE mutually exclusively so two mod menus never overlap
            bool keroseneOn = modMenu == MOD_KEROSENE_ONLY;
            bool viseCoreOn = modMenu == MOD_VISE_ONLY || modMenu == MOD_MENYOO_PLUS_VISE_SCRIPTS;
            bool viseMenuOn = modMenu == MOD_VISE_ONLY;

            string nativeModsDir = ResolveNativeModsDir(runtimeDir, _rootDir, isLarp);
            string modsDir = isClancy ? nativeModsDir : (isLarp ? Path.Combine(runtimeDir, "mods") : Path.Combine(_rootDir, "mods"));
            Directory.CreateDirectory(modsDir);
            ToggleFileState(Path.Combine(modsDir, "Kerosene.asi"), Path.Combine(modsDir, "Kerosene.asi.disabled"), keroseneOn);

            // Clancy loads VISE natively from <clancyRoot>\mods\vise\ and REFUSES VISE if xinput1_4.dll proxy is present
            string viseTargetDir = isClancy ? Path.Combine(nativeModsDir, "vise") : runtimeDir;
            if (isClancy)
            {
                Directory.CreateDirectory(viseTargetDir);
                ToggleFileState(Path.Combine(runtimeDir, "xinput1_4.dll"), Path.Combine(runtimeDir, "xinput1_4.dll.clancy_disabled"), false);
                ToggleFileState(Path.Combine(viseTargetDir, "xinput1_4.dll"), Path.Combine(viseTargetDir, "xinput1_4.dll.clancy_disabled"), false);
            }

            bool pandaMartOn = GetBool(_config, "pandaMart", false);
            string viseSrc = Path.Combine(_binDir, "vise");
            if (Directory.Exists(viseSrc) && viseCoreOn)
            {
                // Sync matching VISE core, ViceHook compat, profiles, plugins & locales (NEVER inject xinput1_4.dll into Clancy!)
                string[] viseBinaries = isClancy
                    ? new[] { "vise_core.dll", "ViceHook.dll" }
                    : new[] { "vise_core.dll", "xinput1_4.dll", "ViceHook.dll" };
                foreach (string vf in viseBinaries)
                {
                    string srcF = Path.Combine(viseSrc, vf);
                    if (File.Exists(srcF))
                    {
                        try { CopyFileIfChanged(srcF, Path.Combine(viseTargetDir, vf)); } catch { }
                    }
                }
                string srcViseIni = Path.Combine(viseSrc, "vise.ini");
                string dstViseIni = Path.Combine(viseTargetDir, "vise.ini");
                if (File.Exists(srcViseIni) && !File.Exists(dstViseIni))
                {
                    try { File.Copy(srcViseIni, dstViseIni, false); } catch { }
                }
                EnsureViseOverlayEnabled(dstViseIni);
                SyncVisePhoneAppScripts(viseSrc, viseTargetDir, pandaMartOn);
                string srcProfiles = Path.Combine(viseSrc, "profiles");
                if (Directory.Exists(srcProfiles))
                {
                    try { CopyDirectoryPreserveExisting(srcProfiles, Path.Combine(viseTargetDir, "profiles"), true); } catch { }
                }
                string plugDir = Path.Combine(viseTargetDir, "plugins");
                Directory.CreateDirectory(plugDir);
                string srcPlugDir = Path.Combine(viseSrc, "plugins");
                if (Directory.Exists(srcPlugDir))
                {
                    foreach (string asi in new[] { "vise-vfs.asi", "vise-luau.asi", "vise-mnk.asi", "vise-textures.asi", "vise-menu.asi" })
                    {
                        string srcAsi = Path.Combine(srcPlugDir, asi);
                        if (File.Exists(srcAsi))
                        {
                            try { CopyFileIfChanged(srcAsi, Path.Combine(plugDir, asi)); } catch { }
                        }
                    }
                    // Disable noisy sample hello.asi if left over from older bundles
                    ToggleFileState(Path.Combine(plugDir, "hello.asi"), Path.Combine(plugDir, "hello.asi.disabled"), false);
                    string srcLocales = Path.Combine(srcPlugDir, "locales");
                    if (Directory.Exists(srcLocales))
                    {
                        try { CopyDirectoryPreserveExisting(srcLocales, Path.Combine(plugDir, "locales"), true); } catch { }
                    }
                }
                // Point VISE VFS directly to the launcher's central mods/ (Layer 1 .ttpf/.meta + Layer 2 mods/stream/)
                try
                {
                    string centralMods = Path.Combine(_rootDir, "mods");
                    string centralStream = Path.Combine(centralMods, "stream");
                    Directory.CreateDirectory(centralMods);
                    Directory.CreateDirectory(centralStream);
                    string vfsIni =
                        "[vfs]\r\n" +
                        "enabled = true\r\n" +
                        "mods_dir = " + centralMods + "\r\n" +
                        "enable_stream_overrides = true\r\n" +
                        "stream_dir = " + centralStream + "\r\n" +
                        "log_redirects = false\r\n" +
                        "log_first_hits = true\r\n" +
                        "allow_rpf_overrides = true\r\n" +
                        "max_files = 65536\r\n";
                    AtomicWriteText(Path.Combine(viseTargetDir, "vise-vfs.ini"), vfsIni);
                }
                catch { }
                try { _streamMods.SyncStreamModsToRuntimeDir(viseTargetDir); } catch { }
                ToggleFileState(Path.Combine(plugDir, "vise-menu.asi"), Path.Combine(plugDir, "vise-menu.asi.disabled"), viseMenuOn);
            }
            else
            {
                string plugDir = Path.Combine(viseTargetDir, "plugins");
                ToggleFileState(Path.Combine(plugDir, "vise-menu.asi"), Path.Combine(plugDir, "vise-menu.asi.disabled"), false);
                // If VISE core is already installed in this runtime (e.g. for VFS/scripts), keep MarketEmpire phone app & overlay synced
                if (File.Exists(Path.Combine(viseTargetDir, "vise_core.dll")))
                {
                    EnsureViseOverlayEnabled(Path.Combine(viseTargetDir, "vise.ini"));
                    SyncVisePhoneAppScripts(viseSrc, viseTargetDir, pandaMartOn);
                }
            }

            // PandaMart v6.5 phone shopping + native 3D Market app (automatic save backup + standalone ViceHook.dll conflict guard in /mods)
            SyncPandaMartToRuntime(runtimeDir, isLarp, pandaMartOn, null);
        }

        public static void EnsureViseOverlayEnabled(string viseIniPath)
        {
            try
            {
                string dir = Path.GetDirectoryName(viseIniPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string orig = File.Exists(viseIniPath)
                    ? File.ReadAllText(viseIniPath, Encoding.UTF8)
                    : "[vise]\r\ntick_hz = 144\r\ngame_tick = frame\r\nlog_level = info\r\nenable_luau_watch = true\r\n";

                string txt = orig;
                if (OverlayEnabledRegex.IsMatch(txt))
                    txt = OverlayReplaceRegex.Replace(txt, "${1}true");
                else
                    txt = txt.TrimEnd() + "\r\nenable_overlay = true\r\n";

                // VISE requires enable_luau_watch = true to load scripts\*.luau
                if (LuauWatchRegex.IsMatch(txt))
                    txt = LuauWatchReplaceRegex.Replace(txt, "${1}true");
                else
                    txt = txt.TrimEnd() + "\r\nenable_luau_watch = true\r\n";

                // VISE v0.9.0 frame_gen_compat accepts auto | safe | off
                var fgm = FrameGenCompatRegex.Match(txt);
                if (fgm.Success)
                {
                    string cur = fgm.Groups[1].Value.Trim().ToLowerInvariant();
                    if (cur != "auto" && cur != "safe" && cur != "off")
                        txt = FrameGenCompatRegex.Replace(txt, "frame_gen_compat = auto");
                }
                else
                {
                    txt = txt.TrimEnd() + "\r\nframe_gen_compat = auto\r\n";
                }

                // Ensure large Luau scripts (e.g. Leonida Patrol, larp-bot v1.8.4) never exceed source cap
                var msb = MaxSourceBytesRegex.Match(txt);
                if (msb.Success)
                {
                    int curBytes;
                    if (int.TryParse(msb.Groups[1].Value, out curBytes) && curBytes < 524288)
                        txt = MaxSourceBytesRegex.Replace(txt, "max_source_bytes = 524288");
                }
                else
                {
                    txt = txt.TrimEnd() + "\r\nmax_source_bytes = 524288\r\n";
                }

                if (File.Exists(viseIniPath) && string.Equals(txt, orig, StringComparison.Ordinal)) return;
                AtomicWriteText(viseIniPath, txt);
            }
            catch { }
        }

        public static void SyncVisePhoneAppScripts(string viseSrcDir, string runtimeDir)
        {
            SyncVisePhoneAppScripts(viseSrcDir, runtimeDir, false);
        }

        public static void SyncVisePhoneAppScripts(string viseSrcDir, string runtimeDir, bool disableFloatingMarketOverlay)
        {
            if (string.IsNullOrEmpty(viseSrcDir) || string.IsNullOrEmpty(runtimeDir)) return;
            try
            {
                string srcScripts = Path.Combine(viseSrcDir, "scripts");
                string dstScripts = Path.Combine(runtimeDir, "scripts");
                Directory.CreateDirectory(dstScripts);

                // Sync VISE standard Luau libraries (phone_app.luau, game_ui.luau, vise_helpers.luau, etc.)
                string srcLib = Path.Combine(srcScripts, "lib");
                if (Directory.Exists(srcLib))
                {
                    CopyDirectoryPreserveExisting(srcLib, Path.Combine(dstScripts, "lib"), true);
                }

                // When PandaMart v6.5 is enabled, phonemod-v6.5.dll renders the native 3D "Market" (Bolsa Leonida)
                // app directly INSIDE Jason/Lucia's 512x1024 phone screen. Disable the external VISE OS floating
                // ImGui overlay script so the player never gets duplicate Market icons or an out-of-phone popup.
                string dstPhoneLua = Path.Combine(dstScripts, "market_empire_phone.luau");
                string dstPhoneLuaDis = Path.Combine(dstScripts, "market_empire_phone.luau.disabled");
                if (disableFloatingMarketOverlay)
                {
                    ToggleFileState(dstPhoneLua, dstPhoneLuaDis, false);
                }
                else
                {
                    string srcPhoneLua = Path.Combine(srcScripts, "market_empire_phone.luau");
                    if (File.Exists(srcPhoneLua))
                    {
                        File.Copy(srcPhoneLua, dstPhoneLua, true);
                        try { if (File.Exists(dstPhoneLuaDis)) File.Delete(dstPhoneLuaDis); } catch { }
                    }
                    else
                    {
                        ToggleFileState(dstPhoneLua, dstPhoneLuaDis, true);
                    }
                }

                // Sync MarketEmpire phone app PNG icon
                string srcAssets = Path.Combine(srcScripts, "assets");
                if (Directory.Exists(srcAssets))
                {
                    CopyDirectoryPreserveExisting(srcAssets, Path.Combine(dstScripts, "assets"), true);
                }

                // Disable noisy default VISE v0.8.0 reminder.luau sample if present
                ToggleFileState(Path.Combine(dstScripts, "reminder.luau"), Path.Combine(dstScripts, "reminder.luau.disabled"), false);
            }
            catch { }
        }

        private static void ToggleFileState(string activePath, string disabledPath, bool enable)
        {
            try
            {
                if (enable)
                {
                    if (!File.Exists(activePath) && File.Exists(disabledPath)) File.Move(disabledPath, activePath);
                }
                else
                {
                    if (File.Exists(activePath))
                    {
                        if (File.Exists(disabledPath)) File.Delete(disabledPath);
                        File.Move(activePath, disabledPath);
                    }
                }
            }
            catch { }
        }

        /* =====================================================================
           UPDATES (GitHub Releases + PE MZ + Optional SHA-256) & UPSTREAM RADAR
           ===================================================================== */
        public Dictionary<string, object> CheckUpdate()
        {
            var info = GitHubUpdater.FetchLatestRelease(Program.GitHubRepo);
            _latestRelease = info;
            _latestShaSumsUrl = (info != null && info.Success && !string.IsNullOrEmpty(info.Sha256SumsUrl)) ? info.Sha256SumsUrl : "";

            bool newer = info != null && info.Success && GitHubUpdater.IsNewerVersion(info.TagName, Program.AppVersion);
            return new Dictionary<string, object>
            {
                { "success", info != null && info.Success },
                { "tagName", info != null ? info.TagName : "" },
                { "title", info != null ? info.Title : "" },
                { "htmlUrl", info != null ? info.HtmlUrl : Program.GitHubReleasesUrl },
                { "publishedAt", info != null ? info.PublishedAt : "" },
                { "body", info != null ? info.Body : "" },
                { "exeDownloadUrl", info != null ? info.ExeDownloadUrl : "" },
                { "sha256Url", _latestShaSumsUrl },
                { "updateAvailable", newer },
                { "error", info != null ? info.Error : "Sem resposta." }
            };
        }

        public void OpenReleasesPage()
        {
            string url = (_latestRelease != null && !string.IsNullOrEmpty(_latestRelease.HtmlUrl))
                ? _latestRelease.HtmlUrl : Program.GitHubReleasesUrl;
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        public Dictionary<string, object> DownloadAndApplyUpdate()
        {
            if (IsGameRunning) throw new InvalidOperationException("Feche o jogo antes de atualizar o launcher.");
            if (_latestRelease == null || !_latestRelease.Success || string.IsNullOrEmpty(_latestRelease.ExeDownloadUrl))
                throw new InvalidOperationException("Nenhuma release com executável disponível.");

            string curExe = Application.ExecutablePath;
            string newExe = curExe + ".new";
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                var req = (HttpWebRequest)WebRequest.Create(_latestRelease.ExeDownloadUrl);
                req.UserAgent = "MenyooInstantLauncher/" + Program.AppVersion;
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rs = resp.GetResponseStream())
                using (var ws = new FileStream(newExe, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    long total = resp.ContentLength;
                    long rec = 0;
                    byte[] buf = new byte[65536];
                    int n;
                    int lastPct = -1;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        ws.Write(buf, 0, n);
                        rec += n;
                        if (total > 0)
                        {
                            int pct = (int)((rec * 100L) / total);
                            if (pct != lastPct)
                            {
                                lastPct = pct;
                                var ph = UpdateProgress;
                                if (ph != null) ph(pct, string.Format("Baixando {0}... {1}% ({2:0.0} / {3:0.0} MB)", _latestRelease.TagName, pct, rec / 1048576.0, total / 1048576.0));
                            }
                        }
                    }
                }

                var fi = new FileInfo(newExe);
                if (!fi.Exists || fi.Length < 40960) throw new Exception("Executável baixado incompleto.");
                byte[] hdr = new byte[2];
                using (var fs = File.OpenRead(newExe)) fs.Read(hdr, 0, 2);
                if (hdr[0] != (byte)'M' || hdr[1] != (byte)'Z') throw new Exception("Assinatura PE/EXE inválida.");

                // Optional SHA-256 verification against release SHA256SUMS*.txt
                if (!string.IsNullOrEmpty(_latestShaSumsUrl))
                {
                    var ph = UpdateProgress;
                    if (ph != null) ph(99, "Verificando integridade SHA-256...");
                    VerifyDownloadedSha256(newExe, _latestShaSumsUrl);
                }

                string batPath = Path.Combine(Path.GetTempPath(), "menyoo_launcher_upd_" + Process.GetCurrentProcess().Id + ".cmd");
                string bat = "@echo off\r\nping 127.0.0.1 -n 3 >nul\r\nmove /Y \"" + newExe + "\" \"" + curExe + "\" >nul\r\nstart \"\" \"" + curExe + "\"\r\ndel \"%~f0\" >nul 2>&1\r\n";
                File.WriteAllText(batPath, bat, Encoding.Default);
                SaveLauncherIni();
                SaveUiState();
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + batPath + "\"") { CreateNoWindow = true, UseShellExecute = false });
                return new Dictionary<string, object> { { "restarting", true }, { "message", "Atualização verificada! Reiniciando launcher..." } };
            }
            catch
            {
                try { if (File.Exists(newExe)) File.Delete(newExe); } catch { }
                throw;
            }
        }

        private static void VerifyDownloadedSha256(string filePath, string sumsUrl)
        {
            string text;
            using (var wc = new WebClient())
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers.Add("User-Agent", "MenyooInstantLauncher/" + Program.AppVersion);
                text = wc.DownloadString(sumsUrl);
            }
            var m = Regex.Match(text, @"([0-9a-fA-F]{64})\s+\*?Menyoo_Instant_Launcher\.exe", RegexOptions.IgnoreCase);
            if (!m.Success) return;
            string expected = m.Groups[1].Value.ToLowerInvariant();
            string actual;
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                actual = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            }
            if (actual != expected)
                throw new Exception("Falha na verificação SHA-256! Esperado " + expected.Substring(0, 12) + "..., obtido " + actual.Substring(0, 12) + "...");
        }

        public List<Dictionary<string, object>> CheckRadar()
        {
            var targets = new[]
            {
                Tuple.Create("LarpCity (AMD/NV)", "LarpCity/larp", "v1.3.1-amd"),
                Tuple.Create("Clancy (AMD/NV/Arc)", "ka1qux/clancy-larp", "v2.1.0"),
                Tuple.Create("larp-more-better (LMB)", "larp-more-better/larp-more-better", "v0.8.1"),
                Tuple.Create("Kelvaroq (AMD/NV/Arc)", "fablinoo/kelvaroq", "v0.3.1-test.46"),
                Tuple.Create("larp-amd (Radeon)", "iceboerg00/larp-amd", "amd-4.7.3"),
                Tuple.Create("VODKA (NVIDIA/Geral)", "skuza-oss/vodka", "v0.7.7"),
                Tuple.Create("VODKA-RDNA (AMD)", "VGLALALA/vodka-rdna", "v1.5.0-pre.2"),
                Tuple.Create("VISE Script/VFS", "letilav0/VISE", "v0.9.10"),
                Tuple.Create("GTA VI Spotify Radio", "c4k3ss/GTA-VI-Spotify-Radio", "v0.3.4"),
                Tuple.Create("VI-Emotes (skicarver522)", "skicarver522/VI-Emotes", "v2.0.1"),
                Tuple.Create("FocusLoot (Loot/Rastreio)", "blakceyes/FocusLoot", "v3.1.3"),
                Tuple.Create("larp-bot (Tracker/Clima)", "YeokiNoewChi/larp-bot", "v1.8.4"),
                Tuple.Create("Home Sweet Home (Casas)", "sjackp/Home-Sweet-Home", "v0.4.1"),
                Tuple.Create("Fish Market (Pesca)", "dalthran/fish-market-simple", "v1.6.4"),
                Tuple.Create("GTA-6-Webshooters", "dreddsy/GTA-6-Webshooters", "1.0.5"),
                Tuple.Create("HelpMe (911 Emergências)", "keiranross/HelpMe", "v1.1.0"),
                Tuple.Create("Fight Club VI (Lutas)", "eyedeuh/Fight-Club-VI", "v0.3.13-beta"),
                Tuple.Create("Leonida Patrol (Polícia)", "Winty-Fresh/leonida-patrol-reup", "v1.1.13"),
                Tuple.Create("The Contractor (Hitman)", "ZazaTsar/the-contractor", "v2.0-beta.9.1"),
                Tuple.Create("enRAGE VI (Nêmesis)", "peva3/enrage-vi", "v0.1.0-alpha.6"),
                Tuple.Create("PandaMart (Loja Celular)", "Leering/PandaMart", "v6.5"),
                Tuple.Create("dlssg_sm86 (RTX 20/30)", "sdli1995/dlssg_for_sm86", "0.4.3-bugfix2"),
                Tuple.Create("Controller Icons", "thyaguster/gta-vi-controller-icons-mod", "v0.8.11"),
                Tuple.Create("hdr-larp Addon", "sov87/hdr-larp", "v1.6.0")
            };

            // Query all upstream repositories via zero-rate-limit GitHub redirect + Atom feed (no api.github.com 403!)
            var tasks = new Task<Dictionary<string, object>>[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                var t = targets[i];
                tasks[i] = Task.Run(() =>
                {
                    try
                    {
                        string lv = (t.Item3 ?? "").ToLowerInvariant();
                        bool preferPre = lv.Contains("-pre") || lv.Contains("-rc") || lv.Contains("-beta") || lv.Contains("-test") || lv.Contains("-alpha");
                        var rel = GitHubUpdater.FetchLatestTagNoApi(t.Item2, preferPre);
                        bool ok = rel != null && rel.Success;
                        string errMsg = ok ? "" : (rel != null ? (rel.Error ?? "Offline") : "Offline");
                        bool isArchived = !ok && (errMsg.IndexOf("DMCA", StringComparison.OrdinalIgnoreCase) >= 0 || errMsg.IndexOf("Repo 404", StringComparison.OrdinalIgnoreCase) >= 0);
                        return new Dictionary<string, object>
                        {
                            { "name", t.Item1 },
                            { "localVersion", t.Item3 },
                            { "remoteVersion", ok ? rel.TagName : "" },
                            { "upToDate", ok && string.Equals(rel.TagName, t.Item3, StringComparison.OrdinalIgnoreCase) },
                            { "archived", isArchived ? errMsg : "" },
                            { "error", isArchived ? "" : errMsg }
                        };
                    }
                    catch (Exception ex)
                    {
                        return new Dictionary<string, object> { { "name", t.Item1 }, { "localVersion", t.Item3 }, { "remoteVersion", "" }, { "upToDate", false }, { "archived", "" }, { "error", ex.Message } };
                    }
                });
            }

            try { Task.WaitAll(tasks, 18000); } catch { }
            var items = new List<Dictionary<string, object>>(targets.Length);
            for (int i = 0; i < tasks.Length; i++)
            {
                if (tasks[i].IsCompleted && !tasks[i].IsFaulted && tasks[i].Result != null)
                    items.Add(tasks[i].Result);
                else
                    items.Add(new Dictionary<string, object> { { "name", targets[i].Item1 }, { "localVersion", targets[i].Item3 }, { "remoteVersion", "" }, { "upToDate", false }, { "archived", "" }, { "error", "Timeout" } });
            }

            return items;
        }

        /* =====================================================================
           SHARED STATIC HELPERS
           ===================================================================== */
        public static string ResolveTitleExe(string inputPath, out string titleDir)
        {
            titleDir = "";
            string clean = (inputPath ?? "").Trim().Trim('"').TrimEnd('\\');
            if (string.IsNullOrEmpty(clean)) return "";
            if (File.Exists(clean) && clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                titleDir = Path.GetDirectoryName(clean) ?? "";
                return clean;
            }
            if (Directory.Exists(clean))
            {
                titleDir = clean;
                try
                {
                    string[] exes = Directory.GetFiles(clean, "*.exe", SearchOption.TopDirectoryOnly);
                    string best = null;
                    long bestSize = -1;
                    foreach (string exe in exes)
                    {
                        string fn = Path.GetFileName(exe).ToLowerInvariant();
                        if (fn.StartsWith("larp") || fn.StartsWith("unins") || fn.StartsWith("crash") ||
                            fn.StartsWith("setup") || fn.StartsWith("launcher") || fn.StartsWith("menyoo") ||
                            fn.StartsWith("vc_redist") || fn.StartsWith("dxsetup")) continue;
                        if (fn.EndsWith("_master.exe")) return exe;
                        long len = 0;
                        try { len = new FileInfo(exe).Length; } catch { }
                        if (len > bestSize) { bestSize = len; best = exe; }
                    }
                    if (!string.IsNullOrEmpty(best)) return best;
                }
                catch { }
            }
            return "";
        }

        private string DetectLocalTitleId()
        {
            string dataRoot = Path.Combine(_rootDir, "data");
            if (Directory.Exists(dataRoot))
            {
                try
                {
                    foreach (string sub in Directory.GetDirectories(dataRoot))
                    {
                        string n = Path.GetFileName(sub);
                        if (IsHexTitleId(n)) return n;
                    }
                }
                catch { }
            }
            return null;
        }

        private static bool IsHexTitleId(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 8) return false;
            for (int i = 0; i < 8; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static string ExtractTitleIdFromPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return null;
            foreach (string part in p.Split('\\', '/'))
                if (IsHexTitleId(part)) return part.ToUpperInvariant();
            return null;
        }

        private static void CopyDirectoryRecursive(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(destDir, name), true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
                CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
        }

        public static bool CopyFileIfChanged(string src, string dst)
        {
            if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(dst) || !File.Exists(src)) return false;
            try
            {
                if (File.Exists(dst))
                {
                    var si = new FileInfo(src);
                    var di = new FileInfo(dst);
                    if (si.Length == di.Length && Math.Abs((si.LastWriteTimeUtc - di.LastWriteTimeUtc).TotalSeconds) <= 2.0)
                        return false;
                }
            }
            catch { }
            string parent = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.Copy(src, dst, true);
            return true;
        }

        private static void CopyDirectoryPreserveExisting(string sourceDir, string destDir, bool overwrite)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                string dst = Path.Combine(destDir, name);
                if (overwrite) CopyFileIfChanged(file, dst);
                else if (!File.Exists(dst)) File.Copy(file, dst, false);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
                CopyDirectoryPreserveExisting(sub, Path.Combine(destDir, Path.GetFileName(sub)), overwrite);
        }

        public static void AtomicWriteText(string path, string content)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp." + Process.GetCurrentProcess().Id;
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null, true);
            else File.Move(tmp, path);
        }

        public static string GetStr(Dictionary<string, object> d, string k, string def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null) return Convert.ToString(v);
            return def;
        }

        public static int GetInt(Dictionary<string, object> d, string k, int def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                int n;
                if (int.TryParse(Convert.ToString(v), out n)) return n;
            }
            return def;
        }

        public static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                string s = Convert.ToString(v).Trim().ToLowerInvariant();
                if (s == "true" || s == "1") return true;
                if (s == "false" || s == "0") return false;
            }
            return def;
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v is Dictionary<string, object>)
                return (Dictionary<string, object>)v;
            return new Dictionary<string, object>();
        }

        public static List<object> GetList(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v))
            {
                if (v is List<object>) return (List<object>)v;
                if (v is object[]) return new List<object>((object[])v);
            }
            return new List<object>();
        }

        private static int ClampInt(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        public void Shutdown()
        {
            SaveLauncherIni();
            SaveUiState();
            CloseLogWriter();
        }
    }
}
