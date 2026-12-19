using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MenyooInstantLauncher
{
    internal sealed class WebViewHostForm : Form
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly LauncherService _svc;
        private readonly string _uiFolder;
        private readonly string _captureDir;
        private WebView2 _webView;
        private BridgeRouter _router;
        private Label _lblLoading;

        public bool FallbackToLegacyRequested { get; private set; }
        public string FallbackReason { get; private set; }

        public WebViewHostForm(LauncherService svc, string uiFolder, string captureDir)
        {
            _svc = svc;
            _uiFolder = uiFolder;
            _captureDir = captureDir;

            Text = "Menyoo Instant Launcher v" + Program.AppVersion + " — Vice Neon 2.0";
            BackColor = Color.FromArgb(8, 11, 20);
            ForeColor = Color.FromArgb(245, 245, 250);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            RestoreWindowBounds();

            _lblLoading = new Label
            {
                Text = "Carregando interface Vice Neon 2.0 (WebView2)...",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 217, 245),
                BackColor = Color.FromArgb(8, 11, 20)
            };
            Controls.Add(_lblLoading);

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(8, 11, 20),
                Visible = false
            };
            Controls.Add(_webView);

            _router = new BridgeRouter(
                _svc,
                this,
                PostJsonToWebView,
                RequestLegacyFallback,
                () => { try { BeginInvoke((Action)(() => Close())); } catch { } });

            _svc.LogEmitted += line => _router.PushEvent("play.log", new Dictionary<string, object> { { "line", line } });
            _svc.GameExited += (code, hint) => _router.PushEvent("play.exited", new Dictionary<string, object> { { "exitCode", code }, { "dxgiHint", hint } });
            _svc.UiSuspendChanged += susp =>
            {
                _router.PushEvent("ui.suspend", new Dictionary<string, object> { { "suspended", susp } });
                SetWebViewMemoryTarget(susp);
            };
            _svc.UpdateProgress += (pct, txt) => _router.PushEvent("update.progress", new Dictionary<string, object> { { "pct", pct }, { "text", txt } });

            HandleCreated += (s, e) => EnableDarkTitlebar();
            Shown += async (s, e) => await InitializeWebViewAsync();
        }

        private void EnableDarkTitlebar()
        {
            try
            {
                int useDark = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
            }
            catch { }
        }

        private void RestoreWindowBounds()
        {
            var prefs = _svc.GetUiPrefs();
            float dpiScale = 1.0f;
            try
            {
                using (var g = CreateGraphics())
                {
                    if (g.DpiX > 96f) dpiScale = Math.Min(2.5f, g.DpiX / 96f);
                }
            }
            catch { }

            Screen targetScr = null;
            try { targetScr = Screen.FromPoint(Cursor.Position); } catch { }
            if (targetScr == null) targetScr = Screen.PrimaryScreen;
            Rectangle wa = targetScr != null ? targetScr.WorkingArea : new Rectangle(0, 0, 1280, 720);

            int minW = Math.Min((int)(720 * dpiScale), Math.Max(600, wa.Width - 40));
            int minH = Math.Min((int)(520 * dpiScale), Math.Max(440, wa.Height - 40));
            MinimumSize = new Size(minW, minH);

            int defW = Math.Min((int)(1220 * dpiScale), Math.Max(minW, wa.Width - 48));
            int defH = Math.Min((int)(780 * dpiScale), Math.Max(minH, wa.Height - 48));

            int w = LauncherService.GetInt(prefs, "windowWidth", defW);
            int h = LauncherService.GetInt(prefs, "windowHeight", defH);
            if (w < minW) w = defW;
            if (h < minH) h = defH;
            if (wa.Width > 0 && w > wa.Width) w = Math.Max(minW, wa.Width - 24);
            if (wa.Height > 0 && h > wa.Height) h = Math.Max(minH, wa.Height - 24);
            Size = new Size(w, h);

            if (LauncherService.GetBool(prefs, "windowMaximized", false))
            {
                WindowState = FormWindowState.Maximized;
            }
            else if (prefs.ContainsKey("windowX") && prefs.ContainsKey("windowY"))
            {
                int x = LauncherService.GetInt(prefs, "windowX", -99999);
                int y = LauncherService.GetInt(prefs, "windowY", -99999);
                var pt = new Point(x, y);
                foreach (Screen sc in Screen.AllScreens)
                {
                    if (sc.WorkingArea.Contains(pt))
                    {
                        StartPosition = FormStartPosition.Manual;
                        Location = pt;
                        break;
                    }
                }
            }
        }

        private void SaveWindowBounds()
        {
            try
            {
                var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                var patch = new Dictionary<string, object>
                {
                    { "windowWidth", Math.Max(MinimumSize.Width, bounds.Width) },
                    { "windowHeight", Math.Max(MinimumSize.Height, bounds.Height) },
                    { "windowX", bounds.X },
                    { "windowY", bounds.Y },
                    { "windowMaximized", WindowState == FormWindowState.Maximized }
                };
                _svc.SaveUiPrefs(patch);
            }
            catch { }
        }

        private string DetectBrowserRuntimeFolder()
        {
            string fixedDir = Path.Combine(_svc.RootDir, "bin", "webview2-fixed");
            if (Directory.Exists(fixedDir) && File.Exists(Path.Combine(fixedDir, "msedgewebview2.exe")))
                return fixedDir;
            return null; // Use Windows Evergreen Runtime
        }

        private async Task InitializeWebViewAsync()
        {
            try
            {
                string fixedDir = DetectBrowserRuntimeFolder();
                string ver = null;
                try { ver = CoreWebView2Environment.GetAvailableBrowserVersionString(fixedDir); } catch { }
                if (string.IsNullOrEmpty(ver))
                {
                    FallbackReason = "Microsoft Edge WebView2 Runtime não está instalado neste PC.";
                    FallbackToLegacyRequested = true;
                    Close();
                    return;
                }

                if (!Directory.Exists(_uiFolder) || !File.Exists(Path.Combine(_uiFolder, "index.html")))
                {
                    FallbackReason = "Arquivos da interface WebView2 não encontrados em " + _uiFolder;
                    FallbackToLegacyRequested = true;
                    Close();
                    return;
                }

                string userData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MenyooInstantLauncher", "WebView2");
                Directory.CreateDirectory(userData);

                var opts = new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection");
                var envTask = CoreWebView2Environment.CreateAsync(fixedDir, userData, opts);
                if (await Task.WhenAny(envTask, Task.Delay(15000)) != envTask)
                    throw new TimeoutException("Tempo esgotado (15s) ao iniciar o ambiente WebView2.");
                var env = await envTask;
                var initTask = _webView.EnsureCoreWebView2Async(env);
                if (await Task.WhenAny(initTask, Task.Delay(15000)) != initTask)
                    throw new TimeoutException("Tempo esgotado (15s) ao carregar CoreWebView2.");
                await initTask;

                var core = _webView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;

                core.SetVirtualHostNameToFolderMapping("app.vice.local", _uiFolder, CoreWebView2HostResourceAccessKind.DenyCors);

                // Strictly block any navigation outside trusted virtual host
                core.NavigationStarting += (s, ev) =>
                {
                    if (!BridgeRouter.IsTrustedOrigin(ev.Uri))
                    {
                        ev.Cancel = true;
                    }
                };
                core.NewWindowRequested += (s, ev) => { ev.Handled = true; };

                core.WebMessageReceived += (s, ev) =>
                {
                    string raw = "";
                    try { raw = ev.TryGetWebMessageAsString(); } catch { return; }
                    _router.Dispatch(ev.Source, raw);
                };

                core.NavigationCompleted += async (s, ev) =>
                {
                    _webView.Visible = true;
                    _lblLoading.Visible = false;
                    if (!string.IsNullOrEmpty(_captureDir) && ev.IsSuccess)
                    {
                        await CaptureAutomatedScreenshotsAsync(_captureDir);
                    }
                };

                core.Navigate("https://app.vice.local/index.html");
            }
            catch (Exception ex)
            {
                FallbackReason = "Falha ao inicializar WebView2: " + ex.Message;
                FallbackToLegacyRequested = true;
                Close();
            }
        }

        private async Task CaptureAutomatedScreenshotsAsync(string outDir)
        {
            try
            {
                Directory.CreateDirectory(outDir);
                for (int w = 0; w < 40; w++)
                {
                    string ready = await _webView.CoreWebView2.ExecuteScriptAsync("String(window.__viceBootstrapped === true)");
                    if (ready != null && ready.Contains("true")) break;
                    await Task.Delay(150);
                }
                await Task.Delay(500);

                string[] pages = { "inicio", "emulador", "graficos", "mods", "saves", "updates" };
                for (int i = 0; i < pages.Length; i++)
                {
                    string p = pages[i];
                    await _webView.CoreWebView2.ExecuteScriptAsync("window.__viceUi && window.__viceUi.setPage('" + p + "');");
                    await Task.Delay(p == "saves" ? 1200 : 450);
                    string file = Path.Combine(outDir, string.Format("{0:00}-{1}.png", i + 1, p));
                    using (var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                    }
                    if (p == "mods")
                    {
                        await _webView.CoreWebView2.ExecuteScriptAsync("var c=document.getElementById('jerseyPreviewCanvas'); if(c) c.scrollIntoView({block:'start'});");
                        await Task.Delay(350);
                        using (var fs2 = new FileStream(Path.Combine(outDir, "04b-mods-studio.png"), FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs2);
                        }
                    }
                }

                // Appearance drawer screenshot
                await _webView.CoreWebView2.ExecuteScriptAsync("window.__viceUi && window.__viceUi.setPage('inicio'); window.__viceUi && window.__viceUi.openAppearance();");
                await Task.Delay(450);
                using (var fs = new FileStream(Path.Combine(outDir, "07-aparencia.png"), FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                }

                // Compact responsive 900x620 test screenshot
                await _webView.CoreWebView2.ExecuteScriptAsync("window.__viceUi && window.__viceUi.closeAppearance();");
                WindowState = FormWindowState.Normal;
                Size = new Size(900, 620);
                await Task.Delay(500);
                using (var fs = new FileStream(Path.Combine(outDir, "08-compacto-900x620.png"), FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                }
            }
            catch { }
            finally
            {
                Close();
            }
        }

        private void SetWebViewMemoryTarget(bool lowMemory)
        {
            if (IsDisposed || !IsHandleCreated || _webView == null) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    try
                    {
                        if (!IsDisposed && _webView != null && _webView.CoreWebView2 != null)
                        {
                            _webView.CoreWebView2.MemoryUsageTargetLevel = lowMemory
                                ? CoreWebView2MemoryUsageTargetLevel.Low
                                : CoreWebView2MemoryUsageTargetLevel.Normal;
                        }
                    }
                    catch { }
                }));
            }
            catch { }
        }

        private void PostJsonToWebView(string json)
        {
            if (IsDisposed || !IsHandleCreated || _webView == null) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (!IsDisposed && _webView != null && _webView.CoreWebView2 != null)
                    {
                        _webView.CoreWebView2.PostWebMessageAsString(json);
                    }
                }));
            }
            catch { }
        }

        private void RequestLegacyFallback()
        {
            try
            {
                BeginInvoke((Action)(() =>
                {
                    FallbackReason = "Troca manual para UI clássica WinForms.";
                    FallbackToLegacyRequested = true;
                    Close();
                }));
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (string.IsNullOrEmpty(_captureDir)) SaveWindowBounds();
            _svc.Shutdown();
            base.OnFormClosing(e);
        }
    }
}
