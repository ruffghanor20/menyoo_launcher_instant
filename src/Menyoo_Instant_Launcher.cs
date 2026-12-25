using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MenyooInstantLauncher
{
    internal static class Program
    {
        public const string AppVersion = "2.7.3";
        public const string GitHubRepo = "ruffghanor20/menyoo_launcher_instant";
        public const string GitHubReleasesUrl = "https://github.com/ruffghanor20/menyoo_launcher_instant/releases/latest";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls; } catch { }

            // Headless hardware probe for automated verification (`--probe`)
            if (args != null && args.Length > 0 && args[0] == "--probe")
            {
                AttachConsole(-1);
                var hw = HardwareInfo.Detect();
                Console.WriteLine("Version=" + AppVersion);
                Console.WriteLine("Repo=" + GitHubRepo);
                Console.WriteLine("GPU=" + hw.GpuName);
                Console.WriteLine("Vendor=" + hw.VendorTag + " (0x" + hw.VendorId.ToString("X4") + ")");
                Console.WriteLine("Arch=" + hw.GpuArch);
                Console.WriteLine("VRAM_GB=" + hw.VramGb.ToString("0.0"));
                Console.WriteLine("RAM_GB=" + hw.RamGb.ToString("0.0"));
                Console.WriteLine("Commit_GB=" + hw.CommitLimitGb.ToString("0.0"));
                Console.WriteLine("CPU_Threads=" + hw.CpuThreads);
                Console.WriteLine("MultiGPU=" + hw.IsHybridMultiGpu);
                Console.WriteLine("TDR_Delay=" + hw.TdrDelay);
                Console.WriteLine("HAGS=" + hw.HagsEnabled);
                Console.WriteLine("Recommendation=" + hw.RecommendSummary());
                return;
            }

            // Headless GitHub release check for automated verification (`--check-update`)
            if (args != null && args.Length > 0 && args[0] == "--check-update")
            {
                AttachConsole(-1);
                var rel = GitHubUpdater.FetchLatestRelease(GitHubRepo);
                Console.WriteLine("Current=" + AppVersion);
                if (rel == null || !rel.Success)
                {
                    Console.WriteLine("Status=ERROR");
                    Console.WriteLine("Error=" + (rel != null ? rel.Error : "unknown"));
                    Environment.ExitCode = 1;
                    return;
                }
                bool newer = GitHubUpdater.IsNewerVersion(rel.TagName, AppVersion);
                Console.WriteLine("Status=OK");
                Console.WriteLine("Latest=" + rel.TagName);
                Console.WriteLine("UpdateAvailable=" + newer);
                Console.WriteLine("ReleaseUrl=" + rel.HtmlUrl);
                Console.WriteLine("ExeAssetUrl=" + (rel.ExeDownloadUrl ?? ""));
                return;
            }

            // Headless embedded bundle inspection (`--bundle-info`)
            if (args != null && args.Length > 0 && args[0] == "--bundle-info")
            {
                AttachConsole(-1);
                long bOff, bLen;
                bool hasB = EmbeddedBundleExtractor.TryReadHeader(Application.ExecutablePath, out bOff, out bLen);
                Console.WriteLine("Version=" + AppVersion);
                Console.WriteLine("StandaloneBundle=" + hasB);
                Console.WriteLine("PayloadOffset=" + bOff);
                Console.WriteLine("PayloadBytes=" + bLen);
                if (hasB)
                {
                    Console.WriteLine("PayloadMB=" + (bLen / (1024.0 * 1024.0)).ToString("0.00"));
                    Console.WriteLine("EntryCount=" + EmbeddedBundleExtractor.CountEntries(Application.ExecutablePath, bOff, bLen));
                }
                return;
            }

            // Headless isolated self-test for bridge security, settings.ini, saves & cache guards (`--self-test <tempDir>`)
            if (args != null && args.Length >= 2 && args[0] == "--self-test")
            {
                AttachConsole(-1);
                Environment.ExitCode = RunSelfTests(args[1]);
                return;
            }

            bool legacyUi = false;
            string captureDir = null;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--legacy-ui" || args[i] == "--winforms") legacyUi = true;
                    else if (args[i] == "--capture-screenshots" && i + 1 < args.Length) captureDir = args[++i];
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string rootDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            EmbeddedBundleExtractor.EnsureExtracted(rootDir);

            if (legacyUi)
            {
                Application.Run(new LauncherForm());
                return;
            }

            RegisterWebView2Resolver(rootDir);
            string fallbackReason;
            bool needFallback = TryRunWebViewUi(rootDir, captureDir, out fallbackReason);
            if (needFallback && string.IsNullOrEmpty(captureDir))
            {
                if (!string.IsNullOrEmpty(fallbackReason) && !fallbackReason.Contains("Troca manual"))
                {
                    MessageBox.Show(
                        fallbackReason + "\n\nAbrindo a interface clássica WinForms de fallback (todas as funcionalidades preservadas).",
                        "Menyoo Instant Launcher — Fallback WinForms",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                Application.Run(new LauncherForm());
            }
        }

        private static void RegisterWebView2Resolver(string rootDir)
        {
            string wvDir = Path.Combine(rootDir, "bin", "webview2");
            if (Directory.Exists(wvDir))
            {
                try { SetDllDirectory(wvDir); } catch { }
            }
            AppDomain.CurrentDomain.AssemblyResolve += (s, ev) =>
            {
                try
                {
                    string asmName = new AssemblyName(ev.Name).Name + ".dll";
                    string candidate = Path.Combine(wvDir, asmName);
                    if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
                }
                catch { }
                return null;
            };
        }

        private static string ResolveUiFolder(string rootDir)
        {
            string bundled = Path.Combine(rootDir, "bin", "ui");
            if (File.Exists(Path.Combine(bundled, "index.html"))) return bundled;
            string devRepo = Path.Combine(rootDir, "src", "UI");
            if (File.Exists(Path.Combine(devRepo, "index.html"))) return devRepo;
            string siblingRepo = Path.Combine(rootDir, "menyoo_launcher_instant_repo", "src", "UI");
            if (File.Exists(Path.Combine(siblingRepo, "index.html"))) return siblingRepo;
            return bundled;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryRunWebViewUi(string rootDir, string captureDir, out string fallbackReason)
        {
            fallbackReason = null;
            try
            {
                string uiFolder = ResolveUiFolder(rootDir);
                var svc = new LauncherService(rootDir);
                using (var form = new WebViewHostForm(svc, uiFolder, captureDir))
                {
                    Application.Run(form);
                    if (form.FallbackToLegacyRequested)
                    {
                        fallbackReason = form.FallbackReason;
                        return true;
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                fallbackReason = "WebView2 indisponível (" + ex.Message + ").";
                return true;
            }
        }

        private static int RunSelfTests(string tempRoot)
        {
            int passed = 0;
            int failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) { passed++; Console.WriteLine("[PASS] " + name); }
                else { failed++; Console.WriteLine("[FAIL] " + name + " :: " + detail); }
            };

            try
            {
                Directory.CreateDirectory(tempRoot);
                var svc = new LauncherService(tempRoot);
                var router = new BridgeRouter(svc, null, null, null, null);
                const string trusted = "https://app.vice.local/index.html";

                // 1. Bridge origin rejection
                string r1 = router.HandleSyncForTest("https://evil.example/index.html", "{\"v\":1,\"id\":\"1\",\"type\":\"app.bootstrap\",\"payload\":{}}");
                check("Bridge.RejectUntrustedOrigin", r1.Contains("\"UNTRUSTED_ORIGIN\""), r1);

                // 2. Bridge unknown / arbitrary command rejection
                string r2 = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"2\",\"type\":\"shell.exec\",\"payload\":{\"cmd\":\"calc.exe\"}}");
                check("Bridge.RejectForbiddenOp", r2.Contains("\"FORBIDDEN_OP\""), r2);

                // 3. Bridge invalid JSON rejection
                string r3 = router.HandleSyncForTest(trusted, "{broken-json");
                check("Bridge.RejectMalformedJson", r3.Contains("\"INVALID_JSON\""), r3);

                // 4. Bridge valid bootstrap
                string r4 = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"4\",\"type\":\"app.bootstrap\",\"payload\":{}}");
                check("Bridge.BootstrapOk", r4.Contains("\"ok\":true") && r4.Contains("\"version\":\"" + AppVersion + "\""), r4);

                // 5. settings.ini comment & unknown key preservation + Ultra FPS RT-Low & MVFG keys
                string iniDir = Path.Combine(tempRoot, "data", "7952987A");
                Directory.CreateDirectory(iniDir);
                string iniPath = Path.Combine(iniDir, "settings.ini");
                File.WriteAllText(iniPath, "; Original header comment\r\n[picture]\r\n; Keep me\r\nresolution = 1920x1080\r\ncustom_unknown_key = keep_value\r\n[untested]\r\ntexture_quality = high\r\n", new UTF8Encoding(false));
                string r5 = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"5\",\"type\":\"graphics.save\",\"payload\":{\"values\":{\"resolution\":\"2560x1440\",\"antilag2\":\"on\",\"frame_generator\":\"mvfg\",\"frame_generation\":\"3x\",\"bvh_quality\":\"low\",\"rt_directional_shadows\":\"low\",\"async_compute_enabled\":\"on\",\"vrs_enabled\":\"on\"}}}");
                string savedIni = File.ReadAllText(iniPath, Encoding.UTF8);
                check("SettingsIni.PreserveCommentsAndUnknownKeys",
                    r5.Contains("\"ok\":true") && savedIni.Contains("; Original header comment") && savedIni.Contains("; Keep me") &&
                    savedIni.Contains("custom_unknown_key = keep_value") && savedIni.Contains("resolution = 2560x1440") && savedIni.Contains("antilag2 = on") &&
                    savedIni.Contains("frame_generator = mvfg") && savedIni.Contains("bvh_quality = low") && savedIni.Contains("vrs_enabled = on"),
                    savedIni);

                // 6. Named profiles CRUD + atomic launcher-ui.json
                string r6 = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"6\",\"type\":\"profiles.save\",\"payload\":{\"name\":\"Vice Test\",\"config\":{\"runtime\":3,\"console\":\"series-s\",\"modMenu\":0},\"graphics\":{\"resolution\":\"1920x1080\"}}}");
                check("Profiles.SaveAndAtomicJson", r6.Contains("\"ok\":true") && File.Exists(Path.Combine(tempRoot, "launcher-ui.json")), r6);

                // 7. Save import integrity: empty/.log rejection, nested discovery, pre-backup, copy/verify/swap/rollback safety
                string activeSaveDir = Path.Combine(tempRoot, "data", "7952987A", "saves");
                string tidRoot = Path.Combine(tempRoot, "data", "7952987A");
                string extSaveDir = Path.Combine(tempRoot, "ext_save");
                string emptySaveDir = Path.Combine(tempRoot, "empty_save");
                string logOnlySaveDir = Path.Combine(tempRoot, "log_only_save");
                string nestedLogOnlyParent = Path.Combine(tempRoot, "nested_log_parent");
                string nestedValidParent = Path.Combine(tempRoot, "nested_valid_parent");
                Directory.CreateDirectory(activeSaveDir);
                Directory.CreateDirectory(extSaveDir);
                Directory.CreateDirectory(emptySaveDir);
                Directory.CreateDirectory(logOnlySaveDir);
                Directory.CreateDirectory(Path.Combine(nestedLogOnlyParent, "data", "7952987A", "saves"));
                Directory.CreateDirectory(Path.Combine(nestedValidParent, "data", "7952987A", "saves"));
                File.WriteAllText(Path.Combine(activeSaveDir, "slot0.sav"), "OLD_SAVE_DATA");
                File.WriteAllText(Path.Combine(extSaveDir, "slot0.sav"), "NEW_SAVE_DATA");
                File.WriteAllText(Path.Combine(extSaveDir, "ignored.log"), "SHOULD_NOT_BE_COPIED");
                File.WriteAllText(Path.Combine(logOnlySaveDir, "debug.log"), "ONLY_LOG");
                File.WriteAllText(Path.Combine(nestedLogOnlyParent, "larp.exe"), "DUMMY_PARENT_EXE");
                File.WriteAllText(Path.Combine(nestedLogOnlyParent, "data", "7952987A", "saves", "trace.log"), "ONLY_LOG_NESTED");
                File.WriteAllText(Path.Combine(nestedValidParent, "larp.exe"), "DUMMY_PARENT_EXE");
                File.WriteAllText(Path.Combine(nestedValidParent, "data", "7952987A", "saves", "slot0.sav"), "NESTED_SAVE_DATA");
                File.WriteAllText(Path.Combine(nestedValidParent, "data", "7952987A", "saves", "run.log"), "IGNORE_ME");

                // 7a. Reject empty folder without touching active save or creating backup
                bool emptyRejected = false;
                try { svc.ImportSaveFromDirectory(emptySaveDir, "7952987A"); } catch (InvalidOperationException) { emptyRejected = true; }
                bool logOnlyRejected = false;
                try { svc.ImportSaveFromDirectory(logOnlySaveDir, "7952987A"); } catch (InvalidOperationException) { logOnlyRejected = true; }
                bool nestedLogRejected = false;
                try { svc.ImportSaveFromDirectory(nestedLogOnlyParent, null); } catch (InvalidOperationException) { nestedLogRejected = true; }
                int backupsAfterReject = Directory.GetDirectories(tidRoot, "saves_backup_*").Length;
                check("Saves.RejectEmptyAndLogOnlyWithoutTouchingActive",
                    emptyRejected && logOnlyRejected && nestedLogRejected && backupsAfterReject == 0 &&
                    File.ReadAllText(Path.Combine(activeSaveDir, "slot0.sav")) == "OLD_SAVE_DATA",
                    "empty=" + emptyRejected + " logOnly=" + logOnlyRejected + " nestedLog=" + nestedLogRejected + " bkps=" + backupsAfterReject);

                // 7b. Simulated copy failure leaves active save untouched & cleans temp staging
                bool copyFailed = false;
                svc.SaveImportTestHook = stage => { if (stage == "copy") throw new IOException("SIMULATED_COPY_IO_ERROR"); };
                try { svc.ImportSaveFromDirectory(extSaveDir, "7952987A"); } catch (IOException) { copyFailed = true; }
                svc.SaveImportTestHook = null;
                int tmpLeftAfterCopy = Directory.GetDirectories(tidRoot, ".saves_import_tmp_*").Length;
                check("Saves.CopyFailurePreservesActiveAndCleansStaging",
                    copyFailed && tmpLeftAfterCopy == 0 && Directory.GetDirectories(tidRoot, "saves_backup_*").Length == 0 &&
                    File.ReadAllText(Path.Combine(activeSaveDir, "slot0.sav")) == "OLD_SAVE_DATA",
                    "copyFailed=" + copyFailed + " tmpLeft=" + tmpLeftAfterCopy);

                // 7c. Simulated swap failure rolls back original active save cleanly
                bool swapFailedRolledBack = false;
                svc.SaveImportTestHook = stage => { if (stage == "swap") throw new IOException("SIMULATED_SWAP_IO_ERROR"); };
                try { svc.ImportSaveFromDirectory(extSaveDir, "7952987A"); } catch (IOException ex) { swapFailedRolledBack = ex.Message.Contains("restaurado"); }
                svc.SaveImportTestHook = null;
                int tmpLeftAfterSwap = Directory.GetDirectories(tidRoot, ".saves_import_tmp_*").Length;
                int bkpsAfterRollback = Directory.GetDirectories(tidRoot, "saves_backup_*").Length;
                check("Saves.SwapFailureRollsBackOriginal",
                    swapFailedRolledBack && tmpLeftAfterSwap == 0 && bkpsAfterRollback == 0 &&
                    File.ReadAllText(Path.Combine(activeSaveDir, "slot0.sav")) == "OLD_SAVE_DATA",
                    "rolledBack=" + swapFailedRolledBack + " tmpLeft=" + tmpLeftAfterSwap + " bkps=" + bkpsAfterRollback);

                // 7d. Simulated swap + rollback double failure preserves backup and reports its path
                string preservedBackupMsg = "";
                svc.SaveImportTestHook = stage =>
                {
                    if (stage == "swap") throw new IOException("SIMULATED_SWAP_FAIL");
                    if (stage == "rollback") throw new IOException("SIMULATED_ROLLBACK_FAIL");
                };
                try { svc.ImportSaveFromDirectory(extSaveDir, "7952987A"); } catch (IOException ex) { preservedBackupMsg = ex.Message; }
                svc.SaveImportTestHook = null;
                string[] preservedBkps = Directory.GetDirectories(tidRoot, "saves_backup_*");
                bool doubleFailPreserved = preservedBkps.Length == 1 &&
                    preservedBackupMsg.Contains(preservedBkps[0]) &&
                    File.ReadAllText(Path.Combine(preservedBkps[0], "slot0.sav")) == "OLD_SAVE_DATA";
                check("Saves.DoubleFailurePreservesBackupAndShowsPath", doubleFailPreserved, "bkps=" + preservedBkps.Length + " msg=" + preservedBackupMsg);
                // Restore active save from preserved backup to continue valid import tests
                if (preservedBkps.Length == 1 && !Directory.Exists(activeSaveDir))
                    Directory.Move(preservedBkps[0], activeSaveDir);

                // 7e. Valid direct import (ignores .log, backs up active) + nested parent import
                svc.ImportSaveFromDirectory(extSaveDir, "7952987A");
                string[] backups = Directory.GetDirectories(tidRoot, "saves_backup_*");
                bool directOk = backups.Length == 1 &&
                    File.ReadAllText(Path.Combine(activeSaveDir, "slot0.sav")) == "NEW_SAVE_DATA" &&
                    !File.Exists(Path.Combine(activeSaveDir, "ignored.log")) &&
                    File.ReadAllText(Path.Combine(backups[0], "slot0.sav")) == "OLD_SAVE_DATA";
                svc.ImportSaveFromDirectory(nestedValidParent, null);
                string[] backupsAfterNested = Directory.GetDirectories(tidRoot, "saves_backup_*");
                bool nestedOk = backupsAfterNested.Length == 2 &&
                    File.ReadAllText(Path.Combine(activeSaveDir, "slot0.sav")) == "NESTED_SAVE_DATA" &&
                    !File.Exists(Path.Combine(activeSaveDir, "larp.exe")) &&
                    !File.Exists(Path.Combine(activeSaveDir, "run.log"));
                check("Saves.PreBackupBeforeOverwriteAndNestedImport",
                    directOk && nestedOk,
                    "directOk=" + directOk + " nestedOk=" + nestedOk + " backups=" + backupsAfterNested.Length);

                // 8. Selective cache clear (per-emulator isolated caches) + data/ protection + unauthorized target block
                string c1 = Path.Combine(tempRoot, "cache");
                string c2 = Path.Combine(tempRoot, "cache_vodka");
                string c3 = Path.Combine(tempRoot, "cache_larp_amd");
                string c4 = Path.Combine(tempRoot, "cache_nextena");
                string c5 = Path.Combine(tempRoot, "cache_darner");
                string c6 = Path.Combine(tempRoot, "cache_bogdy");
                string c7 = Path.Combine(tempRoot, "cache_kelvaroq");
                string c8 = Path.Combine(tempRoot, "cache_lmb");
                string c9 = Path.Combine(tempRoot, "cache_clancy");
                Directory.CreateDirectory(c1);
                Directory.CreateDirectory(c2);
                Directory.CreateDirectory(c3);
                Directory.CreateDirectory(c4);
                Directory.CreateDirectory(c5);
                Directory.CreateDirectory(c6);
                Directory.CreateDirectory(c7);
                Directory.CreateDirectory(c8);
                Directory.CreateDirectory(c9);
                File.WriteAllText(Path.Combine(c1, "pso.bin"), "123");
                File.WriteAllText(Path.Combine(c2, "vodka.bin"), "456");
                File.WriteAllText(Path.Combine(c3, "larpamd.bin"), "789");
                File.WriteAllText(Path.Combine(c4, "nextena.bin"), "abc");
                File.WriteAllText(Path.Combine(c5, "darner.bin"), "def");
                File.WriteAllText(Path.Combine(c6, "bogdy.bin"), "ghi");
                File.WriteAllText(Path.Combine(c7, "kelvaroq.bin"), "jkl");
                File.WriteAllText(Path.Combine(c8, "lmb.bin"), "mno");
                File.WriteAllText(Path.Combine(c9, "clancy.bin"), "pqr");
                bool mapOk =
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\Larp\bin\larp.exe") == "cache" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\larp-amd-fix-4.7.3\bin\larp.exe") == "cache_larp_amd" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Launcher\bin\runtimes\larp-amd\larp.exe") == "cache_larp_amd" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Launcher\bin\nextena_victory.exe") == "cache_nextena" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Launcher\bin\darner.exe") == "cache_darner" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\Vodka-RDNA-1.5.0-pre.2\extracted\vodka.exe") == "cache_vodka" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\VIctory-Bogdy-2.6.0\extracted\victory-amd.exe") == "cache_bogdy" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\Kelvaroq-0.3.1-test.46\Kelvaroq\native\kelvaroq-engine.exe") == "cache_kelvaroq" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\larp-more-better-0.8.1\LarpMoreBetter-0.8.1\bin\larp.exe") == "cache_lmb" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Launcher\bin\runtimes\lmb\larp.exe") == "cache_lmb" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Downloads\Clancy-2.0.1\bin\clancy.exe") == "cache_clancy" &&
                    LauncherService.ResolveRuntimeCacheFolderName(@"C:\Launcher\bin\runtimes\clancy\bin\clancy.exe") == "cache_clancy";
                string r8a = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8a\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"../data\"}}");
                string r8b = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8b\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_vodka\"}}");
                string r8c = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8c\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_larp_amd\"}}");
                string r8d = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8d\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_bogdy\"}}");
                string r8e = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8e\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_kelvaroq\"}}");
                string r8f = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8f\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_lmb\"}}");
                string r8g = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"8g\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_clancy\"}}");
                check("Cache.BlockTraversalAndPerEmulatorIsolation",
                    mapOk &&
                    r8a.Contains("\"UNAUTHORIZED\"") && r8b.Contains("\"ok\":true") && r8c.Contains("\"ok\":true") &&
                    r8d.Contains("\"ok\":true") && r8e.Contains("\"ok\":true") && r8f.Contains("\"ok\":true") && r8g.Contains("\"ok\":true") &&
                    Directory.Exists(c1) && !Directory.Exists(c2) && !Directory.Exists(c3) &&
                    !Directory.Exists(c6) && !Directory.Exists(c7) && !Directory.Exists(c8) && !Directory.Exists(c9) &&
                    Directory.Exists(c4) && Directory.Exists(c5) && Directory.Exists(activeSaveDir),
                    "mapOk=" + mapOk + " | " + r8a + " | " + r8b + " | " + r8c + " | " + r8d + " | " + r8e + " | " + r8f + " | " + r8g);

                // 9. Junction / ReparsePoint guard on cache folder
                string victimDir = Path.Combine(tempRoot, "protected_victim");
                Directory.CreateDirectory(victimDir);
                File.WriteAllText(Path.Combine(victimDir, "precious.txt"), "DO_NOT_DELETE");
                string juncCache = Path.Combine(tempRoot, "cache_vodka");
                var mk = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + juncCache + "\" \"" + victimDir + "\"") { CreateNoWindow = true, UseShellExecute = false });
                if (mk != null) mk.WaitForExit();
                string r9 = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"9\",\"type\":\"cache.clear\",\"payload\":{\"target\":\"cache_vodka\"}}");
                check("Cache.BlockJunctionDeletion",
                    r9.Contains("\"UNAUTHORIZED\"") && File.Exists(Path.Combine(victimDir, "precious.txt")),
                    r9);

                // 10. Config schema=2 backward compatibility
                svc.SaveLauncherIni();
                string iniOut = File.ReadAllText(Path.Combine(tempRoot, "launcher.ini"), Encoding.UTF8);
                check("Config.LauncherIniSchema2", iniOut.Contains("schema=2") && iniOut.Contains("mod_menu="), iniOut);

                // 11. StreamMods Football Jersey Studio + VFS toggle + traversal guard + safe delete
                string r11a = router.HandleSyncForTest(trusted,
                    "{\"v\":1,\"id\":\"11a\",\"type\":\"stream.createJersey\",\"payload\":{\"clubId\":\"gremio-tricolor\",\"clubName\":\"Gremio Tricolor\",\"pattern\":\"stripes_v\",\"colorPrimary\":\"#0D80BF\",\"colorSecondary\":\"#10141A\",\"colorTrim\":\"#F5F7FA\",\"playerName\":\"JASON\",\"playerNumber\":\"10\",\"badgeText\":\"GFPA\",\"sponsorText\":\"IMORTAL\",\"character\":\"Jason\",\"resolution\":1024}}");
                string jDir = Path.Combine(tempRoot, "mods", "stream", "gremio-tricolor_jason_10");
                string jPng = Path.Combine(jDir, "jersey_1024.png");
                string jDds = Path.Combine(jDir, "jersey_1024.dds");
                bool pngOk = File.Exists(jPng) && File.ReadAllBytes(jPng).Length > 1024 && File.ReadAllBytes(jPng)[0] == 0x89 && File.ReadAllBytes(jPng)[1] == 0x50;
                bool ddsOk = File.Exists(jDds) && File.ReadAllBytes(jDds).Length == 128 + 1024 * 1024 * 4 && File.ReadAllBytes(jDds)[0] == 'D' && File.ReadAllBytes(jDds)[1] == 'D' && File.ReadAllBytes(jDds)[2] == 'S';
                string r11b = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"11b\",\"type\":\"stream.toggle\",\"payload\":{\"slug\":\"gremio-tricolor_jason_10\",\"enable\":false}}");
                bool movedDisabled = !Directory.Exists(jDir) && Directory.Exists(Path.Combine(tempRoot, "mods", "stream_disabled", "gremio-tricolor_jason_10"));
                string r11c = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"11c\",\"type\":\"stream.delete\",\"payload\":{\"slug\":\"../data\",\"enabled\":true}}");
                string r11d = router.HandleSyncForTest(trusted, "{\"v\":1,\"id\":\"11d\",\"type\":\"stream.delete\",\"payload\":{\"slug\":\"gremio-tricolor_jason_10\",\"enabled\":false}}");
                bool deletedOk = !Directory.Exists(Path.Combine(tempRoot, "mods", "stream_disabled", "gremio-tricolor_jason_10"));
                check("StreamMods.CreateJerseyToggleAndGuard",
                    r11a.Contains("\"ok\":true") && pngOk && ddsOk && r11b.Contains("\"ok\":true") && movedDisabled &&
                    r11c.Contains("\"UNAUTHORIZED\"") && r11d.Contains("\"ok\":true") && deletedOk,
                    "png=" + pngOk + " dds=" + ddsOk + " moved=" + movedDisabled + " r11c=" + r11c + " del=" + deletedOk);

                // 12. PandaMart v6.5 sync: automatic save backup + standalone ViceHook.dll conflict guard in /mods + clean rollback
                string pmSrc = Path.Combine(tempRoot, "pm_src");
                Directory.CreateDirectory(Path.Combine(pmSrc, "catalog", "buildings"));
                File.WriteAllText(Path.Combine(pmSrc, "phonemod-v6.5.dll"), "MZ_FAKE_PM65");
                File.WriteAllText(Path.Combine(pmSrc, "pandamart.ini"), "[general]\r\nversion=6.5\r\n");
                File.WriteAllText(Path.Combine(pmSrc, "catalog", "buildings", "key.png"), "PNG");

                string pmRtRoot = Path.Combine(tempRoot, "fake_larp");
                string pmRtBin = Path.Combine(pmRtRoot, "bin");
                string pmRtMods = Path.Combine(pmRtRoot, "mods");
                Directory.CreateDirectory(pmRtBin);
                Directory.CreateDirectory(pmRtMods);
                File.WriteAllText(Path.Combine(pmRtMods, "ViceHook.dll"), "STANDALONE_VH");
                File.WriteAllText(Path.Combine(pmRtMods, "phonemod-v6.dll"), "OLD_PM6");

                svc.SyncPandaMartToRuntime(pmRtBin, true, true, pmSrc);
                bool pmEnabledOk =
                    File.Exists(Path.Combine(pmRtMods, "phonemod-v6.5.dll")) &&
                    !File.Exists(Path.Combine(pmRtMods, "ViceHook.dll")) &&
                    File.Exists(Path.Combine(pmRtMods, "ViceHook.dll.pandamart_disabled")) &&
                    !File.Exists(Path.Combine(pmRtMods, "phonemod-v6.dll")) &&
                    File.Exists(Path.Combine(pmRtMods, "phonemod-v6.dll.disabled")) &&
                    File.Exists(Path.Combine(pmRtMods, "pandamart.ini")) &&
                    File.Exists(Path.Combine(pmRtMods, "catalog", "buildings", "key.png")) &&
                    Directory.GetDirectories(Path.Combine(tempRoot, "data", "7952987A"), "saves_backup_pandamart_*").Length >= 1;

                svc.SyncPandaMartToRuntime(pmRtBin, true, false, pmSrc);
                bool pmDisabledOk =
                    !File.Exists(Path.Combine(pmRtMods, "phonemod-v6.5.dll")) &&
                    File.Exists(Path.Combine(pmRtMods, "phonemod-v6.5.dll.disabled")) &&
                    File.Exists(Path.Combine(pmRtMods, "ViceHook.dll")) &&
                    !File.Exists(Path.Combine(pmRtMods, "ViceHook.dll.pandamart_disabled"));

                check("PandaMart.SyncWithoutViceHookConflictAndRollback",
                    pmEnabledOk && pmDisabledOk,
                    "enabledOk=" + pmEnabledOk + " disabledOk=" + pmDisabledOk);

                // 13. VISE Phone App sync (enable_overlay = true + market_empire_phone.luau + icon PNG)
                string vSrc = Path.Combine(tempRoot, "vise_src");
                Directory.CreateDirectory(Path.Combine(vSrc, "scripts", "lib"));
                Directory.CreateDirectory(Path.Combine(vSrc, "scripts", "assets"));
                File.WriteAllText(Path.Combine(vSrc, "scripts", "lib", "phone_app.luau"), "-- lib");
                File.WriteAllText(Path.Combine(vSrc, "scripts", "market_empire_phone.luau"), "-- app");
                File.WriteAllBytes(Path.Combine(vSrc, "scripts", "assets", "market_empire_icon.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47 });
                string vDst = Path.Combine(tempRoot, "vise_rt");
                Directory.CreateDirectory(vDst);
                string vIni = Path.Combine(vDst, "vise.ini");
                File.WriteAllText(vIni, "[vise]\r\ntick_hz = 60\r\nenable_overlay = false\r\nenable_luau_watch = false\r\nframe_gen_compat = true\r\n");
                LauncherService.EnsureViseOverlayEnabled(vIni);
                LauncherService.SyncVisePhoneAppScripts(vSrc, vDst, false);
                string vIniAfter = File.ReadAllText(vIni);
                bool visePhoneFallbackOk =
                    vIniAfter.Contains("enable_overlay = true") &&
                    vIniAfter.Contains("enable_luau_watch = true") &&
                    vIniAfter.Contains("frame_gen_compat = auto") &&
                    vIniAfter.Contains("max_source_bytes = 524288") &&
                    File.Exists(Path.Combine(vDst, "scripts", "market_empire_phone.luau")) &&
                    File.Exists(Path.Combine(vDst, "scripts", "assets", "market_empire_icon.png")) &&
                    File.Exists(Path.Combine(vDst, "scripts", "lib", "phone_app.luau"));
                LauncherService.SyncVisePhoneAppScripts(vSrc, vDst, true);
                bool visePhone3dHandoffOk =
                    !File.Exists(Path.Combine(vDst, "scripts", "market_empire_phone.luau")) &&
                    File.Exists(Path.Combine(vDst, "scripts", "market_empire_phone.luau.disabled"));
                check("VISE.PhoneAppSyncAndOverlayEnabled", visePhoneFallbackOk && visePhone3dHandoffOk,
                    "fallback=" + visePhoneFallbackOk + " handoff3d=" + visePhone3dHandoffOk);

                // 14. CopyFileIfChanged skips redundant SSD writes when size + timestamp match
                string cSrc = Path.Combine(tempRoot, "copy_src.bin");
                string cDst = Path.Combine(tempRoot, "copy_dst.bin");
                File.WriteAllText(cSrc, "PAYLOAD_V1");
                bool copied1 = LauncherService.CopyFileIfChanged(cSrc, cDst);
                bool skipped2 = !LauncherService.CopyFileIfChanged(cSrc, cDst);
                File.WriteAllText(cSrc, "PAYLOAD_V2_LONGER");
                bool copied3 = LauncherService.CopyFileIfChanged(cSrc, cDst) && File.ReadAllText(cDst) == "PAYLOAD_V2_LONGER";
                check("Perf.CopyFileIfChangedSkipsUnchanged", copied1 && skipped2 && copied3,
                    "copied1=" + copied1 + " skipped2=" + skipped2 + " copied3=" + copied3);

                // 15. VI-Emotes v1.2.1 zip extraction + PE MZ validation + runtime detection
                string emZip = Path.Combine(tempRoot, "vi_emotes_test.zip");
                string emRt = Path.Combine(tempRoot, "vi_emotes_rt");
                Directory.CreateDirectory(emRt);
                using (var za = System.IO.Compression.ZipFile.Open(emZip, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var e1 = za.CreateEntry("plugins/vi-emotes-pose.asi");
                    using (var s1 = e1.Open()) { s1.Write(new byte[] { 0x4D, 0x5A, 0x90, 0x00 }, 0, 4); }
                    var e2 = za.CreateEntry("plugins/vi-emotes-pose.ini");
                    using (var sw = new StreamWriter(e2.Open())) { sw.Write("[arms]\r\nelbow_hinge=0\r\n"); }
                    var e3 = za.CreateEntry("scripts/vi_emotes.luau");
                    using (var sw = new StreamWriter(e3.Open())) { sw.Write("-- VI Emotes"); }
                }
                int emCount = LauncherService.ExtractViEmotesZipToRuntime(emZip, emRt);
                bool emInstalled = emCount == 3 && LauncherService.IsViEmotesInstalledInDir(emRt);
                check("VIEmotes.ExtractVerifyAndDetect", emInstalled, "count=" + emCount + " detected=" + LauncherService.IsViEmotesInstalledInDir(emRt));

                // 16. Community Mods Pack v2.7.1 detection (12 mods across standard VISE plugins/scripts + Clancy mods\vise\ + native /mods)
                string cmRtRoot = Path.Combine(tempRoot, "cm_larp");
                string cmRtBin = Path.Combine(cmRtRoot, "bin");
                string cmRtMods = Path.Combine(cmRtRoot, "mods");
                Directory.CreateDirectory(Path.Combine(cmRtBin, "plugins"));
                Directory.CreateDirectory(Path.Combine(cmRtBin, "scripts"));
                Directory.CreateDirectory(cmRtMods);
                File.WriteAllText(Path.Combine(cmRtBin, "plugins", "FocusLoot.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "tracker_hack.luau"), "-- lb");
                File.WriteAllText(Path.Combine(cmRtMods, "HomeSweetHome.dll"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "plugins", "fish-market.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "web_swing.luau"), "-- ws");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "helpme.luau"), "-- hm");
                File.WriteAllText(Path.Combine(cmRtMods, "fight_club.dll"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "plugins", "leonida_native.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "leonida_patrol.luau"), "-- lp");
                File.WriteAllText(Path.Combine(cmRtMods, "vi_radio.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "contractor.luau"), "-- tc");
                File.WriteAllText(Path.Combine(cmRtBin, "plugins", "contractor-pay.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "enrage_vi.luau"), "-- ev");
                File.WriteAllText(Path.Combine(cmRtBin, "plugins", "phone-kit.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmRtBin, "scripts", "vi_emotes.luau"), "-- ve");
                File.WriteAllText(Path.Combine(cmRtBin, "plugins", "vi-emotes-pose.asi"), "MZ");

                string cmClancyRoot = Path.Combine(tempRoot, "cm_clancy");
                string cmClancyBin = Path.Combine(cmClancyRoot, "bin");
                string cmClancyMods = Path.Combine(cmClancyRoot, "mods");
                string cmClancyVise = Path.Combine(cmClancyMods, "vise");
                Directory.CreateDirectory(cmClancyBin);
                Directory.CreateDirectory(Path.Combine(cmClancyVise, "plugins"));
                Directory.CreateDirectory(Path.Combine(cmClancyVise, "scripts"));
                File.WriteAllText(Path.Combine(cmClancyVise, "plugins", "FocusLoot.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "tracker_hack.luau"), "-- lb");
                File.WriteAllText(Path.Combine(cmClancyMods, "HomeSweetHome.dll"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "plugins", "fish-market.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "web_swing.luau"), "-- ws");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "helpme.luau"), "-- hm");
                File.WriteAllText(Path.Combine(cmClancyMods, "fight_club.dll"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "plugins", "leonida_native.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "leonida_patrol.luau"), "-- lp");
                File.WriteAllText(Path.Combine(cmClancyMods, "vi_radio.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "contractor.luau"), "-- tc");
                File.WriteAllText(Path.Combine(cmClancyVise, "plugins", "contractor-pay.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "enrage_vi.luau"), "-- ev");
                File.WriteAllText(Path.Combine(cmClancyVise, "plugins", "phone-kit.asi"), "MZ");
                File.WriteAllText(Path.Combine(cmClancyVise, "scripts", "vi_emotes.luau"), "-- ve");
                File.WriteAllText(Path.Combine(cmClancyVise, "plugins", "vi-emotes-pose.asi"), "MZ");

                var cmAll = LauncherService.DetectCommunityMods(cmRtBin, cmRtMods);
                var cmClancy = LauncherService.DetectCommunityMods(cmClancyBin, cmClancyMods);
                var cmEmpty = LauncherService.DetectCommunityMods(Path.Combine(tempRoot, "missing_rt"), Path.Combine(tempRoot, "missing_mods"));
                check("CommunityMods.DetectInstalledPack",
                    Convert.ToInt32(cmAll["enabledCount"]) == 12 && Convert.ToInt32(cmAll["installedCount"]) == 12 && Convert.ToInt32(cmAll["totalCount"]) == 12 &&
                    Convert.ToInt32(cmClancy["enabledCount"]) == 12 && Convert.ToInt32(cmClancy["installedCount"]) == 12 && Convert.ToInt32(cmClancy["totalCount"]) == 12 &&
                    Convert.ToInt32(cmEmpty["installedCount"]) == 0,
                    "all=" + cmAll["enabledCount"] + "/" + cmAll["totalCount"] + " clancy=" + cmClancy["enabledCount"] + "/" + cmClancy["totalCount"] + " empty=" + cmEmpty["installedCount"]);

                // 16b. Community Mods per-mod toggle OFF -> .disabled -> ON round-trip + unknown ID rejection
                bool offOk = LauncherService.ToggleCommunityModInDirs("enrageVi", false, cmRtBin, cmRtMods) &&
                             LauncherService.ToggleCommunityModInDirs("leonidaPatrol", false, cmClancyBin, cmClancyMods);
                var cmAfterOff = LauncherService.DetectCommunityMods(cmRtBin, cmRtMods);
                var cmClancyOff = LauncherService.DetectCommunityMods(cmClancyBin, cmClancyMods);
                bool onOk = LauncherService.ToggleCommunityModInDirs("enrageVi", true, cmRtBin, cmRtMods) &&
                            LauncherService.ToggleCommunityModInDirs("leonidaPatrol", true, cmClancyBin, cmClancyMods);
                var cmAfterOn = LauncherService.DetectCommunityMods(cmRtBin, cmRtMods);
                bool badIdRejected = false;
                try { LauncherService.ToggleCommunityModInDirs("../evil", false, cmRtBin, cmRtMods); } catch (ArgumentException) { badIdRejected = true; }
                check("CommunityMods.ToggleEnableDisableRoundTrip",
                    offOk && onOk && badIdRejected &&
                    Convert.ToInt32(cmAfterOff["enabledCount"]) == 11 && Convert.ToInt32(cmAfterOff["installedCount"]) == 12 &&
                    Convert.ToInt32(cmClancyOff["enabledCount"]) == 11 && Convert.ToInt32(cmClancyOff["installedCount"]) == 12 &&
                    Convert.ToInt32(cmAfterOn["enabledCount"]) == 12,
                    "off=" + cmAfterOff["enabledCount"] + "/" + cmAfterOff["installedCount"] + " clancyOff=" + cmClancyOff["enabledCount"] + " on=" + cmAfterOn["enabledCount"] + " badId=" + badIdRejected);

                // 17. GitHubUpdater No-API redirect + Atom parsers (immune to 60 req/h REST API 403 rate limit)
                string parsed302 = GitHubUpdater.ExtractTagFromUrl("https://github.com/letilav0/VISE/releases/tag/v0.9.8");
                string parsedAtom = GitHubUpdater.ExtractTagFromAtomXml("<feed><entry><link href=\"https://github.com/c4k3ss/GTA-VI-Spotify-Radio/releases/tag/v0.3.4-rc.2\"/></entry></feed>");
                check("GitHubUpdater.NoApiTagParsers",
                    parsed302 == "v0.9.8" && parsedAtom == "v0.3.4-rc.2",
                    "302=" + parsed302 + " atom=" + parsedAtom);
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("[FAIL] UnhandledException :: " + ex.Message);
            }

            Console.WriteLine(string.Format("SUMMARY: Passed={0} Failed={1}", passed, failed));
            return failed == 0 ? 0 : 1;
        }
    }

    internal sealed class SubStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _offset;
        private readonly long _length;
        private long _pos;

        public SubStream(Stream inner, long offset, long length)
        {
            _inner = inner;
            _offset = offset;
            _length = length;
            _pos = 0;
            _inner.Seek(_offset, SeekOrigin.Begin);
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _length; } }
        public override long Position
        {
            get { return _pos; }
            set { Seek(value, SeekOrigin.Begin); }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long remaining = _length - _pos;
            if (remaining <= 0) return 0;
            int toRead = (int)Math.Min(count, remaining);
            _inner.Seek(_offset + _pos, SeekOrigin.Begin);
            int read = _inner.Read(buffer, offset, toRead);
            _pos += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long next;
            if (origin == SeekOrigin.Begin) next = offset;
            else if (origin == SeekOrigin.Current) next = _pos + offset;
            else next = _length + offset;
            if (next < 0) next = 0;
            if (next > _length) next = _length;
            _pos = next;
            return _pos;
        }

        public override void Flush() { }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    internal static class EmbeddedBundleExtractor
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MILPK24\0");

        public static bool TryReadHeader(string exePath, out long offset, out long length)
        {
            offset = 0;
            length = 0;
            try
            {
                using (var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 4096) return false;
                    fs.Seek(-24, SeekOrigin.End);
                    byte[] trailer = new byte[24];
                    if (fs.Read(trailer, 0, 24) != 24) return false;
                    for (int i = 0; i < 8; i++)
                    {
                        if (trailer[16 + i] != Magic[i]) return false;
                    }
                    long off = BitConverter.ToInt64(trailer, 0);
                    long len = BitConverter.ToInt64(trailer, 8);
                    if (off <= 0 || len <= 0 || off + len != fs.Length - 24) return false;
                    offset = off;
                    length = len;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static int CountEntries(string exePath, long offset, long length)
        {
            try
            {
                using (var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sub = new SubStream(fs, offset, length))
                using (var zip = new ZipArchive(sub, ZipArchiveMode.Read, true))
                {
                    return zip.Entries.Count;
                }
            }
            catch
            {
                return 0;
            }
        }

        public static void EnsureExtracted(string rootDir)
        {
            string exePath = Application.ExecutablePath;
            long offset, length;
            if (!TryReadHeader(exePath, out offset, out length)) return;

            string binDir = Path.Combine(rootDir, "bin");
            string stampPath = Path.Combine(binDir, ".bundle_stamp");
            string expectedStamp = string.Format("v{0}|{1}|{2}", Program.AppVersion, offset, length);

            bool corePresent =
                File.Exists(Path.Combine(binDir, "darner.exe")) &&
                File.Exists(Path.Combine(binDir, "nextena_victory.exe")) &&
                File.Exists(Path.Combine(binDir, "runtimes", "larpcity", "larp.exe")) &&
                File.Exists(Path.Combine(binDir, "runtimes", "vodka", "vodka.exe")) &&
                File.Exists(Path.Combine(binDir, "ui", "index.html")) &&
                File.Exists(Path.Combine(binDir, "webview2", "Microsoft.Web.WebView2.WinForms.dll"));

            if (corePresent && File.Exists(stampPath))
            {
                try
                {
                    if (File.ReadAllText(stampPath, Encoding.UTF8).Trim() == expectedStamp)
                        return;
                }
                catch { }
            }

            using (var dlg = new BundleExtractForm(exePath, offset, length, rootDir, stampPath, expectedStamp))
            {
                dlg.ShowDialog();
            }
        }
    }

    internal sealed class BundleExtractForm : Form
    {
        private readonly string _exePath;
        private readonly long _offset;
        private readonly long _length;
        private readonly string _rootDir;
        private readonly string _stampPath;
        private readonly string _expectedStamp;
        private readonly Label _lblTitle;
        private readonly Label _lblDetail;
        private readonly ProgressBar _bar;

        public BundleExtractForm(string exePath, long offset, long length, string rootDir, string stampPath, string expectedStamp)
        {
            _exePath = exePath;
            _offset = offset;
            _length = length;
            _rootDir = rootDir;
            _stampPath = stampPath;
            _expectedStamp = expectedStamp;

            Text = "Menyoo Instant Launcher v" + Program.AppVersion + " — Preparando Pacote All-in-One";
            Size = new Size(510, 178);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(14, 21, 29);
            ForeColor = Color.FromArgb(238, 246, 250);
            Font = new Font("Segoe UI", 9.5f);

            _lblTitle = new Label
            {
                Text = "Extraindo emuladores, DLSS/FSR e Mod Menus (1a execucao)...",
                Font = new Font("Segoe UI", 10.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 212, 255),
                Location = new Point(18, 18),
                Size = new Size(460, 24)
            };
            _bar = new ProgressBar
            {
                Location = new Point(18, 54),
                Size = new Size(458, 24),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            _lblDetail = new Label
            {
                Text = "Inicializando pacote integrado (saves e configs existentes sao preservados)...",
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = Color.FromArgb(170, 195, 212),
                Location = new Point(18, 90),
                Size = new Size(460, 36)
            };
            Controls.Add(_lblTitle);
            Controls.Add(_bar);
            Controls.Add(_lblDetail);

            try
            {
                float dpiScale = 1.0f;
                using (var g = CreateGraphics())
                {
                    if (g.DpiX > 96f) dpiScale = Math.Min(2.5f, g.DpiX / 96f);
                }
                if (dpiScale > 1.05f)
                {
                    Scale(new SizeF(dpiScale, dpiScale));
                }
            }
            catch { }

            Shown += (s, e) => ThreadPool.QueueUserWorkItem(_ => RunExtraction());
        }

        private void RunExtraction()
        {
            string err = null;
            try
            {
                string fullRoot = Path.GetFullPath(_rootDir).TrimEnd('\\') + "\\";
                using (var fs = new FileStream(_exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sub = new SubStream(fs, _offset, _length))
                using (var zip = new ZipArchive(sub, ZipArchiveMode.Read, true))
                {
                    int total = Math.Max(1, zip.Entries.Count);
                    int idx = 0;
                    int lastPct = -1;
                    foreach (var entry in zip.Entries)
                    {
                        idx++;
                        string rel = entry.FullName.Replace('/', '\\').TrimStart('\\');
                        if (string.IsNullOrEmpty(rel) || rel.EndsWith("\\")) continue;

                        string dst = Path.GetFullPath(Path.Combine(_rootDir, rel));
                        if (!dst.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) continue;

                        // Preserve existing user config files
                        string fileName = Path.GetFileName(dst);
                        if (File.Exists(dst) && (
                            fileName.Equals("menyooConfig.ini", StringComparison.OrdinalIgnoreCase) ||
                            fileName.Equals("launcher.ini", StringComparison.OrdinalIgnoreCase) ||
                            fileName.Equals("game-dir.txt", StringComparison.OrdinalIgnoreCase) ||
                            fileName.Equals("settings.ini", StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        string dir = Path.GetDirectoryName(dst);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                        try
                        {
                            using (var srcStream = entry.Open())
                            using (var dstStream = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                srcStream.CopyTo(dstStream);
                            }
                            if (entry.LastWriteTime.Year >= 2000)
                            {
                                try { File.SetLastWriteTimeUtc(dst, entry.LastWriteTime.UtcDateTime); } catch { }
                            }
                        }
                        catch
                        {
                            // Skip locked file cleanly if another process holds it
                        }

                        int pct = (int)((idx * 100L) / total);
                        if (pct != lastPct || idx == total)
                        {
                            lastPct = pct;
                            string shortRel = rel.Length > 58 ? "..." + rel.Substring(rel.Length - 55) : rel;
                            int capPct = Math.Min(100, Math.Max(0, pct));
                            int capIdx = idx;
                            try
                            {
                                if (!IsDisposed && IsHandleCreated)
                                {
                                    BeginInvoke((Action)(() =>
                                    {
                                        _bar.Value = capPct;
                                        _lblDetail.Text = string.Format("{0}% ({1}/{2})  •  {3}", capPct, capIdx, total, shortRel);
                                    }));
                                }
                            }
                            catch { }
                        }
                    }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(_stampPath));
                File.WriteAllText(_stampPath, _expectedStamp, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }

            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (!string.IsNullOrEmpty(err))
                        {
                            MessageBox.Show("Aviso ao extrair pacote integrado:\n" + err, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        Close();
                    }));
                }
            }
            catch { }
        }
    }

    internal sealed class GitHubReleaseInfo
    {
        public bool Success;
        public string TagName = "";
        public string Title = "";
        public string HtmlUrl = "";
        public string PublishedAt = "";
        public string Body = "";
        public string ExeDownloadUrl = "";
        public string Sha256SumsUrl = "";
        public string Error = "";
    }

    internal static class GitHubUpdater
    {
        private static string ExtractJsonString(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            string raw = m.Groups[1].Value;
            return raw.Replace("\\r\\n", Environment.NewLine)
                      .Replace("\\n", Environment.NewLine)
                      .Replace("\\\"", "\"")
                      .Replace("\\\\", "\\")
                      .Replace("\\/", "/");
        }

        public static string ExtractTagFromUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            var m = Regex.Match(url, "/releases/tag/([^/?#\"'<>\\s]+)", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            try { return Uri.UnescapeDataString(m.Groups[1].Value); } catch { return m.Groups[1].Value; }
        }

        public static string ExtractTagFromAtomXml(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            var m = Regex.Match(xml, "/releases/tag/([^/?#\"'<>\\s]+)", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            try { return Uri.UnescapeDataString(m.Groups[1].Value); } catch { return m.Groups[1].Value; }
        }

        public static GitHubReleaseInfo FetchLatestTagNoApi(string repo, bool preferPrerelease)
        {
            var res = new GitHubReleaseInfo();
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                if (ServicePointManager.DefaultConnectionLimit < 32)
                    ServicePointManager.DefaultConnectionLimit = 32;

                string tag = "";
                int httpCode = 0;

                // 1) Lightweight HEAD redirect on github.com/<repo>/releases/latest (0 API rate-limit cost)
                if (!preferPrerelease)
                {
                    try
                    {
                        var req = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/releases/latest");
                        req.Method = "HEAD";
                        req.AllowAutoRedirect = false;
                        req.KeepAlive = false;
                        req.Timeout = 8000;
                        req.ReadWriteTimeout = 8000;
                        req.UserAgent = "MenyooInstantLauncher/" + Program.AppVersion;
                        string loc = "";
                        try
                        {
                            using (var resp = (HttpWebResponse)req.GetResponse())
                            {
                                httpCode = (int)resp.StatusCode;
                                loc = resp.Headers["Location"] ?? "";
                            }
                        }
                        catch (WebException wex)
                        {
                            var hr = wex.Response as HttpWebResponse;
                            if (hr != null)
                            {
                                httpCode = (int)hr.StatusCode;
                                loc = hr.Headers["Location"] ?? "";
                                hr.Close();
                            }
                        }
                        tag = ExtractTagFromUrl(loc);
                    }
                    catch { }
                }

                // Short-circuit known DMCA (451) or removed (404) repos cleanly
                if (httpCode == 451)
                {
                    res.Success = false;
                    res.Error = "DMCA/451 (cópia local preservada)";
                    return res;
                }
                if (httpCode == 404)
                {
                    res.Success = false;
                    res.Error = "Repo 404 (cópia local preservada)";
                    return res;
                }

                // 2) Public Atom feed fallback (covers pre-releases & repos without "latest" tag, 0 API rate-limit cost)
                if (string.IsNullOrEmpty(tag))
                {
                    try
                    {
                        var req2 = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/releases.atom");
                        req2.Method = "GET";
                        req2.KeepAlive = false;
                        req2.Timeout = 8000;
                        req2.ReadWriteTimeout = 8000;
                        req2.UserAgent = "MenyooInstantLauncher/" + Program.AppVersion;
                        using (var resp2 = (HttpWebResponse)req2.GetResponse())
                        using (var sr = new StreamReader(resp2.GetResponseStream(), Encoding.UTF8))
                        {
                            string xml = sr.ReadToEnd();
                            tag = ExtractTagFromAtomXml(xml);
                        }
                    }
                    catch (WebException wex)
                    {
                        var hr = wex.Response as HttpWebResponse;
                        if (hr != null)
                        {
                            int code = (int)hr.StatusCode;
                            hr.Close();
                            if (code == 451) { res.Success = false; res.Error = "DMCA/451 (cópia local preservada)"; return res; }
                            if (code == 404) { res.Success = false; res.Error = "Repo 404 (cópia local preservada)"; return res; }
                        }
                        else if (wex.Status == WebExceptionStatus.ConnectionClosed ||
                                 wex.Status == WebExceptionStatus.KeepAliveFailure ||
                                 wex.Status == WebExceptionStatus.SecureChannelFailure)
                        {
                            // GitHub closes/resets TLS on some DMCA-blocked release endpoints; probe repo page HEAD
                            try
                            {
                                var probe = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo);
                                probe.Method = "HEAD";
                                probe.AllowAutoRedirect = false;
                                probe.KeepAlive = false;
                                probe.Timeout = 5000;
                                probe.UserAgent = "MenyooInstantLauncher/" + Program.AppVersion;
                                using (var pr = (HttpWebResponse)probe.GetResponse()) { }
                            }
                            catch (WebException pwex)
                            {
                                var phr = pwex.Response as HttpWebResponse;
                                if (phr != null)
                                {
                                    int pcode = (int)phr.StatusCode;
                                    phr.Close();
                                    if (pcode == 451) { res.Success = false; res.Error = "DMCA/451 (cópia local preservada)"; return res; }
                                    if (pcode == 404) { res.Success = false; res.Error = "Repo 404 (cópia local preservada)"; return res; }
                                }
                            }
                            res.Success = false;
                            res.Error = "DMCA/Indisponível (cópia local preservada)";
                            return res;
                        }
                        res.Success = false;
                        res.Error = wex.Message;
                        return res;
                    }
                }

                if (!string.IsNullOrEmpty(tag))
                {
                    res.TagName = tag;
                    res.Title = tag;
                    res.HtmlUrl = "https://github.com/" + repo + "/releases/tag/" + Uri.EscapeDataString(tag);
                    res.ExeDownloadUrl = "https://github.com/" + repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/Menyoo_Instant_Launcher.exe";
                    res.Sha256SumsUrl = "https://github.com/" + repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/SHA256SUMS.txt";
                    res.Success = true;
                    return res;
                }

                res.Success = false;
                res.Error = "Release vazia ou tag ausente.";
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Error = ex.Message;
            }
            return res;
        }

        public static GitHubReleaseInfo FetchLatestRelease(string repo)
        {
            var res = new GitHubReleaseInfo();
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "MenyooInstantLauncher/" + Program.AppVersion);
                    wc.Headers.Add("Accept", "application/vnd.github+json");
                    string token = Environment.GetEnvironmentVariable("GITHUB_TOKEN") ?? Environment.GetEnvironmentVariable("GH_TOKEN");
                    if (!string.IsNullOrWhiteSpace(token))
                        wc.Headers.Add("Authorization", "Bearer " + token.Trim());
                    string url = "https://api.github.com/repos/" + repo + "/releases/latest";
                    string json = wc.DownloadString(url);

                    res.TagName = ExtractJsonString(json, "tag_name");
                    res.Title = ExtractJsonString(json, "name");
                    res.HtmlUrl = ExtractJsonString(json, "html_url");
                    res.PublishedAt = ExtractJsonString(json, "published_at");
                    res.Body = ExtractJsonString(json, "body");

                    // Find direct Menyoo_Instant_Launcher.exe asset URL if published
                    var am = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*Menyoo_Instant_Launcher[^\"]*\\.exe)\"", RegexOptions.IgnoreCase);
                    if (am.Success)
                    {
                        res.ExeDownloadUrl = am.Groups[1].Value.Replace("\\/", "/");
                    }
                    var sm = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*SHA256SUMS[^\"]*\\.txt)\"", RegexOptions.IgnoreCase);
                    if (sm.Success)
                    {
                        res.Sha256SumsUrl = sm.Groups[1].Value.Replace("\\/", "/");
                    }
                    res.Success = !string.IsNullOrEmpty(res.TagName);
                    if (!res.Success) res.Error = "Release vazia ou tag ausente.";
                }
            }
            catch (WebException wex)
            {
                int code = 0;
                var hr = wex.Response as HttpWebResponse;
                if (hr != null) { code = (int)hr.StatusCode; hr.Close(); }
                // Automatic zero-rate-limit fallback when api.github.com returns 403/429
                if (code == 403 || code == 429)
                {
                    var fb = FetchLatestTagNoApi(repo, false);
                    if (fb.Success) return fb;
                }
                res.Success = false;
                res.Error = wex.Message;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Error = ex.Message;
            }
            return res;
        }

        public static string FetchGiteaLatestTag(string apiUrl)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "MenyooInstantLauncher/" + Program.AppVersion);
                    string json = wc.DownloadString(apiUrl);
                    return ExtractJsonString(json, "tag_name");
                }
            }
            catch { return ""; }
        }

        public static int[] ParseSemVer(string raw)
        {
            var nums = new[] { 0, 0, 0 };
            if (string.IsNullOrEmpty(raw)) return nums;
            var m = Regex.Match(raw, @"(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return nums;
            int.TryParse(m.Groups[1].Value, out nums[0]);
            if (m.Groups[2].Success) int.TryParse(m.Groups[2].Value, out nums[1]);
            if (m.Groups[3].Success) int.TryParse(m.Groups[3].Value, out nums[2]);
            return nums;
        }

        public static bool IsNewerVersion(string remoteTag, string localVersion)
        {
            int[] r = ParseSemVer(remoteTag);
            int[] l = ParseSemVer(localVersion);
            for (int i = 0; i < 3; i++)
            {
                if (r[i] > l[i]) return true;
                if (r[i] < l[i]) return false;
            }
            return false;
        }
    }

    internal static class SettingsIniStore
    {
        public static Dictionary<string, string> Load(string path)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return dict;
            try
            {
                foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    dict[k] = v;
                }
            }
            catch { }
            return dict;
        }

        public static void SaveMerging(string path, Dictionary<string, string> updates, Dictionary<string, string> sectionMap)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var lines = File.Exists(path)
                ? new List<string>(File.ReadAllLines(path, Encoding.UTF8))
                : new List<string> { "; Managed by Menyoo Instant Launcher & F10 overlay", "[picture]", "[untested]" };

            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith(";") || trimmed.StartsWith("#") || trimmed.StartsWith("[")) continue;
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                string key = trimmed.Substring(0, eq).Trim();
                string newVal;
                if (updates.TryGetValue(key, out newVal))
                {
                    lines[i] = key + " = " + newVal;
                    written.Add(key);
                }
            }

            // Append any keys that did not exist yet into their matching section
            foreach (var kv in updates)
            {
                if (written.Contains(kv.Key)) continue;
                string targetSec = sectionMap.ContainsKey(kv.Key) ? sectionMap[kv.Key] : "[picture]";
                int secIdx = -1;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].Trim().Equals(targetSec, StringComparison.OrdinalIgnoreCase))
                    {
                        secIdx = i;
                        break;
                    }
                }
                if (secIdx >= 0)
                {
                    lines.Insert(secIdx + 1, kv.Key + " = " + kv.Value);
                }
                else
                {
                    lines.Add("");
                    lines.Add(targetSec);
                    lines.Add(kv.Key + " = " + kv.Value);
                }
            }

            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }
    }

    internal sealed class HardwareInfo
    {
        public string GpuName = "Desconhecida";
        public uint VendorId;
        public string VendorTag = "GPU";
        public string GpuArch = "Generic";
        public double VramGb;
        public double RamGb;
        public double CommitLimitGb;
        public int CpuThreads = Environment.ProcessorCount;
        public bool IsAmd;
        public bool IsNvidia;
        public bool IsIntel;
        public bool IsAmdRdna4;
        public bool IsHybridMultiGpu;
        public int TdrDelay = -1;
        public bool HagsEnabled;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateDXGIFactory1Fn(ref Guid riid, out IntPtr ppFactory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Fn(IntPtr factory, uint index, out IntPtr ppAdapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Fn(IntPtr adapter, out DXGI_ADAPTER_DESC1 pDesc);

        public static HardwareInfo Detect()
        {
            var info = new HardwareInfo();
            info.DetectMemory();
            info.DetectGpuViaDxgi();
            info.RefreshTdr();
            return info;
        }

        private void DetectMemory()
        {
            try
            {
                var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref ms))
                {
                    RamGb = Math.Round(ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    CommitLimitGb = Math.Round(ms.ullTotalPageFile / (1024.0 * 1024.0 * 1024.0), 1);
                }
            }
            catch { }
        }

        private void DetectGpuViaDxgi()
        {
            // Explicitly load System32\dxgi.dll so we never trigger Menyoo's bin\dxgi.dll proxy
            IntPtr hDxgi = LoadLibraryW(Path.Combine(Environment.SystemDirectory, "dxgi.dll"));
            if (hDxgi == IntPtr.Zero) return;

            IntPtr pCreate = GetProcAddress(hDxgi, "CreateDXGIFactory1");
            if (pCreate == IntPtr.Zero) return;

            var createFactory = (CreateDXGIFactory1Fn)Marshal.GetDelegateForFunctionPointer(pCreate, typeof(CreateDXGIFactory1Fn));
            Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            IntPtr factoryPtr;
            if (createFactory(ref iidFactory1, out factoryPtr) != 0 || factoryPtr == IntPtr.Zero) return;

            try
            {
                IntPtr factoryVtbl = Marshal.ReadIntPtr(factoryPtr);
                IntPtr pEnum = Marshal.ReadIntPtr(factoryVtbl, 12 * IntPtr.Size); // IDXGIFactory1::EnumAdapters1
                var enumAdapters1 = (EnumAdapters1Fn)Marshal.GetDelegateForFunctionPointer(pEnum, typeof(EnumAdapters1Fn));

                var hwAdapters = new List<DXGI_ADAPTER_DESC1>();
                for (uint i = 0; i < 16; i++)
                {
                    IntPtr adapterPtr;
                    int hr = enumAdapters1(factoryPtr, i, out adapterPtr);
                    if (hr != 0 || adapterPtr == IntPtr.Zero) break;
                    try
                    {
                        IntPtr adapterVtbl = Marshal.ReadIntPtr(adapterPtr);
                        IntPtr pGetDesc1 = Marshal.ReadIntPtr(adapterVtbl, 10 * IntPtr.Size); // IDXGIAdapter1::GetDesc1
                        var getDesc1 = (GetDesc1Fn)Marshal.GetDelegateForFunctionPointer(pGetDesc1, typeof(GetDesc1Fn));
                        DXGI_ADAPTER_DESC1 desc;
                        if (getDesc1(adapterPtr, out desc) == 0)
                        {
                            // Skip software renderer (DXGI_ADAPTER_FLAG_SOFTWARE = 2)
                            if ((desc.Flags & 2u) == 0) hwAdapters.Add(desc);
                        }
                    }
                    finally
                    {
                        Marshal.Release(adapterPtr);
                    }
                }

                if (hwAdapters.Count == 0) return;
                IsHybridMultiGpu = hwAdapters.Count >= 2;

                // Pick the adapter with highest DedicatedVideoMemory
                DXGI_ADAPTER_DESC1 best = hwAdapters[0];
                foreach (var a in hwAdapters)
                {
                    if (a.DedicatedVideoMemory.ToUInt64() > best.DedicatedVideoMemory.ToUInt64()) best = a;
                }

                GpuName = (best.Description ?? "GPU").Trim();
                VendorId = best.VendorId;
                VramGb = Math.Round(best.DedicatedVideoMemory.ToUInt64() / (1024.0 * 1024.0 * 1024.0), 1);

                if (VendorId == 0x1002)
                {
                    IsAmd = true;
                    VendorTag = "AMD";
                    string up = GpuName.ToUpperInvariant();
                    if (Regex.IsMatch(up, @"\b90[0-9]{2}\b|RDNA\s*4"))
                    {
                        IsAmdRdna4 = true;
                        GpuArch = "RDNA 4";
                    }
                    else if (Regex.IsMatch(up, @"\b7[0-9]{3}\b|RDNA\s*3"))
                    {
                        GpuArch = "RDNA 3";
                    }
                    else if (Regex.IsMatch(up, @"\b6[0-9]{3}\b|RDNA\s*2"))
                    {
                        GpuArch = "RDNA 2";
                    }
                    else
                    {
                        GpuArch = "Radeon";
                    }
                }
                else if (VendorId == 0x10DE)
                {
                    IsNvidia = true;
                    VendorTag = "NVIDIA";
                    string up = GpuName.ToUpperInvariant();
                    if (up.Contains("RTX 50")) GpuArch = "RTX 50";
                    else if (up.Contains("RTX 40")) GpuArch = "RTX 40";
                    else if (up.Contains("RTX 30")) GpuArch = "RTX 30";
                    else if (up.Contains("RTX 20")) GpuArch = "RTX 20";
                    else GpuArch = "GeForce";
                }
                else if (VendorId == 0x8086)
                {
                    IsIntel = true;
                    VendorTag = "Intel";
                    GpuArch = "Arc/Intel";
                }
            }
            finally
            {
                Marshal.Release(factoryPtr);
            }
        }

        public void RefreshTdr()
        {
            TdrDelay = -1;
            HagsEnabled = false;
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("TdrDelay");
                        if (val != null) TdrDelay = Convert.ToInt32(val);
                        object hags = key.GetValue("HwSchMode");
                        if (hags != null) HagsEnabled = Convert.ToInt32(hags) == 2;
                    }
                }
            }
            catch { }
        }

        public bool RecommendSeriesX()
        {
            return VramGb >= 12.0 && RamGb >= 24.0;
        }

        public int RecommendPreloadThreads()
        {
            if (CpuThreads >= 16) return 6;
            if (CpuThreads >= 12) return 4;
            return 2;
        }

        public int RecommendDStorageWorkers()
        {
            if (CpuThreads >= 16) return 8;
            if (CpuThreads >= 12) return 6;
            return 4;
        }

        public int RecommendNvidiaHeapMb()
        {
            return VramGb <= 8.5 ? 1024 : 2048;
        }

        public string RecommendSummary()
        {
            string console = RecommendSeriesX() ? "Series X (4K)" : "Series S (1080p)";
            if (IsNvidia)
                return string.Format("Darner v2026.12.12 / VODKA v0.7.7 / Clancy v2.1.0 / LMB v0.8.1 (NVIDIA) | {0} | Heap {1} MB", console, RecommendNvidiaHeapMb());
            if (IsAmd && IsAmdRdna4)
                return string.Format("VODKA-RDNA v1.5.0-pre.2 / Clancy v2.1.0 / LMB v0.8.1 / LarpCity v1.3.1 / VIctory-Bogdy v2.6.0 | {0} | FSR 4", console);
            if (IsAmd)
                return string.Format("VODKA-RDNA v1.5.0-pre.2 / Clancy v2.1.0 / LMB v0.8.1 / LarpCity v1.3.1 / VIctory-Bogdy v2.6.0 ({0}) | {1} | FSR 3.1/XeSS", GpuArch, console);
            return string.Format("Nextena v1.2.0 (Zero Preload) | {0} | 8ms PSO", console);
        }
    }

    internal sealed class LauncherForm : Form
    {
        // Runtime ComboBox indices
        private const int RT_AUTO = 0;
        private const int RT_NEXTENA = 1;
        private const int RT_DARNER = 2;
        private const int RT_LARPCITY = 3;
        private const int RT_LARP_AMD = 4;
        private const int RT_VODKA = 5;
        private const int RT_CUSTOM = 6;
        private const int RT_VICTORY_BOGDY = 7;
        private const int RT_KELVAROQ = 8;
        private const int RT_LMB = 9;
        private const int RT_CLANCY = 10;

        // Unified Mod Menu selector indices (zero overlay overlap by design)
        private const int MOD_MENYOO_ONLY = 0;
        private const int MOD_KEROSENE_ONLY = 1;
        private const int MOD_VISE_ONLY = 2;
        private const int MOD_MENYOO_PLUS_VISE_SCRIPTS = 3;
        private const int MOD_NONE = 4;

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
        private readonly string _marketEmpireExe;
        private readonly string _marketEmpireSensorSrc;
        private readonly string _mediaRadioExe;
        private readonly string _iconsInstallerExe;

        private readonly HardwareInfo _hw;

        private TextBox _txtGameDir;
        private Label _lblGameStatus;
        private Label _lblHardware;
        private Label _lblAutoSummary;
        private Label _lblTdrStatus;
        private ComboBox _cmbRuntime;
        private TextBox _txtCustomRuntime;
        private Button _btnBrowseRuntime;
        private Label _lblRtHint;
        private ComboBox _cmbConsole;
        private ComboBox _cmbDisplay;
        private ComboBox _cmbPsoBudget;
        private ComboBox _cmbWorkers;
        private ComboBox _cmbVrs;
        private CheckBox _chkSkipIntro;
        private CheckBox _chkAmdWave32;
        private CheckBox _chkRayTracing;
        private ComboBox _cmbModMenu;
        private Label _lblModHint;
        private ComboBox _cmbLanguage;
        private ComboBox _cmbHotkey;
        private Label _lblLeonidaMods;
        private Button _btnMarketEmpire;
        private Button _btnMediaRadio;
        private Button _btnIconsMod;
        private Label _lblShortcuts;
        private TextBox _txtLog;
        private Button _btnPlay;
        private Button _btnBrowse;
        private Button _btnAutoConfig;
        private Button _btnTdr;
        private Button _btnNvProfile;
        private Button _btnImportSave;
        private Button _btnLogs;
        private Button _btnClearCache;

        // v2.4 Tabbed UI, Header Update Pill, Advanced Graphics & GitHub Auto-Updater
        private Button _btnHeaderUpdate;
        private Button[] _navButtons;
        private Panel[] _tabPanels;
        private int _activeTab;
        private readonly Dictionary<string, ComboBox> _gfxCombos = new Dictionary<string, ComboBox>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _gfxSections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Label _lblGfxStatus;
        private Label _lblUpdStatus;
        private TextBox _txtUpdNotes;
        private Button _btnUpdCheck;
        private Button _btnUpdDownload;
        private Button _btnUpdOpenGitHub;
        private Button _btnRadarCheck;
        private TextBox _txtRadarLog;
        private GitHubReleaseInfo _latestRelease;
        private bool _checkingUpdate;
        private bool _checkingRadar;

        private Process _gameProcess;
        private StreamWriter _logWriter;
        private string _currentLogPath;
        private readonly object _logLock = new object();

        // Dark Emerald/Cyan Instant-Start palette
        private static readonly Color BgMain = Color.FromArgb(12, 18, 24);
        private static readonly Color BgCard = Color.FromArgb(20, 29, 39);
        private static readonly Color BgInput = Color.FromArgb(28, 40, 54);
        private static readonly Color BorderCard = Color.FromArgb(40, 62, 78);
        private static readonly Color TextPrimary = Color.FromArgb(238, 246, 250);
        private static readonly Color TextMuted = Color.FromArgb(150, 175, 192);
        private static readonly Color AccentPink = Color.FromArgb(16, 185, 129);   // Primary Instant-Start Emerald
        private static readonly Color AccentCyan = Color.FromArgb(0, 212, 255);
        private static readonly Color AccentGreen = Color.FromArgb(52, 232, 158);
        private static readonly Color AccentPurple = Color.FromArgb(148, 108, 255);
        private static readonly Color StatusAmber = Color.FromArgb(255, 185, 70);

        private static readonly Tuple<string, string>[] HotkeyItems =
        {
            Tuple.Create("F8 (Recomendado)", "119"),
            Tuple.Create("F7 (Padrao v3.4.5)", "118"),
            Tuple.Create("F4", "115"),
            Tuple.Create("F9", "120"),
            Tuple.Create("Insert", "45")
        };

        private static readonly Tuple<string, string>[] LanguageItems =
        {
            Tuple.Create("Portugues (BR)", "pt-BR"),
            Tuple.Create("English (US)", "en-US"),
            Tuple.Create("Espanol", "es-ES"),
            Tuple.Create("Francais", "fr-FR"),
            Tuple.Create("Italiano", "it-IT"),
            Tuple.Create("Turkce", "tr-TR"),
            Tuple.Create("Chinese (CN)", "zh-CN")
        };

        public LauncherForm()
        {
            _rootDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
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
            _bogdyExe = DetectFirstExistingExe(new[]
            {
                Path.Combine(downloads, "VIctory-Bogdy-2.5.0", "victory-amd.exe"),
                Path.Combine(downloads, "VIctory-Bogdy", "victory-amd.exe"),
                Path.Combine(desktop, "VIctory-Bogdy-2.5.0", "victory-amd.exe"),
                Path.Combine(_binDir, "runtimes", "victory-bogdy", "victory-amd.exe")
            });
            _kelvaroqExe = DetectFirstExistingExe(new[]
            {
                Path.Combine(downloads, "Kelvaroq-0.3.1-test.46", "Kelvaroq", "native", "kelvaroq-engine.exe"),
                Path.Combine(downloads, "Kelvaroq-0.3.1-test.46", "native", "kelvaroq-engine.exe"),
                Path.Combine(downloads, "Kelvaroq", "native", "kelvaroq-engine.exe"),
                Path.Combine(_binDir, "runtimes", "kelvaroq", "kelvaroq-engine.exe")
            });
            _lmbExe = DetectFirstExistingExe(new[]
            {
                Path.Combine(downloads, "larp-more-better-0.8.1", "LarpMoreBetter-0.8.1", "bin", "larp.exe"),
                Path.Combine(downloads, "larp-more-better-0.8.1", "bin", "larp.exe"),
                Path.Combine(downloads, "larp-more-better", "bin", "larp.exe"),
                Path.Combine(_binDir, "runtimes", "lmb", "larp.exe")
            });
            _clancyExe = DetectFirstExistingExe(new[]
            {
                Path.Combine(downloads, "Clancy-2.1.0", "bin", "clancy.exe"),
                Path.Combine(downloads, "Clancy-2.0.1", "bin", "clancy.exe"),
                Path.Combine(downloads, "Clancy", "bin", "clancy.exe"),
                Path.Combine(desktop, "Clancy-2.1.0", "bin", "clancy.exe"),
                Path.Combine(desktop, "Clancy-2.0.1", "bin", "clancy.exe"),
                Path.Combine(_binDir, "runtimes", "clancy", "bin", "clancy.exe")
            });

            _menyooConfigPath = Path.Combine(_binDir, "menyooStuff", "menyooConfig.ini");
            _gameDirFile = Path.Combine(_rootDir, "game-dir.txt");
            _launcherIniPath = Path.Combine(_rootDir, "launcher.ini");

            _marketEmpireExe = Path.Combine(desktop, "MarketEmpire_Mod", "MarketEmpire.exe");
            _marketEmpireSensorSrc = Path.Combine(desktop, "MarketEmpire_Mod", "sensor", "MarketEmpireSensor.dll");
            _mediaRadioExe = Path.Combine(_rootDir, "MediaRadio", "MediaRadio_Companion.exe");
            _iconsInstallerExe = Path.Combine(_rootDir, "tools", "GTA_VI_Button_Icons_Installer.exe");

            InitializeUi();
            ApplyAutoConfig(false);
            LoadSettings();
            LoadAdvancedGraphicsFromIni();
            UpdateRuntimeUi();
            UpdateGameDirStatus();
            UpdateLeonidaModsStatus();
            UpdateShortcutText();
            Shown += (s, e) => CheckLauncherUpdateAsync(true);
        }

        private static string DetectLarpExe(string downloadsDir, string[] folderCandidates, string bundledFallback)
        {
            foreach (string folder in folderCandidates)
            {
                string exe = Path.Combine(downloadsDir, folder, "bin", "larp.exe");
                if (File.Exists(exe)) return exe;
            }
            if (!string.IsNullOrEmpty(bundledFallback) && File.Exists(bundledFallback))
                return bundledFallback;
            return !string.IsNullOrEmpty(bundledFallback)
                ? bundledFallback
                : Path.Combine(downloadsDir, folderCandidates[0], "bin", "larp.exe");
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
            candidates.Add(Path.Combine(downloadsDir, "Vodka", "vodka.exe"));
            candidates.Add(Path.Combine(downloadsDir, "Vodka", "bin", "vodka.exe"));
            candidates.Add(Path.Combine(downloadsDir, "vodka-win64", "vodka.exe"));
            candidates.Add(Path.Combine(desktopDir, "Vodka", "vodka.exe"));
            candidates.Add(bundledFallback);
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return preferRdna && !string.IsNullOrEmpty(bundledRdnaFallback)
                ? bundledRdnaFallback
                : (!string.IsNullOrEmpty(bundledFallback) ? bundledFallback : candidates[0]);
        }

        private static string DetectFirstExistingExe(string[] candidates)
        {
            if (candidates == null || candidates.Length == 0) return "";
            foreach (string exe in candidates)
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            return candidates[candidates.Length - 1];
        }

        private void InitializeUi()
        {
            Text = "Menyoo Instant Launcher v" + Program.AppVersion + " — Suite Leonida (Emuladores + Graficos F10 + Auto-Update)";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            MinimumSize = new Size(640, 480);
            MaximumSize = Size.Empty;
            AutoScroll = true;
            Size = new Size(920, 790);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgMain;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // 1. Header Banner
            var header = new Panel { Location = new Point(0, 0), Size = new Size(888, 76), BackColor = BgCard };
            header.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bgBrush = new LinearGradientBrush(
                    new Rectangle(0, 0, header.Width, header.Height),
                    Color.FromArgb(13, 35, 44), Color.FromArgb(16, 24, 42), LinearGradientMode.Horizontal))
                {
                    g.FillRectangle(bgBrush, header.ClientRectangle);
                }
                using (var accentBrush = new LinearGradientBrush(
                    new Rectangle(0, header.Height - 3, header.Width, 3),
                    AccentPink, AccentCyan, LinearGradientMode.Horizontal))
                {
                    g.FillRectangle(accentBrush, 0, header.Height - 3, header.Width, 3);
                }
            };
            header.Controls.Add(new Label
            {
                Text = "MENYOO INSTANT LAUNCHER v" + Program.AppVersion + "  •  SUITE LEONIDA",
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(20, 11),
                AutoSize = true
            });
            header.Controls.Add(new Label
            {
                Text = "LarpCity v1.3.1 • larp-more-better v0.6.3 • VIctory-Bogdy v2.6.0 • VODKA v0.7.7  |  Menyoo v4.1.2 + VISE v0.8.0",
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = Color.FromArgb(182, 224, 234),
                BackColor = Color.Transparent,
                Location = new Point(22, 43),
                AutoSize = true
            });

            _btnHeaderUpdate = CreateFlatButton("Checando GitHub...", 682, 20, 186, 34, Color.FromArgb(26, 44, 60), AccentCyan);
            _btnHeaderUpdate.Font = new Font("Segoe UI", 8.3f, FontStyle.Bold);
            _btnHeaderUpdate.FlatAppearance.BorderSize = 1;
            _btnHeaderUpdate.FlatAppearance.BorderColor = Color.FromArgb(48, 86, 108);
            _btnHeaderUpdate.Click += (s, e) => SwitchTab(3);
            header.Controls.Add(_btnHeaderUpdate);
            Controls.Add(header);

            // 2. Modern Tab Navigation Bar
            var navBar = new Panel { Location = new Point(0, 76), Size = new Size(888, 42), BackColor = Color.FromArgb(15, 22, 30) };
            navBar.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCard, 1))
                    e.Graphics.DrawLine(pen, 0, navBar.Height - 1, navBar.Width, navBar.Height - 1);
            };
            string[] tabTitles =
            {
                "▶  Jogar & Emulador",
                "🎨  Graficos Avancados (F10)",
                "🧩  Mod Menu & Suite",
                "🔄  Atualizacoes & PC"
            };
            int[] tabWidths = { 214, 232, 214, 208 };
            _navButtons = new Button[tabTitles.Length];
            _tabPanels = new Panel[tabTitles.Length];
            int navX = 10;
            for (int i = 0; i < tabTitles.Length; i++)
            {
                int tabIdx = i;
                var nb = new Button
                {
                    Text = tabTitles[i],
                    Location = new Point(navX, 4),
                    Size = new Size(tabWidths[i], 37),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                    BackColor = Color.FromArgb(15, 22, 30),
                    ForeColor = TextMuted
                };
                nb.FlatAppearance.BorderSize = 0;
                nb.Paint += (s, e) =>
                {
                    if (_activeTab == tabIdx)
                    {
                        using (var br = new SolidBrush(AccentCyan))
                            e.Graphics.FillRectangle(br, 6, nb.Height - 3, nb.Width - 12, 3);
                    }
                };
                nb.Click += (s, e) => SwitchTab(tabIdx);
                _navButtons[i] = nb;
                navBar.Controls.Add(nb);
                navX += tabWidths[i] + 4;

                var tp = new Panel
                {
                    Location = new Point(0, 118),
                    Size = new Size(888, 554),
                    BackColor = BgMain,
                    Visible = (i == 0)
                };
                _tabPanels[i] = tp;
                Controls.Add(tp);
            }
            Controls.Add(navBar);

            // =========================================================================
            // TAB 0: JOGAR & EMULADOR
            // =========================================================================
            var tabPlay = _tabPanels[0];
            int y = 12;

            // Card 1: Hardware DXGI + Auto-config
            var cardHw = CreateCard(20, y, 848, 76);
            cardHw.Controls.Add(new Label
            {
                Text = "HARDWARE DETECTADO (DXGI REAL)",
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 7),
                AutoSize = true
            });
            string hybridTag = _hw.IsHybridMultiGpu ? " [2 GPUs: dGPU forcada]" : "";
            string hagsTag = _hw.HagsEnabled ? " • HAGS: ON" : " • HAGS: OFF";
            _lblHardware = new Label
            {
                Text = string.Format("{0} ({1:0.0} GB VRAM, {2}){3}  •  RAM: {4:0.0} GB  •  CPU: {5}T{6}",
                    _hw.GpuName, _hw.VramGb, _hw.GpuArch, hybridTag, _hw.RamGb, _hw.CpuThreads, hagsTag),
                Font = new Font("Segoe UI", 9.1f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(14, 26),
                Size = new Size(654, 21)
            };
            _lblAutoSummary = new Label
            {
                Text = "Recomendado: " + _hw.RecommendSummary(),
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = AccentGreen,
                Location = new Point(14, 49),
                Size = new Size(654, 18)
            };
            _lblTdrStatus = new Label
            {
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Location = new Point(676, 8),
                Size = new Size(158, 18),
                TextAlign = ContentAlignment.MiddleRight
            };
            UpdateTdrLabel();

            _btnAutoConfig = CreateFlatButton("Auto-Configurar PC", 684, 33, 150, 32, Color.FromArgb(32, 66, 92), AccentCyan);
            _btnAutoConfig.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _btnAutoConfig.Click += (s, e) => ApplyAutoConfig(true);

            cardHw.Controls.Add(_lblHardware);
            cardHw.Controls.Add(_lblAutoSummary);
            cardHw.Controls.Add(_lblTdrStatus);
            cardHw.Controls.Add(_btnAutoConfig);
            tabPlay.Controls.Add(cardHw);
            y += 86;

            // Card 2: Pasta do Jogo
            var cardGame = CreateCard(20, y, 848, 80);
            cardGame.Controls.Add(new Label
            {
                Text = "1. PASTA / EXECUTAVEL DO TITULO (.exe)",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = AccentPink,
                Location = new Point(14, 8),
                AutoSize = true
            });
            _txtGameDir = new TextBox
            {
                Location = new Point(14, 29),
                Size = new Size(666, 25),
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.2f)
            };
            _txtGameDir.TextChanged += (s, e) => UpdateGameDirStatus();

            _btnBrowse = CreateFlatButton("Selecionar...", 690, 27, 144, 28, Color.FromArgb(44, 58, 84), Color.White);
            _btnBrowse.Click += OnBrowseGameClick;

            _lblGameStatus = new Label
            {
                Location = new Point(14, 58),
                Size = new Size(820, 18),
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            cardGame.Controls.Add(_txtGameDir);
            cardGame.Controls.Add(_btnBrowse);
            cardGame.Controls.Add(_lblGameStatus);
            tabPlay.Controls.Add(cardGame);
            y += 90;

            // Card 3: Seletor de Motor / Port Atualizado
            var cardRt = CreateCard(20, y, 848, 80);
            cardRt.Controls.Add(new Label
            {
                Text = "2. EMULADOR / PORT ATUALIZADO",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 8),
                AutoSize = true
            });
            _cmbRuntime = CreateDarkCombo(14, 29, 444);
            _cmbRuntime.Items.AddRange(new object[]
            {
                "Auto (Nextena v1.2.0 AMD/Intel  |  Darner 12.12 NVIDIA)",
                "Nextena v1.2.0 (AMD/NV — Zero Preload + Fast Tex Stream)",
                "Darner v2026.12.12.03 (NVIDIA/AMD — Zero Preload + DLSS/FSR)",
                "LarpCity v1.3.1-amd (Estavel AMD/NV + F10 PT-BR + Mods)",
                "larp-amd v4.7.3 (AMD Radeon Dedicado + HDR10)",
                "VODKA v0.7.7 / VODKA-RDNA v1.5.0-pre.2 (NVIDIA DLSS/FG + AMD RDNA +33% FPS + XeSS 6x + F9/F10)",
                "Outro Emulador (Personalizado)...",
                "VIctory-Bogdy v2.6.0 (AMD Night Barrier + BOGDY_* + cache_bogdy)",
                "Kelvaroq v0.3.1-test.46 (Rust GPL-3.0 + AMD FPS Fix + cache_kelvaroq)",
                "larp-more-better v0.8.1 (LMB + Fix Texturas/Reflexos + cache_lmb)",
                "Clancy v2.1.0 (FSR 4 Lite/INT8 + XeSS FG + VISE Nativo + cache_clancy)"
            });
            _cmbRuntime.SelectedIndexChanged += (s, e) => UpdateRuntimeUi();

            _txtCustomRuntime = new TextBox
            {
                Location = new Point(468, 30),
                Size = new Size(250, 24),
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.4f),
                Enabled = false
            };
            _btnBrowseRuntime = CreateFlatButton("Escolher .exe", 726, 28, 108, 26, Color.FromArgb(38, 62, 78), Color.White);
            _btnBrowseRuntime.Font = new Font("Segoe UI", 8.3f, FontStyle.Bold);
            _btnBrowseRuntime.Enabled = false;
            _btnBrowseRuntime.Click += OnBrowseRuntimeClick;

            _lblRtHint = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 7.9f),
                ForeColor = TextMuted,
                Location = new Point(14, 58),
                Size = new Size(820, 16)
            };
            cardRt.Controls.Add(_cmbRuntime);
            cardRt.Controls.Add(_txtCustomRuntime);
            cardRt.Controls.Add(_btnBrowseRuntime);
            cardRt.Controls.Add(_lblRtHint);
            tabPlay.Controls.Add(cardRt);
            y += 90;

            // Card 4: Desempenho & Execucao Rapida
            var cardGfx = CreateCard(20, y, 848, 146);
            cardGfx.Controls.Add(new Label
            {
                Text = "3. DESEMPENHO, COMPILACAO & EXECUCAO",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 9),
                AutoSize = true
            });
            var btnJumpGfx = CreateFlatButton("Abrir Graficos Avancados (F10) →", 614, 6, 220, 24, Color.FromArgb(26, 52, 68), AccentCyan);
            btnJumpGfx.Font = new Font("Segoe UI", 7.9f, FontStyle.Bold);
            btnJumpGfx.Click += (s, e) => SwitchTab(1);
            cardGfx.Controls.Add(btnJumpGfx);

            cardGfx.Controls.Add(CreateFieldLabel("Perfil do Console:", 14, 34));
            _cmbConsole = CreateDarkCombo(14, 52, 226);
            _cmbConsole.Items.AddRange(new object[]
            {
                "Xbox Series S (1080p — Mais Estavel)",
                "Xbox Series X (4K — 12+ GB VRAM)"
            });
            cardGfx.Controls.Add(_cmbConsole);

            cardGfx.Controls.Add(CreateFieldLabel("Modo de Tela:", 252, 34));
            _cmbDisplay = CreateDarkCombo(252, 52, 134);
            _cmbDisplay.Items.AddRange(new object[] { "Janela (Padrao)", "Borderless" });
            cardGfx.Controls.Add(_cmbDisplay);

            cardGfx.Controls.Add(CreateFieldLabel("Orcamento PSO/Frame:", 398, 34));
            _cmbPsoBudget = CreateDarkCombo(398, 52, 146);
            _cmbPsoBudget.Items.AddRange(new object[] { "8 ms (Padrao)", "16 ms (Medio)", "0 ms (Esperar)" });
            cardGfx.Controls.Add(_cmbPsoBudget);

            cardGfx.Controls.Add(CreateFieldLabel("Workers:", 556, 34));
            _cmbWorkers = CreateDarkCombo(556, 52, 118);
            _cmbWorkers.Items.AddRange(new object[] { "2 (Estavel)", "4 (Rapido)", "6 (Max)" });
            cardGfx.Controls.Add(_cmbWorkers);

            cardGfx.Controls.Add(CreateFieldLabel("VRS Hardware:", 686, 34));
            _cmbVrs = CreateDarkCombo(686, 52, 148);
            _cmbVrs.Items.AddRange(new object[] { "Desligado", "2x1 (Balanceado)", "2x2 (Desempenho)" });
            cardGfx.Controls.Add(_cmbVrs);

            _chkSkipIntro = new CheckBox
            {
                Text = "Pular Intro (-skipToIIS)",
                Location = new Point(14, 90),
                Size = new Size(198, 22),
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 8.4f)
            };
            _chkAmdWave32 = new CheckBox
            {
                Text = "AMD Wave32 (RDNA 2/3 — FSR 4/3.1 Auto)",
                Location = new Point(222, 90),
                Size = new Size(268, 22),
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 8.4f)
            };
            _chkRayTracing = new CheckBox
            {
                Text = "Ray Tracing BVH (Nextena; Larp gerencia no F10)",
                Location = new Point(500, 90),
                Size = new Size(336, 22),
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 8.4f)
            };
            cardGfx.Controls.Add(_chkSkipIntro);
            cardGfx.Controls.Add(_chkAmdWave32);
            cardGfx.Controls.Add(_chkRayTracing);

            cardGfx.Controls.Add(new Label
            {
                Text = "Dica: Use a aba \"Graficos Avancados (F10)\" para ajustar Resolucao, FPS, FSR/DLSS, Frame Generation e Qualidade diretamente no settings.ini.",
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = TextMuted,
                Location = new Point(14, 120),
                Size = new Size(820, 18)
            });
            tabPlay.Controls.Add(cardGfx);
            y += 156;

            // Card 5: Atalhos + Log ao Vivo
            var cardLog = CreateCard(20, y, 848, 108);
            _lblShortcuts = new Label
            {
                Location = new Point(14, 7),
                Size = new Size(820, 18),
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                ForeColor = AccentCyan
            };
            _txtLog = new TextBox
            {
                Location = new Point(14, 29),
                Size = new Size(820, 70),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(11, 14, 20),
                ForeColor = Color.FromArgb(195, 212, 230),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.2f)
            };
            cardLog.Controls.Add(_lblShortcuts);
            cardLog.Controls.Add(_txtLog);
            tabPlay.Controls.Add(cardLog);

            // =========================================================================
            // TAB 1: GRAFICOS AVANCADOS (settings.ini / F10)
            // =========================================================================
            var tabGfx = _tabPanels[1];
            var cardGfxBar = CreateCard(20, 12, 848, 46);
            _lblGfxStatus = new Label
            {
                Text = "settings.ini carregado",
                Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
                ForeColor = AccentGreen,
                Location = new Point(14, 14),
                Size = new Size(340, 20)
            };
            var btnGfxPreset = CreateFlatButton("Preset GPU Ideal", 362, 9, 122, 28, Color.FromArgb(30, 62, 88), AccentCyan);
            btnGfxPreset.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);
            btnGfxPreset.Click += (s, e) => ApplyRecommendedGraphicsPreset();

            var btnGfxReset = CreateFlatButton("Padroes", 492, 9, 76, 28, Color.FromArgb(46, 52, 70), TextPrimary);
            btnGfxReset.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);
            btnGfxReset.Click += (s, e) => ResetAdvancedGraphics();

            var btnGfxOpenIni = CreateFlatButton("Abrir .ini", 576, 9, 82, 28, Color.FromArgb(42, 54, 72), TextPrimary);
            btnGfxOpenIni.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);
            btnGfxOpenIni.Click += (s, e) => OpenSettingsIniFile();

            var btnGfxSave = CreateFlatButton("💾 Salvar Graficos", 666, 9, 168, 28, AccentPink, Color.White);
            btnGfxSave.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            btnGfxSave.Click += (s, e) => SaveAdvancedGraphicsToIni(true);

            cardGfxBar.Controls.Add(_lblGfxStatus);
            cardGfxBar.Controls.Add(btnGfxPreset);
            cardGfxBar.Controls.Add(btnGfxReset);
            cardGfxBar.Controls.Add(btnGfxOpenIni);
            cardGfxBar.Controls.Add(btnGfxSave);
            tabGfx.Controls.Add(cardGfxBar);

            // Picture Section Card ([picture])
            var cardPic = CreateCard(20, 66, 848, 240);
            cardPic.Controls.Add(new Label
            {
                Text = "EXIBICAO, UPSCALER (FSR/DLSS), FRAME GENERATION & LATENCIA  [picture]",
                Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 9),
                AutoSize = true
            });
            int colW = 198;
            int colGap = 10;
            int rowH = 51;
            int gx0 = 14;
            int gy0 = 33;

            AddGfxField(cardPic, "[picture]", "resolution", "Resolucao de Saida:", gx0 + 0 * (colW + colGap), gy0 + 0 * rowH, colW,
                new[] { "default", "1280x720", "1664x936", "1920x1080", "2560x1440", "3840x2160" });
            AddGfxField(cardPic, "[picture]", "frame_rate", "Limite de FPS:", gx0 + 1 * (colW + colGap), gy0 + 0 * rowH, colW,
                new[] { "default", "30", "40", "60" });
            AddGfxField(cardPic, "[picture]", "upscaler", "Upscaler:", gx0 + 2 * (colW + colGap), gy0 + 0 * rowH, colW,
                new[] { "default", "off", "fsr", "dlss" });
            AddGfxField(cardPic, "[picture]", "upscaler_mode", "Modo Upscaler:", gx0 + 3 * (colW + colGap), gy0 + 0 * rowH, colW,
                new[] { "default", "quality", "balanced", "performance", "ultra performance" });

            AddGfxField(cardPic, "[picture]", "frame_generation", "Frame Generation:", gx0 + 0 * (colW + colGap), gy0 + 1 * rowH, colW,
                new[] { "default", "off", "2x", "3x", "4x" });
            AddGfxField(cardPic, "[picture]", "frame_generator", "Gerador de Quadros:", gx0 + 1 * (colW + colGap), gy0 + 1 * rowH, colW,
                new[] { "default", "fsr", "dlss" });
            AddGfxField(cardPic, "[picture]", "upscaler_sharpening", "Nitidez (Sharpening):", gx0 + 2 * (colW + colGap), gy0 + 1 * rowH, colW,
                new[] { "default", "off", "0.2", "0.4", "0.6", "0.8", "1" });
            AddGfxField(cardPic, "[picture]", "exposure", "Exposicao (Brilho EV):", gx0 + 3 * (colW + colGap), gy0 + 1 * rowH, colW,
                new[] { "default", "-1.0", "-0.5", "-0.25", "0.0", "+0.25", "+0.5", "+1.0" });

            AddGfxField(cardPic, "[picture]", "antilag2", "AMD Anti-Lag 2:", gx0 + 0 * (colW + colGap), gy0 + 2 * rowH, colW,
                new[] { "default", "off", "on" });
            AddGfxField(cardPic, "[picture]", "reflex", "NVIDIA Reflex:", gx0 + 1 * (colW + colGap), gy0 + 2 * rowH, colW,
                new[] { "default", "off", "on", "boost" });
            AddGfxField(cardPic, "[picture]", "texture_detail", "Detalhe Texturas (VRAM):", gx0 + 2 * (colW + colGap), gy0 + 2 * rowH, colW,
                new[] { "default", "full", "1 level down", "2 levels down" });
            AddGfxField(cardPic, "[picture]", "motion_blur", "Motion Blur:", gx0 + 3 * (colW + colGap), gy0 + 2 * rowH, colW,
                new[] { "default", "off", "on" });

            AddGfxField(cardPic, "[picture]", "taa", "Anti-Aliasing (TAA):", gx0 + 0 * (colW + colGap), gy0 + 3 * rowH, colW,
                new[] { "default", "0", "1", "2" });
            AddGfxField(cardPic, "[picture]", "borderless", "Tela Sem Bordas (Borderless):", gx0 + 1 * (colW + colGap), gy0 + 3 * rowH, colW,
                new[] { "default", "off", "on" });
            AddGfxField(cardPic, "[picture]", "sync_interval", "VSync (Sync Interval):", gx0 + 2 * (colW + colGap), gy0 + 3 * rowH, colW,
                new[] { "default", "1", "2", "3", "4" });
            AddGfxField(cardPic, "[picture]", "first_person", "Camera 1a Pessoa (VODKA):", gx0 + 3 * (colW + colGap), gy0 + 3 * rowH, colW,
                new[] { "default", "off", "on" });
            tabGfx.Controls.Add(cardPic);

            // Quality Section Card ([untested])
            var cardQual = CreateCard(20, 314, 848, 226);
            cardQual.Controls.Add(new Label
            {
                Text = "QUALIDADE VISUAL & ENGINE  [untested]  (Sincronizado com menu F10 do Larp/VODKA)",
                Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
                ForeColor = AccentPink,
                Location = new Point(14, 9),
                AutoSize = true
            });
            string[] qLevels = { "default", "low", "medium", "high", "ultra" };
            int qy0 = 33;

            AddGfxField(cardQual, "[untested]", "graphics_quality_preset", "Preset Grafico do Titulo:", gx0 + 0 * (colW + colGap), qy0 + 0 * rowH, colW,
                new[] { "default", "0", "1", "2", "3" });
            AddGfxField(cardQual, "[untested]", "texture_quality", "Qualidade de Texturas:", gx0 + 1 * (colW + colGap), qy0 + 0 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "global_illumination_quality", "Iluminacao Global (GI):", gx0 + 2 * (colW + colGap), qy0 + 0 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "lighting_quality", "Iluminacao Geral:", gx0 + 3 * (colW + colGap), qy0 + 0 * rowH, colW, qLevels);

            AddGfxField(cardQual, "[untested]", "directional_shadow_quality", "Sombras do Sol:", gx0 + 0 * (colW + colGap), qy0 + 1 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "local_shadow_quality", "Sombras Locais:", gx0 + 1 * (colW + colGap), qy0 + 1 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "reflection_quality", "Reflexos:", gx0 + 2 * (colW + colGap), qy0 + 1 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "water_quality", "Qualidade da Agua:", gx0 + 3 * (colW + colGap), qy0 + 1 * rowH, colW, qLevels);

            AddGfxField(cardQual, "[untested]", "volumetrics_quality", "Volumetricos (Neblina/Luz):", gx0 + 0 * (colW + colGap), qy0 + 2 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "particle_quality", "Particulas:", gx0 + 1 * (colW + colGap), qy0 + 2 * rowH, colW, qLevels);
            AddGfxField(cardQual, "[untested]", "grass_lod", "Distancia da Grama (LOD):", gx0 + 2 * (colW + colGap), qy0 + 2 * rowH, colW,
                new[] { "default", "0.25", "0.5", "0.75", "1", "1.5", "2" });
            AddGfxField(cardQual, "[untested]", "async_compute_enabled", "Async Compute GPU:", gx0 + 3 * (colW + colGap), qy0 + 2 * rowH, colW,
                new[] { "default", "off", "on" });

            cardQual.Controls.Add(new Label
            {
                Text = "Salvar preserva todos os comentarios originais do settings.ini. Em jogo, pressione F10 para ajustar ao vivo sem reiniciar.",
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = TextMuted,
                Location = new Point(14, 196),
                Size = new Size(820, 18)
            });
            tabGfx.Controls.Add(cardQual);

            // =========================================================================
            // TAB 2: MOD MENU & SUITE LEONIDA
            // =========================================================================
            var tabMod = _tabPanels[2];

            var cardMod = CreateCard(20, 12, 848, 196);
            cardMod.Controls.Add(new Label
            {
                Text = "MOD MENU ATIVO (ZERO SOBREPOSICAO DE OVERLAY)",
                Font = new Font("Segoe UI", 8.7f, FontStyle.Bold),
                ForeColor = AccentPink,
                Location = new Point(14, 10),
                AutoSize = true
            });
            cardMod.Controls.Add(CreateFieldLabel("Escolha qual Mod Menu ativar ao iniciar o jogo:", 14, 34));
            _cmbModMenu = CreateDarkCombo(14, 53, 520);
            _cmbModMenu.Items.AddRange(new object[]
            {
                "Apenas Menyoo DX12 v4.1.2 (SDK v5 c/ MarketEmpire v3.1)",
                "Apenas Kerosene v0.10.1-alpha (via ViceHook 0.3.2)",
                "Apenas VISE v0.8.0 Menu (Natives + Luau + VFS + Compat)",
                "Menyoo v4.1.2 + VISE v0.8.0 Scripts/VFS (Sem Menu VISE)",
                "Nenhum Mod Menu (Jogo Limpo / So MediaRadio)"
            });
            _cmbModMenu.SelectedIndexChanged += (s, e) => UpdateModMenuUi();
            cardMod.Controls.Add(_cmbModMenu);

            cardMod.Controls.Add(CreateFieldLabel("Tecla Menyoo:", 548, 34));
            _cmbHotkey = CreateDarkCombo(548, 53, 138);
            foreach (var item in HotkeyItems) _cmbHotkey.Items.Add(item.Item1);
            _cmbHotkey.SelectedIndexChanged += (s, e) => UpdateShortcutText();
            cardMod.Controls.Add(_cmbHotkey);

            cardMod.Controls.Add(CreateFieldLabel("Idioma:", 698, 34));
            _cmbLanguage = CreateDarkCombo(698, 53, 136);
            foreach (var item in LanguageItems) _cmbLanguage.Items.Add(item.Item1);
            cardMod.Controls.Add(_cmbLanguage);

            _lblModHint = new Label
            {
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 92),
                Size = new Size(820, 22)
            };
            cardMod.Controls.Add(_lblModHint);

            cardMod.Controls.Add(new Label
            {
                Text = "Alternancia automatica e reversivel: o launcher desativa o menu nao escolhido (.menyoo_disabled / .disabled) e sincroniza\n" +
                       "a cadeia completa DXGI (Controller Icons v0.8.11 -> Menyoo DX12 v4.1.2 -> MarketEmpireSensor v3.1) no emulador selecionado.",
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = TextMuted,
                Location = new Point(14, 122),
                Size = new Size(820, 40)
            });
            cardMod.Controls.Add(new Label
            {
                Text = "Controle (Xbox/DualSense): Menyoo abre com RB + D-Pad Para Baixo (ou F8 no teclado). Kerosene: F4 / RB+Esq. VISE: F4 / L1+Dir.",
                Font = new Font("Segoe UI", 8.1f, FontStyle.Bold),
                ForeColor = AccentGreen,
                Location = new Point(14, 166),
                Size = new Size(820, 20)
            });
            tabMod.Controls.Add(cardMod);

            // Suite Leonida Card
            var cardSuite = CreateCard(20, 218, 848, 178);
            cardSuite.Controls.Add(new Label
            {
                Text = "SUITE LEONIDA & COMPLEMENTOS INSTALADOS",
                Font = new Font("Segoe UI", 8.7f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 10),
                AutoSize = true
            });
            _lblLeonidaMods = new Label
            {
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                ForeColor = AccentGreen,
                Location = new Point(14, 34),
                Size = new Size(820, 36)
            };
            cardSuite.Controls.Add(_lblLeonidaMods);

            _btnMarketEmpire = CreateFlatButton("📈  Abrir MarketEmpire v3.1", 14, 82, 264, 42, Color.FromArgb(46, 36, 86), Color.FromArgb(222, 204, 255));
            _btnMarketEmpire.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            _btnMarketEmpire.Click += OnLaunchMarketEmpireClick;

            _btnMediaRadio = CreateFlatButton("🎵  Abrir Radio YT / Spotify", 292, 82, 264, 42, Color.FromArgb(24, 62, 76), Color.FromArgb(170, 242, 255));
            _btnMediaRadio.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            _btnMediaRadio.Click += OnLaunchMediaRadioClick;

            _btnIconsMod = CreateFlatButton("🎮  Instalar Icones Controle", 570, 82, 264, 42, Color.FromArgb(62, 50, 28), Color.FromArgb(255, 224, 145));
            _btnIconsMod.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            _btnIconsMod.Click += OnLaunchIconsModClick;

            cardSuite.Controls.Add(_btnMarketEmpire);
            cardSuite.Controls.Add(_btnMediaRadio);
            cardSuite.Controls.Add(_btnIconsMod);

            cardSuite.Controls.Add(new Label
            {
                Text = "Bolsa LCN/BAWSAQ, Save/Crime Engine,\nAmmu-Nation & Vice Fashion (F6/F7).",
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = TextMuted,
                Location = new Point(14, 130),
                Size = new Size(264, 34)
            });
            cardSuite.Controls.Add(new Label
            {
                Text = "Radio personalizada integrada ao\nveiculo (YouTube / Spotify / local).",
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = TextMuted,
                Location = new Point(292, 130),
                Size = new Size(264, 34)
            });
            cardSuite.Controls.Add(new Label
            {
                Text = "Controller Icons v0.8.11 (PlayStation /\nXbox) encadeado com Menyoo DX12.",
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = TextMuted,
                Location = new Point(570, 130),
                Size = new Size(264, 34)
            });
            tabMod.Controls.Add(cardSuite);

            // Reference Card
            var cardRef = CreateCard(20, 406, 848, 134);
            cardRef.Controls.Add(new Label
            {
                Text = "GUIA RAPIDO DE ATALHOS EM JOGO",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = AccentPurple,
                Location = new Point(14, 10),
                AutoSize = true
            });
            cardRef.Controls.Add(new Label
            {
                Text = "•  Menyoo DX12 v4.1.2:   F8 (teclado) ou RB + D-Pad Para Baixo (controle) — Numpad 8/2/4/6/5/0 ou Setas.\n" +
                       "•  LarpCity / larp-amd / VODKA:   F10 abre Menu Grafico em tempo real   |   F9 alterna HUD de FPS/VRAM.\n" +
                       "•  MarketEmpire v3.1:   F6 / F7 alterna carteira & loja   |   Sensores automaticos leem save e eventos do jogo.\n" +
                       "•  Darner / Nextena:   F1 abre Configuracoes do Emulador   |   Alt + Enter alterna Tela Cheia / Borderless.",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextPrimary,
                Location = new Point(14, 34),
                Size = new Size(820, 88)
            });
            tabMod.Controls.Add(cardRef);

            // =========================================================================
            // TAB 3: ATUALIZACOES (GITHUB) & DIAGNOSTICO DO PC
            // =========================================================================
            var tabUpd = _tabPanels[3];

            var cardUpd = CreateCard(20, 12, 848, 248);
            cardUpd.Controls.Add(new Label
            {
                Text = "ATUALIZADOR OFICIAL DO LAUNCHER  •  GITHUB RELEASES (" + Program.GitHubRepo + ")",
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                ForeColor = AccentCyan,
                Location = new Point(14, 10),
                AutoSize = true
            });
            _lblUpdStatus = new Label
            {
                Text = string.Format("Versao instalada: v{0}  •  Aguardando verificacao no GitHub...", Program.AppVersion),
                Font = new Font("Segoe UI", 9.1f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(14, 34),
                Size = new Size(820, 22)
            };
            cardUpd.Controls.Add(_lblUpdStatus);

            _btnUpdCheck = CreateFlatButton("🔍 Verificar Atualizacoes Agora", 14, 62, 232, 34, Color.FromArgb(30, 62, 90), AccentCyan);
            _btnUpdCheck.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _btnUpdCheck.Click += (s, e) => CheckLauncherUpdateAsync(false);

            _btnUpdDownload = CreateFlatButton("⬇ Baixar e Atualizar EXE (1-Clique)", 256, 62, 256, 34, AccentPink, Color.White);
            _btnUpdDownload.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _btnUpdDownload.Enabled = false;
            _btnUpdDownload.Click += (s, e) => StartSelfUpdateDownload();

            _btnUpdOpenGitHub = CreateFlatButton("🌐 Abrir Releases no GitHub", 522, 62, 210, 34, Color.FromArgb(44, 54, 76), Color.White);
            _btnUpdOpenGitHub.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _btnUpdOpenGitHub.Click += (s, e) =>
            {
                string url = (_latestRelease != null && !string.IsNullOrEmpty(_latestRelease.HtmlUrl))
                    ? _latestRelease.HtmlUrl
                    : Program.GitHubReleasesUrl;
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            };

            cardUpd.Controls.Add(_btnUpdCheck);
            cardUpd.Controls.Add(_btnUpdDownload);
            cardUpd.Controls.Add(_btnUpdOpenGitHub);

            _txtUpdNotes = new TextBox
            {
                Location = new Point(14, 106),
                Size = new Size(820, 128),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(11, 14, 20),
                ForeColor = Color.FromArgb(204, 220, 235),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.4f),
                Text = "O atualizador consulta https://github.com/" + Program.GitHubRepo + "/releases/latest.\r\n" +
                       "Quando uma nova versao estiver disponivel, clique em \"Baixar e Atualizar EXE\" para substituir apenas o executavel preservando seus saves, caches e configuracoes."
            };
            cardUpd.Controls.Add(_txtUpdNotes);
            tabUpd.Controls.Add(cardUpd);

            // Card Radar Emuladores & Diagnostico PC
            var cardRadar = CreateCard(20, 270, 848, 270);
            cardRadar.Controls.Add(new Label
            {
                Text = "RADAR DE EMULADORES & MODS (UPSTREAM)  +  DIAGNOSTICO DO PC",
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                ForeColor = AccentPink,
                Location = new Point(14, 10),
                AutoSize = true
            });

            _btnRadarCheck = CreateFlatButton("📡 Checar Versoes de Emuladores & Mods", 14, 34, 286, 32, Color.FromArgb(40, 48, 86), Color.FromArgb(210, 205, 255));
            _btnRadarCheck.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            _btnRadarCheck.Click += (s, e) => CheckEmulatorVersionsAsync();

            var btnDiagRefresh = CreateFlatButton("🖥 Mostrar Diagnostico Local", 310, 34, 212, 32, Color.FromArgb(34, 56, 70), TextPrimary);
            btnDiagRefresh.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            btnDiagRefresh.Click += (s, e) => PopulateLocalDiagnostics();

            cardRadar.Controls.Add(_btnRadarCheck);
            cardRadar.Controls.Add(btnDiagRefresh);

            _txtRadarLog = new TextBox
            {
                Location = new Point(14, 74),
                Size = new Size(820, 182),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(11, 14, 20),
                ForeColor = Color.FromArgb(195, 215, 232),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.3f)
            };
            cardRadar.Controls.Add(_txtRadarLog);
            tabUpd.Controls.Add(cardRadar);
            PopulateLocalDiagnostics();

            // =========================================================================
            // 3. PERSISTENT GLOBAL FOOTER BAR
            // =========================================================================
            var footer = new Panel { Location = new Point(0, 672), Size = new Size(888, 68), BackColor = Color.FromArgb(15, 22, 30) };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCard, 1))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            _btnTdr = CreateFlatButton("TDR 15s", 20, 16, 80, 36, Color.FromArgb(40, 50, 70), TextPrimary);
            _btnTdr.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            _btnTdr.Click += OnFixTdrClick;

            int nextX = 108;
            _btnNvProfile = CreateFlatButton(
                string.Format("Heap NV ({0}M)", _hw.RecommendNvidiaHeapMb()),
                nextX, 16, 110, 36, Color.FromArgb(30, 74, 48), Color.FromArgb(145, 255, 175));
            _btnNvProfile.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);
            _btnNvProfile.Visible = _hw.IsNvidia;
            _btnNvProfile.Click += OnApplyNvidiaProfileClick;
            if (_hw.IsNvidia) nextX += 118;

            _btnImportSave = CreateFlatButton("Importar Save", nextX, 16, 112, 36, Color.FromArgb(34, 54, 82), AccentCyan);
            _btnImportSave.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            _btnImportSave.Click += OnImportSaveClick;
            nextX += 120;

            _btnLogs = CreateFlatButton("Logs", nextX, 16, 66, 36, Color.FromArgb(40, 50, 70), TextPrimary);
            _btnLogs.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            _btnLogs.Click += OnOpenLogsClick;
            nextX += 74;

            _btnClearCache = CreateFlatButton("Limpar Cache", nextX, 16, 108, 36, Color.FromArgb(66, 38, 50), Color.FromArgb(255, 190, 205));
            _btnClearCache.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            _btnClearCache.Click += OnClearCacheClick;

            _btnPlay = CreateFlatButton("▶  INICIAR JOGO", 592, 10, 276, 48, AccentPink, Color.White);
            _btnPlay.Font = new Font("Segoe UI", 11.4f, FontStyle.Bold);
            _btnPlay.Click += OnPlayClick;

            footer.Controls.Add(_btnTdr);
            footer.Controls.Add(_btnNvProfile);
            footer.Controls.Add(_btnImportSave);
            footer.Controls.Add(_btnLogs);
            footer.Controls.Add(_btnClearCache);
            footer.Controls.Add(_btnPlay);
            Controls.Add(footer);

            // Scale controls proportionally to system DPI so 125%-200% Windows scaling never clips text/buttons
            try
            {
                float dpiScale = 1.0f;
                using (var g = CreateGraphics())
                {
                    if (g.DpiX > 96f) dpiScale = Math.Min(2.5f, g.DpiX / 96f);
                }
                if (dpiScale > 1.05f)
                {
                    Scale(new SizeF(dpiScale, dpiScale));
                }
                Rectangle wa = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1280, 720);
                int targetW = Math.Min(Math.Max(Width, (int)(920 * dpiScale)), Math.Max(640, wa.Width - 24));
                int targetH = Math.Min(Math.Max(Height, (int)(790 * dpiScale)), Math.Max(480, wa.Height - 24));
                Size = new Size(targetW, targetH);
                if (targetW >= wa.Width - 40 || targetH >= wa.Height - 40)
                {
                    WindowState = FormWindowState.Maximized;
                }
            }
            catch { }

            SwitchTab(0);

            // Initial helpful log lines
            AppendLog("Menyoo Instant Launcher v" + Program.AppVersion + " | Hardware DXGI: " + _hw.GpuName + " (" + _hw.VramGb.ToString("0.0") + " GB VRAM) | RAM: " + _hw.RamGb.ToString("0.0") + " GB | Virtual: " + _hw.CommitLimitGb.ToString("0.0") + " GB | HAGS: " + (_hw.HagsEnabled ? "ON" : "OFF"));
            if (File.Exists(_larpCityExe)) AppendLog("[Detectado] LarpCity v1.3.1-amd: " + _larpCityExe);
            if (File.Exists(_larpAmdExe)) AppendLog("[Detectado] larp-amd v4.7.2: " + _larpAmdExe);
            if (File.Exists(_vodkaExe)) AppendLog("[Detectado] VODKA v0.7.0 (Radeon Exp.): " + _vodkaExe);
            if (_hw.CommitLimitGb > 0 && _hw.CommitLimitGb < 30.0)
            {
                AppendLog("[AVISO] Memoria virtual (RAM + Pagefile = " + _hw.CommitLimitGb.ToString("0.0") + " GB) abaixo de 32 GB. Se ocorrer erro 1455/OOM, aumente o Arquivo de Paginacao.");
            }
        }

        private void SwitchTab(int index)
        {
            if (_tabPanels == null || index < 0 || index >= _tabPanels.Length) return;
            _activeTab = index;
            for (int i = 0; i < _tabPanels.Length; i++)
            {
                bool active = (i == index);
                _tabPanels[i].Visible = active;
                _navButtons[i].BackColor = active ? Color.FromArgb(24, 38, 52) : Color.FromArgb(15, 22, 30);
                _navButtons[i].ForeColor = active ? Color.White : TextMuted;
                _navButtons[i].Invalidate();
            }
        }

        private void AddGfxField(Panel parent, string section, string key, string labelText, int x, int y, int width, string[] options)
        {
            parent.Controls.Add(CreateFieldLabel(labelText, x, y));
            var cmb = CreateDarkCombo(x, y + 17, width);
            foreach (string opt in options) cmb.Items.Add(opt);
            if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
            parent.Controls.Add(cmb);
            _gfxCombos[key] = cmb;
            _gfxSections[key] = section;
        }

        private string ResolveActiveSettingsIniPath()
        {
            string tid = DetectLocalTitleId();
            if (string.IsNullOrEmpty(tid)) tid = "7952987A";
            return Path.Combine(_rootDir, "data", tid, "settings.ini");
        }

        private void SetGfxComboValue(string key, string val)
        {
            ComboBox cmb;
            if (!_gfxCombos.TryGetValue(key, out cmb)) return;
            string clean = (val ?? "default").Trim();
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                if (string.Equals(cmb.Items[i].ToString(), clean, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedIndex = i;
                    return;
                }
            }
            if (!string.IsNullOrEmpty(clean))
            {
                cmb.Items.Add(clean);
                cmb.SelectedIndex = cmb.Items.Count - 1;
            }
        }

        private void LoadAdvancedGraphicsFromIni()
        {
            string iniPath = ResolveActiveSettingsIniPath();
            var values = SettingsIniStore.Load(iniPath);
            foreach (var kv in _gfxCombos)
            {
                string v;
                if (values.TryGetValue(kv.Key, out v))
                    SetGfxComboValue(kv.Key, v);
                else
                    SetGfxComboValue(kv.Key, "default");
            }
            if (_lblGfxStatus != null)
            {
                _lblGfxStatus.Text = File.Exists(iniPath)
                    ? "✔ Lido de data\\" + Path.GetFileName(Path.GetDirectoryName(iniPath)) + "\\settings.ini"
                    : "ℹ Novo settings.ini sera criado ao salvar";
                _lblGfxStatus.ForeColor = File.Exists(iniPath) ? AccentGreen : StatusAmber;
            }
        }

        private void SaveAdvancedGraphicsToIni(bool announce)
        {
            string iniPath = ResolveActiveSettingsIniPath();
            try
            {
                var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in _gfxCombos)
                {
                    string val = kv.Value.SelectedItem != null ? kv.Value.SelectedItem.ToString() : "default";
                    updates[kv.Key] = val;
                }
                SettingsIniStore.SaveMerging(iniPath, updates, _gfxSections);
                if (_lblGfxStatus != null)
                {
                    _lblGfxStatus.Text = "✔ Salvo em " + Path.GetFileName(Path.GetDirectoryName(iniPath)) + "\\settings.ini (" + DateTime.Now.ToString("HH:mm:ss") + ")";
                    _lblGfxStatus.ForeColor = AccentGreen;
                }
                if (announce) AppendLog("[Graficos] settings.ini atualizado com sucesso: " + iniPath);
            }
            catch (Exception ex)
            {
                if (_lblGfxStatus != null)
                {
                    _lblGfxStatus.Text = "✖ Erro ao salvar settings.ini: " + ex.Message;
                    _lblGfxStatus.ForeColor = StatusAmber;
                }
            }
        }

        private void ApplyRecommendedGraphicsPreset()
        {
            bool highVram = _hw.VramGb >= 12.0;
            SetGfxComboValue("resolution", highVram ? "1920x1080" : "1664x936");
            SetGfxComboValue("frame_rate", "60");
            SetGfxComboValue("upscaler", _hw.IsNvidia ? "dlss" : "fsr");
            SetGfxComboValue("upscaler_mode", highVram ? "quality" : "balanced");
            SetGfxComboValue("upscaler_sharpening", "0.4");
            SetGfxComboValue("frame_generation", _hw.IsNvidia ? "2x" : "2x");
            SetGfxComboValue("frame_generator", _hw.IsNvidia ? "dlss" : "fsr");
            SetGfxComboValue("exposure", "default");
            SetGfxComboValue("antilag2", _hw.IsAmd ? "on" : "default");
            SetGfxComboValue("reflex", _hw.IsNvidia ? "on" : "default");
            SetGfxComboValue("texture_detail", highVram ? "full" : "1 level down");
            SetGfxComboValue("motion_blur", "off");
            SetGfxComboValue("taa", "default");
            SetGfxComboValue("borderless", "default");
            SetGfxComboValue("sync_interval", "default");
            SetGfxComboValue("first_person", "off");

            string q = highVram ? "high" : "medium";
            SetGfxComboValue("graphics_quality_preset", "default");
            SetGfxComboValue("texture_quality", highVram ? "high" : "medium");
            SetGfxComboValue("global_illumination_quality", q);
            SetGfxComboValue("lighting_quality", q);
            SetGfxComboValue("directional_shadow_quality", q);
            SetGfxComboValue("local_shadow_quality", "medium");
            SetGfxComboValue("reflection_quality", q);
            SetGfxComboValue("water_quality", q);
            SetGfxComboValue("volumetrics_quality", "medium");
            SetGfxComboValue("particle_quality", q);
            SetGfxComboValue("grass_lod", "1");
            SetGfxComboValue("async_compute_enabled", "default");

            SaveAdvancedGraphicsToIni(true);
            AppendLog("[Graficos] Preset recomendado aplicado para " + _hw.GpuName + " (" + _hw.VramGb.ToString("0.0") + " GB VRAM).");
        }

        private void ResetAdvancedGraphics()
        {
            foreach (var kv in _gfxCombos)
                SetGfxComboValue(kv.Key, "default");
            SaveAdvancedGraphicsToIni(true);
            AppendLog("[Graficos] Todas as opcoes restauradas para 'default' (valores originais do jogo).");
        }

        private void OpenSettingsIniFile()
        {
            string iniPath = ResolveActiveSettingsIniPath();
            if (!File.Exists(iniPath)) SaveAdvancedGraphicsToIni(false);
            try { Process.Start(new ProcessStartInfo(iniPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("Nao foi possivel abrir o settings.ini: " + ex.Message, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void PopulateLocalDiagnostics()
        {
            if (_txtRadarLog == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("=== DIAGNOSTICO LOCAL DO PC & EMULADORES (v" + Program.AppVersion + ") ===");
            sb.AppendLine(string.Format("GPU DXGI      : {0} ({1:0.0} GB VRAM | {2})", _hw.GpuName, _hw.VramGb, _hw.GpuArch));
            sb.AppendLine(string.Format("RAM / Virtual : {0:0.0} GB RAM | {1:0.0} GB Commit (Pagefile)", _hw.RamGb, _hw.CommitLimitGb));
            sb.AppendLine(string.Format("CPU / GPU Sys : {0} threads | TDRDelay={1}s | HAGS={2}", _hw.CpuThreads, _hw.TdrDelay, _hw.HagsEnabled ? "ON" : "OFF"));
            sb.AppendLine("Repo GitHub   : " + Program.GitHubReleasesUrl);
            sb.AppendLine("");
            sb.AppendLine("--- Emuladores & Mods Instalados Localmente ---");
            sb.AppendLine("LarpCity      : " + (File.Exists(_larpCityExe) ? "OK  (" + _larpCityExe + ")" : "Ausente"));
            sb.AppendLine("larp-amd      : " + (File.Exists(_larpAmdExe) ? "OK  (" + _larpAmdExe + ")" : "Ausente"));
            sb.AppendLine("VODKA         : " + (File.Exists(_vodkaExe) ? "OK  (" + _vodkaExe + ")" : "Ausente"));
            sb.AppendLine("Darner        : " + (File.Exists(_darnerExe) ? "OK  (" + _darnerExe + ")" : "Ausente"));
            sb.AppendLine("Nextena       : " + (File.Exists(_nextenaExe) ? "OK  (" + _nextenaExe + ")" : "Ausente"));
            sb.AppendLine("MarketEmpire  : " + (File.Exists(_marketEmpireExe) ? "OK  (v3.1)" : "Ausente"));
            sb.AppendLine("VISE Core     : " + (File.Exists(Path.Combine(_binDir, "vise", "vise_core.dll")) ? "OK  (v0.5.0)" : "Ausente"));
            sb.AppendLine("hdr-larp      : " + (File.Exists(Path.Combine(_binDir, "reshade-addons", "larp-hdr.addon64")) ? "OK  (v1.3.0)" : "Ausente"));
            _txtRadarLog.Text = sb.ToString();
        }

        private void CheckLauncherUpdateAsync(bool silent)
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            if (_btnUpdCheck != null) _btnUpdCheck.Enabled = false;
            if (_btnHeaderUpdate != null)
            {
                _btnHeaderUpdate.Text = "Checando GitHub...";
                _btnHeaderUpdate.ForeColor = AccentCyan;
            }
            if (!silent && _lblUpdStatus != null)
            {
                _lblUpdStatus.Text = "Consultando GitHub Releases (" + Program.GitHubRepo + ")...";
                _lblUpdStatus.ForeColor = AccentCyan;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                GitHubReleaseInfo info = GitHubUpdater.FetchLatestRelease(Program.GitHubRepo);
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() => ApplyUpdateCheckResult(info, silent)));
                }
                catch { }
            });
        }

        private void ApplyUpdateCheckResult(GitHubReleaseInfo info, bool silent)
        {
            _checkingUpdate = false;
            if (_btnUpdCheck != null) _btnUpdCheck.Enabled = true;
            _latestRelease = info;

            if (info == null || !info.Success)
            {
                string err = (info != null && !string.IsNullOrEmpty(info.Error)) ? info.Error : "Sem conexao com GitHub.";
                if (_btnHeaderUpdate != null)
                {
                    _btnHeaderUpdate.Text = "GitHub: Offline";
                    _btnHeaderUpdate.ForeColor = TextMuted;
                }
                if (_lblUpdStatus != null)
                {
                    _lblUpdStatus.Text = "⚠ Nao foi possivel verificar atualizacoes: " + err;
                    _lblUpdStatus.ForeColor = StatusAmber;
                }
                if (!silent) AppendLog("[Update] Falha ao consultar GitHub: " + err);
                return;
            }

            bool hasNewer = GitHubUpdater.IsNewerVersion(info.TagName, Program.AppVersion);
            string dateStr = !string.IsNullOrEmpty(info.PublishedAt) && info.PublishedAt.Length >= 10
                ? info.PublishedAt.Substring(0, 10)
                : "";

            if (hasNewer)
            {
                if (_btnHeaderUpdate != null)
                {
                    _btnHeaderUpdate.Text = "⬆ Nova Versao " + info.TagName + "!";
                    _btnHeaderUpdate.BackColor = Color.FromArgb(88, 52, 18);
                    _btnHeaderUpdate.ForeColor = StatusAmber;
                    _btnHeaderUpdate.FlatAppearance.BorderColor = StatusAmber;
                }
                if (_lblUpdStatus != null)
                {
                    _lblUpdStatus.Text = string.Format("⬆ ATUALIZACAO DISPONIVEL: {0} (voce esta na v{1})  •  {2}", info.TagName, Program.AppVersion, dateStr);
                    _lblUpdStatus.ForeColor = StatusAmber;
                }
                if (_btnUpdDownload != null)
                {
                    _btnUpdDownload.Enabled = true;
                    _btnUpdDownload.Text = !string.IsNullOrEmpty(info.ExeDownloadUrl)
                        ? "⬇ Baixar e Atualizar para " + info.TagName
                        : "🌐 Baixar " + info.TagName + " no GitHub";
                }
                AppendLog("[Update] Nova versao encontrada no GitHub: " + info.TagName + " -> abra a aba 'Atualizacoes & PC'.");
            }
            else
            {
                if (_btnHeaderUpdate != null)
                {
                    _btnHeaderUpdate.Text = "✔ v" + Program.AppVersion + " Atualizado";
                    _btnHeaderUpdate.BackColor = Color.FromArgb(18, 48, 42);
                    _btnHeaderUpdate.ForeColor = AccentGreen;
                    _btnHeaderUpdate.FlatAppearance.BorderColor = AccentGreen;
                }
                if (_lblUpdStatus != null)
                {
                    _lblUpdStatus.Text = string.Format("✔ Voce ja esta na versao mais recente (v{0}  |  Release GitHub: {1}  {2})", Program.AppVersion, info.TagName, dateStr);
                    _lblUpdStatus.ForeColor = AccentGreen;
                }
                if (_btnUpdDownload != null)
                {
                    _btnUpdDownload.Enabled = !string.IsNullOrEmpty(info.ExeDownloadUrl);
                    _btnUpdDownload.Text = "↻ Rebaixar EXE (" + info.TagName + ")";
                }
                if (!silent) AppendLog("[Update] Launcher atualizado (v" + Program.AppVersion + " | GitHub: " + info.TagName + ").");
            }

            if (_txtUpdNotes != null)
            {
                var sb = new StringBuilder();
                sb.AppendLine("Release : " + info.TagName + (string.IsNullOrEmpty(info.Title) ? "" : " — " + info.Title));
                sb.AppendLine("Link    : " + (string.IsNullOrEmpty(info.HtmlUrl) ? Program.GitHubReleasesUrl : info.HtmlUrl));
                sb.AppendLine("EXE     : " + (string.IsNullOrEmpty(info.ExeDownloadUrl) ? "(baixar manualmente pela pagina da Release)" : info.ExeDownloadUrl));
                sb.AppendLine("--------------------------------------------------------------------");
                sb.AppendLine(string.IsNullOrEmpty(info.Body) ? "(Sem notas adicionais nesta release.)" : info.Body);
                _txtUpdNotes.Text = sb.ToString();
            }
        }

        private void StartSelfUpdateDownload()
        {
            if (_gameProcess != null && !_gameProcess.HasExited)
            {
                MessageBox.Show("Feche o jogo antes de atualizar o launcher.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_latestRelease == null || !_latestRelease.Success)
            {
                CheckLauncherUpdateAsync(false);
                return;
            }
            if (string.IsNullOrEmpty(_latestRelease.ExeDownloadUrl))
            {
                string url = !string.IsNullOrEmpty(_latestRelease.HtmlUrl) ? _latestRelease.HtmlUrl : Program.GitHubReleasesUrl;
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                return;
            }

            var ans = MessageBox.Show(
                string.Format("Baixar e instalar {0} agora?\n\nApenas o executavel Menyoo_Instant_Launcher.exe sera substituido.\nSeus saves, caches, mods e settings.ini serao preservados.", _latestRelease.TagName),
                "Atualizacao Automatica", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ans != DialogResult.Yes) return;

            _btnUpdDownload.Enabled = false;
            _btnUpdCheck.Enabled = false;
            _lblUpdStatus.Text = "⬇ Baixando " + _latestRelease.TagName + " do GitHub...";
            _lblUpdStatus.ForeColor = AccentCyan;

            string downloadUrl = _latestRelease.ExeDownloadUrl;
            string curExe = Application.ExecutablePath;
            string newExe = curExe + ".new";

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null;
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                    var req = (HttpWebRequest)WebRequest.Create(downloadUrl);
                    req.UserAgent = "MenyooInstantLauncher/" + Program.AppVersion;
                    req.AllowAutoRedirect = true;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var rs = resp.GetResponseStream())
                    using (var ws = new FileStream(newExe, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        long totalBytes = resp.ContentLength;
                        long received = 0;
                        byte[] buf = new byte[65536];
                        int n;
                        int lastPct = -1;
                        long lastMbTick = -1;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            ws.Write(buf, 0, n);
                            received += n;
                            if (totalBytes > 0)
                            {
                                int pct = (int)((received * 100L) / totalBytes);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    string progText = string.Format("⬇ Baixando {0}... {1}% ({2:0.0} / {3:0.0} MB)",
                                        _latestRelease.TagName, pct, received / (1024.0 * 1024.0), totalBytes / (1024.0 * 1024.0));
                                    if (!IsDisposed && IsHandleCreated)
                                        try { BeginInvoke((Action)(() => { _lblUpdStatus.Text = progText; })); } catch { }
                                }
                            }
                            else
                            {
                                long mbTick = received / (1024 * 1024);
                                if (mbTick != lastMbTick)
                                {
                                    lastMbTick = mbTick;
                                    string progText = string.Format("⬇ Baixando {0}... {1:0.0} MB", _latestRelease.TagName, received / (1024.0 * 1024.0));
                                    if (!IsDisposed && IsHandleCreated)
                                        try { BeginInvoke((Action)(() => { _lblUpdStatus.Text = progText; })); } catch { }
                                }
                            }
                        }
                    }
                    var fi = new FileInfo(newExe);
                    if (!fi.Exists || fi.Length < 40960)
                    {
                        throw new Exception("Arquivo baixado incompleto ou invalido.");
                    }
                    byte[] hdr = new byte[2];
                    using (var fs = File.OpenRead(newExe)) fs.Read(hdr, 0, 2);
                    if (hdr[0] != (byte)'M' || hdr[1] != (byte)'Z')
                    {
                        throw new Exception("Assinatura PE/EXE invalida no download.");
                    }
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                    try { if (File.Exists(newExe)) File.Delete(newExe); } catch { }
                }

                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    if (!string.IsNullOrEmpty(err))
                    {
                        _btnUpdDownload.Enabled = true;
                        _btnUpdCheck.Enabled = true;
                        _lblUpdStatus.Text = "✖ Falha no download: " + err;
                        _lblUpdStatus.ForeColor = StatusAmber;
                        MessageBox.Show("Erro ao baixar atualizacao:\n" + err, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    try
                    {
                        string batPath = Path.Combine(Path.GetTempPath(), "menyoo_launcher_upd_" + Process.GetCurrentProcess().Id + ".cmd");
                        string bat =
                            "@echo off\r\n" +
                            "ping 127.0.0.1 -n 3 >nul\r\n" +
                            "move /Y \"" + newExe + "\" \"" + curExe + "\" >nul\r\n" +
                            "start \"\" \"" + curExe + "\"\r\n" +
                            "del \"%~f0\" >nul 2>&1\r\n";
                        File.WriteAllText(batPath, bat, Encoding.Default);
                        Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + batPath + "\"")
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                        SaveSettings();
                        Application.Exit();
                    }
                    catch (Exception ex)
                    {
                        _btnUpdDownload.Enabled = true;
                        _btnUpdCheck.Enabled = true;
                        MessageBox.Show("Erro ao aplicar atualizacao: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }));
            });
        }

        private void CheckEmulatorVersionsAsync()
        {
            if (_checkingRadar) return;
            _checkingRadar = true;
            _btnRadarCheck.Enabled = false;
            _txtRadarLog.Text = "Consultando versoes mais recentes nos repositorios oficiais (GitHub/Gitea)...";

            ThreadPool.QueueUserWorkItem(_ =>
            {
                var sb = new StringBuilder();
                sb.AppendLine("=== RADAR UPSTREAM DE EMULADORES & MODS (" + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + ") ===");
                sb.AppendLine("");

                var githubTargets = new[]
                {
                    Tuple.Create("LarpCity (AMD/NV)", "LarpCity/larp", "v1.3.1-amd"),
                    Tuple.Create("larp-amd (Radeon)", "LarpAmd/larp-amd", "amd-4.7.2"),
                    Tuple.Create("Darner", "DarnerApp/Darner", "v2026.12.12.03"),
                    Tuple.Create("VISE Script/VFS", "letilav0/VISE", "v0.5.0"),
                    Tuple.Create("Controller Icons", "thyaguster/gta-vi-controller-icons-mod", "v0.8.11"),
                    Tuple.Create("hdr-larp Addon", "sov87/hdr-larp", "v1.3.0")
                };

                foreach (var t in githubTargets)
                {
                    var rel = GitHubUpdater.FetchLatestRelease(t.Item2);
                    string remote = (rel != null && rel.Success) ? rel.TagName : ("erro: " + (rel != null ? rel.Error : "offline"));
                    sb.AppendLine(string.Format("{0,-20} | Local: {1,-14} | Remoto: {2}", t.Item1, t.Item3, remote));
                }

                string vodkaTag = GitHubUpdater.FetchGiteaLatestTag("https://git.gtahub.st/api/v1/repos/skuza/vodka/releases/latest");
                sb.AppendLine(string.Format("{0,-20} | Local: {1,-14} | Remoto: {2}", "VODKA Emulator", "v0.7.0", string.IsNullOrEmpty(vodkaTag) ? "indisponivel" : vodkaTag));
                sb.AppendLine("");
                sb.AppendLine("Dica: Versoes upstream novas podem ser integradas atualizando as pastas em Downloads\\Larp, Downloads\\Vodka ou bin\\.");

                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    _checkingRadar = false;
                    _btnRadarCheck.Enabled = true;
                    _txtRadarLog.Text = sb.ToString();
                }));
            });
        }

        private void ApplyAutoConfig(bool announce)
        {
            if (_hw.IsAmd && File.Exists(_larpCityExe))
                _cmbRuntime.SelectedIndex = RT_LARPCITY;
            else if (_hw.IsAmd && File.Exists(_larpAmdExe))
                _cmbRuntime.SelectedIndex = RT_LARP_AMD;
            else
                _cmbRuntime.SelectedIndex = RT_AUTO;

            _cmbConsole.SelectedIndex = _hw.RecommendSeriesX() ? 1 : 0;
            _cmbDisplay.SelectedIndex = 0;
            _cmbPsoBudget.SelectedIndex = 0; // 8 ms
            int pt = _hw.RecommendPreloadThreads();
            _cmbWorkers.SelectedIndex = pt >= 6 ? 2 : (pt >= 4 ? 1 : 0);
            _cmbVrs.SelectedIndex = 0; // Off by default
            _chkSkipIntro.Checked = true;
            _chkAmdWave32.Checked = _hw.IsAmd && !_hw.IsAmdRdna4;
            _chkRayTracing.Checked = _hw.IsNvidia && _hw.VramGb >= 12.0;

            _cmbModMenu.SelectedIndex = MOD_MENYOO_ONLY;
            _cmbHotkey.SelectedIndex = 0; // F8
            _cmbLanguage.SelectedIndex = 0; // pt-BR
            UpdateModMenuUi();

            if (announce)
            {
                AppendLog("[Auto-Config] Aplicado perfil otimizado: " + _hw.RecommendSummary());
            }
        }

        private bool IsMenyooActive()
        {
            int m = _cmbModMenu != null ? _cmbModMenu.SelectedIndex : MOD_MENYOO_ONLY;
            return m == MOD_MENYOO_ONLY || m == MOD_MENYOO_PLUS_VISE_SCRIPTS;
        }

        private void UpdateModMenuUi()
        {
            if (_cmbModMenu == null) return;
            bool menyooOn = IsMenyooActive();
            _cmbHotkey.Enabled = menyooOn;
            _cmbLanguage.Enabled = menyooOn;

            switch (_cmbModMenu.SelectedIndex)
            {
                case MOD_MENYOO_ONLY:
                    _lblModHint.Text = "Apenas Menyoo v4.1.2 (Kerosene/VISE desativados) — MarketEmpire v3.1 ativo.";
                    break;
                case MOD_KEROSENE_ONLY:
                    _lblModHint.Text = "Apenas Kerosene via ViceHook (Menyoo desativado — zero conflito).";
                    break;
                case MOD_VISE_ONLY:
                    _lblModHint.Text = "Apenas VISE v0.5.0 Menu + Luau + VFS + DualSense (Menyoo desativado).";
                    break;
                case MOD_MENYOO_PLUS_VISE_SCRIPTS:
                    _lblModHint.Text = "Menyoo v4.1.2 + VISE v0.5.0 Luau/VFS (vise-menu.asi desativado).";
                    break;
                default:
                    _lblModHint.Text = "Todos os mod menus desativados (apenas jogo + MediaRadio).";
                    break;
            }
            UpdateShortcutText();
        }

        private void UpdateRuntimeUi()
        {
            int idx = _cmbRuntime.SelectedIndex;
            bool custom = idx == RT_CUSTOM;
            _txtCustomRuntime.Enabled = custom;
            _btnBrowseRuntime.Enabled = custom;

            if (idx == RT_LARPCITY)
            {
                _txtCustomRuntime.Text = _larpCityExe;
                _lblRtHint.Text = File.Exists(_larpCityExe)
                    ? "LarpCity v1.3.1-amd pronto (F10 PT-BR, FSR 3.1/FG, Menyoo v4.1.2 + MarketEmpire v3.1)."
                    : "LarpCity nao encontrado em Downloads\\Larp\\bin\\larp.exe.";
            }
            else if (idx == RT_LARP_AMD)
            {
                _txtCustomRuntime.Text = _larpAmdExe;
                _lblRtHint.Text = File.Exists(_larpAmdExe)
                    ? "larp-amd v4.7.2 pronto (AMD Radeon dedicado, HDR10, Compiler Guard + Menyoo v4.1.2)."
                    : "larp-amd nao encontrado em Downloads\\larp-amd-fix-4.7.2\\bin\\larp.exe.";
            }
            else if (idx == RT_VODKA)
            {
                _txtCustomRuntime.Text = _vodkaExe;
                if (!File.Exists(_vodkaExe))
                    _lblRtHint.Text = "VODKA nao encontrado em Downloads\\Vodka\\vodka.exe.";
                else if (_hw.IsAmd)
                    _lblRtHint.Text = "VODKA v0.7.0 pronto! Suporte experimental AMD Radeon (cache_vodka + salvaguarda shader + F9/F10 + FOV).";
                else
                    _lblRtHint.Text = "VODKA v0.7.0 pronto (F10 Menu, F9 HUD, FOV 1a pessoa, saves em 2o plano + Menyoo v4.1.2).";
            }
            else if (idx == RT_VICTORY_BOGDY)
            {
                _txtCustomRuntime.Text = _bogdyExe;
                _lblRtHint.Text = File.Exists(_bogdyExe)
                    ? "VIctory-Bogdy v2.6.0 pronto (AMD Night Barrier + cache_bogdy isolado + perfil AMD/NV BOGDY_*)."
                    : "VIctory-Bogdy nao encontrado em bin\\runtimes\\victory-bogdy\\victory-amd.exe.";
            }
            else if (idx == RT_KELVAROQ)
            {
                _txtCustomRuntime.Text = _kelvaroqExe;
                _lblRtHint.Text = File.Exists(_kelvaroqExe)
                    ? "Kelvaroq v0.3.1-test.46 pronto (cache_kelvaroq isolado + AMD FPS Fix KELVAROQ_INDIRECT_GUARD=0)."
                    : "Kelvaroq nao encontrado em Downloads\\Kelvaroq-0.3.1-test.46\\Kelvaroq\\native\\kelvaroq-engine.exe.";
            }
            else if (idx == RT_LMB)
            {
                _txtCustomRuntime.Text = _lmbExe;
                _lblRtHint.Text = File.Exists(_lmbExe)
                    ? "larp-more-better v0.8.1 pronto (fix texturas/reflexos + cache_lmb isolado)."
                    : "larp-more-better nao encontrado em Downloads\\larp-more-better-0.8.1\\LarpMoreBetter-0.8.1\\bin\\larp.exe.";
            }
            else if (idx == RT_CLANCY)
            {
                _txtCustomRuntime.Text = _clancyExe;
                _lblRtHint.Text = File.Exists(_clancyExe)
                    ? "Clancy v2.1.0 pronto (fix freezes 2.0, FSR 4 Lite/INT8, XeSS FG 2x-4x, VISE nativo mods\\vise e cache_clancy isolado)."
                    : "Clancy nao encontrado em Downloads\\Clancy-2.1.0\\bin\\clancy.exe.";
            }
            else if (idx == RT_DARNER)
            {
                _lblRtHint.Text = "Darner v2026.12.12.03 (Zero Preload portatil DARNER_HOME, DualSense, DLSS/FSR, menu F1).";
            }
            else if (idx == RT_NEXTENA)
            {
                _lblRtHint.Text = "Nextena v1.2.0 (Zero Preload + Fast LIFO Texture Streaming + Non-Blocking Texture Refresh + VRS).";
            }
            else if (idx == RT_AUTO)
            {
                _lblRtHint.Text = "Auto: usa Nextena v1.2.0 em AMD/Intel e Darner v2026.12.12.03 em NVIDIA RTX (compilacao sob demanda).";
            }
            else
            {
                _lblRtHint.Text = "Selecione qualquer executavel compativel (Larp, larp-amd, Darner, Nextena, VIctory, Vodka ou Nerr).";
            }
            UpdateShortcutText();
        }

        private void UpdateLeonidaModsStatus()
        {
            bool hasMePlugin = File.Exists(Path.Combine(_binDir, "menyooStuff", "plugins", "MarketEmpireSensor.dll")) ||
                               File.Exists(_marketEmpireSensorSrc);
            bool hasMeApp = File.Exists(_marketEmpireExe);
            bool hasRadioDll = File.Exists(Path.Combine(_rootDir, "mods", "MediaRadioSensor.dll"));
            bool hasRadioApp = File.Exists(_mediaRadioExe);
            bool hasIcons = File.Exists(_iconsInstallerExe);
            bool hasVise = File.Exists(Path.Combine(_binDir, "vise", "vise_core.dll"));
            bool hasHdr = File.Exists(Path.Combine(_binDir, "reshade-addons", "larp-hdr.addon64"));

            _btnMarketEmpire.Enabled = hasMeApp;
            _btnMediaRadio.Enabled = hasRadioApp;
            _btnIconsMod.Enabled = hasIcons;

            string meTag = hasMePlugin ? "MarketEmpire v3.1 ✔" : "MarketEmpire (off)";
            string radioTag = hasRadioDll ? "MediaRadio ✔" : "MediaRadio (off)";
            string extraTag = (hasVise ? "VISE 0.8.0 ✔" : "VISE (off)") + (hasHdr ? " • hdr-larp 1.4.0" : "");
            _lblLeonidaMods.Text = string.Format("Leonida: {0} • {1}\nExtras: {2}", meTag, radioTag, extraTag);
        }

        private string ResolveRuntimeExe(out bool isDarner, out bool isNextena, out bool isLarp)
        {
            isDarner = false;
            isNextena = false;
            isLarp = false;

            int idx = _cmbRuntime.SelectedIndex;
            if (idx == RT_LARPCITY)
            {
                isLarp = true;
                return _larpCityExe;
            }
            if (idx == RT_LARP_AMD)
            {
                isLarp = true;
                return _larpAmdExe;
            }
            if (idx == RT_VODKA)
            {
                isLarp = true;
                return _vodkaExe;
            }
            if (idx == RT_VICTORY_BOGDY)
            {
                isLarp = true;
                return _bogdyExe;
            }
            if (idx == RT_KELVAROQ)
            {
                isLarp = true;
                return _kelvaroqExe;
            }
            if (idx == RT_LMB)
            {
                isLarp = true;
                return _lmbExe;
            }
            if (idx == RT_CLANCY)
            {
                isLarp = true;
                return _clancyExe;
            }
            if (idx == RT_CUSTOM)
            {
                string custom = (_txtCustomRuntime.Text ?? "").Trim().Trim('"');
                string fn = Path.GetFileName(custom).ToLowerInvariant();
                isDarner = fn.Contains("darner");
                isNextena = (fn.Contains("victory") && !LauncherService.IsBogdyRuntimePath(custom)) || fn.Contains("nextena");
                isLarp = fn.Contains("larp") || fn.Contains("vodka") || LauncherService.IsBogdyRuntimePath(custom) || LauncherService.IsKelvaroqRuntimePath(custom) || LauncherService.IsLmbRuntimePath(custom) || LauncherService.IsClancyRuntimePath(custom);
                return custom;
            }

            bool pickDarner = (idx == RT_DARNER) || (idx == RT_AUTO && _hw.IsNvidia);
            if (pickDarner && File.Exists(_darnerExe))
            {
                isDarner = true;
                return _darnerExe;
            }
            if (File.Exists(_nextenaExe))
            {
                isNextena = true;
                return _nextenaExe;
            }
            if (File.Exists(_darnerExe))
            {
                isDarner = true;
                return _darnerExe;
            }
            return _nextenaExe;
        }

        private void EnsureHighPerformanceGpuPreference(string exePath)
        {
            if (!_hw.IsHybridMultiGpu || string.IsNullOrEmpty(exePath)) return;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (key != null)
                    {
                        key.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String);
                    }
                }
            }
            catch { }
        }

        private void EnsureLatestMarketEmpireSensor(string menyooStuffDir)
        {
            if (!File.Exists(_marketEmpireSensorSrc)) return;
            try
            {
                string pluginsDir = Path.Combine(menyooStuffDir, "plugins");
                Directory.CreateDirectory(pluginsDir);
                string dst = Path.Combine(pluginsDir, "MarketEmpireSensor.dll");
                if (!File.Exists(dst) || File.GetLastWriteTimeUtc(_marketEmpireSensorSrc) > File.GetLastWriteTimeUtc(dst))
                {
                    File.Copy(_marketEmpireSensorSrc, dst, true);
                }
            }
            catch { }
        }

        private static bool HasChainedDxgi(string dir)
        {
            return File.Exists(Path.Combine(dir, "button-icons-chain.dll")) ||
                   File.Exists(Path.Combine(dir, "button-icons-dxgi.dll")) ||
                   File.Exists(Path.Combine(dir, "dxgi_orig.dll")) ||
                   File.Exists(Path.Combine(dir, "dxgi_chain.dll")) ||
                   File.Exists(Path.Combine(dir, "ReShade.ini"));
        }

        private void ConfigureMenyooProxyState(string runtimeDir, bool enableMenyoo)
        {
            string dstDll = Path.Combine(runtimeDir, "dxgi.dll");
            string dstDisabled = Path.Combine(runtimeDir, "dxgi.dll.menyoo_disabled");
            bool chained = HasChainedDxgi(runtimeDir);

            if (enableMenyoo)
            {
                // Restore standalone Menyoo dxgi.dll if it was previously disabled
                if (!File.Exists(dstDll) && File.Exists(dstDisabled))
                {
                    File.Move(dstDisabled, dstDll);
                }
                SyncMenyooToExternalRuntimeDir(runtimeDir);
            }
            else
            {
                // If not chained with Controller Icons / ReShade, cleanly park standalone dxgi.dll
                if (!chained && File.Exists(dstDll))
                {
                    if (File.Exists(dstDisabled)) File.Delete(dstDisabled);
                    File.Move(dstDll, dstDisabled);
                    AppendLog("[Menyoo] Desativado de forma reversivel (dxgi.dll -> dxgi.dll.menyoo_disabled) para evitar sobreposicao.");
                }
                else if (chained)
                {
                    AppendLog("[Menyoo] Chain DXGI detectada — desativando Menyoo via MENYOO_DX12=0 mantendo Icons/ReShade ativos.");
                }
            }
        }

        private void SyncMenyooToExternalRuntimeDir(string runtimeDir)
        {
            // Always refresh MarketEmpireSensor.dll in local bin\menyooStuff first
            EnsureLatestMarketEmpireSensor(Path.Combine(_binDir, "menyooStuff"));
            if (string.Equals(runtimeDir.TrimEnd('\\'), _binDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;

            string srcChainMenyoo = Path.Combine(_binDir, "button-icons-chain.dll");
            string srcIconsIni    = Path.Combine(_binDir, "larp-button-icons.ini");
            string srcIconsArt    = Path.Combine(_binDir, "larp-button-icons.art");
            string srcDll         = Path.Combine(_binDir, "dxgi.dll");
            if (!File.Exists(srcDll))
            {
                string srcDis = Path.Combine(_binDir, "dxgi.dll.menyoo_disabled");
                if (File.Exists(srcDis)) srcDll = srcDis;
            }

            // Identify the real Menyoo DLL (if _binDir has Controller Icons installed, real Menyoo is in button-icons-chain.dll!)
            bool localHasIconsChain = File.Exists(srcChainMenyoo) && new FileInfo(srcChainMenyoo).Length > 1000000;
            string realMenyooDll = localHasIconsChain ? srcChainMenyoo : srcDll;

            string dstDll        = Path.Combine(runtimeDir, "dxgi.dll");
            string dstChainDll   = Path.Combine(runtimeDir, "button-icons-chain.dll");
            string dstBak        = Path.Combine(runtimeDir, "dxgi.dll.bak");
            bool dstHasChain     = HasChainedDxgi(runtimeDir);

            if (localHasIconsChain && File.Exists(srcDll) && File.Exists(srcIconsIni) && File.Exists(srcIconsArt))
            {
                // Sync the COMPLETE Controller Icons + Menyoo v3.4.5 chain together (never copy orphan proxy!)
                File.Copy(srcDll, dstDll, true);
                File.Copy(srcChainMenyoo, dstChainDll, true);
                File.Copy(srcIconsIni, Path.Combine(runtimeDir, "larp-button-icons.ini"), true);
                File.Copy(srcIconsArt, Path.Combine(runtimeDir, "larp-button-icons.art"), true);
                AppendLog("[Menyoo v3.4.5 + Icons] Chain completa sincronizada (dxgi.dll + button-icons-chain.dll + config).");
            }
            else if (dstHasChain && File.Exists(dstChainDll) && File.Exists(realMenyooDll))
            {
                // External runtime already has Controller Icons chain -> keep its dxgi.dll and refresh Menyoo in chain slot
                File.Copy(realMenyooDll, dstChainDll, true);
                AppendLog("[Menyoo v3.4.5] Chain DXGI detectada — atualizado button-icons-chain.dll mantendo Icones ativos.");
            }
            else if (File.Exists(realMenyooDll) && !dstHasChain)
            {
                if (File.Exists(dstDll) && !File.Exists(dstBak))
                {
                    if (new FileInfo(dstDll).Length != new FileInfo(realMenyooDll).Length)
                    {
                        File.Copy(dstDll, dstBak, true);
                    }
                }
                File.Copy(realMenyooDll, dstDll, true);
            }
            else if (dstHasChain)
            {
                AppendLog("[Menyoo v3.4.5] Chain DXGI detectada (Controller Icons / ReShade) — mantendo dxgi.dll encadeado.");
            }

            string srcStuff = Path.Combine(_binDir, "menyooStuff");
            string dstStuff = Path.Combine(runtimeDir, "menyooStuff");
            if (Directory.Exists(srcStuff))
            {
                SyncMenyooStuffSafe(srcStuff, dstStuff);
                EnsureLatestMarketEmpireSensor(dstStuff);
                // Sync hotkey & language into external menyooConfig.ini too
                string extCfg = Path.Combine(dstStuff, "menyooConfig.ini");
                if (File.Exists(extCfg)) ApplyMenyooConfigFile(extCfg);
            }
        }

        private static void SyncMenyooStuffSafe(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            var preserveUserDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Vehicles", "Outfits", "Spooner", "Maps", "Screenshots", "Captures", "Loadouts"
            };

            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Equals("menyooConfig.ini", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(destDir, name))) continue;
                if (name.Equals("rvas.json", StringComparison.OrdinalIgnoreCase)) continue; // Let Menyoo v3.4.5 use built-in v56 RVAs
                File.Copy(file, Path.Combine(destDir, name), true);
            }

            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                string dirName = Path.GetFileName(sub);
                string dstSub = Path.Combine(destDir, dirName);
                if (preserveUserDirs.Contains(dirName))
                {
                    // Create folder if missing, copy only files that don't overwrite user creations
                    Directory.CreateDirectory(dstSub);
                    foreach (string f in Directory.GetFiles(sub))
                    {
                        string targetFile = Path.Combine(dstSub, Path.GetFileName(f));
                        if (!File.Exists(targetFile)) File.Copy(f, targetFile, false);
                    }
                }
                else if (dirName.Equals("plugins", StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(dstSub);
                    foreach (string f in Directory.GetFiles(sub))
                    {
                        string targetFile = Path.Combine(dstSub, Path.GetFileName(f));
                        if (!File.Exists(targetFile) || File.GetLastWriteTimeUtc(f) >= File.GetLastWriteTimeUtc(targetFile))
                        {
                            File.Copy(f, targetFile, true);
                        }
                    }
                }
                else
                {
                    CopyDirectoryRecursive(sub, dstSub);
                }
            }
        }

        private void SyncViceHookAndMods(string runtimeDir, bool isLarp, bool isClancy)
        {
            string leafDir = Path.GetFileName(runtimeDir.TrimEnd('\\')) ?? "";
            string runtimeParent = Directory.GetParent(runtimeDir) != null
                ? Directory.GetParent(runtimeDir).FullName
                : runtimeDir;
            string modsBase = leafDir.Equals("bin", StringComparison.OrdinalIgnoreCase) ? runtimeParent : runtimeDir;
            string targetModsDir = isLarp ? Path.Combine(modsBase, "mods") : Path.Combine(_rootDir, "mods");
            Directory.CreateDirectory(targetModsDir);

            // Clancy loads VISE natively from <clancyRoot>\mods\vise\ and refuses VISE if xinput1_4.dll proxy is present
            if (isClancy)
            {
                string clancyViseDir = Path.Combine(targetModsDir, "vise");
                Directory.CreateDirectory(clancyViseDir);
                foreach (string px in new[] { Path.Combine(runtimeDir, "xinput1_4.dll"), Path.Combine(clancyViseDir, "xinput1_4.dll") })
                {
                    if (File.Exists(px))
                    {
                        string dis = px + ".clancy_disabled";
                        try { if (File.Exists(dis)) File.Delete(dis); File.Move(px, dis); } catch { }
                    }
                }
                return;
            }

            // Always sync MediaRadioSensor.dll to external Larp runtimes
            string srcRadio = Path.Combine(_rootDir, "mods", "MediaRadioSensor.dll");
            if (isLarp && File.Exists(srcRadio))
            {
                string dstRadio = Path.Combine(targetModsDir, "MediaRadioSensor.dll");
                if (!File.Exists(dstRadio) || File.GetLastWriteTimeUtc(srcRadio) > File.GetLastWriteTimeUtc(dstRadio))
                {
                    File.Copy(srcRadio, dstRadio, true);
                }
            }

            string vhProxySrc = Path.Combine(_binDir, "vicehook", "xinput1_4.dll");
            string viseSrcDir = Path.Combine(_binDir, "vise");
            string viseProxySrc = Path.Combine(viseSrcDir, "xinput1_4.dll");
            string proxyDst = Path.Combine(runtimeDir, "xinput1_4.dll");
            string proxyDisabled = proxyDst + ".disabled";

            string keroActive = Path.Combine(targetModsDir, "Kerosene.asi");
            string keroDisabled = keroActive + ".disabled";
            string vhActive = Path.Combine(targetModsDir, "ViceHook.dll");
            string vhDisabled = vhActive + ".disabled";

            int mode = _cmbModMenu.SelectedIndex;
            bool wantKerosene = (mode == MOD_KEROSENE_ONLY);
            bool wantVise = (mode == MOD_VISE_ONLY || mode == MOD_MENYOO_PLUS_VISE_SCRIPTS);
            bool wantViseMenu = (mode == MOD_VISE_ONLY);

            if (wantKerosene)
            {
                // Restore or copy ViceHook.dll + Kerosene.asi + Kerosene folder
                if (!File.Exists(vhActive) && File.Exists(vhDisabled)) File.Move(vhDisabled, vhActive);
                if (!File.Exists(keroActive) && File.Exists(keroDisabled)) File.Move(keroDisabled, keroActive);

                string localVh = Path.Combine(_rootDir, "mods", "ViceHook.dll");
                string localKero = Path.Combine(_rootDir, "mods", "Kerosene.asi");
                string localKeroDir = Path.Combine(_rootDir, "mods", "Kerosene");
                if (!string.Equals(targetModsDir.TrimEnd('\\'), Path.Combine(_rootDir, "mods").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(localVh) && !File.Exists(vhActive)) File.Copy(localVh, vhActive, true);
                    if (File.Exists(localKero) && !File.Exists(keroActive)) File.Copy(localKero, keroActive, true);
                    if (Directory.Exists(localKeroDir) && !Directory.Exists(Path.Combine(targetModsDir, "Kerosene")))
                    {
                        CopyDirectoryRecursive(localKeroDir, Path.Combine(targetModsDir, "Kerosene"));
                    }
                }

                if (isLarp)
                {
                    if (File.Exists(vhProxySrc)) File.Copy(vhProxySrc, proxyDst, true);
                }
                else
                {
                    if (File.Exists(proxyDst))
                    {
                        if (File.Exists(proxyDisabled)) File.Delete(proxyDisabled);
                        File.Move(proxyDst, proxyDisabled);
                    }
                }
            }
            else if (wantVise)
            {
                // Disable Kerosene.asi so ViceHook and VISE never double-hook
                if (File.Exists(keroActive))
                {
                    if (File.Exists(keroDisabled)) File.Delete(keroDisabled);
                    File.Move(keroActive, keroDisabled);
                }
                if (Directory.Exists(viseSrcDir) && File.Exists(viseProxySrc))
                {
                    File.Copy(viseProxySrc, proxyDst, true);
                    string viseCore = Path.Combine(viseSrcDir, "vise_core.dll");
                    if (File.Exists(viseCore)) File.Copy(viseCore, Path.Combine(runtimeDir, "vise_core.dll"), true);
                    string viseVh = Path.Combine(viseSrcDir, "ViceHook.dll");
                    if (File.Exists(viseVh)) File.Copy(viseVh, Path.Combine(runtimeDir, "ViceHook.dll"), true);
                    string viseIniSrc = Path.Combine(viseSrcDir, "vise.ini");
                    string viseIniDst = Path.Combine(runtimeDir, "vise.ini");
                    if (File.Exists(viseIniSrc) && !File.Exists(viseIniDst)) File.Copy(viseIniSrc, viseIniDst, false);

                    foreach (string subName in new[] { "profiles", "plugins", "scripts" })
                    {
                        string sDir = Path.Combine(viseSrcDir, subName);
                        string dDir = Path.Combine(runtimeDir, subName);
                        if (!Directory.Exists(sDir)) continue;
                        Directory.CreateDirectory(dDir);
                        CopyDirectoryPreserveExisting(sDir, dDir, subName == "profiles");
                    }

                    // Toggle vise-menu.asi depending on whether VISE Menu or Menyoo+VISE Scripts was chosen
                    string viseMenuActive = Path.Combine(runtimeDir, "plugins", "vise-menu.asi");
                    string viseMenuDisabled = viseMenuActive + ".disabled";
                    if (wantViseMenu)
                    {
                        if (!File.Exists(viseMenuActive) && File.Exists(viseMenuDisabled)) File.Move(viseMenuDisabled, viseMenuActive);
                        AppendLog("[VISE v0.3.2] Menu + Luau + VFS ativos (Menyoo e Kerosene desativados).");
                    }
                    else
                    {
                        if (File.Exists(viseMenuActive))
                        {
                            if (File.Exists(viseMenuDisabled)) File.Delete(viseMenuDisabled);
                            File.Move(viseMenuActive, viseMenuDisabled);
                        }
                        AppendLog("[VISE v0.3.2] Modo Scripts/VFS ativo (vise-menu.asi desativado para nao sobrepor o Menyoo).");
                    }
                }
            }
            else
            {
                // Menyoo-only or None: cleanly disable xinput1_4.dll proxy & Kerosene.asi (reversible!)
                if (File.Exists(proxyDst))
                {
                    if (File.Exists(proxyDisabled)) File.Delete(proxyDisabled);
                    File.Move(proxyDst, proxyDisabled);
                }
                if (File.Exists(keroActive))
                {
                    if (File.Exists(keroDisabled)) File.Delete(keroDisabled);
                    File.Move(keroActive, keroDisabled);
                }
            }
        }

        private static void CopyDirectoryPreserveExisting(string sourceDir, string destDir, bool overwrite)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                string dst = Path.Combine(destDir, name);
                if (overwrite || !File.Exists(dst)) File.Copy(file, dst, true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                CopyDirectoryPreserveExisting(sub, Path.Combine(destDir, Path.GetFileName(sub)), overwrite);
            }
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
            {
                CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
            }
        }

        private Panel CreateCard(int x, int y, int w, int h)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = BgCard };
            p.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCard, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
            };
            return p;
        }

        private Label CreateFieldLabel(string text, int x, int y)
        {
            return new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 8.2f) };
        }

        private ComboBox CreateDarkCombo(int x, int y, int w)
        {
            return new ComboBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 25),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
        }

        private Button CreateFlatButton(string text, int x, int y, int w, int h, Color bg, Color fg)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private void UpdateTdrLabel()
        {
            if (_hw.TdrDelay >= 10)
            {
                _lblTdrStatus.Text = string.Format("✔ TDR GPU: {0}s", _hw.TdrDelay);
                _lblTdrStatus.ForeColor = AccentGreen;
            }
            else
            {
                _lblTdrStatus.Text = "⚠ TDR GPU: 2s";
                _lblTdrStatus.ForeColor = StatusAmber;
            }
        }

        private void UpdateShortcutText()
        {
            string keyName = IsMenyooActive() && _cmbHotkey.SelectedIndex >= 0
                ? HotkeyItems[_cmbHotkey.SelectedIndex].Item1.Split(' ')[0]
                : "";
            bool isLarp = _cmbRuntime.SelectedIndex == RT_LARPCITY || _cmbRuntime.SelectedIndex == RT_LARP_AMD || _cmbRuntime.SelectedIndex == RT_VODKA || _cmbRuntime.SelectedIndex == RT_VICTORY_BOGDY || _cmbRuntime.SelectedIndex == RT_KELVAROQ || _cmbRuntime.SelectedIndex == RT_LMB || _cmbRuntime.SelectedIndex == RT_CLANCY;
            string cfgKey = isLarp ? "F10 = Larp (PT-BR)" : "F1 = Config";
            string menuHint;
            switch (_cmbModMenu != null ? _cmbModMenu.SelectedIndex : MOD_MENYOO_ONLY)
            {
                case MOD_MENYOO_ONLY:
                    menuHint = keyName + " / RB+Baixo = Menyoo v4.1.2";
                    break;
                case MOD_KEROSENE_ONLY:
                    menuHint = "F4 / RB+Esq = Kerosene v0.10.1";
                    break;
                case MOD_VISE_ONLY:
                    menuHint = "F4 / L1+Dir = VISE v0.5.0";
                    break;
                case MOD_MENYOO_PLUS_VISE_SCRIPTS:
                    menuHint = keyName + " / RB+Baixo = Menyoo v4.1.2 (+ VISE 0.5.0)";
                    break;
                default:
                    menuHint = "Mod Menu: OFF";
                    break;
            }
            _lblShortcuts.Text = string.Format(
                "ATALHOS:   {0}   |   {1}   |   F6/F7 = MarketEmpire   |   Alt+Enter = Tela Cheia",
                menuHint, cfgKey);
        }

        private static string ResolveTitleExe(string inputPath, out string titleDir)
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
                            fn.StartsWith("vc_redist") || fn.StartsWith("dxsetup"))
                            continue;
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

        private void UpdateGameDirStatus()
        {
            string dir;
            string exe = ResolveTitleExe(_txtGameDir.Text, out dir);
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                _lblGameStatus.Text = "✔ Executavel validado (" + Path.GetFileName(exe) + ")";
                _lblGameStatus.ForeColor = AccentGreen;
            }
            else
            {
                _lblGameStatus.Text = "⚠ Clique em \"Selecionar...\" e escolha o executavel principal (.exe) do titulo";
                _lblGameStatus.ForeColor = StatusAmber;
            }
        }

        private void LoadSettings()
        {
            if (File.Exists(_gameDirFile))
            {
                try
                {
                    string saved = File.ReadAllText(_gameDirFile).Trim().Trim('"');
                    if (!string.IsNullOrEmpty(saved)) _txtGameDir.Text = saved;
                }
                catch { }
            }

            if (!File.Exists(_launcherIniPath)) return;
            try
            {
                int savedRt = -1;
                string savedCustom = "";
                bool isV2 = false;

                foreach (string rawLine in File.ReadAllLines(_launcherIniPath))
                {
                    int eq = rawLine.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = rawLine.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = rawLine.Substring(eq + 1).Trim();
                    if (k == "schema" && v == "2") isV2 = true;
                    else if (k == "runtime") int.TryParse(v, out savedRt);
                    else if (k == "title_exe" && !string.IsNullOrEmpty(v)) _txtGameDir.Text = v;
                    else if (k == "custom_runtime") savedCustom = v;
                    else if (k == "console") _cmbConsole.SelectedIndex = (v == "series-x") ? 1 : 0;
                    else if (k == "display") _cmbDisplay.SelectedIndex = (v == "borderless") ? 1 : 0;
                    else if (k == "pso_budget") _cmbPsoBudget.SelectedIndex = (v == "16") ? 1 : ((v == "0") ? 2 : 0);
                    else if (k == "workers") _cmbWorkers.SelectedIndex = (v == "4") ? 1 : ((v == "6") ? 2 : 0);
                    else if (k == "vrs") _cmbVrs.SelectedIndex = (v == "1") ? 1 : ((v == "2") ? 2 : 0);
                    else if (k == "skip_intro") _chkSkipIntro.Checked = (v != "0");
                    else if (k == "amd_wave32") _chkAmdWave32.Checked = (v == "1");
                    else if (k == "ray_tracing") _chkRayTracing.Checked = (v == "1");
                    else if (k == "mod_menu")
                    {
                        int mm;
                        if (int.TryParse(v, out mm) && mm >= 0 && mm < _cmbModMenu.Items.Count) _cmbModMenu.SelectedIndex = mm;
                    }
                    else if (k == "menyoo" && v == "0") _cmbModMenu.SelectedIndex = MOD_NONE;
                    else if (k == "hotkey")
                    {
                        for (int i = 0; i < HotkeyItems.Length; i++)
                            if (HotkeyItems[i].Item2 == v) _cmbHotkey.SelectedIndex = i;
                    }
                    else if (k == "language")
                    {
                        for (int i = 0; i < LanguageItems.Length; i++)
                            if (LanguageItems[i].Item2.Equals(v, StringComparison.OrdinalIgnoreCase) ||
                                LanguageItems[i].Item2.StartsWith(v + "-", StringComparison.OrdinalIgnoreCase))
                                _cmbLanguage.SelectedIndex = i;
                    }
                }

                _txtCustomRuntime.Text = savedCustom;
                if (savedRt >= 0)
                {
                    if (!isV2 && savedRt == 3)
                    {
                        // Migrate v1.0 custom runtime cleanly to new v2.0 dedicated Larp slots
                        string low = savedCustom.ToLowerInvariant();
                        if (low.Contains(@"\larp\bin\larp.exe") && File.Exists(_larpCityExe))
                            _cmbRuntime.SelectedIndex = RT_LARPCITY;
                        else if (low.Contains("larp-amd") && File.Exists(_larpAmdExe))
                            _cmbRuntime.SelectedIndex = RT_LARP_AMD;
                        else
                            _cmbRuntime.SelectedIndex = RT_CUSTOM;
                    }
                    else if (savedRt < _cmbRuntime.Items.Count)
                    {
                        _cmbRuntime.SelectedIndex = savedRt;
                    }
                }
                UpdateModMenuUi();
            }
            catch { }
        }

        private void ApplyMenyooConfigFile(string cfgPath)
        {
            if (!File.Exists(cfgPath)) return;
            try
            {
                string hotkeyVk = _cmbHotkey.SelectedIndex >= 0 ? HotkeyItems[_cmbHotkey.SelectedIndex].Item2 : "119";
                string langCode = _cmbLanguage.SelectedIndex >= 0 ? LanguageItems[_cmbLanguage.SelectedIndex].Item2 : "pt-BR";
                string ini = File.ReadAllText(cfgPath, Encoding.UTF8);
                ini = Regex.Replace(ini, @"(?m)^open_key\s*=.*$", "open_key = " + hotkeyVk);
                if (Regex.IsMatch(ini, @"(?m)^language\s*="))
                    ini = Regex.Replace(ini, @"(?m)^language\s*=.*$", "language = " + langCode);
                else
                    ini = ini.TrimEnd() + Environment.NewLine + Environment.NewLine + "[ui]" + Environment.NewLine + "language = " + langCode + Environment.NewLine;
                File.WriteAllText(cfgPath, ini, Encoding.UTF8);
            }
            catch { }
        }

        private void SaveSettings()
        {
            string dir;
            string resolvedExe = ResolveTitleExe(_txtGameDir.Text, out dir);
            if (!string.IsNullOrEmpty(dir))
            {
                try { File.WriteAllText(_gameDirFile, dir + Environment.NewLine, Encoding.UTF8); } catch { }
            }

            string psoBudget = _cmbPsoBudget.SelectedIndex == 1 ? "16" : (_cmbPsoBudget.SelectedIndex == 2 ? "0" : "8");
            string workers = _cmbWorkers.SelectedIndex == 1 ? "4" : (_cmbWorkers.SelectedIndex == 2 ? "6" : "2");
            string vrs = _cmbVrs.SelectedIndex == 1 ? "1" : (_cmbVrs.SelectedIndex == 2 ? "2" : "0");
            string hotkeyVk = _cmbHotkey.SelectedIndex >= 0 ? HotkeyItems[_cmbHotkey.SelectedIndex].Item2 : "119";
            string langCode = _cmbLanguage.SelectedIndex >= 0 ? LanguageItems[_cmbLanguage.SelectedIndex].Item2 : "pt-BR";

            var sb = new StringBuilder();
            sb.AppendLine("schema=2");
            if (!string.IsNullOrEmpty(resolvedExe)) sb.AppendLine("title_exe=" + resolvedExe);
            sb.AppendLine("runtime=" + _cmbRuntime.SelectedIndex);
            sb.AppendLine("custom_runtime=" + (_txtCustomRuntime.Text ?? "").Trim());
            sb.AppendLine("console=" + (_cmbConsole.SelectedIndex == 1 ? "series-x" : "series-s"));
            sb.AppendLine("display=" + (_cmbDisplay.SelectedIndex == 1 ? "borderless" : "windowed"));
            sb.AppendLine("pso_budget=" + psoBudget);
            sb.AppendLine("workers=" + workers);
            sb.AppendLine("vrs=" + vrs);
            sb.AppendLine("skip_intro=" + (_chkSkipIntro.Checked ? "1" : "0"));
            sb.AppendLine("amd_wave32=" + (_chkAmdWave32.Checked ? "1" : "0"));
            sb.AppendLine("ray_tracing=" + (_chkRayTracing.Checked ? "1" : "0"));
            sb.AppendLine("mod_menu=" + _cmbModMenu.SelectedIndex);
            sb.AppendLine("hotkey=" + hotkeyVk);
            sb.AppendLine("language=" + langCode);
            try { File.WriteAllText(_launcherIniPath, sb.ToString(), Encoding.UTF8); } catch { }

            ApplyMenyooConfigFile(_menyooConfigPath);
        }

        private void OnLaunchMarketEmpireClick(object sender, EventArgs e)
        {
            if (!File.Exists(_marketEmpireExe))
            {
                MessageBox.Show("MarketEmpire.exe nao encontrado em:\n" + _marketEmpireExe, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(_marketEmpireExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(_marketEmpireExe),
                    UseShellExecute = true
                });
                AppendLog("[Leonida] MarketEmpire v3.1 iniciado.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao abrir MarketEmpire: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnLaunchMediaRadioClick(object sender, EventArgs e)
        {
            if (!File.Exists(_mediaRadioExe))
            {
                MessageBox.Show("MediaRadio_Companion.exe nao encontrado em:\n" + _mediaRadioExe, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(_mediaRadioExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(_mediaRadioExe),
                    UseShellExecute = true
                });
                AppendLog("[Leonida] MediaRadio (YouTube / Spotify) iniciado.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao abrir MediaRadio: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnLaunchIconsModClick(object sender, EventArgs e)
        {
            if (!File.Exists(_iconsInstallerExe))
            {
                MessageBox.Show("GTA_VI_Button_Icons_Installer.exe nao encontrado em:\n" + _iconsInstallerExe, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(_iconsInstallerExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(_iconsInstallerExe),
                    UseShellExecute = true
                });
                AppendLog("[Icons v0.8.11] Instalador de Icones de Controle aberto (encadeia com Menyoo dxgi.dll).");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao abrir Instalador de Icones: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnBrowseGameClick(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Selecione o executavel principal (.exe) na pasta do titulo";
                dlg.Filter = "Executaveis (*.exe)|*.exe";
                dlg.CheckFileExists = true;
                string curDir;
                ResolveTitleExe(_txtGameDir.Text, out curDir);
                if (Directory.Exists(curDir)) dlg.InitialDirectory = curDir;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtGameDir.Text = dlg.FileName;
                    SaveSettings();
                    UpdateGameDirStatus();
                }
            }
        }

        private void OnBrowseRuntimeClick(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Selecione o executavel do emulador (larp.exe, darner.exe ou victory.exe)";
                dlg.Filter = "Emuladores (*.exe)|*.exe";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtCustomRuntime.Text = dlg.FileName;
                    SaveSettings();
                }
            }
        }

        private void OnApplyNvidiaProfileClick(object sender, EventArgs e)
        {
            if (!File.Exists(_darnerExe))
            {
                MessageBox.Show("bin\\darner.exe nao encontrado.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int mb = _hw.RecommendNvidiaHeapMb();
            var res = MessageBox.Show(
                string.Format("Isso vai aumentar o Shader Heap do driver NVIDIA de 512 MB para {0} MB (para darner.exe e nextena_victory.exe).\n\n" +
                "Isso previne o erro -2005270523 em placas RTX.\n\nExecutar como Administrador agora?", mb),
                "Perfil NVIDIA Shader Heap",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            try
            {
                var psi = new ProcessStartInfo(_darnerExe, string.Format("nv-profile --mb {0} --exe nextena_victory.exe", mb))
                {
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit();
                    if (p != null && p.ExitCode == 0)
                    {
                        MessageBox.Show("Perfil NVIDIA (" + mb + " MB) aplicado com sucesso!", "Sucesso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        AppendLog("[NVIDIA] Shader Heap ajustado para " + mb + " MB.");
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Nao foi possivel aplicar o perfil NVIDIA: " + ex.Message, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnFixTdrClick(object sender, EventArgs e)
        {
            var res = MessageBox.Show(
                "Isso ajusta o Timeout de GPU do Windows (TdrDelay) de 2s para 15s (mantendo recuperacao segura TdrLevel=3).\n\nDeseja aplicar como Administrador?",
                "Corrigir Timeout GPU (15s)",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            try
            {
                string args = "/c reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrLevel /t REG_DWORD /d 3 /f && " +
                              "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrDelay /t REG_DWORD /d 15 /f && " +
                              "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrDdiDelay /t REG_DWORD /d 15 /f";
                var psi = new ProcessStartInfo("cmd.exe", args)
                {
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit();
                    if (p != null && p.ExitCode == 0)
                    {
                        _hw.RefreshTdr();
                        UpdateTdrLabel();
                        MessageBox.Show("TDR configurado para 15s! REINICIE O WINDOWS para entrar em vigor.", "Sucesso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Nao foi possivel aplicar: " + ex.Message, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnOpenLogsClick(object sender, EventArgs e)
        {
            string logsDir = Path.Combine(_rootDir, "logs");
            Directory.CreateDirectory(logsDir);
            Process.Start("explorer.exe", logsDir);
        }

        private static bool IsHexTitleId(string name)
        {
            return !string.IsNullOrEmpty(name) && Regex.IsMatch(name, "^[0-9A-Fa-f]{8}$");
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
                        string name = Path.GetFileName(sub);
                        if (IsHexTitleId(name)) return name;
                    }
                }
                catch { }
            }
            return null;
        }

        private static string ExtractTitleIdFromPath(string dirPath)
        {
            try
            {
                DirectoryInfo cur = new DirectoryInfo(dirPath);
                for (int i = 0; i < 4 && cur != null; i++)
                {
                    if (IsHexTitleId(cur.Name)) return cur.Name;
                    cur = cur.Parent;
                }
            }
            catch { }
            return null;
        }

        private string ResolveSavesDir(string pickedPath, out string titleId)
        {
            string resolved = LauncherService.ResolveSaveSourceDirectory(pickedPath, out titleId);
            if (!string.IsNullOrEmpty(resolved) && string.IsNullOrEmpty(titleId))
                titleId = DetectLocalTitleId();
            return resolved;
        }

        private static DateTime GetNewestSaveFileTimeUtc(string dir)
        {
            DateTime newest = DateTime.MinValue;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return newest;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (!LauncherService.IsCopyableSaveFile(f)) continue;
                    DateTime t = File.GetLastWriteTimeUtc(f);
                    if (t > newest) newest = t;
                }
            }
            catch { }
            return newest;
        }

        private List<string> FindExistingSaveDirs()
        {
            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string ownDataRoot = Path.Combine(_rootDir, "data").TrimEnd('\\');

            Action<string> scanTitleRoot = baseDataDir =>
            {
                if (string.IsNullOrEmpty(baseDataDir) || !Directory.Exists(baseDataDir)) return;
                try
                {
                    foreach (string tidDir in Directory.GetDirectories(baseDataDir))
                    {
                        if (!IsHexTitleId(Path.GetFileName(tidDir))) continue;
                        string savesPath = Path.Combine(tidDir, "saves");
                        if (!Directory.Exists(savesPath)) continue;
                        string norm = Path.GetFullPath(savesPath).TrimEnd('\\');
                        if (norm.StartsWith(ownDataRoot + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        if (seen.Contains(norm)) continue;
                        if (LauncherService.HasCopyableSaveFiles(norm))
                        {
                            seen.Add(norm);
                            found.Add(norm);
                        }
                    }
                }
                catch { }
            };

            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localApp))
            {
                scanTitleRoot(Path.Combine(localApp, "victory", "data"));
                scanTitleRoot(Path.Combine(localApp, "larp", "data"));
                scanTitleRoot(Path.Combine(localApp, "darner", "data"));
                scanTitleRoot(Path.Combine(localApp, "DexNom Runtime", "state"));
            }

            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            scanTitleRoot(Path.Combine(downloads, "Larp", "data"));
            scanTitleRoot(Path.Combine(downloads, "larp-amd-fix-4.6.1", "data"));
            scanTitleRoot(Path.Combine(downloads, "larp-amd-fix-4.5.1", "data"));

            try
            {
                DirectoryInfo parent = Directory.GetParent(_rootDir);
                if (parent != null && parent.Exists)
                {
                    foreach (DirectoryInfo sib in parent.GetDirectories())
                    {
                        scanTitleRoot(Path.Combine(sib.FullName, "data"));
                    }
                }
            }
            catch { }

            found.Sort((a, b) => GetNewestSaveFileTimeUtc(b).CompareTo(GetNewestSaveFileTimeUtc(a)));
            return found;
        }

        private void OnImportSaveClick(object sender, EventArgs e)
        {
            if (_gameProcess != null && !_gameProcess.HasExited)
            {
                MessageBox.Show("Feche o jogo antes de importar um save.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string sourceSaves = null;
            string titleId = DetectLocalTitleId();
            bool confirmedOlder = false;
            var autoFound = FindExistingSaveDirs();
            if (autoFound.Count > 0)
            {
                string best = autoFound[0];
                string bestTid = ExtractTitleIdFromPath(best) ?? titleId;
                string previewDest = !string.IsNullOrEmpty(bestTid)
                    ? Path.Combine(_rootDir, "data", bestTid, "saves")
                    : "";
                DateTime curNewestUtc = GetNewestSaveFileTimeUtc(previewDest);
                bool hasCurrent = curNewestUtc > DateTime.MinValue;

                int count = LauncherService.CountCopyableSaveFiles(best);
                DateTime bestNewestUtc = GetNewestSaveFileTimeUtc(best);
                string dateLine = bestNewestUtc > DateTime.MinValue
                    ? bestNewestUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")
                    : "desconhecida";

                string extraWarn = "";
                if (hasCurrent)
                {
                    string curDate = curNewestUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                    extraWarn = string.Format("\nSave atual neste launcher: {0}", curDate);
                    if (curNewestUtc > bestNewestUtc)
                    {
                        extraWarn += "\n\nATENCAO: o save atual deste launcher e MAIS RECENTE que o save detectado! (Se continuar, o atual sera salvo em saves_backup_...)";
                    }
                }

                var ans = MessageBox.Show(
                    string.Format("Save existente detectado automaticamente!\n\nOrigem: {0}\nData do save: {1}  ({2} arquivos){3}\n\n" +
                    "Clique em SIM para importar este save agora.\n" +
                    "Clique em NAO para escolher outra pasta manualmente.\n" +
                    "Clique em CANCELAR para sair.", best, dateLine, count, extraWarn),
                    "Importar Save Existente",
                    MessageBoxButtons.YesNoCancel,
                    (hasCurrent && curNewestUtc > bestNewestUtc) ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
                if (ans == DialogResult.Cancel) return;
                if (ans == DialogResult.Yes)
                {
                    sourceSaves = best;
                    titleId = bestTid;
                    confirmedOlder = true;
                }
            }

            if (string.IsNullOrEmpty(sourceSaves))
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Selecione a pasta do seu Larp / VIctory / Darner antigo (ou a pasta saves / saves_backup_...)";
                    dlg.ShowNewFolderButton = false;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string pickedTid;
                    sourceSaves = ResolveSavesDir(dlg.SelectedPath, out pickedTid);
                    if (!string.IsNullOrEmpty(pickedTid)) titleId = pickedTid;
                    if (string.IsNullOrEmpty(sourceSaves))
                    {
                        MessageBox.Show(
                            "Nenhum arquivo de save encontrado na pasta selecionada.\n\n" +
                            "Selecione a pasta raiz de outro Larp/VIctory ou diretamente a pasta \"saves\".",
                            "Save Nao Encontrado",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }
                }
            }

            if (string.IsNullOrEmpty(titleId))
            {
                MessageBox.Show(
                    "Nao foi possivel identificar a pasta de ID do titulo para este save.\n\n" +
                    "Inicie o jogo uma vez para criar a estrutura em data\\ ou selecione a pasta raiz do outro emulador (contendo data\\<ID>\\saves).",
                    "ID do Titulo Nao Identificado",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            string destSaves = Path.Combine(_rootDir, "data", titleId, "saves");
            if (string.Equals(Path.GetFullPath(sourceSaves).TrimEnd('\\'), Path.GetFullPath(destSaves).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("A pasta escolhida ja e a pasta de saves atual deste launcher.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DateTime destNewestUtc = GetNewestSaveFileTimeUtc(destSaves);
            bool hasCurrentSave = destNewestUtc > DateTime.MinValue;
            if (!confirmedOlder && hasCurrentSave)
            {
                DateTime srcNewestUtc = GetNewestSaveFileTimeUtc(sourceSaves);
                if (destNewestUtc > srcNewestUtc)
                {
                    var warnAns = MessageBox.Show(
                        string.Format("ATENCAO: o save atual deste launcher ({0}) e MAIS RECENTE que o save escolhido ({1}).\n\n" +
                        "Se continuar, seu save atual sera guardado em backup (saves_backup_...) antes da substituicao.\n\nDeseja continuar mesmo assim?",
                        destNewestUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                        srcNewestUtc > DateTime.MinValue ? srcNewestUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "desconhecida"),
                        "Confirmar Substituicao de Save Mais Recente",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (warnAns != DialogResult.Yes) return;
                }
            }

            try
            {
                var res = LauncherService.ImportSaveFromDirectoryCore(_rootDir, sourceSaves, titleId, true, AppendLog, null);
                int copied = LauncherService.GetInt(res, "copiedFiles", 0);
                string bkpName = LauncherService.GetStr(res, "backupName", "");
                string bkpLine = string.IsNullOrEmpty(bkpName) ? "" : ("\nBackup do save anterior: " + bkpName);
                MessageBox.Show(
                    string.Format("Save importado com sucesso! ({0} arquivos){1}\n\nNa proxima vez que clicar em INICIAR, seu progresso sera carregado automaticamente.", copied, bkpLine),
                    "Save Importado",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao importar save: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnClearCacheClick(object sender, EventArgs e)
        {
            string cacheDir = Path.Combine(_rootDir, "cache");
            if (!Directory.Exists(cacheDir))
            {
                MessageBox.Show("A pasta cache\\ ja esta vazia.", "Limpar Cache", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show("Apagar apenas os shaders em cache? Seus SAVES em data\\ NAO serao tocados.",
                "Limpar Cache", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try
            {
                Directory.Delete(cacheDir, true);
                AppendLog("[Launcher] Cache limpo (saves preservados).");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Feche o jogo antes de limpar o cache.\n" + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnPlayClick(object sender, EventArgs e)
        {
            if (_gameProcess != null && !_gameProcess.HasExited) return;

            string gameDir;
            string gameExe = ResolveTitleExe(_txtGameDir.Text, out gameDir);
            if (string.IsNullOrEmpty(gameExe) || !File.Exists(gameExe))
            {
                MessageBox.Show("Selecione primeiro o executavel principal (.exe) na pasta do titulo!", "Executavel nao encontrado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                OnBrowseGameClick(sender, e);
                return;
            }

            bool isDarner, isNextena, isLarp;
            string runtimeExe = ResolveRuntimeExe(out isDarner, out isNextena, out isLarp);
            if (string.IsNullOrEmpty(runtimeExe) || !File.Exists(runtimeExe))
            {
                MessageBox.Show("Executavel do emulador nao encontrado:\n" + runtimeExe, "Emulador nao encontrado", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            SaveSettings();
            EnsureHighPerformanceGpuPreference(runtimeExe);

            string runtimeDir = Path.GetDirectoryName(runtimeExe) ?? _binDir;
            bool isClancy = LauncherService.IsClancyRuntimePath(runtimeExe);
            bool isExternal = !string.Equals(runtimeDir.TrimEnd('\\'), _binDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            bool menyooOn = IsMenyooActive();

            try
            {
                ConfigureMenyooProxyState(runtimeDir, menyooOn);
                if (menyooOn && isExternal) AppendLog("[Menyoo v4.1.2] dxgi.dll + menyooStuff + MarketEmpireSensor sincronizados em: " + runtimeDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Aviso ao configurar Menyoo: " + ex.Message, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            try
            {
                SyncViceHookAndMods(runtimeDir, isLarp, isClancy);
            }
            catch (Exception ex)
            {
                AppendLog("[Aviso Mods] " + ex.Message);
            }

            string logsDir = Path.Combine(_rootDir, "logs");
            Directory.CreateDirectory(logsDir);
            string mode = _cmbConsole.SelectedIndex == 1 ? "series-x" : "series-s";
            _currentLogPath = Path.Combine(logsDir, string.Format("instant-{0}-{1:yyyyMMdd-HHmmss}.log", mode, DateTime.Now));

            _txtLog.Clear();
            string modLabel = _cmbModMenu.SelectedItem != null ? _cmbModMenu.SelectedItem.ToString() : "Menyoo";
            AppendLog(string.Format("Iniciando: {0} ({1}) | Mod Menu: {2}", Path.GetFileName(runtimeExe), mode, modLabel));
            AppendLog("Log completo: " + _currentLogPath);

            try
            {
                _logWriter = new StreamWriter(_currentLogPath, false, Encoding.UTF8) { AutoFlush = true };

                string cliArgs = isClancy
                    ? string.Format("run \"{0}\" --execute --console {1}", gameExe, mode)
                    : string.Format("run \"{0}\" --console {1} --execute", gameExe, mode);
                if (!isClancy && isLarp && _chkSkipIntro.Checked)
                {
                    cliArgs += " -- -skipToIIS";
                }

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

                string cacheFolderName = LauncherService.ResolveRuntimeCacheFolderName(runtimeExe);
                string cacheDir = Path.Combine(_rootDir, cacheFolderName);
                Directory.CreateDirectory(cacheDir);
                bool isVodka = string.Equals(cacheFolderName, "cache_vodka", StringComparison.OrdinalIgnoreCase);
                bool isLarpAmd = string.Equals(cacheFolderName, "cache_larp_amd", StringComparison.OrdinalIgnoreCase);
                bool isBogdy = string.Equals(cacheFolderName, "cache_bogdy", StringComparison.OrdinalIgnoreCase);
                bool isKelvaroq = string.Equals(cacheFolderName, "cache_kelvaroq", StringComparison.OrdinalIgnoreCase);
                AppendLog(string.Format("[Cache] Diretório isolado ativo para {0}: {1}", Path.GetFileName(runtimeExe), cacheDir));
                string dataDir = Path.Combine(_rootDir, "data");
                string rtFsrDir = Path.Combine(runtimeDir, "fsr");
                string rtDlssDir = Path.Combine(runtimeDir, "dlss");
                string fsrDir = Directory.Exists(rtFsrDir) ? rtFsrDir : Path.Combine(_binDir, "fsr");
                string dlssDir = Directory.Exists(rtDlssDir) ? rtDlssDir : Path.Combine(_binDir, "dlss");
                string workers = _cmbWorkers.SelectedIndex == 1 ? "4" : (_cmbWorkers.SelectedIndex == 2 ? "6" : "2");
                string psoBudget = _cmbPsoBudget.SelectedIndex == 1 ? "16" : (_cmbPsoBudget.SelectedIndex == 2 ? "0" : "8");
                string vrs = _cmbVrs.SelectedIndex == 1 ? "1" : (_cmbVrs.SelectedIndex == 2 ? "2" : "0");
                string winMode = _cmbDisplay.SelectedIndex == 1 ? "borderless" : "windowed";
                string langCode = _cmbLanguage.SelectedIndex >= 0 ? LanguageItems[_cmbLanguage.SelectedIndex].Item2 : "pt-BR";
                string larpLang = langCode.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" :
                                  (langCode.StartsWith("es", StringComparison.OrdinalIgnoreCase) ? "es" :
                                  (langCode.StartsWith("fr", StringComparison.OrdinalIgnoreCase) ? "fr" :
                                  (langCode.StartsWith("tr", StringComparison.OrdinalIgnoreCase) ? "tr" :
                                  (langCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "pt-BR"))));

                // 1) Nextena v1.2.0 / VIctory on-demand async pipeline & fast streaming env vars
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
                psi.EnvironmentVariables["VICTORY_SKIP_INTRO"] = _chkSkipIntro.Checked ? "1" : "0";
                psi.EnvironmentVariables["VICTORY_VRS"] = vrs;
                psi.EnvironmentVariables["VICTORY_BVH_BUILDER"] = _chkRayTracing.Checked ? "1" : "0";
                psi.EnvironmentVariables["VICTORY_AMBIENT"] = "0.55";
                psi.EnvironmentVariables["VICTORY_AMBIENT_AIR"] = "0.75";
                psi.EnvironmentVariables["VICTORY_AMBIENT_FLOOR"] = "0.14";
                psi.EnvironmentVariables["VICTORY_FSR_PC"] = "1";
                if (_chkAmdWave32.Checked)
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

                // 2) Darner portable + on-demand env vars (isolated cache_darner)
                psi.EnvironmentVariables["DARNER_HOME"] = _rootDir;
                psi.EnvironmentVariables["DARNER_GAME_DIR"] = gameDir;
                psi.EnvironmentVariables["DARNER_CACHE_DIR"] = cacheDir;
                psi.EnvironmentVariables["DARNER_PIPELINE_CACHE_DIR"] = Path.Combine(cacheDir, "pipelines");
                psi.EnvironmentVariables["DARNER_DATA_DIR"] = dataDir;
                if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["DARNER_FSR_PATH"] = fsrDir;
                psi.EnvironmentVariables["DARNER_PIPELINE_WAIT_MS"] = psoBudget;
                psi.EnvironmentVariables["DARNER_PIPELINE_WORKERS"] = workers;

                // 3) LarpCity / larp-amd / VODKA env vars (isolated cache per emulator)
                psi.EnvironmentVariables["LARP_GAME_DIR"] = gameDir;
                psi.EnvironmentVariables["LARP_CACHE_DIR"] = cacheDir;
                psi.EnvironmentVariables["LARP_PIPELINE_CACHE_DIR"] = Path.Combine(cacheDir, "pipelines");
                psi.EnvironmentVariables["LARP_DATA_DIR"] = dataDir;
                if (Directory.Exists(fsrDir)) psi.EnvironmentVariables["LARP_FSR_PATH"] = fsrDir;
                if (Directory.Exists(dlssDir)) psi.EnvironmentVariables["LARP_DLSS_PATH"] = dlssDir;
                string rtShaderReplace = Path.Combine(runtimeDir, "shader-replace");
                if (Directory.Exists(rtShaderReplace)) psi.EnvironmentVariables["LARP_SHADER_REPLACE"] = rtShaderReplace;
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
                if (_chkAmdWave32.Checked)
                {
                    if (isLarpAmd && _hw.IsAmd && !_hw.IsAmdRdna4)
                    {
                        AppendLog("[larp-amd] Perfil RDNA 3 seguro: wave_lanes nativo mantido (Wave32 forçado desativado para evitar blocos pretos).");
                    }
                    else
                    {
                        psi.EnvironmentVariables["LARP_HOST_MAX_WAVE"] = "32";
                    }
                    // Deixar LARP_FSR_VERSION livre para LarpCity/VODKA escolher FSR 4.1.2 automaticamente (fallback FSR 3.1.6)
                }
                if (isVodka)
                {
                    psi.EnvironmentVariables["LARP_EVEN_PACING"] = "1";
                    psi.EnvironmentVariables["LARP_COPY_SLAB"] = "1";
                    try
                    {
                        var gfxMap = SettingsIniStore.Load(Path.Combine(dataDir, "7952987A", "settings.ini"));
                        string resIni;
                        if (gfxMap.TryGetValue("resolution", out resIni) && !string.IsNullOrWhiteSpace(resIni) && !string.Equals(resIni, "default", StringComparison.OrdinalIgnoreCase))
                            psi.EnvironmentVariables["LARP_RESOLUTION"] = resIni.Trim();
                    }
                    catch { }
                    AppendLog("[VODKA] Perfil otimizado ativo: cache_vodka isolado + preload completo + LARP_EVEN_PACING=1 + LARP_COPY_SLAB=1.");
                }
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
                        psi.EnvironmentVariables["BOGDY_VRAM_TARGET_PCT"] = "88";
                        if (_hw.CpuThreads <= 12) psi.EnvironmentVariables["BOGDY_SUBRENDER_WORKERS"] = "6";
                        if (_hw.VramGb >= 15.0) psi.EnvironmentVariables["BOGDY_KEPT_MIPS_MB"] = "2048";
                        else if (_hw.VramGb > 8.5) psi.EnvironmentVariables["BOGDY_KEPT_MIPS_MB"] = "1024";
                        if (_hw.VramGb > 8.5 && _hw.RamGb >= 15.5)
                        {
                            psi.EnvironmentVariables["BOGDY_KEEP_DRAWN_PIPELINES"] = "1";
                            psi.EnvironmentVariables["BOGDY_PRELOAD_NO_DEPTH"] = "all";
                        }
                    }
                    else if (_hw.IsNvidia)
                    {
                        psi.EnvironmentVariables["BOGDY_GPU_VENDOR"] = "NVIDIA";
                        psi.EnvironmentVariables["BOGDY_DLSS_PRESET"] = "K";
                    }
                    AppendLog("[VIctory-Bogdy] Perfil v2.5.0 aplicado (cache_bogdy isolado + BOGDY_*).");
                }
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
                    if (_hw.IsAmd) psi.EnvironmentVariables["KELVAROQ_INDIRECT_GUARD"] = "0";
                    else if (_hw.IsNvidia) psi.EnvironmentVariables["KELVAROQ_DLSS_PRESET"] = "K";
                    AppendLog("[Kelvaroq] Perfil v0.3.1-test.46 aplicado (cache_kelvaroq isolado + KELVAROQ_INDIRECT_GUARD=0 em AMD).");
                }
                if (isClancy)
                {
                    int modIdx = _cmbModMenu != null ? _cmbModMenu.SelectedIndex : MOD_MENYOO_ONLY;
                    bool clancyViseOn = modIdx == MOD_VISE_ONLY || modIdx == MOD_MENYOO_PLUS_VISE_SCRIPTS;
                    psi.EnvironmentVariables["CLANCY_DATA_DIR"] = dataDir;
                    psi.EnvironmentVariables["CLANCY_CACHE_DIR"] = cacheDir;
                    psi.EnvironmentVariables["CLANCY_VISE"] = clancyViseOn ? "1" : "0";
                    if (modIdx == MOD_NONE) psi.EnvironmentVariables["CLANCY_NO_MODS"] = "1";
                    AppendLog("[Clancy v2.0.1] Perfil ativo (CLANCY_DATA_DIR compartilhado + cache_clancy isolado + CLANCY_VISE=" + (clancyViseOn ? "1" : "0") + ").");
                }

                // 4) Menyoo DX12 v3.4.5 Overlay
                psi.EnvironmentVariables["MENYOO_DX12"] = menyooOn ? "1" : "0";
                psi.EnvironmentVariables["MENYOO_DX12_LIVE_HOOKS"] = menyooOn ? "1" : "0";
                psi.EnvironmentVariables["MENYOO_DX12_DIR"] = Path.Combine(runtimeDir, "menyooStuff");

                _gameProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _gameProcess.OutputDataReceived += (s, ev) => HandleLogLine(ev.Data);
                _gameProcess.ErrorDataReceived += (s, ev) => HandleLogLine(ev.Data);
                _gameProcess.Exited += OnGameExited;

                _gameProcess.Start();
                _gameProcess.BeginOutputReadLine();
                _gameProcess.BeginErrorReadLine();
                SetRunningState(true);
            }
            catch (Exception ex)
            {
                CloseLogWriter();
                SetRunningState(false);
                MessageBox.Show("Erro ao iniciar: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void HandleLogLine(string line)
        {
            if (line == null) return;
            string clean = Regex.Replace(line, @"\x1B\[[0-9;]*m", "");
            lock (_logLock)
            {
                try { if (_logWriter != null) _logWriter.WriteLine(clean); } catch { }
            }
            if (clean.Contains("build ") || clean.Contains("FSR:") || clean.Contains("DLSS") ||
                clean.Contains("wave lanes") || clean.Contains("ERROR") || clean.Contains("fps,") ||
                clean.Contains("pipelines:") || clean.Contains("AMD GPU") || clean.Contains("ViceHook") ||
                clean.Contains("Menyoo"))
            {
                AppendLog(clean);
            }
        }

        private void OnGameExited(object sender, EventArgs e)
        {
            int exitCode = 0;
            try { exitCode = _gameProcess.ExitCode; } catch { }
            CloseLogWriter();
            BeginInvoke((Action)(() =>
            {
                SetRunningState(false);
                AppendLog(string.Format("[Launcher] Jogo encerrado (codigo {0}).", exitCode));
                if (exitCode == -2005270523)
                {
                    if (_hw.IsNvidia)
                    {
                        var ans = MessageBox.Show(
                            "O jogo encerrou com erro de GPU (-2005270523).\n\nEm placas NVIDIA, isso quase sempre e resolvido aplicando o Perfil NVIDIA (Shader Heap).\nDeseja aplicar agora?",
                            "Aviso NVIDIA", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                        if (ans == DialogResult.Yes) OnApplyNvidiaProfileClick(this, EventArgs.Empty);
                    }
                    else if (_hw.TdrDelay < 10)
                    {
                        var ans = MessageBox.Show(
                            "O jogo encerrou com erro de timeout de GPU (-2005270523).\nDeseja aumentar o TDR do Windows para 15s agora?",
                            "Aviso TDR", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                        if (ans == DialogResult.Yes) OnFixTdrClick(this, EventArgs.Empty);
                    }
                }
            }));
        }

        private void CloseLogWriter()
        {
            lock (_logLock)
            {
                try { if (_logWriter != null) { _logWriter.Flush(); _logWriter.Dispose(); _logWriter = null; } } catch { }
            }
        }

        private void SetRunningState(bool running)
        {
            _btnPlay.Enabled = !running;
            _btnPlay.Text = running ? "●   EM EXECUCAO..." : "▶  INICIAR JOGO";
            _btnPlay.BackColor = running ? Color.FromArgb(46, 130, 88) : AccentPink;
            _btnBrowse.Enabled = !running;
            _btnImportSave.Enabled = !running;
            _btnClearCache.Enabled = !running;
            _cmbRuntime.Enabled = !running;
            _btnAutoConfig.Enabled = !running;
        }

        private void AppendLog(string msg)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => AppendLog(msg))); } catch { }
                return;
            }
            if (_txtLog.TextLength > 12000) _txtLog.Text = _txtLog.Text.Substring(_txtLog.TextLength - 6000);
            _txtLog.AppendText((_txtLog.TextLength > 0 ? Environment.NewLine : "") + msg);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveSettings();
            CloseLogWriter();
            base.OnFormClosing(e);
        }
    }
}
