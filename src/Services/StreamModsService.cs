using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MenyooInstantLauncher
{
    internal sealed class StreamModsService
    {
        private static readonly HashSet<string> Rage9StreamExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".ztd", ".zdr", ".zft", ".zcd", ".zdd", ".zbn", ".zmap", ".ztyp", ".zmt", ".ttpf"
        };

        private readonly string _rootDir;
        private readonly string _binDir;
        private readonly string _streamActiveDir;
        private readonly string _streamDisabledDir;
        private readonly string _ttpfExe;

        public StreamModsService(string rootDir)
        {
            _rootDir = (rootDir ?? AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
            _binDir = Path.Combine(_rootDir, "bin");
            _streamActiveDir = Path.Combine(_rootDir, "mods", "stream");
            _streamDisabledDir = Path.Combine(_rootDir, "mods", "stream_disabled");
            _ttpfExe = FindTtpfStudioExe(_rootDir);
            Directory.CreateDirectory(_streamActiveDir);
            Directory.CreateDirectory(_streamDisabledDir);
        }

        private static string FindTtpfStudioExe(string rootDir)
        {
            string[] candidates =
            {
                Path.Combine(rootDir, "tools", "TTPF-Studio", "TTPF Studio.exe"),
                Path.Combine(rootDir, "tools", "TTPF-Studio", "TTPF-Studio", "TTPF Studio.exe"),
                Path.Combine(rootDir, "tools", "TTPF-Studio", "ttpf-studio.exe")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            string baseDir = Path.Combine(rootDir, "tools", "TTPF-Studio");
            if (Directory.Exists(baseDir))
            {
                try
                {
                    foreach (string f in Directory.GetFiles(baseDir, "*TTPF*.exe", SearchOption.AllDirectories))
                        return f;
                }
                catch { }
            }
            return candidates[0];
        }

        public string StreamActiveDir { get { return _streamActiveDir; } }
        public bool HasTtpfStudio { get { return File.Exists(_ttpfExe); } }
        public string TtpfStudioPath { get { return _ttpfExe; } }

        public Dictionary<string, object> GetOverview()
        {
            var packs = new List<Dictionary<string, object>>();
            ScanPackRoot(_streamActiveDir, true, packs);
            ScanPackRoot(_streamDisabledDir, false, packs);
            packs.Sort((a, b) =>
            {
                bool ea = LauncherService.GetBool(a, "enabled", false);
                bool eb = LauncherService.GetBool(b, "enabled", false);
                if (ea != eb) return eb.CompareTo(ea);
                return string.Compare(LauncherService.GetStr(a, "name", ""), LauncherService.GetStr(b, "name", ""), StringComparison.OrdinalIgnoreCase);
            });

            return new Dictionary<string, object>
            {
                { "activeDir", _streamActiveDir },
                { "hasTtpfStudio", HasTtpfStudio },
                { "ttpfStudioPath", _ttpfExe },
                { "packs", packs }
            };
        }

        private void ScanPackRoot(string baseDir, bool enabled, List<Dictionary<string, object>> output)
        {
            if (!Directory.Exists(baseDir)) return;
            try
            {
                foreach (string dir in Directory.GetDirectories(baseDir))
                {
                    if (LauncherService.IsReparsePoint(dir)) continue;
                    string slug = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(slug) || slug.StartsWith(".")) continue;

                    int streamFiles = 0;
                    int validRageHeader = 0;
                    int pngCount = 0;
                    int ddsCount = 0;
                    long totalBytes = 0;
                    string previewDataUri = "";

                    foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        var fi = new FileInfo(f);
                        totalBytes += fi.Length;
                        string ext = fi.Extension.ToLowerInvariant();
                        if (Rage9StreamExts.Contains(ext))
                        {
                            streamFiles++;
                            if (HasValidRage9Header(f)) validRageHeader++;
                        }
                        else if (ext == ".png") pngCount++;
                        else if (ext == ".dds") ddsCount++;
                    }

                    string prevFile = Path.Combine(dir, "jersey_preview.png");
                    if (!File.Exists(prevFile)) prevFile = Path.Combine(dir, "jersey_1024.png");
                    if (File.Exists(prevFile))
                    {
                        try
                        {
                            byte[] pb = File.ReadAllBytes(prevFile);
                            if (pb.Length <= 512 * 1024)
                                previewDataUri = "data:image/png;base64," + Convert.ToBase64String(pb);
                        }
                        catch { }
                    }

                    string displayName = slug;
                    string clubLabel = "";
                    string targetChar = "";
                    string manifestPath = Path.Combine(dir, "manifest.json");
                    if (File.Exists(manifestPath))
                    {
                        try
                        {
                            var ser = new JavaScriptSerializer();
                            var mf = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifestPath, Encoding.UTF8));
                            if (mf != null)
                            {
                                displayName = LauncherService.GetStr(mf, "displayName", slug);
                                clubLabel = LauncherService.GetStr(mf, "club", "");
                                targetChar = LauncherService.GetStr(mf, "character", "");
                            }
                        }
                        catch { }
                    }

                    output.Add(new Dictionary<string, object>
                    {
                        { "slug", slug },
                        { "name", displayName },
                        { "club", clubLabel },
                        { "character", targetChar },
                        { "enabled", enabled },
                        { "path", dir },
                        { "streamFiles", streamFiles },
                        { "validRageHeader", validRageHeader },
                        { "pngCount", pngCount },
                        { "ddsCount", ddsCount },
                        { "sizeBytes", totalBytes },
                        { "readyForVfs", streamFiles > 0 },
                        { "previewDataUri", previewDataUri }
                    });
                }
            }
            catch { }
        }

        private static bool HasValidRage9Header(string filePath)
        {
            try
            {
                byte[] hdr = new byte[4];
                using (var fs = File.OpenRead(filePath))
                {
                    if (fs.Read(hdr, 0, 4) < 4) return false;
                }
                // RSC8 (0x38435352) or RDS5 (0x35534452)
                bool isRsc8 = hdr[0] == 'R' && hdr[1] == 'S' && hdr[2] == 'C' && hdr[3] == '8';
                bool isRds5 = hdr[0] == 'R' && hdr[1] == 'D' && hdr[2] == 'S' && hdr[3] == '5';
                return isRsc8 || isRds5;
            }
            catch { return false; }
        }

        public static string SanitizeSlug(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            s = Regex.Replace(s, @"[^a-z0-9_\-]+", "_").Trim('_', '-');
            if (s.Length > 48) s = s.Substring(0, 48);
            return string.IsNullOrEmpty(s) ? ("pack_" + DateTime.Now.ToString("HHmmss")) : s;
        }

        private void ValidatePackSlug(string slug)
        {
            if (string.IsNullOrEmpty(slug) || slug.Contains("..") || slug.Contains("\\") || slug.Contains("/") || !Regex.IsMatch(slug, @"^[a-zA-Z0-9_\-]+$"))
                throw new UnauthorizedAccessException("Identificador de pack inválido.");
        }

        public Dictionary<string, object> TogglePack(string slug, bool enable)
        {
            ValidatePackSlug(slug);
            string src = Path.Combine(enable ? _streamDisabledDir : _streamActiveDir, slug);
            string dst = Path.Combine(enable ? _streamActiveDir : _streamDisabledDir, slug);
            if (!Directory.Exists(src)) throw new DirectoryNotFoundException("Pack não encontrado: " + slug);
            if (LauncherService.ContainsReparsePoint(src)) throw new UnauthorizedAccessException("Operação bloqueada: link simbólico detectado.");
            if (Directory.Exists(dst)) Directory.Delete(dst, true);
            Directory.Move(src, dst);
            return GetOverview();
        }

        public Dictionary<string, object> DeletePack(string slug, bool enabled)
        {
            ValidatePackSlug(slug);
            string baseDir = Path.GetFullPath(enabled ? _streamActiveDir : _streamDisabledDir).TrimEnd('\\') + "\\";
            string target = Path.GetFullPath(Path.Combine(baseDir, slug)).TrimEnd('\\');
            if (!target.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Caminho fora de mods/stream/.");
            if (!Directory.Exists(target)) throw new DirectoryNotFoundException("Pack não encontrado.");
            if (LauncherService.ContainsReparsePoint(target))
                throw new UnauthorizedAccessException("Exclusão bloqueada: junction ou symlink detectado.");
            Directory.Delete(target, true);
            return GetOverview();
        }

        public void OpenPackFolder(string slug, bool enabled)
        {
            string dir = _streamActiveDir;
            if (!string.IsNullOrEmpty(slug))
            {
                ValidatePackSlug(slug);
                string cand = Path.Combine(enabled ? _streamActiveDir : _streamDisabledDir, slug);
                if (Directory.Exists(cand)) dir = cand;
            }
            Directory.CreateDirectory(dir);
            Process.Start("explorer.exe", dir);
        }

        public void LaunchTtpfStudio()
        {
            if (!HasTtpfStudio)
                throw new FileNotFoundException("TTPF Studio não encontrado em tools\\TTPF-Studio.");
            Process.Start(new ProcessStartInfo(_ttpfExe)
            {
                WorkingDirectory = Path.GetDirectoryName(_ttpfExe),
                UseShellExecute = true
            });
        }

        public Dictionary<string, object> ImportStreamFiles(string packName, string[] filePaths)
        {
            if (filePaths == null || filePaths.Length == 0)
                throw new ArgumentException("Nenhum arquivo selecionado.");

            string slug = SanitizeSlug(packName);
            string dstDir = Path.Combine(_streamActiveDir, slug);
            Directory.CreateDirectory(dstDir);

            int copied = 0;
            foreach (string src in filePaths)
            {
                if (string.IsNullOrEmpty(src) || !File.Exists(src)) continue;
                string fn = Path.GetFileName(src);
                string ext = Path.GetExtension(fn).ToLowerInvariant();
                if (!Rage9StreamExts.Contains(ext) && ext != ".png" && ext != ".dds") continue;
                string dst = Path.Combine(dstDir, fn);
                if (dst.Length > 245) continue; // VISE VFS 250-byte path limit
                File.Copy(src, dst, true);
                copied++;
            }

            if (copied == 0)
                throw new InvalidOperationException("Nenhum arquivo RAGE9 (.ztd/.zdr/.zft/.ttpf) ou textura (.png/.dds) válido encontrado.");

            return new Dictionary<string, object>
            {
                { "slug", slug },
                { "copied", copied },
                { "overview", GetOverview() }
            };
        }

        /* =====================================================================
           FOOTBALL JERSEY TEXTURE STUDIO (1024x1024 PNG + DDS DX10 + Preview)
           Grêmio & Brazilian/World Club presets + Custom Club Designer
           ===================================================================== */
        public Dictionary<string, object> CreateFootballJerseyPack(Dictionary<string, object> opts)
        {
            string clubId = LauncherService.GetStr(opts, "clubId", "gremio-tricolor");
            string clubName = LauncherService.GetStr(opts, "clubName", "Gremio Tricolor");
            string pattern = LauncherService.GetStr(opts, "pattern", "stripes_v");
            string c1Hex = LauncherService.GetStr(opts, "colorPrimary", "#0D80BF");
            string c2Hex = LauncherService.GetStr(opts, "colorSecondary", "#10141A");
            string c3Hex = LauncherService.GetStr(opts, "colorTrim", "#F5F7FA");
            string playerName = LauncherService.GetStr(opts, "playerName", "JASON").Trim().ToUpperInvariant();
            string numberStr = LauncherService.GetStr(opts, "playerNumber", "10").Trim();
            string badgeText = LauncherService.GetStr(opts, "badgeText", "GFPA").Trim().ToUpperInvariant();
            string character = LauncherService.GetStr(opts, "character", "Jason");
            string sponsorText = LauncherService.GetStr(opts, "sponsorText", "LEONIDA FC").Trim().ToUpperInvariant();
            int size = LauncherService.GetInt(opts, "resolution", 1024);
            if (size != 1024 && size != 2048) size = 1024;
            if (playerName.Length > 14) playerName = playerName.Substring(0, 14);
            if (numberStr.Length > 2) numberStr = numberStr.Substring(0, 2);
            if (badgeText.Length > 5) badgeText = badgeText.Substring(0, 5);
            if (sponsorText.Length > 18) sponsorText = sponsorText.Substring(0, 18);

            Color c1 = ParseHexColor(c1Hex, Color.FromArgb(13, 128, 191));
            Color c2 = ParseHexColor(c2Hex, Color.FromArgb(16, 20, 26));
            Color c3 = ParseHexColor(c3Hex, Color.FromArgb(245, 247, 250));

            string slug = SanitizeSlug(clubId + "_" + character + "_" + (string.IsNullOrEmpty(numberStr) ? "10" : numberStr));
            string packDir = Path.Combine(_streamActiveDir, slug);
            Directory.CreateDirectory(packDir);

            string texPngPath = Path.Combine(packDir, "jersey_" + size + ".png");
            string texDdsPath = Path.Combine(packDir, "jersey_" + size + ".dds");
            string prevPngPath = Path.Combine(packDir, "jersey_preview.png");

            using (var bmp = RenderJerseyTexture(size, pattern, c1, c2, c3, playerName, numberStr, badgeText, sponsorText))
            {
                bmp.Save(texPngPath, ImageFormat.Png);
                WriteDdsBgra8(bmp, texDdsPath);

                using (var thumb = new Bitmap(256, 256))
                using (var g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, 0, 0, 256, 256);
                    thumb.Save(prevPngPath, ImageFormat.Png);
                }
            }

            var manifest = new Dictionary<string, object>
            {
                { "schema", 1 },
                { "displayName", clubName + " #" + numberStr + " (" + character + ")" },
                { "club", clubName },
                { "clubId", clubId },
                { "character", character },
                { "pattern", pattern },
                { "colorPrimary", c1Hex },
                { "colorSecondary", c2Hex },
                { "colorTrim", c3Hex },
                { "playerName", playerName },
                { "playerNumber", numberStr },
                { "badgeText", badgeText },
                { "sponsorText", sponsorText },
                { "texturePng", Path.GetFileName(texPngPath) },
                { "textureDds", Path.GetFileName(texDdsPath) },
                { "createdAt", DateTime.Now.ToString("o") }
            };
            var ser = new JavaScriptSerializer();
            LauncherService.AtomicWriteText(Path.Combine(packDir, "manifest.json"), ser.Serialize(manifest));

            string guide =
                "Pack de Camisa gerado pelo Estúdio Vice Neon (" + clubName + " #" + numberStr + ")\r\n" +
                "Arquivos prontos:\r\n" +
                " - " + Path.GetFileName(texPngPath) + " (PNG " + size + "x" + size + " para substituir textura no TTPF Studio)\r\n" +
                " - " + Path.GetFileName(texDdsPath) + " (DDS BGRA8 para pipelines DDS/RAGE9)\r\n\r\n" +
                "Como aplicar no GTA VI (sem alterar os .rpf originais):\r\n" +
                "1. Clique em 'Abrir TTPF Studio' no launcher e abra a pasta do GTA VI.\r\n" +
                "2. Em Clothing -> escolha uma camiseta de " + character + " -> Replace Texture -> selecione " + Path.GetFileName(texPngPath) + ".\r\n" +
                "3. Salve/exporte o .ztd resultante dentro desta pasta (" + packDir + ").\r\n" +
                "4. No launcher, selecione 'Menyoo + VISE Scripts/VFS' e clique em JOGAR!\r\n";
            LauncherService.AtomicWriteText(Path.Combine(packDir, "COMO_USAR.txt"), guide);

            return new Dictionary<string, object>
            {
                { "slug", slug },
                { "packDir", packDir },
                { "pngPath", texPngPath },
                { "ddsPath", texDdsPath },
                { "overview", GetOverview() }
            };
        }

        private static Bitmap RenderJerseyTexture(int size, string pattern, Color c1, Color c2, Color c3, string playerName, string numberStr, string badgeText, string sponsorText)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            float sc = size / 1024f;
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(c1);

                // 1) Base pattern (Left half = Front UV 0..512, Right half = Back UV 512..1024, Bottom band = Sleeves/Collar)
                if (pattern == "stripes_v")
                {
                    // Classic Tricolor vertical stripes (Grêmio style: Celeste + Black + thin White pinstripes)
                    int stripeW = (int)(64 * sc);
                    int pinW = Math.Max(4, (int)(9 * sc));
                    for (int x = 0; x < size; x += stripeW * 2)
                    {
                        using (var br2 = new SolidBrush(c2))
                            g.FillRectangle(br2, x + stripeW, 0, stripeW, (int)(820 * sc));
                        using (var br3 = new SolidBrush(c3))
                        {
                            g.FillRectangle(br3, x + stripeW - pinW / 2, 0, pinW, (int)(820 * sc));
                            g.FillRectangle(br3, x + stripeW * 2 - pinW / 2, 0, pinW, (int)(820 * sc));
                        }
                    }
                }
                else if (pattern == "stripes_h")
                {
                    // Horizontal stripes (Flamengo / classic hooped style)
                    int stripeH = (int)(88 * sc);
                    for (int y = 0; y < (int)(820 * sc); y += stripeH * 2)
                    {
                        using (var br2 = new SolidBrush(c2))
                            g.FillRectangle(br2, 0, y + stripeH, size, stripeH);
                    }
                }
                else if (pattern == "chest_band")
                {
                    // Tricolor horizontal chest band (Grêmio Reserva / São Paulo style)
                    using (var br2 = new SolidBrush(c2))
                        g.FillRectangle(br2, 0, (int)(260 * sc), size, (int)(120 * sc));
                    using (var br3 = new SolidBrush(c3))
                        g.FillRectangle(br3, 0, (int)(380 * sc), size, (int)(32 * sc));
                    using (var br1 = new SolidBrush(c1))
                        g.FillRectangle(br1, 0, (int)(228 * sc), size, (int)(32 * sc));
                }
                else if (pattern == "sash")
                {
                    // Diagonal sash across front & back
                    using (var br2 = new SolidBrush(c2))
                    {
                        PointF[] frontSash = { new PointF(0, 80 * sc), new PointF(140 * sc, 0), new PointF(512 * sc, 640 * sc), new PointF(370 * sc, 780 * sc) };
                        PointF[] backSash = { new PointF(512 * sc, 80 * sc), new PointF(652 * sc, 0), new PointF(1024 * sc, 640 * sc), new PointF(882 * sc, 780 * sc) };
                        g.FillPolygon(br2, frontSash);
                        g.FillPolygon(br2, backSash);
                    }
                }

                // 2) Subtle fabric micro-weave overlay
                using (var weavePen = new Pen(Color.FromArgb(18, 255, 255, 255), Math.Max(1f, sc)))
                {
                    for (int y = 0; y < size; y += (int)(8 * sc))
                        g.DrawLine(weavePen, 0, y, size, y);
                }

                // 3) Sleeves & Collar zone (bottom 820..1024)
                using (var slvBr = new SolidBrush(c2))
                    g.FillRectangle(slvBr, 0, (int)(820 * sc), size, (int)(204 * sc));
                using (var cuffBr = new SolidBrush(c3))
                    g.FillRectangle(cuffBr, 0, (int)(820 * sc), size, (int)(22 * sc));
                using (var trimBr = new SolidBrush(c1))
                    g.FillRectangle(trimBr, 0, (int)(982 * sc), size, (int)(42 * sc));

                // 4) Collar arch on front & back top
                using (var colPen = new Pen(c3, 18 * sc))
                {
                    g.DrawArc(colPen, 166 * sc, -64 * sc, 180 * sc, 140 * sc, 0, 180);
                    g.DrawArc(colPen, 678 * sc, -64 * sc, 180 * sc, 110 * sc, 0, 180);
                }

                // 5) Club Crest on Front Left Chest (x=310, y=180)
                DrawClubCrest(g, 336 * sc, 210 * sc, 56 * sc, c1, c2, c3, badgeText);

                // 6) Sponsor banner on Front Chest (center x=256, y=380)
                if (!string.IsNullOrEmpty(sponsorText))
                {
                    using (var spBox = new SolidBrush(Color.FromArgb(155, 10, 14, 22)))
                        g.FillRectangle(spBox, 64 * sc, 348 * sc, 384 * sc, 78 * sc);
                    using (var spFont = new Font("Segoe UI", 34 * sc, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var wBr = new SolidBrush(Color.White))
                    {
                        g.DrawString(sponsorText, spFont, wBr, new RectangleF(64 * sc, 348 * sc, 384 * sc, 78 * sc), sf);
                    }
                }

                // 7) Back Player Name & Large Jersey Number (Right half x=512..1024)
                using (var backPanel = new SolidBrush(Color.FromArgb(170, c2)))
                    g.FillRectangle(backPanel, 572 * sc, 168 * sc, 392 * sc, 456 * sc);

                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (!string.IsNullOrEmpty(playerName))
                    {
                        using (var nameFont = new Font("Segoe UI", 48 * sc, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var shBr = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
                        using (var fgBr = new SolidBrush(Color.White))
                        {
                            g.DrawString(playerName, nameFont, shBr, new RectangleF(564 * sc + 3 * sc, 186 * sc + 3 * sc, 408 * sc, 74 * sc), sf);
                            g.DrawString(playerName, nameFont, fgBr, new RectangleF(564 * sc, 186 * sc, 408 * sc, 74 * sc), sf);
                        }
                    }

                    if (!string.IsNullOrEmpty(numberStr))
                    {
                        using (var numFont = new Font("Segoe UI", 240 * sc, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var shBr = new SolidBrush(Color.FromArgb(190, 0, 0, 0)))
                        using (var fgBr = new SolidBrush(Color.White))
                        {
                            g.DrawString(numberStr, numFont, shBr, new RectangleF(560 * sc + 5 * sc, 275 * sc + 5 * sc, 416 * sc, 310 * sc), sf);
                            g.DrawString(numberStr, numFont, fgBr, new RectangleF(560 * sc, 275 * sc, 416 * sc, 310 * sc), sf);
                        }
                    }
                }

                // 8) Subtle divider seam (Front | Back)
                using (var seam = new Pen(Color.FromArgb(70, 0, 0, 0), 2 * sc))
                    g.DrawLine(seam, 512 * sc, 0, 512 * sc, 820 * sc);
            }
            return bmp;
        }

        private static void DrawClubCrest(Graphics g, float cx, float cy, float r, Color c1, Color c2, Color c3, string badgeText)
        {
            PointF[] shield =
            {
                new PointF(cx - r * 0.85f, cy - r * 0.85f),
                new PointF(cx + r * 0.85f, cy - r * 0.85f),
                new PointF(cx + r * 0.85f, cy + r * 0.15f),
                new PointF(cx, cy + r * 1.05f),
                new PointF(cx - r * 0.85f, cy + r * 0.15f)
            };
            using (var bg = new SolidBrush(c1)) g.FillPolygon(bg, shield);
            using (var mid = new SolidBrush(c2))
                g.FillRectangle(mid, cx - r * 0.80f, cy - r * 0.22f, r * 1.60f, r * 0.44f);
            using (var pen = new Pen(c3, Math.Max(3f, r * 0.12f)))
                g.DrawPolygon(pen, shield);

            // 3 championship stars above crest
            using (var starBr = new SolidBrush(Color.FromArgb(255, 215, 64)))
            {
                float sy = cy - r * 1.12f;
                float sr = r * 0.12f;
                g.FillEllipse(starBr, cx - r * 0.36f - sr, sy - sr, sr * 2, sr * 2);
                g.FillEllipse(starBr, cx - sr, sy - sr * 1.4f, sr * 2, sr * 2);
                g.FillEllipse(starBr, cx + r * 0.36f - sr, sy - sr, sr * 2, sr * 2);
            }

            using (var f = new Font("Segoe UI", r * 0.36f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var w = new SolidBrush(Color.White))
            {
                g.DrawString(badgeText, f, w, new RectangleF(cx - r, cy - r * 0.28f, r * 2, r * 0.56f), sf);
            }
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            try
            {
                string h = (hex ?? "").Trim().TrimStart('#');
                if (h.Length == 6)
                {
                    int r = Convert.ToInt32(h.Substring(0, 2), 16);
                    int gg = Convert.ToInt32(h.Substring(2, 2), 16);
                    int b = Convert.ToInt32(h.Substring(4, 2), 16);
                    return Color.FromArgb(255, r, gg, b);
                }
            }
            catch { }
            return fallback;
        }

        /* Writes a valid uncompressed 32-bit BGRA8 DDS file (128-byte DDS_HEADER + raw pixels) */
        private static void WriteDdsBgra8(Bitmap bmp, string outPath)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            var rect = new Rectangle(0, 0, w, h);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[w * h * 4];
            try
            {
                for (int y = 0; y < h; y++)
                {
                    IntPtr row = new IntPtr(data.Scan0.ToInt64() + y * data.Stride);
                    Marshal.Copy(row, pixels, y * w * 4, w * 4);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(0x20534444u); // "DDS "
                bw.Write(124u);        // dwSize
                bw.Write(0x0002100Fu); // DDSD_CAPS | HEIGHT | WIDTH | PIXELFORMAT | PITCH | MIPMAPCOUNT
                bw.Write((uint)h);
                bw.Write((uint)w);
                bw.Write((uint)(w * 4)); // pitch
                bw.Write(0u);            // depth
                bw.Write(1u);            // mipMapCount
                for (int i = 0; i < 11; i++) bw.Write(0u); // reserved1

                // DDS_PIXELFORMAT (32 bytes)
                bw.Write(32u);           // dwSize
                bw.Write(0x00000041u);   // DDPF_RGB | DDPF_ALPHAPIXELS
                bw.Write(0u);            // dwFourCC
                bw.Write(32u);           // dwRGBBitCount
                bw.Write(0x00FF0000u);   // R mask
                bw.Write(0x0000FF00u);   // G mask
                bw.Write(0x000000FFu);   // B mask
                bw.Write(0xFF000000u);   // A mask

                bw.Write(0x00001000u);   // DDSCAPS_TEXTURE
                bw.Write(0u); bw.Write(0u); bw.Write(0u); bw.Write(0u);
                bw.Write(pixels);
            }
        }

        /* =====================================================================
           SYNC ACTIVE mods/stream/ PACKS + VISE VFS INTO TARGET EMULATOR DIR
           ===================================================================== */
        public Dictionary<string, object> SyncStreamModsToRuntimeDir(string runtimeDir)
        {
            if (string.IsNullOrEmpty(runtimeDir) || !Directory.Exists(runtimeDir))
                throw new DirectoryNotFoundException("Diretório do emulador não encontrado.");

            string viseSrc = Path.Combine(_binDir, "vise");
            if (Directory.Exists(viseSrc))
            {
                foreach (string f in new[] { "vise_core.dll", "xinput1_4.dll", "vise.ini" })
                {
                    string s = Path.Combine(viseSrc, f);
                    string d = Path.Combine(runtimeDir, f);
                    if (File.Exists(s) && !File.Exists(d))
                    {
                        try { File.Copy(s, d, false); } catch { }
                    }
                }
                string vfsSrc = Path.Combine(viseSrc, "plugins", "vise-vfs.asi");
                string plugDir = Path.Combine(runtimeDir, "plugins");
                Directory.CreateDirectory(plugDir);
                if (File.Exists(vfsSrc))
                {
                    try { File.Copy(vfsSrc, Path.Combine(plugDir, "vise-vfs.asi"), true); } catch { }
                }
            }

            string dstStreamRoot = Path.Combine(runtimeDir, "mods", "stream");
            Directory.CreateDirectory(dstStreamRoot);

            int syncedPacks = 0;
            int syncedAssets = 0;

            if (!string.Equals(Path.GetFullPath(_streamActiveDir).TrimEnd('\\'), Path.GetFullPath(dstStreamRoot).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                foreach (string packDir in Directory.GetDirectories(_streamActiveDir))
                {
                    if (LauncherService.IsReparsePoint(packDir)) continue;
                    string slug = Path.GetFileName(packDir);
                    string dstPack = Path.Combine(dstStreamRoot, slug);
                    int packCopied = 0;
                    foreach (string f in Directory.GetFiles(packDir, "*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (!Rage9StreamExts.Contains(ext)) continue;
                        string rel = f.Substring(packDir.Length).TrimStart('\\');
                        string dstFile = Path.Combine(dstPack, rel);
                        if (dstFile.Length > 245) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                        File.Copy(f, dstFile, true);
                        packCopied++;
                        syncedAssets++;
                    }
                    if (packCopied > 0) syncedPacks++;
                }
            }

            return new Dictionary<string, object>
            {
                { "runtimeDir", runtimeDir },
                { "syncedPacks", syncedPacks },
                { "syncedAssets", syncedAssets },
                { "message", string.Format("VISE VFS sincronizado em {0} ({1} pack(s), {2} arquivo(s) RAGE9).", runtimeDir, syncedPacks, syncedAssets) }
            };
        }
    }
}
