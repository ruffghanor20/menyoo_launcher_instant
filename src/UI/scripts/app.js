/* VICE NEON 2.0 — Main Application Controller
   Presentation & interaction layer only · All operational actions go through ViceBridge */
(function (global) {
  'use strict';

  var S = global.ViceState;
  var B = global.ViceBridge;
  var I = global.ViceIcons;
  var st = S.store;

  function $(id) { return document.getElementById(id); }

  function esc(v) {
    return String(v == null ? '' : v)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;');
  }

  function hexToRgb(hex) {
    var m = /^#?([a-f\d]{2})([a-f\d]{2})([a-f\d]{2})$/i.exec(hex || '');
    return m ? (parseInt(m[1], 16) + ', ' + parseInt(m[2], 16) + ', ' + parseInt(m[3], 16)) : '255, 54, 143';
  }

  function formatBytes(bytes) {
    if (!bytes || bytes <= 0) return '0 B';
    if (bytes < 1024) return bytes + ' B';
    if (bytes < 1048576) return (bytes / 1024).toFixed(1).replace('.', ',') + ' KB';
    if (bytes < 1073741824) return (bytes / 1048576).toFixed(1).replace('.', ',') + ' MB';
    return (bytes / 1073741824).toFixed(2).replace('.', ',') + ' GB';
  }

  /* Toast Notifications */
  function toast(msg, kind) {
    var host = $('toastHost');
    if (!host) return;
    var el = document.createElement('div');
    var k = kind || 'info';
    var ic = k === 'ok' ? 'check' : (k === 'warn' ? 'alert' : (k === 'err' ? 'error' : 'sparkles'));
    el.className = 'toast ' + k;
    el.innerHTML = '<span class="ico">' + I.get(ic) + '</span><span>' + esc(msg) + '</span>';
    host.appendChild(el);
    setTimeout(function () { if (el.parentNode) el.parentNode.removeChild(el); }, 4200);
  }

  /* Confirmation Modal */
  function showConfirm(opts) {
    var bd = $('modalBackdrop');
    var box = $('modalContent');
    box.innerHTML =
      '<div class="row-between"><h3 class="card-title">' + esc(opts.title || 'Confirmar ação') + '</h3>' +
      '<button class="btn sm icon-only ghost" id="modalCloseBtn" type="button" aria-label="Fechar">' + I.get('close') + '</button></div>' +
      '<div class="small muted" style="white-space:pre-wrap;line-height:1.55">' + esc(opts.message || '') + '</div>' +
      (opts.codeBlock ? '<div class="terminal selectable" style="max-height:120px">' + esc(opts.codeBlock) + '</div>' : '') +
      '<div class="row" style="justify-content:flex-end;margin-top:4px">' +
      '<button class="btn" id="modalCancelBtn" type="button">' + esc(opts.cancelText || 'Cancelar') + '</button>' +
      '<button class="btn ' + (opts.danger ? 'danger' : 'primary') + '" id="modalConfirmBtn" type="button">' + esc(opts.confirmText || 'Confirmar') + '</button>' +
      '</div>';
    bd.classList.add('open');
    var close = function () { bd.classList.remove('open'); };
    $('modalCloseBtn').onclick = close;
    $('modalCancelBtn').onclick = close;
    $('modalConfirmBtn').onclick = function () {
      close();
      if (opts.onConfirm) opts.onConfirm();
    };
    $('modalConfirmBtn').focus();
  }

  /* Apply UI Theme & Preferences */
  function applyUiPrefs(persist) {
    var p = st.uiPrefs;
    var root = document.documentElement;
    root.setAttribute('data-theme', p.theme || 'vice-neon');
    root.setAttribute('data-density', p.density || 'comfortable');
    root.setAttribute('data-effects', p.effectIntensity || 'medium');
    root.setAttribute('data-low-power', p.lowPowerMode ? 'true' : 'false');
    root.setAttribute('data-animations', p.animations === false ? 'false' : 'true');

    if (p.accentColor && /^#[0-9a-f]{6}$/i.test(p.accentColor)) {
      root.style.setProperty('--accent', p.accentColor);
      root.style.setProperty('--accent-rgb', hexToRgb(p.accentColor));
    }

    var shell = $('appShell');
    if (shell) shell.classList.toggle('sidebar-collapsed', !!p.sidebarCollapsed);

    if (persist && B.isNative) {
      B.call('ui.preferences.save', { uiPrefs: p }).catch(function () {});
    }
  }

  /* Switch Page */
  function setPage(pageId) {
    var pages = ['inicio', 'emulador', 'graficos', 'mods', 'saves', 'updates'];
    if (pages.indexOf(pageId) === -1) return;
    st.page = pageId;

    var navBtns = document.querySelectorAll('#sidebarNav .nav-btn');
    for (var i = 0; i < navBtns.length; i++) {
      navBtns[i].classList.toggle('active', navBtns[i].getAttribute('data-page') === pageId);
    }
    var sections = document.querySelectorAll('.page');
    for (var j = 0; j < sections.length; j++) {
      sections[j].classList.toggle('active', sections[j].id === 'page-' + pageId);
    }
    renderActivePage();
    var mv = $('mainView');
    if (mv) mv.scrollTop = 0;
  }

  /* Global Chrome Sync (Topbar + Bottom Persistent Action Bar) */
  function renderChrome() {
    var ver = (st.bootstrap && st.bootstrap.version) ? ('v' + st.bootstrap.version) : 'v2.5.0';
    $('topVersion').textContent = ver;

    var activeProf = getActiveProfileName();
    $('topProfileChip').textContent = activeProf;
    $('barProfile').textContent = activeProf;

    var hw = st.hardware;
    if (hw) {
      var gpuShort = hw.gpuName || 'GPU desconhecida';
      var vramStr = hw.vramGb > 0 ? (hw.vramGb.toFixed(1) + ' GB') : 'VRAM N/D';
      $('topHardwareSummary').innerHTML =
        '<span class="pill small">' + esc(gpuShort) + ' · ' + esc(vramStr) + '</span>' +
        '<span class="pill small ' + (hw.tdrDelay >= 10 ? 'ok' : 'warn') + '">' +
        I.get(hw.tdrDelay >= 10 ? 'check' : 'alert') + ' TDR ' + (hw.tdrDelay >= 0 ? hw.tdrDelay + 's' : 'N/D') + '</span>';
    }

    var rtObj = getSelectedRuntimeObj();
    $('barRuntime').textContent = rtObj ? rtObj.shortName : 'Auto';

    var gameValid = !!(st.config && st.config.gameValid);
    var rtReady = rtObj ? rtObj.installed : false;
    var readyEl = $('barReadiness');
    if (st.gameRunning) {
      readyEl.textContent = 'Jogo em execução';
      readyEl.style.color = 'var(--ok)';
    } else if (gameValid && rtReady) {
      readyEl.textContent = 'Pronto para iniciar';
      readyEl.style.color = 'var(--ok)';
    } else if (!gameValid) {
      readyEl.textContent = 'Selecione o .exe do título';
      readyEl.style.color = 'var(--warn)';
    } else {
      readyEl.textContent = 'Emulador indisponível';
      readyEl.style.color = 'var(--err)';
    }

    var gfxDiffs = S.getGraphicsDiff();
    var pendingCount = gfxDiffs.length + (S.hasConfigChanges() ? 1 : 0);
    $('navGfxDirty').classList.toggle('hidden', gfxDiffs.length === 0);
    $('navGfxDirty').textContent = String(gfxDiffs.length);
    $('barPendingPill').classList.toggle('hidden', pendingCount === 0);
    $('barPendingText').textContent = gfxDiffs.length > 0
      ? (gfxDiffs.length + ' ajuste(s) gráfico(s) não salvo(s)')
      : 'Configuração alterada';

    var playBtn = $('btnBarPlay');
    var playTxt = $('btnBarPlayText');
    playBtn.disabled = st.playBusy || st.gameRunning;
    playBtn.classList.toggle('running', st.gameRunning);
    playTxt.textContent = st.gameRunning ? 'EM EXECUÇÃO' : (st.playBusy ? 'INICIANDO...' : 'JOGAR');

    // Update pill in topbar
    var upd = st.updateInfo;
    var pill = $('topUpdatePill');
    var uTxt = $('topUpdateText');
    var navBadge = $('navUpdateBadge');
    if (upd && upd.success) {
      if (upd.updateAvailable) {
        pill.className = 'pill warn';
        uTxt.textContent = 'Nova versão ' + upd.tagName;
        navBadge.classList.remove('hidden');
      } else {
        pill.className = 'pill ok';
        uTxt.textContent = ver + ' atualizado';
        navBadge.classList.add('hidden');
      }
    } else if (upd && !upd.success) {
      pill.className = 'pill';
      uTxt.textContent = 'GitHub offline';
      navBadge.classList.add('hidden');
    }
  }

  function getSelectedRuntimeObj() {
    if (!st.config || !st.runtimes.length) return null;
    for (var i = 0; i < st.runtimes.length; i++) {
      if (st.runtimes[i].index === st.config.runtime) return st.runtimes[i];
    }
    return st.runtimes[0];
  }

  function getActiveProfileName() {
    if (st.activeProfileId) {
      for (var i = 0; i < st.profiles.length; i++) {
        if (st.profiles[i].id === st.activeProfileId) return st.profiles[i].name;
      }
    }
    return 'Perfil Atual';
  }

  function getSelectedModObj() {
    if (!st.config || !st.modModes.length) return null;
    for (var i = 0; i < st.modModes.length; i++) {
      if (st.modModes[i].index === st.config.modMenu) return st.modModes[i];
    }
    return st.modModes[0];
  }

  function renderActivePage() {
    renderChrome();
    if (st.page === 'inicio') renderHome();
    else if (st.page === 'emulador') renderEmulator();
    else if (st.page === 'graficos') renderGraphics();
    else if (st.page === 'mods') renderMods();
    else if (st.page === 'saves') {
      renderSaves();
      if (!st.savesLoadedOnce) {
        st.savesLoadedOnce = true;
        refreshSavesAndCaches();
      }
    }
    else if (st.page === 'updates') renderUpdates();
  }

  /* =========================================================================
     PAGE 1: INÍCIO (Cinematic Hero + Hardware + Profiles + Live Logs)
     ========================================================================= */
  function renderHome() {
    var root = $('page-inicio');
    var hw = st.hardware || {};
    var cfg = st.config || {};
    var rt = getSelectedRuntimeObj();
    var mod = getSelectedModObj();
    var suite = st.suite || {};
    var est = S.estimateGraphicsImpact();

    var gameTitle = cfg.gameExeName ? cfg.gameExeName : 'Título não selecionado';
    var resActive = (st.graphicsSaved.resolution && st.graphicsSaved.resolution !== 'default')
      ? st.graphicsSaved.resolution
      : (cfg.console === 'series-x' ? 'Series X (4K)' : 'Series S (1080p)');
    var upActive = (st.graphicsSaved.upscaler && st.graphicsSaved.upscaler !== 'default')
      ? st.graphicsSaved.upscaler.toUpperCase()
      : (hw.isNvidia ? 'DLSS / Nativo' : 'FSR / Nativo');

    var alertsHtml = '';
    if (!cfg.gameValid) {
      alertsHtml += '<div class="notice warn mt-12">' + I.get('alert') +
        '<div><b>Primeiro uso:</b> Selecione o executável principal (<code>.exe</code>) do título para habilitar o início.</div></div>';
    }
    if (hw.commitLimitGb > 0 && hw.commitLimitGb < 30) {
      alertsHtml += '<div class="notice warn mt-12">' + I.get('alert') +
        '<div>Memória virtual (RAM + Pagefile = <b>' + hw.commitLimitGb.toFixed(1) + ' GB</b>) abaixo de 32 GB. Aumente o Arquivo de Paginação para evitar erro 1455/OOM.</div></div>';
    }
    if (hw.tdrDelay >= 0 && hw.tdrDelay < 10) {
      alertsHtml += '<div class="notice warn mt-12">' + I.get('alert') +
        '<div>TDR do Windows está em <b>' + hw.tdrDelay + 's</b>. Recomendado aplicar <b>TDR 15s</b> em Saves &amp; Manutenção para evitar timeout durante compilação de shaders.</div></div>';
    }

    var profileOpts = '<option value="">— Selecione um perfil salvo —</option>';
    for (var i = 0; i < st.profiles.length; i++) {
      var pr = st.profiles[i];
      profileOpts += '<option value="' + esc(pr.id) + '"' + (pr.id === st.activeProfileId ? ' selected' : '') + '>' + esc(pr.name) + '</option>';
    }

    root.innerHTML =
      '<div class="grid-12">' +
        // Hero Banner
        '<div class="span-12">' +
          '<article class="hero-banner' + (st.uiPrefs.showBanner === false ? ' no-banner' : '') + '">' +
            '<div class="hero-art">' + I.HERO_ART_SVG + '</div>' +
            '<div class="hero-content">' +
              '<div class="row-between">' +
                '<span class="page-eyebrow">Suite Leonida · ' + esc(getActiveProfileName()) + '</span>' +
                '<span class="pill ' + (cfg.gameValid ? 'ok' : 'warn') + '">' +
                  I.get(cfg.gameValid ? 'check' : 'alert') + ' ' +
                  (cfg.gameValid ? ('Executável validado: ' + esc(gameTitle)) : 'Executável não configurado') +
                '</span>' +
              '</div>' +
              '<h1 class="hero-title">' + esc(rt ? rt.name : 'Menyoo Instant Launcher') + '</h1>' +
              '<div class="pill-row">' +
                '<span class="pill">' + I.get('cpu') + ' ' + esc(hw.gpuName || 'GPU indisponível') + (hw.vramGb > 0 ? (' · ' + hw.vramGb.toFixed(1) + ' GB VRAM') : '') + '</span>' +
                '<span class="pill">RAM ' + (hw.ramGb > 0 ? (hw.ramGb.toFixed(1) + ' GB') : 'N/D') + '</span>' +
                '<span class="pill info">' + esc(resActive) + ' · ' + esc(upActive) + '</span>' +
                '<span class="pill">' + I.get('layers') + ' ' + esc(mod ? mod.shortName : 'Mod Menu') + '</span>' +
                '<span class="pill ' + (hw.tdrDelay >= 10 ? 'ok' : 'warn') + '">TDR ' + (hw.tdrDelay >= 0 ? hw.tdrDelay + 's' : 'N/D') + '</span>' +
                '<span class="pill">HAGS ' + (hw.hagsKnown ? (hw.hagsEnabled ? 'ON' : 'OFF') : 'N/D') + '</span>' +
                (est.calibrated ? '<span class="pill accent">Estimativa: ' + esc(est.fpsBaseText) + ' FPS' + (est.fgMult > 1 ? (' (' + esc(est.fpsFgText) + ' FG)') : '') + '</span>' : '') +
              '</div>' +
            '</div>' +
            '<div class="hero-actions">' +
              '<button class="btn primary play-hero' + (st.gameRunning ? ' running' : '') + '" id="btnHeroPlay" type="button"' + (st.playBusy || st.gameRunning ? ' disabled' : '') + '>' +
                I.get('play') + ' <span>' + (st.gameRunning ? 'JOGO EM EXECUÇÃO' : (st.playBusy ? 'INICIANDO...' : 'INICIAR JOGO')) + '</span>' +
              '</button>' +
              '<button class="btn" id="btnHomeBrowse" type="button">' + I.get('folder') + ' Selecionar Título (.exe)</button>' +
              '<button class="btn" id="btnHomeMarket" type="button"' + (!suite.hasMarketEmpireApp ? ' disabled title="MarketEmpire.exe não encontrado"' : '') + '>' + I.get('chart') + ' MarketEmpire</button>' +
              '<button class="btn" id="btnHomeRadio" type="button"' + (!suite.hasMediaRadioApp ? ' disabled title="MediaRadio não encontrado"' : '') + '>' + I.get('radio') + ' MediaRadio</button>' +
            '</div>' +
          '</article>' +
          alertsHtml +
        '</div>' +

        // Named Profiles Card
        '<article class="card span-6">' +
          '<div class="card-head"><div><h2 class="card-title">' + I.get('sparkles') + ' Perfis Nomeados</h2>' +
          '<p class="card-sub">Salva emulador, execução, mod menu e snapshot das 28 opções gráficas (sem copiar saves ou caches).</p></div></div>' +
          '<div class="field"><label class="field-label" for="homeProfileSelect">Perfis salvos</label>' +
            '<select class="select" id="homeProfileSelect">' + profileOpts + '</select></div>' +
          '<div class="row mt-8">' +
            '<button class="btn primary sm" id="btnProfileApply" type="button">Aplicar</button>' +
            '<button class="btn sm" id="btnProfileRename" type="button">Renomear</button>' +
            '<button class="btn danger sm" id="btnProfileDelete" type="button">Excluir</button>' +
          '</div>' +
          '<div class="field mt-12"><label class="field-label" for="homeProfileNewName">Salvar configuração atual como novo perfil</label>' +
            '<div class="input-row"><input class="input" id="homeProfileNewName" type="text" maxlength="40" placeholder="Ex.: Vice 1080p FSR Quality">' +
            '<button class="btn sm" id="btnProfileSave" type="button">' + I.get('save') + ' Salvar</button></div></div>' +
        '</article>' +

        // Hardware & Quick Auto-Config Card
        '<article class="card span-6">' +
          '<div class="card-head"><div><h2 class="card-title">' + I.get('cpu') + ' Hardware DXGI &amp; Recomendação</h2>' +
          '<p class="card-sub">Leitura direta via System32\\dxgi.dll e Registro do Windows.</p></div>' +
          '<button class="btn sm" id="btnHomeAutoConfig" type="button">' + I.get('sparkles') + ' Auto-Configurar PC</button></div>' +
          '<div class="pill-row">' +
            '<span class="pill">' + esc(hw.gpuName || 'Desconhecida') + '</span>' +
            '<span class="pill">' + esc(hw.gpuArch || 'Generic') + '</span>' +
            '<span class="pill">CPU ' + (hw.cpuThreads || '?') + ' threads</span>' +
            '<span class="pill">Virtual ' + (hw.commitLimitGb > 0 ? (hw.commitLimitGb.toFixed(1) + ' GB') : 'N/D') + '</span>' +
            (hw.isHybridMultiGpu ? '<span class="pill info">Multi-GPU: dGPU forçada</span>' : '') +
          '</div>' +
          '<p class="small muted mt-12"><b>Recomendação:</b> ' + esc(hw.recommendation || 'Indisponível') + '</p>' +
          '<div class="field mt-8"><label class="field-label">Caminho do título</label>' +
            '<div class="input-row"><input class="input mono small" id="homeGamePath" type="text" value="' + esc(cfg.titleExe || '') + '" readonly>' +
            '<button class="btn sm" id="btnHomePick2" type="button">Alterar</button></div></div>' +
        '</article>' +

        // Expandable Log Console
        '<article class="card span-12">' +
          '<div class="card-head">' +
            '<h2 class="card-title">' + I.get('terminal') + ' Console de Logs ao Vivo</h2>' +
            '<div class="row">' +
              '<button class="btn sm" id="btnToggleLogSize" type="button">' + (st.logExpanded ? 'Recolher log' : 'Expandir log') + '</button>' +
              '<button class="btn sm" id="btnOpenLogsHome" type="button">' + I.get('folder') + ' Pasta de logs</button>' +
            '</div>' +
          '</div>' +
          '<div class="terminal selectable' + (st.logExpanded ? ' expanded' : '') + '" id="homeLogBox">' +
            esc(st.logs.length ? st.logs.join('\n') : 'Aguardando eventos do launcher...') +
          '</div>' +
        '</article>' +
      '</div>';

    $('btnHeroPlay').onclick = triggerPlay;
    $('btnHomeBrowse').onclick = pickGameExe;
    $('btnHomePick2').onclick = pickGameExe;
    $('btnHomeMarket').onclick = function () { launchSuiteApp('market'); };
    $('btnHomeRadio').onclick = function () { launchSuiteApp('radio'); };
    $('btnHomeAutoConfig').onclick = applyAutoConfig;
    $('btnOpenLogsHome').onclick = function () { B.call('logs.open', {}).catch(showErr); };
    $('btnToggleLogSize').onclick = function () { st.logExpanded = !st.logExpanded; renderHome(); };

    $('btnProfileSave').onclick = saveNamedProfile;
    $('btnProfileApply').onclick = applySelectedProfile;
    $('btnProfileRename').onclick = renameSelectedProfile;
    $('btnProfileDelete').onclick = deleteSelectedProfile;
    var logBox = $('homeLogBox');
    if (logBox) logBox.scrollTop = logBox.scrollHeight;
  }

  /* =========================================================================
     PAGE 2: EMULADOR & ENGINE
     ========================================================================= */
  function renderEmulator() {
    var root = $('page-emulador');
    var cfg = st.config || {};
    var hw = st.hardware || {};
    var rtKey = S.getActiveRuntimeKey();
    var isAmd = S.getVendorKey() === 'amd';
    var isNextena = rtKey === 'nextena' || (rtKey === 'auto' && !hw.isNvidia);

    var cardsHtml = '';
    for (var i = 0; i < st.runtimes.length; i++) {
      var r = st.runtimes[i];
      var active = cfg.runtime === r.index;
      cardsHtml +=
        '<button type="button" class="choice-card' + (active ? ' active' : '') + '" data-rt-index="' + r.index + '">' +
          '<div class="choice-card-top">' +
            '<span class="choice-card-title">' + esc(r.shortName) + '</span>' +
            '<span class="pill small ' + (r.installed ? 'ok' : 'err') + '">' +
              I.get(r.installed ? 'check' : 'error') + ' ' + (r.installed ? 'Instalado' : 'Ausente') +
            '</span>' +
          '</div>' +
          '<div class="choice-card-desc">' + esc(r.description) + '</div>' +
          '<div class="pill-row">' +
            '<span class="pill small">' + esc(r.version) + '</span>' +
            '<span class="pill small">' + esc(r.compatibility) + '</span>' +
            (r.recommended ? '<span class="pill small accent">Recomendado p/ sua GPU</span>' : '') +
            '<span class="pill small info">' + esc(r.origin) + '</span>' +
          '</div>' +
          '<div class="choice-card-path" title="' + esc(r.resolvedPath || '') + '">' + esc(r.resolvedPath || 'Selecione um .exe personalizado') + '</div>' +
        '</button>';
    }

    var customHtml = rtKey === 'custom'
      ? '<div class="field mt-12"><label class="field-label">Executável do Emulador Personalizado</label>' +
          '<div class="input-row"><input class="input mono" id="emuCustomPath" type="text" value="' + esc(cfg.customRuntime || '') + '">' +
          '<button class="btn" id="btnPickCustomRt" type="button">' + I.get('folder') + ' Escolher .exe</button></div></div>'
      : '';

    root.innerHTML =
      '<div class="page-head"><div><div class="page-eyebrow">Motor de Execução</div>' +
        '<h1 class="page-title">Emulador &amp; Engine</h1>' +
        '<p class="page-desc">Escolha o runtime DX12 e ajuste compilação de pipelines. Opções incompatíveis com sua GPU/motor ficam ocultas sem apagar valores salvos.</p>' +
      '</div><button class="btn primary" id="btnEmuSave" type="button">' + I.get('save') + ' Salvar Configurações</button></div>' +

      '<div class="grid-12">' +
        '<article class="card span-12">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('cpu') + ' Emuladores Disponíveis</h2>' +
          '<span class="small muted">Critério de recomendação: GPU DXGI (' + esc(hw.vendorTag || 'N/D') + ' · ' + esc(hw.gpuArch || 'N/D') + ') e disponibilidade local.</span></div>' +
          '<div class="choice-grid">' + cardsHtml + '</div>' +
          customHtml +
        '</article>' +

        '<article class="card span-6">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('sliders') + ' Execução &amp; Compilação PSO</h2></div>' +
          '<div class="field"><label class="field-label" for="emuConsole">Perfil do Console</label>' +
            '<select class="select" id="emuConsole">' +
              '<option value="series-s"' + (cfg.console !== 'series-x' ? ' selected' : '') + '>Xbox Series S (1080p — Mais Estável)</option>' +
              '<option value="series-x"' + (cfg.console === 'series-x' ? ' selected' : '') + '>Xbox Series X (4K — 12+ GB VRAM)</option>' +
            '</select></div>' +
          '<div class="field mt-12"><label class="field-label">Modo de Tela (Precedência sobre settings.ini)</label>' +
            '<div class="segmented" id="emuDisplaySeg">' +
              '<button type="button" data-val="windowed" class="' + (cfg.display !== 'borderless' ? 'active' : '') + '">Janela (Padrão)</button>' +
              '<button type="button" data-val="borderless" class="' + (cfg.display === 'borderless' ? 'active' : '') + '">Borderless</button>' +
            '</div></div>' +
          '<div class="grid-12 mt-12">' +
            '<div class="field span-6"><label class="field-label" for="emuPso">Orçamento PSO/Frame</label>' +
              '<select class="select" id="emuPso">' +
                '<option value="8"' + (cfg.psoBudget === '8' ? ' selected' : '') + '>8 ms (Padrão)</option>' +
                '<option value="16"' + (cfg.psoBudget === '16' ? ' selected' : '') + '>16 ms (Médio)</option>' +
                '<option value="0"' + (cfg.psoBudget === '0' ? ' selected' : '') + '>0 ms (Esperar)</option>' +
              '</select></div>' +
            '<div class="field span-6"><label class="field-label" for="emuWorkers">Workers de Pipeline</label>' +
              '<select class="select" id="emuWorkers">' +
                '<option value="2"' + (cfg.workers === '2' ? ' selected' : '') + '>2 (Estável)</option>' +
                '<option value="4"' + (cfg.workers === '4' ? ' selected' : '') + '>4 (Rápido)</option>' +
                '<option value="6"' + (cfg.workers === '6' ? ' selected' : '') + '>6 (Máximo)</option>' +
              '</select></div>' +
          '</div>' +
          '<div class="notice info mt-12">' + I.get('alert') +
            '<div>O <b>Modo de Tela</b> definido aqui é enviado via variável de ambiente e prevalece sobre <code>borderless</code> no <code>settings.ini</code>.</div></div>' +
        '</article>' +

        '<article class="card span-6">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('shield') + ' Recursos do Motor &amp; GPU</h2>' +
          '<span class="pill small">GPU: ' + esc(hw.vendorTag || 'Desconhecida') + '</span></div>' +
          '<div style="display:flex;flex-direction:column;gap:10px">' +
            renderSwitchHtml('swSkipIntro', 'Pular Intro (-skipToIIS)', 'Entrada imediata no título sem vídeos iniciais.', !!cfg.skipIntro) +
            (isAmd || st.showAllIncompatible
              ? renderSwitchHtml('swAmdWave32', 'AMD Wave32 + FSR 3.1', 'Força Wave32 para estabilidade e cores corretas em AMD RDNA 2/3.', !!cfg.amdWave32)
              : '') +
            (isNextena || st.showAllIncompatible
              ? '<div class="field"><label class="field-label" for="emuVrs">VRS Hardware (Nextena)</label>' +
                  '<select class="select" id="emuVrs">' +
                    '<option value="0"' + (cfg.vrs === '0' ? ' selected' : '') + '>Desligado</option>' +
                    '<option value="1"' + (cfg.vrs === '1' ? ' selected' : '') + '>2x1 (Balanceado)</option>' +
                    '<option value="2"' + (cfg.vrs === '2' ? ' selected' : '') + '>2x2 (Desempenho)</option>' +
                  '</select></div>' +
                renderSwitchHtml('swRayTracing', 'Ray Tracing BVH (Nextena)', 'Ativa construtor BVH no Nextena (Larp gerencia via F10).', !!cfg.rayTracing)
              : '') +
            (hw.isNvidia
              ? '<div class="notice info">' + I.get('sparkles') +
                  '<div><b>GPU NVIDIA detectada:</b> Opções exclusivas AMD foram ocultadas. Use <b>Heap NV</b> em Saves &amp; Manutenção caso ocorra erro -2005270523.</div></div>'
              : '') +
          '</div>' +
        '</article>' +
      '</div>';

    var rtCards = root.querySelectorAll('[data-rt-index]');
    for (var k = 0; k < rtCards.length; k++) {
      rtCards[k].onclick = function () {
        st.config.runtime = parseInt(this.getAttribute('data-rt-index'), 10);
        renderEmulator();
        renderChrome();
      };
    }
    if ($('btnPickCustomRt')) $('btnPickCustomRt').onclick = pickCustomRuntime;
    if ($('emuCustomPath')) $('emuCustomPath').oninput = function () { st.config.customRuntime = this.value; renderChrome(); };
    $('emuConsole').onchange = function () { st.config.console = this.value; renderChrome(); };
    $('emuPso').onchange = function () { st.config.psoBudget = this.value; renderChrome(); };
    $('emuWorkers').onchange = function () { st.config.workers = this.value; renderChrome(); };
    if ($('emuVrs')) $('emuVrs').onchange = function () { st.config.vrs = this.value; renderChrome(); };

    bindSegmented('emuDisplaySeg', function (val) { st.config.display = val; renderChrome(); });
    bindSwitch('swSkipIntro', function (v) { st.config.skipIntro = v; renderChrome(); });
    bindSwitch('swAmdWave32', function (v) { st.config.amdWave32 = v; renderChrome(); });
    bindSwitch('swRayTracing', function (v) { st.config.rayTracing = v; renderChrome(); });
    $('btnEmuSave').onclick = saveLauncherConfig;
  }

  /* =========================================================================
     PAGE 3: GRÁFICOS (F10) — All 28 settings.ini keys + Search + Diff + Estimator
     ========================================================================= */
  function renderGraphics() {
    var root = $('page-graficos');
    var supported = S.isSettingsIniSupportedByRuntime();
    var diffs = S.getGraphicsDiff();
    var est = S.estimateGraphicsImpact();
    var query = (st.gfxSearch || '').trim().toLowerCase();

    var groupsHtml = '';
    var hiddenCount = 0;
    var visibleCount = 0;

    for (var gIdx = 0; gIdx < S.GRAPHICS_GROUPS.length; gIdx++) {
      var grp = S.GRAPHICS_GROUPS[gIdx];
      var itemsHtml = '';
      for (var i = 0; i < S.GRAPHICS_SCHEMA.length; i++) {
        var item = S.GRAPHICS_SCHEMA[i];
        if (item.group !== grp.id) continue;
        if (!S.isGraphicsOptionVisible(item)) { hiddenCount++; continue; }
        if (query && item.label.toLowerCase().indexOf(query) === -1 && item.key.toLowerCase().indexOf(query) === -1) continue;

        visibleCount++;
        var curVal = st.graphicsDraft[item.key] || 'default';
        var savedVal = st.graphicsSaved[item.key] || 'default';
        var isDirty = curVal.toLowerCase() !== savedVal.toLowerCase();
        var opts = S.getFilteredOptions(item);

        var ctrlHtml = '';
        if (item.control === 'segmented') {
          ctrlHtml = '<div class="segmented" data-gfx-seg="' + esc(item.key) + '">';
          for (var oi = 0; oi < opts.length; oi++) {
            var o = opts[oi];
            var act = curVal.toLowerCase() === o.toLowerCase();
            ctrlHtml += '<button type="button" data-val="' + esc(o) + '" class="' + (act ? 'active' : '') + '">' + esc(o) + '</button>';
          }
          ctrlHtml += '</div>';
        } else {
          ctrlHtml = '<select class="select" data-gfx-sel="' + esc(item.key) + '">';
          var foundCur = false;
          for (var oj = 0; oj < opts.length; oj++) {
            var ov = opts[oj];
            var sel = curVal.toLowerCase() === ov.toLowerCase();
            if (sel) foundCur = true;
            ctrlHtml += '<option value="' + esc(ov) + '"' + (sel ? ' selected' : '') + '>' + esc(ov) + '</option>';
          }
          if (!foundCur) ctrlHtml += '<option value="' + esc(curVal) + '" selected>' + esc(curVal) + '</option>';
          ctrlHtml += '</select>';
        }

        itemsHtml +=
          '<div class="field gfx-item' + (isDirty ? ' dirty' : '') + '" title="' + esc(item.tip) + '">' +
            '<label class="field-label"><span>' + esc(item.label) + '</span><span class="field-key">' + esc(item.key) + '</span></label>' +
            ctrlHtml +
          '</div>';
      }
      if (itemsHtml) {
        groupsHtml += '<div class="gfx-group"><h3 class="gfx-group-title"><span>' + esc(grp.title) + '</span></h3><div class="gfx-grid">' + itemsHtml + '</div></div>';
      }
    }

    if (!groupsHtml) {
      groupsHtml = '<div class="notice">Nenhuma opção encontrada para "' + esc(st.gfxSearch) + '".</div>';
    }

    var diffHtml = '';
    if (diffs.length > 0) {
      diffHtml = '<div class="mt-12"><div class="small" style="font-weight:700;margin-bottom:6px;color:var(--warn)">Comparação pendente (' + diffs.length + ')</div>' +
        '<table class="data-table"><thead><tr><th>Opção</th><th>Atual</th><th>Proposto</th></tr></thead><tbody>';
      for (var di = 0; di < diffs.length; di++) {
        diffHtml += '<tr><td>' + esc(diffs[di].label) + '</td><td class="mono muted">' + esc(diffs[di].from) + '</td><td class="mono" style="color:var(--accent-secondary)">' + esc(diffs[di].to) + '</td></tr>';
      }
      diffHtml += '</tbody></table></div>';
    }

    var warnHtml = '';
    for (var wi = 0; wi < est.warnings.length; wi++) {
      warnHtml += '<div class="notice warn mt-8">' + I.get('alert') + '<div>' + esc(est.warnings[wi]) + '</div></div>';
    }

    root.innerHTML =
      '<div class="page-head"><div><div class="page-eyebrow">settings.ini · 28 Opções Preservadas</div>' +
        '<h1 class="page-title">Gráficos Avançados (F10)</h1>' +
        '<p class="page-desc">Edita <code>settings.ini</code> preservando comentários e chaves extras. ' + (hiddenCount > 0 ? (hiddenCount + ' opção(ões) incompatível(is) ocultada(s) sem perda.') : '') + '</p>' +
      '</div><div class="row">' +
        '<button class="btn sm" id="btnGfxOpenIni" type="button">' + I.get('external') + ' Abrir .ini</button>' +
        '<button class="btn sm" id="btnGfxRevert" type="button"' + (diffs.length === 0 ? ' disabled' : '') + '>Descartar</button>' +
        '<button class="btn primary sm" id="btnGfxSave" type="button">' + I.get('save') + ' Salvar Gráficos' + (diffs.length ? (' (' + diffs.length + ')') : '') + '</button>' +
      '</div></div>' +

      (!supported
        ? '<div class="notice warn mb-12" style="margin-bottom:14px">' + I.get('alert') +
          '<div><b>Atenção:</b> O emulador selecionado (<b>' + esc(S.getActiveRuntimeKey()) + '</b>) não lê <code>settings.ini</code> do Larp/VODKA diretamente. Você ainda pode editar/salvar o arquivo para quando usar LarpCity, larp-amd ou VODKA.</div></div>'
        : '') +

      '<div class="grid-12">' +
        '<div class="span-8">' +
          '<article class="card">' +
            '<div class="row-between" style="margin-bottom:14px">' +
              '<div class="input-row" style="flex:1;min-width:220px">' +
                '<input class="input" id="gfxSearchInput" type="text" placeholder="Buscar por nome ou chave INI (ex.: upscaler, shadow, taa)..." value="' + esc(st.gfxSearch) + '">' +
              '</div>' +
              '<div class="row">' +
                '<button class="btn sm" data-preset="gpu-ideal" type="button">GPU Ideal</button>' +
                '<button class="btn sm" data-preset="desempenho" type="button">Desempenho</button>' +
                '<button class="btn sm" data-preset="equilibrado" type="button">Equilibrado</button>' +
                '<button class="btn sm" data-preset="qualidade" type="button">Qualidade</button>' +
                '<button class="btn sm" data-preset="padroes" type="button">Padrões</button>' +
              '</div>' +
            '</div>' +
            groupsHtml +
          '</article>' +
        '</div>' +

        // Impact Estimator Sticky Side Panel
        '<div class="span-4">' +
          '<article class="card sticky-panel">' +
            '<div class="card-head"><h2 class="card-title">' + I.get('chart') + ' Impacto Estimado</h2>' +
            '<span class="pill small info">Estimativa</span></div>' +
            '<p class="small muted" style="margin-top:0">Cálculo heurístico baseado em resolução, texturas, qualidade e multiplicador FG — não substitui benchmark real em jogo.</p>' +
            '<div class="mt-12">' +
              '<div class="row-between"><span class="small muted">VRAM estimada</span><span class="small mono">' + (est.calibrated ? (est.vramPct + '% de ' + est.vramCapText) : 'Hardware N/D') + '</span></div>' +
              '<div class="metric-big">' + esc(est.vramText) + '</div>' +
              '<div class="meter"><div class="meter-fill ' + esc(est.vramSeverity) + '" style="width:' + est.vramPct + '%"></div></div>' +
            '</div>' +
            '<div class="kpi-pair">' +
              '<div class="kpi-box"><span class="k">FPS Base Est.</span><span class="v">' + esc(est.fpsBaseText) + '</span></div>' +
              '<div class="kpi-box"><span class="k">Com Frame Gen</span><span class="v" style="color:var(--accent-secondary)">' + esc(est.fpsFgText) + '</span></div>' +
            '</div>' +
            '<div class="row-between mt-12"><span class="small muted">Peso esperado</span><span class="pill small">' + esc(est.impactLevel) + '</span></div>' +
            warnHtml +
            diffHtml +
          '</article>' +
        '</div>' +
      '</div>';

    var searchEl = $('gfxSearchInput');
    searchEl.oninput = function () {
      st.gfxSearch = this.value;
      var pos = this.selectionStart;
      renderGraphics();
      var el2 = $('gfxSearchInput');
      if (el2) { el2.focus(); el2.setSelectionRange(pos, pos); }
    };

    var presetBtns = root.querySelectorAll('[data-preset]');
    for (var pi = 0; pi < presetBtns.length; pi++) {
      presetBtns[pi].onclick = function () {
        var name = this.getAttribute('data-preset');
        var vals = S.buildPresetValues(name);
        for (var k in vals) if (Object.prototype.hasOwnProperty.call(vals, k)) st.graphicsDraft[k] = vals[k];
        renderGraphics();
        toast('Preset "' + name + '" aplicado no rascunho. Clique em Salvar Gráficos para gravar.', 'info');
      };
    }

    var segs = root.querySelectorAll('[data-gfx-seg]');
    for (var si = 0; si < segs.length; si++) {
      (function (seg) {
        var key = seg.getAttribute('data-gfx-seg');
        var btns = seg.querySelectorAll('button');
        for (var bi = 0; bi < btns.length; bi++) {
          btns[bi].onclick = function () {
            st.graphicsDraft[key] = this.getAttribute('data-val');
            renderGraphics();
          };
        }
      })(segs[si]);
    }

    var sels = root.querySelectorAll('[data-gfx-sel]');
    for (var sj = 0; sj < sels.length; sj++) {
      sels[sj].onchange = function () {
        st.graphicsDraft[this.getAttribute('data-gfx-sel')] = this.value;
        renderGraphics();
      };
    }

    $('btnGfxOpenIni').onclick = function () { B.call('graphics.openIni', {}).catch(showErr); };
    $('btnGfxRevert').onclick = function () {
      st.graphicsDraft = Object.assign({}, st.graphicsSaved);
      renderGraphics();
      toast('Alterações gráficas descartadas.', 'info');
    };
    $('btnGfxSave').onclick = saveGraphicsConfig;
  }

  /* =========================================================================
     PAGE 4: MODS & SUITE LEONIDA
     ========================================================================= */
  function renderMods() {
    var root = $('page-mods');
    var cfg = st.config || {};
    var suite = st.suite || {};
    var menyooOn = cfg.modMenu === 0 || cfg.modMenu === 3;

    var cardsHtml = '';
    for (var i = 0; i < st.modModes.length; i++) {
      var m = st.modModes[i];
      var act = cfg.modMenu === m.index;
      cardsHtml +=
        '<button type="button" class="choice-card' + (act ? ' active' : '') + '" data-mod-index="' + m.index + '">' +
          '<div class="choice-card-top">' +
            '<span class="choice-card-title">' + esc(m.name) + '</span>' +
            (act ? '<span class="pill small ok">' + I.get('check') + ' Ativo</span>' : '') +
          '</div>' +
          '<div class="choice-card-desc">' + esc(m.description) + '</div>' +
          '<div class="pill-row"><span class="pill small info">' + esc(m.shortcut) + '</span></div>' +
        '</button>';
    }

    var hkOpts = S.HOTKEYS.map(function (h) {
      return '<option value="' + esc(h.value) + '"' + (cfg.hotkey === h.value ? ' selected' : '') + '>' + esc(h.label) + '</option>';
    }).join('');
    var langOpts = S.LANGUAGES.map(function (l) {
      return '<option value="' + esc(l.value) + '"' + (cfg.language === l.value ? ' selected' : '') + '>' + esc(l.label) + '</option>';
    }).join('');

    root.innerHTML =
      '<div class="page-head"><div><div class="page-eyebrow">Seleção Exclusiva · Zero Sobreposição</div>' +
        '<h1 class="page-title">Mods &amp; Suite Leonida</h1>' +
        '<p class="page-desc">Alternância automática e reversível da cadeia DXGI (Controller Icons → Menyoo DX12 → MarketEmpireSensor) e ViceHook/VISE.</p>' +
      '</div><button class="btn primary" id="btnModSave" type="button">' + I.get('save') + ' Salvar Preferências de Mods</button></div>' +

      '<div class="grid-12">' +
        '<article class="card span-12">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('layers') + ' Mod Menu Ativo</h2></div>' +
          '<div class="choice-grid">' + cardsHtml + '</div>' +
          '<div class="grid-12 mt-16">' +
            '<div class="field span-6"><label class="field-label" for="modHotkey">Tecla do Menyoo</label>' +
              '<select class="select" id="modHotkey"' + (!menyooOn ? ' disabled' : '') + '>' + hkOpts + '</select></div>' +
            '<div class="field span-6"><label class="field-label" for="modLang">Idioma (Menyoo &amp; Larp)</label>' +
              '<select class="select" id="modLang">' + langOpts + '</select></div>' +
          '</div>' +
        '</article>' +

        '<article class="card span-7">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('sparkles') + ' Suite Leonida &amp; Complementos</h2></div>' +
          '<div class="pill-row">' +
            '<span class="pill ' + (suite.hasMarketEmpirePlugin ? 'ok' : 'warn') + '">' + I.get(suite.hasMarketEmpirePlugin ? 'check' : 'alert') + ' MarketEmpire v3.1</span>' +
            '<span class="pill ' + (suite.hasMediaRadioDll ? 'ok' : 'warn') + '">' + I.get(suite.hasMediaRadioDll ? 'check' : 'alert') + ' MediaRadio</span>' +
            '<span class="pill ' + (suite.hasVise ? 'ok' : 'warn') + '">' + I.get(suite.hasVise ? 'check' : 'alert') + ' VISE v0.5.0</span>' +
            '<span class="pill ' + (suite.hasHdr ? 'ok' : 'warn') + '">' + I.get(suite.hasHdr ? 'check' : 'alert') + ' hdr-larp v1.3.0</span>' +
            '<span class="pill ' + (suite.hasIcons ? 'ok' : 'warn') + '">' + I.get(suite.hasIcons ? 'check' : 'alert') + ' Controller Icons v0.8.11</span>' +
          '</div>' +
          '<div class="row mt-16">' +
            '<button class="btn" id="btnModMarket" type="button"' + (!suite.hasMarketEmpireApp ? ' disabled' : '') + '>' + I.get('chart') + ' Abrir MarketEmpire v3.1</button>' +
            '<button class="btn" id="btnModRadio" type="button"' + (!suite.hasMediaRadioApp ? ' disabled' : '') + '>' + I.get('radio') + ' Abrir MediaRadio</button>' +
            '<button class="btn" id="btnModIcons" type="button"' + (!suite.hasIcons ? ' disabled' : '') + '>' + I.get('gamepad') + ' Instalar Ícones Controle</button>' +
          '</div>' +
        '</article>' +

        '<article class="card span-5">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('gamepad') + ' Guia Rápido de Atalhos</h2></div>' +
          '<div class="small" style="display:flex;flex-direction:column;gap:8px;color:var(--text-secondary)">' +
            '<div><b>Menyoo DX12 v4.1.2:</b> <span class="mono">F8</span> (teclado) ou <span class="mono">RB + D-Pad Baixo</span></div>' +
            '<div><b>Larp / VODKA:</b> <span class="mono">F10</span> Menu Gráfico · <span class="mono">F9</span> HUD FPS/VRAM</div>' +
            '<div><b>Kerosene / VISE:</b> <span class="mono">F4</span> · <span class="mono">RB+Esq</span> (Kerosene) / <span class="mono">L1+Dir</span> (VISE)</div>' +
            '<div><b>MarketEmpire v3.1:</b> <span class="mono">F6 / F7</span> Carteira &amp; Lojas</div>' +
            '<div><b>Darner / Nextena:</b> <span class="mono">F1</span> Config · <span class="mono">Alt+Enter</span> Tela Cheia</div>' +
          '</div>' +
        '</article>' +
      '</div>';

    var modCards = root.querySelectorAll('[data-mod-index]');
    for (var mi = 0; mi < modCards.length; mi++) {
      modCards[mi].onclick = function () {
        st.config.modMenu = parseInt(this.getAttribute('data-mod-index'), 10);
        renderMods();
        renderChrome();
      };
    }
    $('modHotkey').onchange = function () { st.config.hotkey = this.value; renderChrome(); };
    $('modLang').onchange = function () { st.config.language = this.value; renderChrome(); };
    $('btnModSave').onclick = saveLauncherConfig;
    $('btnModMarket').onclick = function () { launchSuiteApp('market'); };
    $('btnModRadio').onclick = function () { launchSuiteApp('radio'); };
    $('btnModIcons').onclick = function () { launchSuiteApp('icons'); };
  }

  /* =========================================================================
     PAGE 5: SAVES & MANUTENÇÃO
     ========================================================================= */
  function renderSaves() {
    var root = $('page-saves');
    var hw = st.hardware || {};
    var caches = st.caches || { cache: { exists: false, bytes: 0, path: '' }, cacheVodka: { exists: false, bytes: 0, path: '' } };

    var saveRows = '';
    if (!st.saves.length) {
      saveRows = '<tr><td colspan="4" class="muted">Nenhum diretório de save detectado ainda. Use "Importar pasta manual" para selecionar um save.</td></tr>';
    } else {
      for (var i = 0; i < st.saves.length; i++) {
        var sv = st.saves[i];
        var actions = '';
        if (sv.isCurrent) {
          actions = '<button class="btn sm" data-save-backup="' + esc(sv.id) + '" type="button">Criar Backup</button>';
        } else {
          actions = '<button class="btn sm primary" data-save-restore="' + esc(sv.id) + '" type="button">' + (sv.isBackup ? 'Restaurar' : 'Importar') + '</button>';
        }
        if (sv.deletable) {
          actions += ' <button class="btn sm danger" data-save-delete="' + esc(sv.id) + '" type="button">' + I.get('trash') + '</button>';
        }
        saveRows +=
          '<tr>' +
            '<td><b>' + esc(sv.label) + '</b> ' +
              (sv.isNewest ? '<span class="pill small ok">Mais recente</span>' : '') +
              (sv.isCurrent ? ' <span class="pill small info">Ativo</span>' : '') +
              '<div class="small muted mono">' + esc(sv.titleId || '7952987A') + ' · ' + sv.fileCount + ' arq.</div></td>' +
            '<td class="small muted" title="' + esc(sv.path) + '">' + esc(sv.origin) + '</td>' +
            '<td class="small">' + esc(sv.modifiedDisplay) + '<div class="muted">' + formatBytes(sv.sizeBytes) + '</div></td>' +
            '<td style="text-align:right;white-space:nowrap">' + actions + '</td>' +
          '</tr>';
      }
    }

    var totalBoth = (caches.cache.bytes || 0) + (caches.cacheVodka.bytes || 0);

    root.innerHTML =
      '<div class="page-head"><div><div class="page-eyebrow">Integridade &amp; Sistema</div>' +
        '<h1 class="page-title">Saves &amp; Manutenção</h1>' +
        '<p class="page-desc">Backup automático antes de qualquer sobrescrita. Limpeza seletiva de caches validada no backend C#.</p>' +
      '</div><div class="row">' +
        '<button class="btn sm" id="btnRefreshSaves" type="button">' + I.get('refresh') + ' Atualizar lista</button>' +
        '<button class="btn primary sm" id="btnImportManualSave" type="button">' + I.get('folder') + ' Importar pasta manual</button>' +
      '</div></div>' +

      '<div class="grid-12">' +
        '<article class="card span-8">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('harddrive') + ' Gerenciador Visual de Saves</h2></div>' +
          '<table class="data-table"><thead><tr><th>Save</th><th>Origem</th><th>Data / Tamanho</th><th style="text-align:right">Ações</th></tr></thead>' +
          '<tbody>' + saveRows + '</tbody></table>' +
          '<div class="notice info mt-12">' + I.get('shield') +
            '<div>Qualquer importação ou restauração cria automaticamente um backup <code>saves_backup_&lt;data&gt;</code> antes de substituir o save ativo.</div></div>' +
        '</article>' +

        '<article class="card span-4">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('trash') + ' Limpeza Seletiva de Cache</h2></div>' +
          '<div class="field"><label class="field-label" for="cacheTargetSel">Diretório alvo</label>' +
            '<select class="select" id="cacheTargetSel">' +
              '<option value="cache"' + (st.selectedCacheTarget === 'cache' ? ' selected' : '') + '>cache\\ — Shaders gerais (' + formatBytes(caches.cache.bytes) + ')</option>' +
              '<option value="cache_vodka"' + (st.selectedCacheTarget === 'cache_vodka' ? ' selected' : '') + '>cache_vodka\\ — Somente VODKA (' + formatBytes(caches.cacheVodka.bytes) + ')</option>' +
              '<option value="both"' + (st.selectedCacheTarget === 'both' ? ' selected' : '') + '>Ambos os caches (' + formatBytes(totalBoth) + ')</option>' +
            '</select></div>' +
          '<div class="small muted mono mt-8" style="word-break:break-all">' +
            esc(st.selectedCacheTarget === 'cache' ? caches.cache.path : (st.selectedCacheTarget === 'cache_vodka' ? caches.cacheVodka.path : (caches.cache.path + ' + ' + caches.cacheVodka.path))) +
          '</div>' +
          '<button class="btn danger mt-12" style="width:100%" id="btnClearCacheConfirm" type="button">' + I.get('trash') + ' Limpar Cache Selecionado</button>' +
          '<p class="small muted mt-8">Seus saves em <code>data\\</code> e configurações nunca são tocados.</p>' +

          '<hr style="border:0;border-top:1px solid var(--border-subtle);margin:14px 0">' +
          '<h3 class="card-title" style="font-size:13.5px;margin-bottom:10px">' + I.get('shield') + ' Ferramentas do Sistema</h3>' +
          '<div class="row">' +
            '<button class="btn sm" id="btnMaintTdr" type="button">TDR 15s (Admin)</button>' +
            (hw.isNvidia ? '<button class="btn sm" id="btnMaintHeapNv" type="button">Heap NV (' + (hw.nvidiaHeapMb || 2048) + 'M)</button>' : '') +
            '<button class="btn sm" id="btnMaintLogs" type="button">' + I.get('folder') + ' Abrir Logs</button>' +
          '</div>' +
        '</article>' +

        '<article class="card span-12">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('cpu') + ' Diagnóstico Completo de Hardware</h2></div>' +
          '<div class="pill-row">' +
            '<span class="pill">GPU: ' + esc(hw.gpuName || 'Desconhecida') + '</span>' +
            '<span class="pill">Vendor: ' + esc(hw.vendorTag || 'N/D') + '</span>' +
            '<span class="pill">Arch: ' + esc(hw.gpuArch || 'N/D') + '</span>' +
            '<span class="pill">VRAM: ' + (hw.vramGb > 0 ? (hw.vramGb.toFixed(1) + ' GB') : 'N/D') + '</span>' +
            '<span class="pill">RAM: ' + (hw.ramGb > 0 ? (hw.ramGb.toFixed(1) + ' GB') : 'N/D') + '</span>' +
            '<span class="pill">Commit: ' + (hw.commitLimitGb > 0 ? (hw.commitLimitGb.toFixed(1) + ' GB') : 'N/D') + '</span>' +
            '<span class="pill">CPU: ' + (hw.cpuThreads || '?') + ' threads</span>' +
            '<span class="pill ' + (hw.tdrDelay >= 10 ? 'ok' : 'warn') + '">TDR: ' + (hw.tdrDelay >= 0 ? hw.tdrDelay + 's' : 'N/D') + '</span>' +
            '<span class="pill">HAGS: ' + (hw.hagsKnown ? (hw.hagsEnabled ? 'ON' : 'OFF') : 'N/D') + '</span>' +
          '</div>' +
        '</article>' +
      '</div>';

    $('btnRefreshSaves').onclick = refreshSavesAndCaches;
    $('btnImportManualSave').onclick = function () {
      B.call('saves.import', { manual: true }, 60000)
        .then(function (res) {
          if (res && res.cancelled) return;
          toast(res.message || 'Save importado com backup prévio.', 'ok');
          refreshSavesAndCaches();
        }).catch(showErr);
    };

    var bkpBtns = root.querySelectorAll('[data-save-backup]');
    for (var bi = 0; bi < bkpBtns.length; bi++) {
      bkpBtns[bi].onclick = function () {
        B.call('saves.backup', {}, 30000).then(function (r) {
          toast('Backup criado: ' + r.backupName, 'ok');
          refreshSavesAndCaches();
        }).catch(showErr);
      };
    }

    var restBtns = root.querySelectorAll('[data-save-restore]');
    for (var ri = 0; ri < restBtns.length; ri++) {
      restBtns[ri].onclick = function () {
        var id = this.getAttribute('data-save-restore');
        var sv = findSaveById(id);
        if (!sv) return;
        showConfirm({
          title: 'Importar / Restaurar Save',
          message: 'Um backup automático do save ativo será criado antes de copiar os arquivos de:\n',
          codeBlock: sv.path + ' (' + sv.fileCount + ' arquivos · ' + formatBytes(sv.sizeBytes) + ')',
          confirmText: 'Criar Backup e Restaurar',
          onConfirm: function () {
            B.call('saves.restore', { saveId: id }, 45000).then(function (r) {
              toast(r.message || 'Save restaurado com sucesso.', 'ok');
              refreshSavesAndCaches();
            }).catch(showErr);
          }
        });
      };
    }

    var delBtns = root.querySelectorAll('[data-save-delete]');
    for (var di = 0; di < delBtns.length; di++) {
      delBtns[di].onclick = function () {
        var id = this.getAttribute('data-save-delete');
        var sv = findSaveById(id);
        if (!sv) return;
        showConfirm({
          title: 'Excluir Backup de Save',
          danger: true,
          message: 'Tem certeza que deseja excluir permanentemente este backup? Esta ação não pode ser desfeita.',
          codeBlock: sv.path + ' (' + formatBytes(sv.sizeBytes) + ')',
          confirmText: 'Excluir permanentemente',
          onConfirm: function () {
            B.call('saves.delete', { saveId: id }, 20000).then(function () {
              toast('Backup excluído.', 'ok');
              refreshSavesAndCaches();
            }).catch(showErr);
          }
        });
      };
    }

    $('cacheTargetSel').onchange = function () { st.selectedCacheTarget = this.value; renderSaves(); };
    $('btnClearCacheConfirm').onclick = function () {
      var target = st.selectedCacheTarget;
      var targetPath = target === 'cache' ? caches.cache.path : (target === 'cache_vodka' ? caches.cacheVodka.path : (caches.cache.path + '\n' + caches.cacheVodka.path));
      var targetSize = target === 'cache' ? caches.cache.bytes : (target === 'cache_vodka' ? caches.cacheVodka.bytes : totalBoth);
      showConfirm({
        title: 'Confirmar Limpeza de Cache',
        danger: true,
        message: 'Somente o(s) diretório(s) de cache listado(s) abaixo será(ão) limpo(s). Seus saves em data\\ não serão alterados.',
        codeBlock: targetPath + '\nTamanho total: ' + formatBytes(targetSize),
        confirmText: 'Limpar Cache Agora',
        onConfirm: function () {
          B.call('cache.clear', { target: target }, 30000).then(function (r) {
            toast(r.message || 'Cache limpo com sucesso.', 'ok');
            refreshSavesAndCaches();
          }).catch(showErr);
        }
      });
    };

    $('btnMaintTdr').onclick = function () {
      B.call('maintenance.tdr', {}, 60000).then(function (r) {
        if (r && r.hardware) st.hardware = r.hardware;
        toast(r.message || 'TDR atualizado.', r.ok === false ? 'warn' : 'ok');
        renderSaves();
        renderChrome();
      }).catch(showErr);
    };
    if ($('btnMaintHeapNv')) {
      $('btnMaintHeapNv').onclick = function () {
        B.call('maintenance.heapNv', {}, 60000).then(function (r) {
          toast(r.message || 'Perfil NVIDIA aplicado.', 'ok');
        }).catch(showErr);
      };
    }
    $('btnMaintLogs').onclick = function () { B.call('logs.open', {}).catch(showErr); };
  }

  function findSaveById(id) {
    for (var i = 0; i < st.saves.length; i++) if (st.saves[i].id === id) return st.saves[i];
    return null;
  }

  /* =========================================================================
     PAGE 6: ATUALIZAÇÕES & RADAR UPSTREAM
     ========================================================================= */
  function renderUpdates() {
    var root = $('page-updates');
    var ver = (st.bootstrap && st.bootstrap.version) ? ('v' + st.bootstrap.version) : 'v2.5.0';
    var u = st.updateInfo;

    var statusHtml = 'Aguardando verificação no GitHub...';
    var badgeClass = 'info';
    var badgeLabel = 'Pendente';
    if (u && u.success) {
      if (u.updateAvailable) {
        statusHtml = 'Nova release disponível: <b>' + esc(u.tagName) + '</b> (publicada em ' + esc((u.publishedAt || '').slice(0, 10)) + ')';
        badgeClass = 'warn';
        badgeLabel = 'Atualização disponível';
      } else {
        statusHtml = 'Você está na versão mais recente (<b>' + esc(ver) + '</b> · Release GitHub: ' + esc(u.tagName) + ')';
        badgeClass = 'ok';
        badgeLabel = 'Atualizado';
      }
    } else if (u && !u.success) {
      statusHtml = 'Não foi possível consultar o GitHub: ' + esc(u.error || 'Offline');
      badgeClass = 'err';
      badgeLabel = 'Offline / Erro';
    }

    var radarRows = '';
    if (!st.radarItems.length) {
      radarRows = '<tr><td colspan="4" class="muted">Clique em "Checar Radar Upstream" para consultar as últimas versões oficiais dos emuladores e mods.</td></tr>';
    } else {
      for (var i = 0; i < st.radarItems.length; i++) {
        var it = st.radarItems[i];
        var pillCls = it.error ? 'err' : (it.upToDate ? 'ok' : 'warn');
        var stText = it.error ? ('Erro: ' + it.error) : (it.upToDate ? 'Atualizado' : 'Nova versão upstream');
        radarRows +=
          '<tr>' +
            '<td><b>' + esc(it.name) + '</b></td>' +
            '<td class="mono">' + esc(it.localVersion) + '</td>' +
            '<td class="mono">' + esc(it.remoteVersion || '—') + '</td>' +
            '<td><span class="pill small ' + pillCls + '">' + esc(stText) + '</span></td>' +
          '</tr>';
      }
    }

    root.innerHTML =
      '<div class="page-head"><div><div class="page-eyebrow">GitHub Releases · Integridade SHA-256 + PE</div>' +
        '<h1 class="page-title">Central de Atualizações</h1>' +
        '<p class="page-desc">Atualização 1-clique preservando saves, caches e <code>settings.ini</code>, com verificação SHA-256 automática quando disponível na release.</p>' +
      '</div></div>' +

      '<div class="grid-12">' +
        '<article class="card span-12">' +
          '<div class="card-head">' +
            '<div><h2 class="card-title">' + I.get('refresh') + ' Menyoo Instant Launcher ' + esc(ver) + '</h2>' +
            '<p class="card-sub">' + statusHtml + '</p></div>' +
            '<span class="pill ' + badgeClass + '">' + esc(badgeLabel) + '</span>' +
          '</div>' +
          '<div class="row">' +
            '<button class="btn" id="btnUpdCheckNow" type="button"' + (st.updateDownloading ? ' disabled' : '') + '>' + I.get('refresh') + ' Verificar Agora</button>' +
            '<button class="btn primary" id="btnUpdDownloadNow" type="button"' + (!u || !u.success || !u.exeDownloadUrl || st.updateDownloading ? ' disabled' : '') + '>' +
              I.get('download') + ' ' + (u && u.updateAvailable ? ('Atualizar para ' + esc(u.tagName)) : 'Rebaixar Executável') +
            '</button>' +
            '<button class="btn" id="btnUpdOpenReleases" type="button">' + I.get('external') + ' Abrir Releases no GitHub</button>' +
          '</div>' +
          (st.updateDownloading || st.updateProgress.text
            ? '<div class="mt-12"><div class="small muted">' + esc(st.updateProgress.text) + '</div>' +
              '<div class="prog-track mt-8"><div class="prog-bar" style="width:' + (st.updateProgress.pct || 0) + '%"></div></div></div>'
            : '') +
          '<div class="terminal selectable mt-12" style="max-height:190px">' +
            esc(u && u.success ? (u.body || 'Sem notas adicionais nesta release.') : 'As notas da última release aparecerão aqui após a verificação.') +
          '</div>' +
        '</article>' +

        '<article class="card span-12">' +
          '<div class="card-head">' +
            '<div><h2 class="card-title">' + I.get('sparkles') + ' Radar Upstream de Emuladores &amp; Mods</h2>' +
            '<p class="card-sub">Falhas individuais de rede são isoladas por componente sem travar a interface.</p></div>' +
            '<button class="btn sm" id="btnRadarRun" type="button"' + (st.radarLoading ? ' disabled' : '') + '>' +
              I.get('refresh') + ' ' + (st.radarLoading ? 'Consultando...' : 'Checar Radar Upstream') +
            '</button>' +
          '</div>' +
          '<table class="data-table"><thead><tr><th>Componente</th><th>Local</th><th>Remoto</th><th>Status</th></tr></thead>' +
          '<tbody>' + radarRows + '</tbody></table>' +
        '</article>' +
      '</div>';

    $('btnUpdCheckNow').onclick = function () { checkUpdates(false); };
    $('btnUpdDownloadNow').onclick = function () {
      if (!st.updateInfo || !st.updateInfo.exeDownloadUrl) return;
      showConfirm({
        title: 'Baixar e Instalar ' + st.updateInfo.tagName,
        message: 'Apenas o executável Menyoo_Instant_Launcher.exe será atualizado (com validação PE MZ e SHA-256 quando publicado). Saves, caches e settings.ini serão preservados.',
        confirmText: 'Iniciar Atualização',
        onConfirm: function () {
          st.updateDownloading = true;
          st.updateProgress = { pct: 2, text: 'Iniciando download...' };
          renderUpdates();
          B.call('updates.download', {}, 600000).then(function (r) {
            toast(r.message || 'Atualização concluída. Reiniciando...', 'ok');
          }).catch(function (err) {
            st.updateDownloading = false;
            st.updateProgress = { pct: 0, text: '' };
            renderUpdates();
            showErr(err);
          });
        }
      });
    };
    $('btnUpdOpenReleases').onclick = function () {
      B.call('updates.openReleases', {}).catch(showErr);
    };
    $('btnRadarRun').onclick = runRadar;
  }

  /* =========================================================================
     APPEARANCE CUSTOMIZATION DRAWER (7 Themes + Custom Accent + Low Power)
     ========================================================================= */
  function openAppearanceDrawer() {
    var bd = $('appearanceBackdrop');
    var dr = $('appearanceDrawer');
    var p = st.uiPrefs;

    var themesHtml = S.THEMES.map(function (t) {
      return '<button type="button" class="theme-tile' + (p.theme === t.id ? ' active' : '') + '" data-theme-id="' + t.id + '">' +
        '<span class="theme-dot" style="background:' + t.dot + '"></span><span>' + esc(t.name) + '</span></button>';
    }).join('');

    var swatchHtml = S.ACCENT_SWATCHES.map(function (sw) {
      return '<button type="button" class="swatch' + ((p.accentColor || '').toLowerCase() === sw.color.toLowerCase() ? ' active' : '') + '" data-swatch="' + sw.color + '" style="background:' + sw.color + '" title="' + esc(sw.name) + '"></button>';
    }).join('');

    dr.innerHTML =
      '<div class="row-between"><h2 class="card-title">' + I.get('palette') + ' Aparência da Interface</h2>' +
      '<button class="btn sm icon-only ghost" id="btnCloseAppearance" type="button" aria-label="Fechar">' + I.get('close') + '</button></div>' +
      '<p class="small muted" style="margin:0">Preferências visuais salvas separadamente em <code>launcher-ui.json</code> sem alterar configurações do jogo.</p>' +

      '<div class="field"><label class="field-label">Tema Visual</label><div class="theme-grid">' + themesHtml + '</div></div>' +

      '<div class="field"><label class="field-label">Cor de Destaque (Acento)</label>' +
        '<div class="swatch-row">' + swatchHtml +
        '<input type="color" id="appCustomColor" value="' + esc(p.accentColor || '#FF368F') + '" title="Cor personalizada" style="width:32px;height:32px;border:0;background:transparent;cursor:pointer">' +
        '</div></div>' +

      '<div class="field"><label class="field-label">Densidade da Interface</label>' +
        '<div class="segmented" id="appDensitySeg">' +
          '<button type="button" data-val="comfortable" class="' + (p.density !== 'compact' ? 'active' : '') + '">Confortável</button>' +
          '<button type="button" data-val="compact" class="' + (p.density === 'compact' ? 'active' : '') + '">Compacta</button>' +
        '</div></div>' +

      '<div class="field"><label class="field-label">Intensidade dos Efeitos</label>' +
        '<div class="segmented" id="appEffectsSeg">' +
          '<button type="button" data-val="low" class="' + (p.effectIntensity === 'low' ? 'active' : '') + '">Leve</button>' +
          '<button type="button" data-val="medium" class="' + (p.effectIntensity === 'medium' ? 'active' : '') + '">Média</button>' +
          '<button type="button" data-val="high" class="' + (p.effectIntensity === 'high' ? 'active' : '') + '">Alta</button>' +
        '</div></div>' +

      renderSwitchHtml('swAppAnim', 'Animações de transição', 'Microanimações suaves (140–200 ms).', p.animations !== false) +
      renderSwitchHtml('swAppLowPower', 'Modo de baixo consumo', 'Desativa blur, brilho e animações para mínimo uso de GPU/RAM.', !!p.lowPowerMode) +
      renderSwitchHtml('swAppBanner', 'Exibir banner cinematográfico', 'Mostra a arte vetorial Vice Neon no topo da tela Início.', p.showBanner !== false) +
      renderSwitchHtml('swAppShowIncompat', 'Modo depuração: mostrar opções incompatíveis', 'Exibe todas as opções mesmo quando não aplicáveis à sua GPU/motor.', !!st.showAllIncompatible);

    bd.classList.add('open');
    $('btnCloseAppearance').onclick = function () { bd.classList.remove('open'); };

    var tBtns = dr.querySelectorAll('[data-theme-id]');
    for (var i = 0; i < tBtns.length; i++) {
      tBtns[i].onclick = function () {
        var id = this.getAttribute('data-theme-id');
        st.uiPrefs.theme = id;
        for (var j = 0; j < S.THEMES.length; j++) {
          if (S.THEMES[j].id === id) st.uiPrefs.accentColor = S.THEMES[j].accent;
        }
        applyUiPrefs(true);
        openAppearanceDrawer();
      };
    }

    var sBtns = dr.querySelectorAll('[data-swatch]');
    for (var k = 0; k < sBtns.length; k++) {
      sBtns[k].onclick = function () {
        st.uiPrefs.accentColor = this.getAttribute('data-swatch');
        applyUiPrefs(true);
        openAppearanceDrawer();
      };
    }

    $('appCustomColor').oninput = function () {
      st.uiPrefs.accentColor = this.value;
      applyUiPrefs(true);
    };
    bindSegmented('appDensitySeg', function (v) { st.uiPrefs.density = v; applyUiPrefs(true); });
    bindSegmented('appEffectsSeg', function (v) { st.uiPrefs.effectIntensity = v; applyUiPrefs(true); });
    bindSwitch('swAppAnim', function (v) { st.uiPrefs.animations = v; applyUiPrefs(true); });
    bindSwitch('swAppLowPower', function (v) { st.uiPrefs.lowPowerMode = v; applyUiPrefs(true); });
    bindSwitch('swAppBanner', function (v) { st.uiPrefs.showBanner = v; applyUiPrefs(true); if (st.page === 'inicio') renderHome(); });
    bindSwitch('swAppShowIncompat', function (v) { st.showAllIncompatible = v; renderActivePage(); });
  }

  /* =========================================================================
     HELPERS FOR SWITCHES, SEGMENTED CONTROLS & ACTIONS
     ========================================================================= */
  function renderSwitchHtml(id, title, desc, checked) {
    return '<div class="switch-row">' +
      '<div class="sw-text"><span class="sw-title">' + esc(title) + '</span><span class="sw-desc">' + esc(desc) + '</span></div>' +
      '<button type="button" class="switch" id="' + id + '" role="switch" aria-checked="' + (checked ? 'true' : 'false') + '" aria-label="' + esc(title) + '"></button>' +
      '</div>';
  }

  function bindSwitch(id, onChange) {
    var el = $(id);
    if (!el) return;
    el.onclick = function () {
      var next = el.getAttribute('aria-checked') !== 'true';
      el.setAttribute('aria-checked', next ? 'true' : 'false');
      onChange(next);
    };
  }

  function bindSegmented(id, onChange) {
    var el = $(id);
    if (!el) return;
    var btns = el.querySelectorAll('button');
    for (var i = 0; i < btns.length; i++) {
      btns[i].onclick = function () {
        for (var j = 0; j < btns.length; j++) btns[j].classList.remove('active');
        this.classList.add('active');
        onChange(this.getAttribute('data-val'));
      };
    }
  }

  function showErr(err) {
    toast((err && err.message) ? err.message : String(err), 'err');
  }

  /* Bridge Action Handlers */
  function triggerPlay() {
    if (st.playBusy || st.gameRunning) return;
    st.playBusy = true;
    renderActivePage();
    B.call('config.save', { config: st.config }).then(function () {
      st.savedConfigJson = JSON.stringify(st.config);
      return B.call('play.start', {}, 25000);
    }).then(function (res) {
      st.playBusy = false;
      if (res && res.started) {
        st.gameRunning = true;
        toast('Jogo iniciado: ' + (res.runtimeName || ''), 'ok');
      } else if (res && res.message) {
        toast(res.message, 'warn');
      }
      renderActivePage();
    }).catch(function (err) {
      st.playBusy = false;
      renderActivePage();
      showErr(err);
    });
  }

  function pickGameExe() {
    B.call('game.pick', {}, 60000).then(function (res) {
      if (!res || res.cancelled) return;
      st.config.titleExe = res.titleExe;
      st.config.gameExeName = res.gameExeName;
      st.config.gameValid = res.gameValid;
      st.savedConfigJson = JSON.stringify(st.config);
      toast('Título validado: ' + res.gameExeName, 'ok');
      renderActivePage();
    }).catch(showErr);
  }

  function pickCustomRuntime() {
    B.call('runtime.pick', {}, 60000).then(function (res) {
      if (!res || res.cancelled) return;
      st.config.customRuntime = res.path;
      st.config.runtime = 6;
      if (res.runtimes) st.runtimes = res.runtimes;
      toast('Emulador personalizado selecionado.', 'ok');
      renderActivePage();
    }).catch(showErr);
  }

  function applyAutoConfig() {
    B.call('config.auto', {}).then(function (res) {
      st.config = res.config;
      st.savedConfigJson = JSON.stringify(st.config);
      toast('Auto-configuração aplicada para ' + (st.hardware ? st.hardware.gpuName : 'seu PC') + '.', 'ok');
      renderActivePage();
    }).catch(showErr);
  }

  function saveLauncherConfig() {
    B.call('config.save', { config: st.config }).then(function (res) {
      if (res && res.config) st.config = res.config;
      if (res && res.runtimes) st.runtimes = res.runtimes;
      st.savedConfigJson = JSON.stringify(st.config);
      toast('Configurações do launcher salvas.', 'ok');
      renderActivePage();
    }).catch(showErr);
  }

  function saveGraphicsConfig() {
    B.call('graphics.save', { values: st.graphicsDraft }).then(function (res) {
      st.graphicsSaved = Object.assign({}, res.values || st.graphicsDraft);
      st.graphicsDraft = Object.assign({}, st.graphicsSaved);
      st.graphicsExists = true;
      toast('settings.ini salvo preservando comentários.', 'ok');
      renderActivePage();
    }).catch(showErr);
  }

  function launchSuiteApp(appKey) {
    B.call('suite.launch', { app: appKey }).then(function (r) {
      toast(r.message || 'Aplicativo iniciado.', 'ok');
    }).catch(showErr);
  }

  function saveNamedProfile() {
    var inp = $('homeProfileNewName');
    var name = inp ? inp.value.trim() : '';
    if (!name) return toast('Informe um nome para o perfil.', 'warn');
    B.call('profiles.save', { name: name, config: st.config, graphics: st.graphicsDraft }).then(function (res) {
      st.profiles = res.profiles || [];
      st.activeProfileId = res.activeProfileId || '';
      toast('Perfil "' + name + '" salvo.', 'ok');
      renderHome();
      renderChrome();
    }).catch(showErr);
  }

  function applySelectedProfile() {
    var sel = $('homeProfileSelect');
    var id = sel ? sel.value : '';
    if (!id) return toast('Selecione um perfil para aplicar.', 'warn');
    B.call('profiles.apply', { id: id }).then(function (res) {
      st.config = res.config;
      st.savedConfigJson = JSON.stringify(st.config);
      if (res.graphics) {
        st.graphicsSaved = Object.assign({}, res.graphics);
        st.graphicsDraft = Object.assign({}, res.graphics);
      }
      st.activeProfileId = id;
      toast(res.summary || 'Perfil aplicado.', 'ok');
      renderActivePage();
    }).catch(showErr);
  }

  function renameSelectedProfile() {
    var sel = $('homeProfileSelect');
    var id = sel ? sel.value : '';
    var inp = $('homeProfileNewName');
    var newName = inp ? inp.value.trim() : '';
    if (!id) return toast('Selecione um perfil para renomear.', 'warn');
    if (!newName) return toast('Digite o novo nome no campo acima e clique em Renomear.', 'warn');
    B.call('profiles.rename', { id: id, name: newName }).then(function (res) {
      st.profiles = res.profiles || [];
      toast('Perfil renomeado para "' + newName + '".', 'ok');
      renderHome();
      renderChrome();
    }).catch(showErr);
  }

  function deleteSelectedProfile() {
    var sel = $('homeProfileSelect');
    var id = sel ? sel.value : '';
    if (!id) return toast('Selecione um perfil para excluir.', 'warn');
    showConfirm({
      title: 'Excluir Perfil Nomeado',
      danger: true,
      message: 'Excluir este perfil salvo? Sua configuração ativa atual NÃO será alterada.',
      confirmText: 'Excluir Perfil',
      onConfirm: function () {
        B.call('profiles.delete', { id: id }).then(function (res) {
          st.profiles = res.profiles || [];
          if (st.activeProfileId === id) st.activeProfileId = '';
          toast('Perfil excluído.', 'ok');
          renderHome();
          renderChrome();
        }).catch(showErr);
      }
    });
  }

  function refreshSavesAndCaches() {
    Promise.all([B.call('saves.list', {}), B.call('cache.inspect', {})]).then(function (arr) {
      st.saves = (arr[0] && arr[0].saves) || [];
      st.caches = arr[1] || st.caches;
      if (st.page === 'saves') renderSaves();
    }).catch(showErr);
  }

  function checkUpdates(silent) {
    B.call('updates.check', {}, 20000).then(function (info) {
      st.updateInfo = info;
      renderChrome();
      if (st.page === 'updates') renderUpdates();
      if (!silent && info && info.success) {
        toast(info.updateAvailable ? ('Nova versão disponível: ' + info.tagName) : 'Launcher atualizado.', info.updateAvailable ? 'warn' : 'ok');
      }
    }).catch(function (err) {
      if (!silent) showErr(err);
    });
  }

  function runRadar() {
    if (st.radarLoading) return;
    st.radarLoading = true;
    renderUpdates();
    B.call('radar.check', {}, 45000).then(function (res) {
      st.radarLoading = false;
      st.radarItems = (res && res.items) || [];
      if (st.page === 'updates') renderUpdates();
      toast('Radar upstream concluído.', 'ok');
    }).catch(function (err) {
      st.radarLoading = false;
      if (st.page === 'updates') renderUpdates();
      showErr(err);
    });
  }

  /* =========================================================================
     BOOTSTRAP & EVENT WIRING
     ========================================================================= */
  function wireGlobalEvents() {
    I.hydrate(document);

    var navBtns = document.querySelectorAll('#sidebarNav .nav-btn');
    for (var i = 0; i < navBtns.length; i++) {
      navBtns[i].onclick = function () { setPage(this.getAttribute('data-page')); };
    }

    $('btnToggleSidebar').onclick = function () {
      st.uiPrefs.sidebarCollapsed = !st.uiPrefs.sidebarCollapsed;
      applyUiPrefs(true);
    };
    $('btnOpenAppearance').onclick = openAppearanceDrawer;
    $('topUpdatePill').onclick = function () { setPage('updates'); };
    $('btnBarPlay').onclick = triggerPlay;
    $('btnSwitchLegacy').onclick = function () {
      B.call('ui.fallbackLegacy', {}).catch(showErr);
    };

    $('appearanceBackdrop').onclick = function (e) {
      if (e.target === this) this.classList.remove('open');
    };
    $('modalBackdrop').onclick = function (e) {
      if (e.target === this) this.classList.remove('open');
    };

    // Keyboard shortcuts: Alt+1..6 & Escape
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') {
        $('appearanceBackdrop').classList.remove('open');
        $('modalBackdrop').classList.remove('open');
        return;
      }
      if (e.altKey && !e.ctrlKey && !e.shiftKey) {
        var map = { '1': 'inicio', '2': 'emulador', '3': 'graficos', '4': 'mods', '5': 'saves', '6': 'updates' };
        if (map[e.key]) {
          e.preventDefault();
          setPage(map[e.key]);
        }
      }
    });

    // Push events from C# Host
    B.on('play.log', function (p) {
      if (!p || !p.line) return;
      st.logs.push(p.line);
      if (st.logs.length > 250) st.logs = st.logs.slice(-180);
      var box = $('homeLogBox');
      if (box) {
        box.textContent = st.logs.join('\n');
        box.scrollTop = box.scrollHeight;
      }
    });

    B.on('play.exited', function (p) {
      st.gameRunning = false;
      st.playBusy = false;
      document.documentElement.setAttribute('data-game-suspended', 'false');
      renderActivePage();
      if (p && p.dxgiHint) {
        toast(p.dxgiHint, 'warn');
      }
    });

    B.on('ui.suspend', function (p) {
      document.documentElement.setAttribute('data-game-suspended', (p && p.suspended) ? 'true' : 'false');
    });

    B.on('update.progress', function (p) {
      if (!p) return;
      st.updateProgress = { pct: p.pct || 0, text: p.text || '' };
      if (st.page === 'updates') renderUpdates();
    });
  }

  function bootstrap() {
    wireGlobalEvents();
    if (!B.isNative) {
      toast('Modo offline sem host WebView2: conecte via Menyoo_Instant_Launcher.exe.', 'warn');
      return;
    }

    B.call('app.bootstrap', {}, 20000).then(function (data) {
      st.loading = false;
      st.bootstrap = data;
      st.hardware = data.hardware;
      st.config = data.config;
      st.savedConfigJson = JSON.stringify(data.config);
      st.runtimes = data.runtimes || [];
      st.modModes = data.modModes || [];
      st.suite = data.suite || {};
      st.graphicsSaved = Object.assign({}, data.graphics || {});
      st.graphicsDraft = Object.assign({}, data.graphics || {});
      st.graphicsPath = data.graphicsPath || '';
      st.graphicsExists = !!data.graphicsExists;
      st.profiles = data.profiles || [];
      st.activeProfileId = data.activeProfileId || '';
      if (data.uiPrefs) st.uiPrefs = Object.assign(st.uiPrefs, data.uiPrefs);
      st.saves = data.saves || [];
      st.caches = data.caches || null;
      st.logs = data.logs || [];

      applyUiPrefs(false);
      global.__viceBootstrapped = true;
      renderActivePage();
      checkUpdates(true);
    }).catch(function (err) {
      showErr(err);
    });
  }

  /* Public test hook for automated UI/screenshot verification (read-only navigation) */
  global.__viceUi = {
    setPage: setPage,
    openAppearance: openAppearanceDrawer,
    closeAppearance: function () { $('appearanceBackdrop').classList.remove('open'); }
  };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bootstrap);
  } else {
    bootstrap();
  }
})(window);
