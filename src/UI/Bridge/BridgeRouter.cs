using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MenyooInstantLauncher
{
    internal sealed class BridgeRouter
    {
        public const string TrustedOriginPrefix = "https://app.vice.local/";
        private const int MaxMessageChars = 512 * 1024;

        private static readonly HashSet<string> AllowedTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "app.bootstrap",
            "hardware.detect",
            "config.load",
            "config.save",
            "config.auto",
            "game.pick",
            "runtime.pick",
            "graphics.load",
            "graphics.save",
            "graphics.openIni",
            "mods.load",
            "mods.save",
            "mods.installPandaMart",
            "mods.installViEmotes",
            "mods.toggleCommunity",
            "suite.launch",
            "saves.list",
            "saves.import",
            "saves.restore",
            "saves.backup",
            "saves.delete",
            "cache.inspect",
            "cache.clear",
            "maintenance.tdr",
            "maintenance.heapNv",
            "logs.open",
            "updates.check",
            "updates.download",
            "updates.openReleases",
            "radar.check",
            "play.start",
            "profiles.save",
            "profiles.apply",
            "profiles.rename",
            "profiles.delete",
            "ui.preferences.save",
            "ui.fallbackLegacy",
            "stream.list",
            "stream.toggle",
            "stream.delete",
            "stream.import",
            "stream.createJersey",
            "stream.openFolder",
            "stream.openTtpf",
            "stream.syncNow"
        };

        private readonly LauncherService _svc;
        private readonly Form _ownerForm;
        private readonly Action<string> _postJson;
        private readonly Action _requestFallbackLegacy;
        private readonly Action _requestAppExit;

        public BridgeRouter(LauncherService svc, Form ownerForm, Action<string> postJson, Action requestFallbackLegacy, Action requestAppExit)
        {
            _svc = svc;
            _ownerForm = ownerForm;
            _postJson = postJson;
            _requestFallbackLegacy = requestFallbackLegacy;
            _requestAppExit = requestAppExit;
        }

        public static bool IsTrustedOrigin(string sourceUri)
        {
            if (string.IsNullOrEmpty(sourceUri)) return false;
            return sourceUri.StartsWith(TrustedOriginPrefix, StringComparison.OrdinalIgnoreCase);
        }

        public void Dispatch(string sourceUri, string rawJson)
        {
            string id = "";
            string type = "";
            Dictionary<string, object> payload;
            string errCode, errMsg;

            if (!ValidateRequest(sourceUri, rawJson, out id, out type, out payload, out errCode, out errMsg))
            {
                SendResponse(id, type, false, null, errCode, errMsg);
                return;
            }

            // UI-thread operations (native dialogs, immediate state mutations)
            if (type == "game.pick" || type == "runtime.pick" || type == "saves.import" || type == "ui.fallbackLegacy" || type == "stream.import")
            {
                try
                {
                    object res = ExecuteUiThreadOperation(type, payload);
                    SendResponse(id, type, true, res, null, null);
                }
                catch (UnauthorizedAccessException ex)
                {
                    SendResponse(id, type, false, null, "UNAUTHORIZED", ex.Message);
                }
                catch (ArgumentException ex)
                {
                    SendResponse(id, type, false, null, "INVALID_ARGUMENT", ex.Message);
                }
                catch (Exception ex)
                {
                    SendResponse(id, type, false, null, "OP_FAILED", ex.Message);
                }
                return;
            }

            // Background operations (keeps WebView2 UI thread responsive)
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    object res = ExecuteBackgroundOperation(type, payload);
                    SendResponse(id, type, true, res, null, null);
                    if (type == "updates.download" && res is Dictionary<string, object> &&
                        LauncherService.GetBool((Dictionary<string, object>)res, "restarting", false))
                    {
                        Thread.Sleep(400);
                        if (_requestAppExit != null) _requestAppExit();
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    SendResponse(id, type, false, null, "UNAUTHORIZED", ex.Message);
                }
                catch (ArgumentException ex)
                {
                    SendResponse(id, type, false, null, "INVALID_ARGUMENT", ex.Message);
                }
                catch (Exception ex)
                {
                    SendResponse(id, type, false, null, "OP_FAILED", ex.Message);
                }
            });
        }

        /* Synchronous test entry point for automated security & contract verification */
        public string HandleSyncForTest(string sourceUri, string rawJson)
        {
            string id, type, errCode, errMsg;
            Dictionary<string, object> payload;
            if (!ValidateRequest(sourceUri, rawJson, out id, out type, out payload, out errCode, out errMsg))
            {
                return BuildResponseJson(id, type, false, null, errCode, errMsg);
            }
            try
            {
                object res = ExecuteBackgroundOperation(type, payload);
                return BuildResponseJson(id, type, true, res, null, null);
            }
            catch (UnauthorizedAccessException ex)
            {
                return BuildResponseJson(id, type, false, null, "UNAUTHORIZED", ex.Message);
            }
            catch (ArgumentException ex)
            {
                return BuildResponseJson(id, type, false, null, "INVALID_ARGUMENT", ex.Message);
            }
            catch (Exception ex)
            {
                return BuildResponseJson(id, type, false, null, "OP_FAILED", ex.Message);
            }
        }

        private static bool ValidateRequest(
            string sourceUri,
            string rawJson,
            out string id,
            out string type,
            out Dictionary<string, object> payload,
            out string errCode,
            out string errMsg)
        {
            id = "";
            type = "";
            payload = new Dictionary<string, object>();
            errCode = null;
            errMsg = null;

            if (!IsTrustedOrigin(sourceUri))
            {
                errCode = "UNTRUSTED_ORIGIN";
                errMsg = "Origem da mensagem não confiável.";
                return false;
            }
            if (string.IsNullOrEmpty(rawJson) || rawJson.Length > MaxMessageChars)
            {
                errCode = "INVALID_SIZE";
                errMsg = "Mensagem vazia ou excede limite de tamanho.";
                return false;
            }

            Dictionary<string, object> msg;
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = MaxMessageChars };
                msg = ser.Deserialize<Dictionary<string, object>>(rawJson);
            }
            catch
            {
                errCode = "INVALID_JSON";
                errMsg = "JSON malformado na ponte.";
                return false;
            }

            if (msg == null)
            {
                errCode = "INVALID_JSON";
                errMsg = "Envelope de mensagem nulo.";
                return false;
            }

            int ver = LauncherService.GetInt(msg, "v", 0);
            id = LauncherService.GetStr(msg, "id", "");
            type = LauncherService.GetStr(msg, "type", "");
            payload = LauncherService.GetDict(msg, "payload");

            if (ver != 1 || string.IsNullOrEmpty(id))
            {
                errCode = "INVALID_PROTOCOL";
                errMsg = "Versão de protocolo ou ID de requisição inválido.";
                return false;
            }
            if (!AllowedTypes.Contains(type))
            {
                errCode = "FORBIDDEN_OP";
                errMsg = "Operação não autorizada pela ponte: " + type;
                return false;
            }
            return true;
        }

        private object ExecuteUiThreadOperation(string type, Dictionary<string, object> payload)
        {
            if (type == "ui.fallbackLegacy")
            {
                if (_requestFallbackLegacy != null) _requestFallbackLegacy();
                return new Dictionary<string, object> { { "switching", true } };
            }

            if (type == "game.pick")
            {
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "Selecione o executável principal (.exe) na pasta do título";
                    dlg.Filter = "Executáveis (*.exe)|*.exe";
                    dlg.CheckFileExists = true;
                    if (dlg.ShowDialog(_ownerForm) != DialogResult.OK)
                        return new Dictionary<string, object> { { "cancelled", true } };

                    var cfg = _svc.GetConfigDto();
                    cfg["titleExe"] = dlg.FileName;
                    var updated = _svc.UpdateConfig(cfg);
                    return new Dictionary<string, object>
                    {
                        { "cancelled", false },
                        { "titleExe", updated["titleExe"] },
                        { "gameExeName", updated["gameExeName"] },
                        { "gameValid", updated["gameValid"] }
                    };
                }
            }

            if (type == "runtime.pick")
            {
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "Selecione o executável do emulador (larp.exe, darner.exe, vodka.exe ou victory.exe)";
                    dlg.Filter = "Emuladores (*.exe)|*.exe";
                    dlg.CheckFileExists = true;
                    if (dlg.ShowDialog(_ownerForm) != DialogResult.OK)
                        return new Dictionary<string, object> { { "cancelled", true } };

                    var cfg = _svc.GetConfigDto();
                    cfg["customRuntime"] = dlg.FileName;
                    cfg["runtime"] = LauncherService.RT_CUSTOM;
                    _svc.UpdateConfig(cfg);
                    return new Dictionary<string, object>
                    {
                        { "cancelled", false },
                        { "path", dlg.FileName },
                        { "runtimes", _svc.GetRuntimeCards() }
                    };
                }
            }

            if (type == "saves.import")
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Selecione a pasta do save (ex.: saves, saves_backup_... ou pasta do emulador antigo)";
                    dlg.ShowNewFolderButton = false;
                    if (dlg.ShowDialog(_ownerForm) != DialogResult.OK)
                        return new Dictionary<string, object> { { "cancelled", true } };

                    return _svc.ImportSaveFromDirectory(dlg.SelectedPath, null);
                }
            }

            if (type == "stream.import")
            {
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "Selecione arquivos RAGE9 (.ztd, .zdr, .zft, .ttpf) ou texturas (.png, .dds)";
                    dlg.Filter = "RAGE9 Stream & Texturas (*.ztd;*.zdr;*.zft;*.ttpf;*.zcd;*.zmt;*.png;*.dds)|*.ztd;*.zdr;*.zft;*.ttpf;*.zcd;*.zmt;*.png;*.dds|Todos (*.*)|*.*";
                    dlg.Multiselect = true;
                    dlg.CheckFileExists = true;
                    if (dlg.ShowDialog(_ownerForm) != DialogResult.OK)
                        return new Dictionary<string, object> { { "cancelled", true } };

                    string packName = LauncherService.GetStr(payload, "packName", "");
                    if (string.IsNullOrWhiteSpace(packName))
                        packName = Path.GetFileNameWithoutExtension(dlg.FileNames[0]);
                    var res = _svc.StreamMods.ImportStreamFiles(packName, dlg.FileNames);
                    res["cancelled"] = false;
                    return res;
                }
            }

            throw new ArgumentException("Operação UI desconhecida.");
        }

        private object ExecuteBackgroundOperation(string type, Dictionary<string, object> payload)
        {
            switch (type)
            {
                case "app.bootstrap":
                    return _svc.GetBootstrapPayload();
                case "hardware.detect":
                    return _svc.GetHardwareDto();
                case "config.load":
                case "mods.load":
                    return new Dictionary<string, object> { { "config", _svc.GetConfigDto() }, { "runtimes", _svc.GetRuntimeCards() } };
                case "config.save":
                case "mods.save":
                    return new Dictionary<string, object>
                    {
                        { "config", _svc.UpdateConfig(LauncherService.GetDict(payload, "config")) },
                        { "runtimes", _svc.GetRuntimeCards() },
                        { "suite", _svc.GetSuiteStatus() }
                    };
                case "mods.installPandaMart":
                    return _svc.InstallPandaMartV6();
                case "mods.installViEmotes":
                    return _svc.InstallViEmotes();
                case "mods.toggleCommunity":
                    return _svc.ToggleCommunityMod(
                        LauncherService.GetStr(payload, "id", ""),
                        LauncherService.GetBool(payload, "enabled", false));
                case "config.auto":
                    return new Dictionary<string, object> { { "config", _svc.ApplyAutoConfig() } };
                case "graphics.load":
                    return _svc.LoadGraphics();
                case "graphics.save":
                    return _svc.SaveGraphics(LauncherService.GetDict(payload, "values"));
                case "graphics.openIni":
                    _svc.OpenSettingsIni();
                    return new Dictionary<string, object> { { "opened", true } };
                case "suite.launch":
                    return _svc.LaunchSuiteApp(LauncherService.GetStr(payload, "app", ""));
                case "saves.list":
                    return new Dictionary<string, object> { { "saves", _svc.ListSaves() } };
                case "saves.backup":
                    return _svc.BackupCurrentSave(null);
                case "saves.restore":
                    return _svc.RestoreSaveById(LauncherService.GetStr(payload, "saveId", ""));
                case "saves.delete":
                    _svc.DeleteBackupById(LauncherService.GetStr(payload, "saveId", ""));
                    return new Dictionary<string, object> { { "deleted", true } };
                case "cache.inspect":
                    return _svc.InspectCaches();
                case "cache.clear":
                    return _svc.ClearCacheTarget(LauncherService.GetStr(payload, "target", ""));
                case "maintenance.tdr":
                    return _svc.ApplyTdr15s();
                case "maintenance.heapNv":
                    return _svc.ApplyNvidiaHeap();
                case "logs.open":
                    _svc.OpenLogsFolder();
                    return new Dictionary<string, object> { { "opened", true } };
                case "updates.check":
                    return _svc.CheckUpdate();
                case "updates.download":
                    return _svc.DownloadAndApplyUpdate();
                case "updates.openReleases":
                    _svc.OpenReleasesPage();
                    return new Dictionary<string, object> { { "opened", true } };
                case "radar.check":
                    return new Dictionary<string, object> { { "items", _svc.CheckRadar() } };
                case "play.start":
                    return _svc.StartGame();
                case "profiles.save":
                    return _svc.SaveProfile(
                        LauncherService.GetStr(payload, "name", ""),
                        LauncherService.GetDict(payload, "config"),
                        LauncherService.GetDict(payload, "graphics"));
                case "profiles.apply":
                    return _svc.ApplyProfile(LauncherService.GetStr(payload, "id", ""));
                case "profiles.rename":
                    return _svc.RenameProfile(
                        LauncherService.GetStr(payload, "id", ""),
                        LauncherService.GetStr(payload, "name", ""));
                case "profiles.delete":
                    return _svc.DeleteProfile(LauncherService.GetStr(payload, "id", ""));
                case "ui.preferences.save":
                    return new Dictionary<string, object> { { "uiPrefs", _svc.SaveUiPrefs(LauncherService.GetDict(payload, "uiPrefs")) } };
                case "stream.list":
                    return _svc.StreamMods.GetOverview();
                case "stream.toggle":
                    return _svc.StreamMods.TogglePack(
                        LauncherService.GetStr(payload, "slug", ""),
                        LauncherService.GetBool(payload, "enable", true));
                case "stream.delete":
                    return _svc.StreamMods.DeletePack(
                        LauncherService.GetStr(payload, "slug", ""),
                        LauncherService.GetBool(payload, "enabled", true));
                case "stream.createJersey":
                    return _svc.StreamMods.CreateFootballJerseyPack(payload);
                case "stream.openFolder":
                    _svc.StreamMods.OpenPackFolder(
                        LauncherService.GetStr(payload, "slug", ""),
                        LauncherService.GetBool(payload, "enabled", true));
                    return new Dictionary<string, object> { { "opened", true } };
                case "stream.openTtpf":
                    _svc.StreamMods.LaunchTtpfStudio();
                    return new Dictionary<string, object> { { "opened", true } };
                case "stream.syncNow":
                    return _svc.SyncStreamToActiveRuntime();
                default:
                    throw new UnauthorizedAccessException("Operação não autorizada: " + type);
            }
        }

        public void PushEvent(string eventName, object payload)
        {
            var env = new Dictionary<string, object>
            {
                { "v", 1 },
                { "event", eventName },
                { "payload", payload ?? new Dictionary<string, object>() }
            };
            var ser = new JavaScriptSerializer { MaxJsonLength = MaxMessageChars };
            if (_postJson != null) _postJson(ser.Serialize(env));
        }

        private void SendResponse(string id, string type, bool ok, object payload, string errCode, string errMsg)
        {
            if (_postJson != null) _postJson(BuildResponseJson(id, type, ok, payload, errCode, errMsg));
        }

        private static string BuildResponseJson(string id, string type, bool ok, object payload, string errCode, string errMsg)
        {
            var env = new Dictionary<string, object>
            {
                { "v", 1 },
                { "id", id ?? "" },
                { "type", type ?? "" },
                { "ok", ok }
            };
            if (ok)
            {
                env["payload"] = payload ?? new Dictionary<string, object>();
            }
            else
            {
                env["error"] = new Dictionary<string, object>
                {
                    { "code", errCode ?? "ERROR" },
                    { "message", errMsg ?? "Erro interno." }
                };
            }
            var ser = new JavaScriptSerializer { MaxJsonLength = MaxMessageChars };
            return ser.Serialize(env);
        }
    }
}
