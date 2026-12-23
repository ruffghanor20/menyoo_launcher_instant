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
    var ver = (st.bootstrap && st.bootstrap.version) ? ('v' + st.bootstrap.version) : 'v2.7.0';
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
            '<div class="field span-12"><label class="field-label" for="emuStreamBudget">Orçamento de Streaming (VRAM/RAM)</label>' +
              '<select class="select" id="emuStreamBudget">' +
                '<option value="0"' + ((!cfg.streamBudget || cfg.streamBudget === '0') ? ' selected' : '') + '>Padrão do Console (Recomendado em 16 GB VRAM)</option>' +
                '<option value="2000"' + (cfg.streamBudget === '2000' ? ' selected' : '') + '>2000 MB (GPUs 8 GB / Economia Máxima de RAM)</option>' +
                '<option value="2500"' + (cfg.streamBudget === '2500' ? ' selected' : '') + '>2500 MB (Equilibrado 8–12 GB VRAM)</option>' +
                '<option value="3000"' + (cfg.streamBudget === '3000' ? ' selected' : '') + '>3000 MB (Sessões Longas em 16 GB RAM)</option>' +
                '<option value="3500"' + (cfg.streamBudget === '3500' ? ' selected' : '') + '>3500 MB (Series S Próximo ao Padrão)</option>' +
                '<option value="4000"' + (cfg.streamBudget === '4000' ? ' selected' : '') + '>4000 MB (Alto — 12+ GB VRAM)</option>' +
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
              ? renderSwitchHtml('swAmdWave32', 'AMD Wave32 (FSR 4/3.1 Auto)', 'Força Wave32 em AMD RDNA 2/3 e deixa o emulador selecionar FSR 4.1.2 automaticamente (fallback FSR 3.1.6).', !!cfg.amdWave32)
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
            (hw.isNvidia || st.showAllIncompatible
              ? renderSwitchHtml('swMfgSm86', 'MFG Super Motion (dlssg_sm86 — RTX 20/30)', 'Desbloqueia DLSS Frame Generation 2x–4x em placas RTX 2000/3000 (requer HAGS ligado no Windows) + DLSS Preset K.', !!cfg.mfgSm86) +
                (!hw.hagsEnabled && cfg.mfgSm86
                  ? '<div class="notice warn">' + I.get('alert') +
                      '<div><b>HAGS desligado:</b> O <code>dlssg_sm86</code> requer <b>Agendamento de GPU acelerado por hardware (HAGS)</b> ligado nas Configurações do Windows + reinício do PC.</div></div>'
                  : '') +
                '<div class="notice info">' + I.get('sparkles') +
                  '<div><b>GPU NVIDIA detectada:</b> DLSS Preset K ativo automaticamente. Use <b>Heap NV</b> em Saves &amp; Manutenção caso ocorra erro -2005270523.</div></div>'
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
    if ($('emuStreamBudget')) $('emuStreamBudget').onchange = function () { st.config.streamBudget = this.value; renderChrome(); };
    if ($('emuVrs')) $('emuVrs').onchange = function () { st.config.vrs = this.value; renderChrome(); };

    bindSegmented('emuDisplaySeg', function (val) { st.config.display = val; renderChrome(); });
    bindSwitch('swSkipIntro', function (v) { st.config.skipIntro = v; renderChrome(); });
    bindSwitch('swAmdWave32', function (v) { st.config.amdWave32 = v; renderChrome(); });
    bindSwitch('swRayTracing', function (v) { st.config.rayTracing = v; renderChrome(); });
    bindSwitch('swMfgSm86', function (v) { st.config.mfgSm86 = v; renderEmulator(); renderChrome(); });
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
      '<div class="page-head"><div><div class="page-eyebrow">settings.ini · 48 Opções Preservadas</div>' +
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
                '<button class="btn sm primary" data-preset="ultra-fps" type="button">Ultra FPS (RT Leve)</button>' +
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
            '<span class="pill ' + (suite.hasMarketEmpirePlugin ? 'ok' : 'warn') + '">' + I.get(suite.hasMarketEmpirePlugin ? 'check' : 'alert') + ' MarketEmpire v3.2 (BuckMe $1B)</span>' +
            '<span class="pill ' + (suite.hasMediaRadioDll ? 'ok' : 'warn') + '">' + I.get(suite.hasMediaRadioDll ? 'check' : 'alert') + ' MediaRadio</span>' +
            '<span class="pill ' + (suite.hasVise ? 'ok' : 'warn') + '">' + I.get(suite.hasVise ? 'check' : 'alert') + ' VISE v0.9.8</span>' +
            '<span class="pill ' + (suite.viEmotesInActiveRuntime ? 'ok' : (suite.hasViEmotes ? 'info' : 'warn')) + '">' + I.get(suite.viEmotesInActiveRuntime ? 'check' : 'alert') + ' VI-Emotes v2.0.1</span>' +
            '<span class="pill ' + (suite.hasHdr ? 'ok' : 'warn') + '">' + I.get(suite.hasHdr ? 'check' : 'alert') + ' hdr-larp v1.5.0</span>' +
            '<span class="pill ' + (suite.hasIcons ? 'ok' : 'warn') + '">' + I.get(suite.hasIcons ? 'check' : 'alert') + ' Controller Icons v0.8.11</span>' +
            '<span class="pill ' + (suite.hasPandaMart ? 'ok' : 'warn') + '">' + I.get(suite.hasPandaMart ? 'check' : 'alert') + ' PandaMart v6.5</span>' +
          '</div>' +
          '<div class="row mt-16">' +
            '<button class="btn" id="btnModMarket" type="button"' + (!suite.hasMarketEmpireApp ? ' disabled' : '') + '>' + I.get('chart') + ' Abrir MarketEmpire v3.2</button>' +
            '<button class="btn" id="btnModRadio" type="button"' + (!suite.hasMediaRadioApp ? ' disabled' : '') + '>' + I.get('radio') + ' Abrir MediaRadio</button>' +
            '<button class="btn" id="btnModIcons" type="button"' + (!suite.hasIcons ? ' disabled' : '') + '>' + I.get('gamepad') + ' Instalar Ícones Controle</button>' +
            '<button class="btn" id="btnInstallViEmotes" type="button">' + I.get('download') + ' ' + (suite.viEmotesInActiveRuntime ? 'Sincronizar VI-Emotes v2.0.1' : 'Instalar VI-Emotes v2.0.1') + '</button>' +
          '</div>' +
        '</article>' +

        '<article class="card span-5">' +
          '<div class="card-head"><h2 class="card-title">' + I.get('gamepad') + ' Guia Rápido de Atalhos</h2></div>' +
          '<div class="small" style="display:flex;flex-direction:column;gap:8px;color:var(--text-secondary)">' +
            '<div><b>Menyoo DX12 v4.1.2:</b> <span class="mono">F8</span> (teclado) ou <span class="mono">RB + D-Pad Baixo</span></div>' +
            '<div><b>Larp / VODKA:</b> <span class="mono">F10</span> Menu Gráfico · <span class="mono">F9</span> HUD FPS/VRAM</div>' +
            '<div><b>Kerosene / VISE:</b> <span class="mono">F4</span> · <span class="mono">RB+Esq</span> (Kerosene) / <span class="mono">L1+Dir</span> (VISE)</div>' +
            '<div><b>MarketEmpire v3.2:</b> <span class="mono">F6 / F7</span> Carteira &amp; Lojas (BuckMe $1B)</div>' +
            '<div><b>VI-Emotes v2.0.1:</b> Segurar <span class="mono">B</span> ou <span class="mono">D-Pad Esq</span> · <span class="mono">Y / Triângulo</span> Party Mode</div>' +
            '<div><b>Webshooters 1.0.5:</b> <span class="mono">LB + D-Pad Dir</span> (ou <span class="mono">F8</span>) · Segurar <span class="mono">RT / Botão Esq</span> para lançar teia</div>' +
            '<div><b>Home Sweet Home v0.4.1:</b> <span class="mono">Ctrl+Shift+F8 / F12</span> ativar/menu · <span class="mono">Ctrl+Shift+F11</span> desativar</div>' +
            '<div><b>The Contractor v2.0-beta.9.1:</b> Celular → <b>Contractor</b> · Segurar <span class="mono">B</span> Disfarce · <span class="mono">H / J</span> Iscas</div>' +
            '<div><b>enRAGE VI (Nêmesis):</b> Celular → <b>GRUDGE</b> · <span class="mono">F9</span> Provocar · Poupar = Recrutar</div>' +
            '<div><b>Leonida Patrol v1.1.13 / Fight Club VI / HelpMe:</b> Polícia <span class="mono">Alt+P</span> (<span class="mono">LB+Baixo</span>) · Clubes após 22h · Contato <span class="mono">911</span></div>' +
            '<div><b>Spotify Radio Nativo:</b> Roda de Rádio → <b>Spotify</b> · Segurar <span class="mono">D-Pad Esq</span> + <span class="mono">B / X</span> (pular/voltar)</div>' +
            '<div><b>PandaMart v6.5 + Bolsa 3D:</b> Abrir Celular → <span class="mono">A</span> em PandaMart / Pandakea → <span class="mono">LB/RB</span> aba <b>Market</b></div>' +
            '<div><b>Darner / Nextena:</b> <span class="mono">F1</span> Config · <span class="mono">Alt+Enter</span> Tela Cheia</div>' +
          '</div>' +
        '</article>' +

        buildCommunityModsCardHtml(suite.communityMods) +

        '<article class="card span-12">' +
          '<div class="card-head">' +
            '<div><h2 class="card-title">' + I.get('sparkles') + ' PandaMart v6.5 — Pandakea, PandaMed, Casas, Negócios &amp; Bolsa Leonida 3D</h2>' +
            '<div class="small muted">Fonte oficial: <code>github.com/Leering/PandaMart</code> (v6.5) + patch Bolsa 3D e bancos Jason/Lucia até $1B · Desativa <code>ViceHook.dll</code> standalone em <code>mods\\</code> e mantém backup do save.</div></div>' +
            '<div class="row">' +
              '<span class="pill small ' + (suite.hasPandaMart ? 'ok' : 'warn') + '">' + (suite.hasPandaMart ? 'v6.5 Instalado' : 'Não instalado') + '</span>' +
              '<span class="pill small info">' + I.get('shield') + ' Guard ViceHook.dll ON</span>' +
            '</div>' +
          '</div>' +
          '<div class="mt-12" style="display:flex;flex-direction:column;gap:12px">' +
            renderSwitchHtml('swPandaMart', 'Ativar PandaMart v6.5 + Bolsa 3D ao iniciar o jogo', 'Sincroniza phonemod-v6.5.dll (Pandakea 662 móveis + PandaMed + Bolsa Leonida 3D) + catálogo na pasta /mods do emulador, cria backup automático do save e desativa ViceHook.dll standalone.', !!cfg.pandaMart) +
            '<div class="row">' +
              '<button class="btn primary sm" id="btnInstallPandaMart" type="button">' + I.get('download') + ' ' + (suite.hasPandaMart ? 'Sincronizar / Verificar PandaMart v6.5' : 'Baixar e Instalar PandaMart v6.5 (GitHub)') + '</button>' +
              '<button class="btn sm" id="btnPandaSaveBackup" type="button">' + I.get('shield') + ' Criar Backup do Save Agora</button>' +
              (suite.pandaMartSource ? '<span class="small muted mono" style="margin-left:auto">' + esc(suite.pandaMartSource) + '</span>' : '') +
            '</div>' +
            '<div class="notice info">' + I.get('alert') +
              '<div><b>Compatibilidade:</b> testado oficialmente no VODKA; o launcher também sincroniza com LarpCity e VIctory-Bogdy (carregador nativo <code>mods\\*.dll</code>) sem <code>ViceHook.dll</code> standalone em <code>mods\\</code>. Se desejar voltar ao estado anterior, basta desligar o switch acima.</div></div>' +
          '</div>' +
        '</article>' +

        buildFootballStudioCardHtml() +
        buildStreamManagerCardHtml() +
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
    $('btnInstallViEmotes').onclick = function () {
      var btn = this;
      btn.disabled = true;
      toast('Sincronizando / instalando VI-Emotes v2.0.1 (skicarver522) no emulador ativo...', 'info');
      B.call('mods.installViEmotes', {}, 300000).then(function (r) {
        btn.disabled = false;
        if (r && r.suite) st.suite = r.suite;
        toast((r && r.message) ? r.message : 'VI-Emotes v2.0.1 pronto.', 'ok');
        renderMods();
      }).catch(function (e) {
        btn.disabled = false;
        showErr(e);
      });
    };
    bindSwitch('swPandaMart', function (v) {
      st.config.pandaMart = v;
      renderChrome();
    });
    $('btnInstallPandaMart').onclick = function () {
      var btn = this;
      btn.disabled = true;
      toast('Preparando / verificando PandaMart v6.5 (SHA-256 + backup de save)...', 'info');
      B.call('mods.installPandaMart', {}, 180000).then(function (r) {
        btn.disabled = false;
        if (r && r.suite) st.suite = r.suite;
        toast((r && r.message) ? r.message : 'PandaMart v6.5 pronto.', 'ok');
        renderMods();
      }).catch(function (e) {
        btn.disabled = false;
        showErr(e);
      });
    };
    $('btnPandaSaveBackup').onclick = function () {
      B.call('saves.backup', {}, 30000).then(function (r) {
        toast('Backup do save criado: ' + (r.backupName || 'OK'), 'ok');
      }).catch(showErr);
    };
    var cmToggles = root.querySelectorAll('[data-cm-toggle]');
    for (var ci = 0; ci < cmToggles.length; ci++) {
      cmToggles[ci].onclick = function () {
        var el = this;
        var modId = el.getAttribute('data-cm-toggle');
        var curOn = el.getAttribute('data-cm-enabled') === '1';
        var nextOn = !curOn;
        el.disabled = true;
        B.call('mods.toggleCommunity', { id: modId, enabled: nextOn }, 30000).then(function (r) {
          if (r && r.suite) st.suite = r.suite;
          toast((r && r.message) ? r.message : (nextOn ? 'Mod ativado.' : 'Mod desativado.'), 'ok');
          renderMods();
        }).catch(function (e) {
          el.disabled = false;
          showErr(e);
        });
      };
    }
    wireFootballAndStreamControls(root);
  }

  function buildCommunityModsCardHtml(cm) {
    var data = cm || { enabledCount: 0, installedCount: 0, totalCount: 12, items: [] };
    var items = Array.isArray(data.items) ? data.items : [];
    var enabledCount = typeof data.enabledCount === 'number' ? data.enabledCount : (data.installedCount || 0);
    var installedCount = data.installedCount || 0;
    var totalCount = data.totalCount || items.length || 12;
    var badgeCls = enabledCount >= totalCount ? 'ok' : (enabledCount > 0 ? 'info' : 'warn');
    var pillsHtml = '';
    for (var i = 0; i < items.length; i++) {
      var it = items[i];
      var installed = !!it.installed;
      var enabled = (typeof it.enabled === 'boolean') ? it.enabled : installed;
      var state = it.state || (enabled ? 'enabled' : (installed ? 'disabled' : 'missing'));
      var pillCls = state === 'enabled' ? 'ok' : (state === 'disabled' ? 'info' : 'warn');
      var pillIcon = state === 'enabled' ? 'check' : 'alert';
      var pillTxt = state === 'enabled' ? ' Ativo' : (state === 'disabled' ? ' Desativado' : ' Ausente');
      var ctrlHtml = installed
        ? '<button type="button" class="switch' + (enabled ? ' on' : '') + '" role="switch" aria-checked="' + (enabled ? 'true' : 'false') + '" aria-label="' + esc((enabled ? 'Desativar ' : 'Ativar ') + it.name) + '" data-cm-toggle="' + esc(it.id) + '" data-cm-enabled="' + (enabled ? '1' : '0') + '"></button>'
        : '<span class="pill small warn">' + I.get('alert') + ' Ausente</span>';
      pillsHtml +=
        '<div class="choice-card' + (enabled ? ' active' : '') + '" style="cursor:default;padding:10px 12px' + (state === 'disabled' ? ';opacity:0.78' : '') + '">' +
          '<div class="choice-card-top" style="gap:8px">' +
            '<span class="choice-card-title" style="font-size:13px">' + esc(it.name) + ' <span class="mono muted" style="font-size:11px">' + esc(it.version) + '</span></span>' +
            '<div style="display:flex;align-items:center;gap:8px">' +
              (installed ? '<span class="pill small ' + pillCls + '">' + I.get(pillIcon) + pillTxt + '</span>' : '') +
              ctrlHtml +
            '</div>' +
          '</div>' +
          '<div class="small muted" style="margin-top:4px">' + esc(it.trigger) + ' · <span class="mono">' + esc(it.kind) + '</span></div>' +
        '</div>';
    }
    return '<article class="card span-12">' +
      '<div class="card-head">' +
        '<div><h2 class="card-title">' + I.get('sparkles') + ' Gerenciador de Mods — Pack Comunidade GTA VI (v2.7.1)</h2>' +
        '<div class="small muted">Ative ou desative cada mod individualmente (reversível via <code>.disabled</code> e sincronizado entre VODKA-RDNA, Clancy, LMB e Larp com o jogo fechado).</div></div>' +
        '<span class="pill small ' + badgeCls + '">' + I.get(enabledCount > 0 ? 'check' : 'alert') + ' ' + enabledCount + '/' + installedCount + ' Ativos (' + totalCount + ' total)</span>' +
      '</div>' +
      '<div class="choice-grid mt-12">' + pillsHtml + '</div>' +
      '<div class="notice info mt-12">' + I.get('alert') +
        '<div><b>Dica de Teclado (Webshooters):</b> <code>GTA-6-Webshooters</code> usa <span class="mono">F8</span> no teclado (ou <span class="mono">LB + D-Pad Dir</span> no controle). Se preferir evitar acionamento simultâneo com o Menyoo em <span class="mono">F8</span>, troque a Tecla do Menyoo acima para <span class="mono">F7</span> ou <span class="mono">Insert</span>.</div>' +
      '</div>' +
    '</article>';
  }

  function buildFootballStudioCardHtml() {
    var jf = st.jerseyForm;
    var clubOpts = S.FOOTBALL_CLUB_PRESETS.map(function (c) {
      return '<option value="' + esc(c.id) + '"' + (jf.clubId === c.id ? ' selected' : '') + '>' + esc(c.name) + '</option>';
    }).join('');
    var patOpts = [
      { id: 'stripes_v', label: 'Listras Verticais (Tricolor)' },
      { id: 'stripes_h', label: 'Listras Horizontais' },
      { id: 'chest_band', label: 'Faixa Horizontal no Peito' },
      { id: 'sash', label: 'Faixa Diagonal' },
      { id: 'solid', label: 'Lisa com Detalhes' }
    ].map(function (p) {
      return '<option value="' + p.id + '"' + (jf.pattern === p.id ? ' selected' : '') + '>' + esc(p.label) + '</option>';
    }).join('');

    return '<article class="card span-12">' +
      '<div class="card-head">' +
        '<div><h2 class="card-title">' + I.get('palette') + ' Estúdio de Camisas de Futebol (Grêmio &amp; Outros Times)</h2>' +
        '<div class="small muted">Gera textura 1024/2048px (PNG + DDS BGRA8) pronta para aplicar via TTPF Studio e carregar pelo VISE VFS em <code>mods/stream/</code> sem modificar os <code>.rpf</code> originais.</div></div>' +
        '<span class="pill small ok">VISE VFS Studio</span>' +
      '</div>' +
      '<div class="grid-12 mt-12">' +
        '<div class="span-4" style="display:flex;flex-direction:column;align-items:center;gap:10px">' +
          '<canvas id="jerseyPreviewCanvas" width="248" height="248" style="width:248px;height:248px;border-radius:12px;border:1px solid var(--border);background:#080B14"></canvas>' +
          '<div class="small muted" style="text-align:center">UV ao vivo: <b>Esquerda = Frente</b> · <b>Direita = Costas</b> · <b>Base = Mangas/Gola</b></div>' +
        '</div>' +
        '<div class="span-8" style="display:flex;flex-direction:column;gap:12px">' +
          '<div style="display:grid;grid-template-columns:2fr 1fr 1fr;gap:12px">' +
            '<div class="field"><label class="field-label" for="jfClub">Clube / Preset</label>' +
              '<select class="select" id="jfClub">' + clubOpts + '</select></div>' +
            '<div class="field"><label class="field-label" for="jfChar">Personagem</label>' +
              '<select class="select" id="jfChar">' +
                '<option value="Jason"' + (jf.character === 'Jason' ? ' selected' : '') + '>Jason</option>' +
                '<option value="Lucia"' + (jf.character === 'Lucia' ? ' selected' : '') + '>Lucia</option>' +
              '</select></div>' +
            '<div class="field"><label class="field-label" for="jfRes">Resolução</label>' +
              '<select class="select" id="jfRes">' +
                '<option value="1024"' + (jf.resolution === 1024 ? ' selected' : '') + '>1024×1024</option>' +
                '<option value="2048"' + (jf.resolution === 2048 ? ' selected' : '') + '>2048×2048</option>' +
              '</select></div>' +
          '</div>' +

          '<div style="display:grid;grid-template-columns:2fr 76px 76px 76px;gap:12px">' +
            '<div class="field"><label class="field-label" for="jfPattern">Estilo da Camisa</label>' +
              '<select class="select" id="jfPattern">' + patOpts + '</select></div>' +
            '<div class="field"><label class="field-label" for="jfC1">Cor 1</label>' +
              '<input class="input" id="jfC1" type="color" value="' + esc(jf.colorPrimary) + '" style="height:36px;padding:2px 4px"></div>' +
            '<div class="field"><label class="field-label" for="jfC2">Cor 2</label>' +
              '<input class="input" id="jfC2" type="color" value="' + esc(jf.colorSecondary) + '" style="height:36px;padding:2px 4px"></div>' +
            '<div class="field"><label class="field-label" for="jfC3">Detalhe</label>' +
              '<input class="input" id="jfC3" type="color" value="' + esc(jf.colorTrim) + '" style="height:36px;padding:2px 4px"></div>' +
          '</div>' +

          '<div style="display:grid;grid-template-columns:1.6fr 0.8fr 1fr 1.6fr;gap:12px">' +
            '<div class="field"><label class="field-label" for="jfPlayer">Nome nas Costas</label>' +
              '<input class="input" id="jfPlayer" type="text" maxlength="14" value="' + esc(jf.playerName) + '" placeholder="JASON"></div>' +
            '<div class="field"><label class="field-label" for="jfNumber">Número</label>' +
              '<input class="input" id="jfNumber" type="text" maxlength="2" value="' + esc(jf.playerNumber) + '" placeholder="10"></div>' +
            '<div class="field"><label class="field-label" for="jfBadge">Sigla Escudo</label>' +
              '<input class="input" id="jfBadge" type="text" maxlength="5" value="' + esc(jf.badgeText) + '" placeholder="GFPA"></div>' +
            '<div class="field"><label class="field-label" for="jfSponsor">Patrocinador</label>' +
              '<input class="input" id="jfSponsor" type="text" maxlength="18" value="' + esc(jf.sponsorText) + '" placeholder="IMORTAL"></div>' +
          '</div>' +

          '<div class="row" style="margin-top:4px">' +
            '<button class="btn primary" id="btnCreateJersey" type="button"' + (st.jerseyBusy ? ' disabled' : '') + '>' + I.get('sparkles') + (st.jerseyBusy ? ' Gerando Pack...' : ' Gerar Pack de Camisa (PNG + DDS)') + '</button>' +
            '<button class="btn" id="btnStudioOpenTtpf" type="button"' + (!(st.streamMods && st.streamMods.hasTtpfStudio) ? ' disabled' : '') + '>' + I.get('external') + ' Abrir TTPF Studio</button>' +
          '</div>' +
        '</div>' +
      '</div>' +
    '</article>';
  }

  function buildStreamManagerCardHtml() {
    var sm = st.streamMods || { activeDir: 'mods\\stream', hasTtpfStudio: false, packs: [] };
    var packs = sm.packs || [];
    var cfg = st.config || {};
    var viseActive = cfg.modMenu === 2 || cfg.modMenu === 3;

    var rowsHtml = '';
    if (!packs.length) {
      rowsHtml = '<tr><td colspan="5" class="muted">Nenhum pack em <code>mods/stream/</code> ainda. Gere uma camisa do Grêmio acima ou importe arquivos <code>.ztd</code> / <code>.zdr</code> / <code>.zft</code>.</td></tr>';
    } else {
      for (var i = 0; i < packs.length; i++) {
        var pk = packs[i];
        var thumb = pk.previewDataUri
          ? '<img src="' + pk.previewDataUri + '" alt="" style="width:42px;height:42px;border-radius:8px;border:1px solid var(--border);object-fit:cover;display:block">'
          : '<div style="width:42px;height:42px;border-radius:8px;border:1px solid var(--border);background:var(--surface-2);display:flex;align-items:center;justify-content:center;color:var(--text-secondary)">' + I.get('layers') + '</div>';
        var vfsBadge = pk.readyForVfs
          ? '<span class="pill small ok">' + I.get('check') + ' Pronto p/ VFS (' + pk.streamFiles + ' RAGE9)</span>'
          : '<span class="pill small warn">' + I.get('alert') + ' Aguardando .ztd (' + pk.pngCount + ' PNG / ' + pk.ddsCount + ' DDS)</span>';
        var stateBadge = pk.enabled
          ? '<span class="pill small info">Ativo</span>'
          : '<span class="pill small">Desativado</span>';

        rowsHtml +=
          '<tr>' +
            '<td style="width:52px">' + thumb + '</td>' +
            '<td><b>' + esc(pk.name) + '</b><div class="small muted mono">' + esc(pk.slug) + (pk.character ? (' · ' + esc(pk.character)) : '') + '</div></td>' +
            '<td>' + vfsBadge + ' ' + stateBadge + '</td>' +
            '<td class="small muted">' + formatBytes(pk.sizeBytes) + '</td>' +
            '<td style="text-align:right;white-space:nowrap">' +
              '<button class="btn sm" data-stream-toggle="' + esc(pk.slug) + '" data-stream-en="' + (pk.enabled ? '1' : '0') + '" type="button">' + (pk.enabled ? 'Desativar' : 'Ativar') + '</button> ' +
              '<button class="btn sm" data-stream-open="' + esc(pk.slug) + '" data-stream-en="' + (pk.enabled ? '1' : '0') + '" type="button" title="Abrir pasta">' + I.get('folder') + '</button> ' +
              '<button class="btn sm danger" data-stream-del="' + esc(pk.slug) + '" data-stream-en="' + (pk.enabled ? '1' : '0') + '" data-stream-name="' + esc(pk.name) + '" type="button" title="Excluir pack">' + I.get('trash') + '</button>' +
            '</td>' +
          '</tr>';
      }
    }

    var viseNotice = !viseActive
      ? '<div class="notice warn mt-12">' + I.get('alert') + '<div>Para o GTA VI carregar os arquivos de <code>mods/stream/</code> em tempo real, ative <b>Menyoo + VISE Scripts/VFS</b>. <button class="btn sm primary" id="btnEnableViseQuick" type="button" style="margin-left:8px">Ativar Menyoo + VISE VFS</button></div></div>'
      : '';

    return '<article class="card span-12">' +
      '<div class="card-head">' +
        '<div><h2 class="card-title">' + I.get('folder') + ' Gerenciador mods/stream/ (VISE VFS Layer 2)</h2>' +
        '<div class="small muted mono">' + esc(sm.activeDir || 'mods\\stream') + ' · TTPF Studio: ' + (sm.hasTtpfStudio ? 'Instalado' : 'Não encontrado') + '</div></div>' +
        '<div class="row">' +
          '<button class="btn sm primary" id="btnStreamImport" type="button">' + I.get('download') + ' Importar .ztd / Textura</button>' +
          '<button class="btn sm" id="btnStreamSync" type="button">' + I.get('refresh') + ' Sincronizar VFS</button>' +
          '<button class="btn sm" id="btnStreamOpenRoot" type="button">' + I.get('folder') + ' Abrir Pasta</button>' +
        '</div>' +
      '</div>' +
      viseNotice +
      '<div class="mt-12" style="overflow-x:auto">' +
        '<table class="table">' +
          '<thead><tr><th></th><th>Pack / Camisa</th><th>Status VFS</th><th>Tamanho</th><th style="text-align:right">Ações</th></tr></thead>' +
          '<tbody>' + rowsHtml + '</tbody>' +
        '</table>' +
      '</div>' +
    '</article>';
  }

  function drawJerseyPreviewCanvas(canvas, f) {
    if (!canvas || !canvas.getContext) return;
    var ctx = canvas.getContext('2d');
    var s = canvas.width;
    var sc = s / 1024;
    var c1 = f.colorPrimary || '#0D80BF';
    var c2 = f.colorSecondary || '#10141A';
    var c3 = f.colorTrim || '#F5F7FA';

    ctx.fillStyle = c1;
    ctx.fillRect(0, 0, s, s);

    if (f.pattern === 'stripes_v') {
      var sw = 64 * sc;
      var pw = Math.max(1.5, 9 * sc);
      for (var x = 0; x < s; x += sw * 2) {
        ctx.fillStyle = c2;
        ctx.fillRect(x + sw, 0, sw, 820 * sc);
        ctx.fillStyle = c3;
        ctx.fillRect(x + sw - pw / 2, 0, pw, 820 * sc);
        ctx.fillRect(x + sw * 2 - pw / 2, 0, pw, 820 * sc);
      }
    } else if (f.pattern === 'stripes_h') {
      var sh = 88 * sc;
      ctx.fillStyle = c2;
      for (var y = 0; y < 820 * sc; y += sh * 2) {
        ctx.fillRect(0, y + sh, s, sh);
      }
    } else if (f.pattern === 'chest_band') {
      ctx.fillStyle = c2;
      ctx.fillRect(0, 260 * sc, s, 120 * sc);
      ctx.fillStyle = c3;
      ctx.fillRect(0, 380 * sc, s, 32 * sc);
      ctx.fillStyle = c1;
      ctx.fillRect(0, 228 * sc, s, 32 * sc);
    } else if (f.pattern === 'sash') {
      ctx.fillStyle = c2;
      ctx.beginPath();
      ctx.moveTo(0, 80 * sc); ctx.lineTo(140 * sc, 0); ctx.lineTo(512 * sc, 640 * sc); ctx.lineTo(370 * sc, 780 * sc);
      ctx.closePath(); ctx.fill();
      ctx.beginPath();
      ctx.moveTo(512 * sc, 80 * sc); ctx.lineTo(652 * sc, 0); ctx.lineTo(1024 * sc, 640 * sc); ctx.lineTo(882 * sc, 780 * sc);
      ctx.closePath(); ctx.fill();
    }

    // Sleeves & collar zone
    ctx.fillStyle = c2;
    ctx.fillRect(0, 820 * sc, s, 204 * sc);
    ctx.fillStyle = c3;
    ctx.fillRect(0, 820 * sc, s, 22 * sc);
    ctx.fillStyle = c1;
    ctx.fillRect(0, 982 * sc, s, 42 * sc);

    // Collars
    ctx.strokeStyle = c3;
    ctx.lineWidth = Math.max(2, 18 * sc);
    ctx.beginPath(); ctx.arc(256 * sc, 6 * sc, 80 * sc, 0, Math.PI); ctx.stroke();
    ctx.beginPath(); ctx.arc(768 * sc, 6 * sc, 80 * sc, 0, Math.PI); ctx.stroke();

    // Crest on front left chest
    var cx = 336 * sc, cy = 210 * sc, r = 56 * sc;
    ctx.beginPath();
    ctx.moveTo(cx - r * 0.85, cy - r * 0.85);
    ctx.lineTo(cx + r * 0.85, cy - r * 0.85);
    ctx.lineTo(cx + r * 0.85, cy + r * 0.15);
    ctx.lineTo(cx, cy + r * 1.05);
    ctx.lineTo(cx - r * 0.85, cy + r * 0.15);
    ctx.closePath();
    ctx.fillStyle = c1; ctx.fill();
    ctx.fillStyle = c2; ctx.fillRect(cx - r * 0.8, cy - r * 0.22, r * 1.6, r * 0.44);
    ctx.strokeStyle = c3; ctx.lineWidth = Math.max(1.5, r * 0.12); ctx.stroke();

    // 3 gold stars
    ctx.fillStyle = '#FFD740';
    var sy = cy - r * 1.12, sr = Math.max(1.4, r * 0.12);
    [-0.36, 0, 0.36].forEach(function (dx, idx) {
      ctx.beginPath();
      ctx.arc(cx + r * dx, idx === 1 ? sy - sr * 0.4 : sy, sr, 0, Math.PI * 2);
      ctx.fill();
    });

    ctx.fillStyle = '#FFFFFF';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.font = '700 ' + Math.max(6, Math.round(r * 0.36)) + 'px Segoe UI, sans-serif';
    ctx.fillText((f.badgeText || '').toUpperCase().slice(0, 5), cx, cy);

    // Sponsor banner
    if (f.sponsorText) {
      ctx.fillStyle = 'rgba(10, 14, 22, 0.62)';
      ctx.fillRect(64 * sc, 348 * sc, 384 * sc, 78 * sc);
      ctx.fillStyle = '#FFFFFF';
      ctx.font = '700 ' + Math.max(8, Math.round(34 * sc)) + 'px Segoe UI, sans-serif';
      ctx.fillText(f.sponsorText.toUpperCase().slice(0, 18), 256 * sc, 387 * sc);
    }

    // Back panel + Name + Number
    ctx.fillStyle = 'rgba(16, 20, 26, 0.68)';
    ctx.fillRect(572 * sc, 168 * sc, 392 * sc, 456 * sc);
    if (f.playerName) {
      ctx.fillStyle = '#FFFFFF';
      ctx.font = '700 ' + Math.max(9, Math.round(48 * sc)) + 'px Segoe UI, sans-serif';
      ctx.fillText(f.playerName.toUpperCase().slice(0, 14), 768 * sc, 223 * sc);
    }
    if (f.playerNumber) {
      ctx.fillStyle = '#FFFFFF';
      ctx.font = '800 ' + Math.max(22, Math.round(230 * sc)) + 'px Segoe UI, sans-serif';
      ctx.fillText(String(f.playerNumber).slice(0, 2), 768 * sc, 430 * sc);
    }

    // Seam divider
    ctx.strokeStyle = 'rgba(0, 0, 0, 0.35)';
    ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(512 * sc, 0); ctx.lineTo(512 * sc, 820 * sc); ctx.stroke();
  }

  function wireFootballAndStreamControls(root) {
    var jf = st.jerseyForm;
    var canvas = $('jerseyPreviewCanvas');
    drawJerseyPreviewCanvas(canvas, jf);

    var redraw = function () { drawJerseyPreviewCanvas($('jerseyPreviewCanvas'), st.jerseyForm); };

    $('jfClub').onchange = function () {
      var id = this.value;
      for (var i = 0; i < S.FOOTBALL_CLUB_PRESETS.length; i++) {
        var c = S.FOOTBALL_CLUB_PRESETS[i];
        if (c.id === id) {
          jf.clubId = c.id;
          jf.clubName = c.name;
          jf.pattern = c.pattern;
          jf.colorPrimary = c.colorPrimary;
          jf.colorSecondary = c.colorSecondary;
          jf.colorTrim = c.colorTrim;
          jf.badgeText = c.badgeText;
          jf.sponsorText = c.sponsorText;
          break;
        }
      }
      renderMods();
    };
    $('jfChar').onchange = function () { jf.character = this.value; };
    $('jfRes').onchange = function () { jf.resolution = parseInt(this.value, 10) || 1024; };
    $('jfPattern').onchange = function () { jf.pattern = this.value; redraw(); };
    $('jfC1').oninput = function () { jf.colorPrimary = this.value; redraw(); };
    $('jfC2').oninput = function () { jf.colorSecondary = this.value; redraw(); };
    $('jfC3').oninput = function () { jf.colorTrim = this.value; redraw(); };
    $('jfPlayer').oninput = function () { jf.playerName = this.value; redraw(); };
    $('jfNumber').oninput = function () { jf.playerNumber = this.value; redraw(); };
    $('jfBadge').oninput = function () { jf.badgeText = this.value; redraw(); };
    $('jfSponsor').oninput = function () { jf.sponsorText = this.value; redraw(); };

    $('btnCreateJersey').onclick = function () {
      st.jerseyBusy = true;
      renderMods();
      B.call('stream.createJersey', st.jerseyForm, 25000).then(function (res) {
        st.jerseyBusy = false;
        if (res && res.overview) st.streamMods = res.overview;
        renderMods();
        toast('Pack "' + (res && res.slug ? res.slug : 'camisa') + '" criado em mods/stream/ (PNG + DDS)!', 'ok');
      }).catch(function (err) {
        st.jerseyBusy = false;
        renderMods();
        showErr(err);
      });
    };

    $('btnStudioOpenTtpf').onclick = function () {
      B.call('stream.openTtpf', {}).then(function () {
        toast('TTPF Studio aberto. Selecione uma camiseta e clique em Replace Texture.', 'info');
      }).catch(showErr);
    };

    var btnQuickVise = $('btnEnableViseQuick');
    if (btnQuickVise) {
      btnQuickVise.onclick = function () {
        st.config.modMenu = 3;
        saveLauncherConfig();
      };
    }

    $('btnStreamImport').onclick = function () {
      B.call('stream.import', {}, 120000).then(function (res) {
        if (!res || res.cancelled) return;
        if (res.overview) st.streamMods = res.overview;
        renderMods();
        toast('Importados ' + (res.copied || 0) + ' arquivo(s) para mods/stream/' + (res.slug || '') + '.', 'ok');
      }).catch(showErr);
    };

    $('btnStreamSync').onclick = function () {
      B.call('stream.syncNow', {}, 20000).then(function (res) {
        toast('VISE VFS sincronizado (' + (res && res.copied ? res.copied : 0) + ' arq.) em ' + (res && res.targetDir ? res.targetDir : 'mods/stream') + '.', 'ok');
      }).catch(showErr);
    };

    $('btnStreamOpenRoot').onclick = function () {
      B.call('stream.openFolder', { slug: '', enabled: true }).catch(showErr);
    };

    var togBtns = root.querySelectorAll('[data-stream-toggle]');
    for (var ti = 0; ti < togBtns.length; ti++) {
      togBtns[ti].onclick = function () {
        var slug = this.getAttribute('data-stream-toggle');
        var curEn = this.getAttribute('data-stream-en') === '1';
        B.call('stream.toggle', { slug: slug, enable: !curEn }).then(function (ov) {
          st.streamMods = ov;
          renderMods();
          toast('Pack "' + slug + '" ' + (!curEn ? 'ativado' : 'desativado') + '.', 'ok');
        }).catch(showErr);
      };
    }

    var openBtns = root.querySelectorAll('[data-stream-open]');
    for (var oi = 0; oi < openBtns.length; oi++) {
      openBtns[oi].onclick = function () {
        var slug = this.getAttribute('data-stream-open');
        var en = this.getAttribute('data-stream-en') === '1';
        B.call('stream.openFolder', { slug: slug, enabled: en }).catch(showErr);
      };
    }

    var delBtns = root.querySelectorAll('[data-stream-del]');
    for (var di = 0; di < delBtns.length; di++) {
      delBtns[di].onclick = function () {
        var slug = this.getAttribute('data-stream-del');
        var en = this.getAttribute('data-stream-en') === '1';
        var nm = this.getAttribute('data-stream-name') || slug;
        showConfirm({
          title: 'Excluir pack de stream?',
          message: 'Remover permanentemente a pasta "' + nm + '" de ' + (en ? 'mods/stream/' : 'mods/stream_disabled/') + '? Arquivos originais do jogo não são afetados.',
          confirmText: 'Excluir Pack',
          danger: true,
          onConfirm: function () {
            B.call('stream.delete', { slug: slug, enabled: en }).then(function (ov) {
              st.streamMods = ov;
              renderMods();
              toast('Pack "' + slug + '" removido.', 'info');
            }).catch(showErr);
          }
        });
      };
    }
  }

  /* =========================================================================
     PAGE 5: SAVES & MANUTENÇÃO
     ========================================================================= */
  function renderSaves() {
    var root = $('page-saves');
    var hw = st.hardware || {};
    var emptyCache = { exists: false, bytes: 0, path: '' };
    var caches = st.caches || {};
    var cLarpCity = caches.cache || emptyCache;
    var cBogdy = caches.cacheBogdy || emptyCache;
    var cClancy = caches.cacheClancy || emptyCache;
    var cKelvaroq = caches.cacheKelvaroq || emptyCache;
    var cLmb = caches.cacheLmb || emptyCache;
    var cLarpAmd = caches.cacheLarpAmd || emptyCache;
    var cNextena = caches.cacheNextena || emptyCache;
    var cDarner = caches.cacheDarner || emptyCache;
    var cVodka = caches.cacheVodka || emptyCache;
    var cacheMap = {
      cache: cLarpCity,
      cache_bogdy: cBogdy,
      cache_clancy: cClancy,
      cache_kelvaroq: cKelvaroq,
      cache_lmb: cLmb,
      cache_larp_amd: cLarpAmd,
      cache_nextena: cNextena,
      cache_darner: cDarner,
      cache_vodka: cVodka
    };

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

    var totalAll = (cLarpCity.bytes || 0) + (cBogdy.bytes || 0) + (cClancy.bytes || 0) + (cKelvaroq.bytes || 0) + (cLmb.bytes || 0) + (cLarpAmd.bytes || 0) + (cNextena.bytes || 0) + (cDarner.bytes || 0) + (cVodka.bytes || 0);
    function resolveCacheSelection(sel) {
      if (cacheMap[sel]) return { path: cacheMap[sel].path || '', bytes: cacheMap[sel].bytes || 0 };
      var paths = [cLarpCity.path, cBogdy.path, cClancy.path, cKelvaroq.path, cLmb.path, cLarpAmd.path, cNextena.path, cDarner.path, cVodka.path].filter(Boolean);
      return { path: paths.join('\n'), bytes: totalAll };
    }
    var selCacheInfo = resolveCacheSelection(st.selectedCacheTarget || 'cache');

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
          '<div class="field"><label class="field-label" for="cacheTargetSel">Diretório isolado por emulador</label>' +
            '<select class="select" id="cacheTargetSel">' +
              '<option value="cache"' + (st.selectedCacheTarget === 'cache' ? ' selected' : '') + '>cache\\ — LarpCity (' + formatBytes(cLarpCity.bytes) + ')</option>' +
              '<option value="cache_bogdy"' + (st.selectedCacheTarget === 'cache_bogdy' ? ' selected' : '') + '>cache_bogdy\\ — VIctory-Bogdy (' + formatBytes(cBogdy.bytes) + ')</option>' +
              '<option value="cache_clancy"' + (st.selectedCacheTarget === 'cache_clancy' ? ' selected' : '') + '>cache_clancy\\ — Clancy v2.0.1 (' + formatBytes(cClancy.bytes) + ')</option>' +
              '<option value="cache_kelvaroq"' + (st.selectedCacheTarget === 'cache_kelvaroq' ? ' selected' : '') + '>cache_kelvaroq\\ — Kelvaroq (' + formatBytes(cKelvaroq.bytes) + ')</option>' +
              '<option value="cache_lmb"' + (st.selectedCacheTarget === 'cache_lmb' ? ' selected' : '') + '>cache_lmb\\ — larp-more-better (' + formatBytes(cLmb.bytes) + ')</option>' +
              '<option value="cache_larp_amd"' + (st.selectedCacheTarget === 'cache_larp_amd' ? ' selected' : '') + '>cache_larp_amd\\ — larp-amd (' + formatBytes(cLarpAmd.bytes) + ')</option>' +
              '<option value="cache_nextena"' + (st.selectedCacheTarget === 'cache_nextena' ? ' selected' : '') + '>cache_nextena\\ — Nextena (' + formatBytes(cNextena.bytes) + ')</option>' +
              '<option value="cache_darner"' + (st.selectedCacheTarget === 'cache_darner' ? ' selected' : '') + '>cache_darner\\ — Darner (' + formatBytes(cDarner.bytes) + ')</option>' +
              '<option value="cache_vodka"' + (st.selectedCacheTarget === 'cache_vodka' ? ' selected' : '') + '>cache_vodka\\ — VODKA (' + formatBytes(cVodka.bytes) + ')</option>' +
              '<option value="all"' + (st.selectedCacheTarget === 'all' || st.selectedCacheTarget === 'both' ? ' selected' : '') + '>Todos os caches isolados (' + formatBytes(totalAll) + ')</option>' +
            '</select></div>' +
          '<div class="small muted mono mt-8" style="word-break:break-all;white-space:pre-line">' +
            esc(selCacheInfo.path) +
          '</div>' +
          '<button class="btn danger mt-12" style="width:100%" id="btnClearCacheConfirm" type="button">' + I.get('trash') + ' Limpar Cache Selecionado</button>' +
          '<p class="small muted mt-8">Cada emulador usa seu próprio cache. Seus saves em <code>data\\</code> e configurações nunca são tocados.</p>' +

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
      var target = st.selectedCacheTarget || 'cache';
      var info = resolveCacheSelection(target);
      var targetPath = info.path;
      var targetSize = info.bytes;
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
    var ver = (st.bootstrap && st.bootstrap.version) ? ('v' + st.bootstrap.version) : 'v2.7.0';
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
        var pillCls = it.archived ? 'info' : (it.error ? 'err' : (it.upToDate ? 'ok' : 'warn'));
        var stText = it.archived ? it.archived : (it.error ? ('Erro: ' + it.error) : (it.upToDate ? 'Atualizado' : 'Nova versão upstream'));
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
      st.streamMods = data.streamMods || null;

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
