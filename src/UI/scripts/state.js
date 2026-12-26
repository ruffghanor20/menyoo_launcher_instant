/* Declarative state, compatibility matrix, 28 graphics keys & honest VRAM/FPS estimator */
(function (global) {
  'use strict';

  var THEMES = [
    { id: 'vice-neon', name: 'Vice Neon', dot: '#FF368F', accent: '#FF368F', secondary: '#00D9F5' },
    { id: 'carbon-black', name: 'Carbon Black', dot: '#F5A623', accent: '#F5A623', secondary: '#E2E8F0' },
    { id: 'midnight-blue', name: 'Midnight Blue', dot: '#4F8CFF', accent: '#4F8CFF', secondary: '#38BDF8' },
    { id: 'emerald', name: 'Emerald', dot: '#10B981', accent: '#10B981', secondary: '#00D9F5' },
    { id: 'arctic-cyan', name: 'Arctic Cyan', dot: '#00D9F5', accent: '#00D9F5', secondary: '#818CF8' },
    { id: 'sunset-orange', name: 'Sunset Orange', dot: '#FF6B35', accent: '#FF6B35', secondary: '#FFB547' }
  ];

  var ACCENT_SWATCHES = [
    { name: 'Vice Magenta', color: '#FF368F' },
    { name: 'Ciano Neon', color: '#00D9F5' },
    { name: 'Esmeralda', color: '#10B981' },
    { name: 'Violeta', color: '#946CFF' },
    { name: 'Âmbar', color: '#FFB547' },
    { name: 'Laranja Sunset', color: '#FF6B35' }
  ];

  var Q_LEVELS = ['default', 'low', 'medium', 'high', 'ultra'];
  var TRI_STATE = ['default', 'off', 'on'];

  /* All 28 real settings.ini keys (16 [picture] + 12 [untested]) */
  var GRAPHICS_SCHEMA = [
    // Tela e resolução
    { key: 'resolution', section: '[picture]', group: 'display', label: 'Resolução de Saída', control: 'select', options: ['default', '1280x720', '1664x936', '1920x1080', '2560x1440', '3840x2160'], tip: 'Tamanho da janela e backbuffers. Requer reiniciar o jogo.' },
    { key: 'borderless', section: '[picture]', group: 'display', label: 'Tela Sem Bordas', control: 'segmented', options: TRI_STATE, tip: 'Alterna janela sem bordas (Alt+Enter também alterna). Obs.: Modo de Tela do emulador prevalece.' },
    { key: 'sync_interval', section: '[picture]', group: 'display', label: 'VSync (Sync Interval)', control: 'select', options: ['default', '1', '2', '3', '4'], tip: 'Intervalo de sincronização vertical do monitor.' },

    // FPS e Frame Generation
    { key: 'frame_rate', section: '[picture]', group: 'fps', label: 'Limite de FPS', control: 'select', options: ['default', '30', '40', '60'], tip: 'Taxa alvo de quadros por segundo do título.' },
    { key: 'frame_generation', section: '[picture]', group: 'fps', label: 'Frame Generation', control: 'segmented', options: ['default', 'off', '2x', '3x', '4x'], tip: 'Quadros gerados entre frames reais (FSR=2x; MVFG/DLSS=2x–4x).' },
    { key: 'frame_generator', section: '[picture]', group: 'fps', label: 'Gerador de Quadros', control: 'segmented', options: ['default', 'fsr', 'mvfg', 'dlss'], filterOptionsByVendor: true, tip: 'Motor de geração de quadros (AMD FSR 2x, MVFG 2x–4x em AMD/NV, ou NVIDIA DLSS).' },

    // Upscaling
    { key: 'upscaler', section: '[picture]', group: 'upscaling', label: 'Upscaler', control: 'segmented', options: ['default', 'off', 'fsr', 'dlss'], filterOptionsByVendor: true, tip: 'Substitui o upscaler interno do jogo por AMD FSR ou NVIDIA DLSS.' },
    { key: 'upscaler_mode', section: '[picture]', group: 'upscaling', label: 'Modo do Upscaler', control: 'select', options: ['default', 'quality', 'balanced', 'performance', 'ultra performance'], tip: 'Escala de renderização interna usada pelo FSR/DLSS.' },
    { key: 'upscaler_sharpening', section: '[picture]', group: 'upscaling', label: 'Nitidez (Sharpening)', control: 'select', options: ['default', 'off', '0.2', '0.4', '0.6', '0.8', '1'], tip: 'Intensidade do filtro de nitidez após upscaling.' },

    // Latência
    { key: 'antilag2', section: '[picture]', group: 'latency', label: 'AMD Anti-Lag 2', control: 'segmented', options: TRI_STATE, vendors: ['amd'], tip: 'Redução de latência nativa para placas AMD Radeon.' },
    { key: 'reflex', section: '[picture]', group: 'latency', label: 'NVIDIA Reflex', control: 'segmented', options: ['default', 'off', 'on', 'boost'], vendors: ['nvidia'], tip: 'Redução de latência de driver exclusiva para placas NVIDIA.' },

    // Pós-processamento
    { key: 'exposure', section: '[picture]', group: 'post', label: 'Exposição (Brilho EV)', control: 'select', options: ['default', '-1.0', '-0.5', '-0.25', '0.0', '+0.25', '+0.5', '+1.0'], tip: 'Ajuste de brilho em EV aplicado em tempo real.' },
    { key: 'taa', section: '[picture]', group: 'post', label: 'Anti-Aliasing (TAA)', control: 'segmented', options: ['default', '0', '1', '2'], tip: '0 desativa TAA, 1 é padrão do título, 2 reforçado.' },
    { key: 'motion_blur', section: '[picture]', group: 'post', label: 'Motion Blur', control: 'segmented', options: TRI_STATE, tip: 'Desfoque de movimento da câmera.' },
    { key: 'texture_detail', section: '[picture]', group: 'post', label: 'Detalhe de Texturas (VRAM)', control: 'select', options: ['default', 'full', '1 level down', '2 levels down'], tip: 'Reduz o mipmap de texturas para aliviar pressão de VRAM.' },

    // Qualidade visual ([untested])
    { key: 'graphics_quality_preset', section: '[untested]', group: 'quality', label: 'Preset Gráfico do Título', control: 'select', options: ['default', '0', '1', '2', '3'], tip: 'Número do preset interno da engine.' },
    { key: 'texture_quality', section: '[untested]', group: 'quality', label: 'Qualidade de Texturas', control: 'select', options: Q_LEVELS, tip: 'Nível geral de qualidade das texturas.' },
    { key: 'global_illumination_quality', section: '[untested]', group: 'quality', label: 'Iluminação Global (GI)', control: 'select', options: Q_LEVELS, tip: 'Qualidade da iluminação indireta (alto impacto em GPU).' },
    { key: 'lighting_quality', section: '[untested]', group: 'quality', label: 'Iluminação Geral', control: 'select', options: Q_LEVELS, tip: 'Qualidade das luzes dinâmicas da cena.' },
    { key: 'directional_shadow_quality', section: '[untested]', group: 'quality', label: 'Sombras do Sol', control: 'select', options: Q_LEVELS, tip: 'Resolução e distância das sombras solares.' },
    { key: 'local_shadow_quality', section: '[untested]', group: 'quality', label: 'Sombras Locais', control: 'select', options: Q_LEVELS, tip: 'Sombras projetadas por postes, faróis e luzes internas.' },
    { key: 'reflection_quality', section: '[untested]', group: 'quality', label: 'Reflexos', control: 'select', options: Q_LEVELS, tip: 'Qualidade de reflexos em vidro, carros e superfícies.' },
    { key: 'water_quality', section: '[untested]', group: 'quality', label: 'Qualidade da Água', control: 'select', options: Q_LEVELS, tip: 'Simulação e reflexos da água.' },
    { key: 'volumetrics_quality', section: '[untested]', group: 'quality', label: 'Volumétricos (Neblina/Luz)', control: 'select', options: Q_LEVELS, tip: 'Neblina volumétrica e feixes de luz (alto peso na GPU).' },
    { key: 'particle_quality', section: '[untested]', group: 'quality', label: 'Partículas', control: 'select', options: Q_LEVELS, tip: 'Fumaça, faíscas, poeira e efeitos de clima.' },

    // Opções experimentais
    { key: 'grass_lod', section: '[untested]', group: 'experimental', label: 'Distância da Grama (LOD)', control: 'select', options: ['default', '0.25', '0.5', '0.75', '1', '1.5', '2'], tip: 'Escala de distância de detalhamento da vegetação.' },
    { key: 'async_compute_enabled', section: '[untested]', group: 'experimental', label: 'Async Compute GPU', control: 'segmented', options: TRI_STATE, tip: 'Permite tarefas paralelas na fila de compute da GPU (ótimo ganho em AMD RDNA).' },
    { key: 'vrs_enabled', section: '[untested]', group: 'experimental', label: 'Variable Rate Shading (VRS)', control: 'segmented', options: TRI_STATE, tip: 'Reduz custo de shading em áreas menos detalhadas (nativo em RDNA 2/3 e RTX).' },
    { key: 'first_person', section: '[picture]', group: 'experimental', label: 'Câmera 1ª Pessoa (VODKA)', control: 'segmented', options: TRI_STATE, runtimes: ['vodka'], tip: 'Recurso específico do emulador VODKA v0.7.x.' },

    // RT Leve & Otimizações Avançadas ([untested] — Estilo Ultra FPS)
    { key: 'bvh_quality', section: '[untested]', group: 'rt_perf', label: 'Ray Tracing BVH', control: 'select', options: Q_LEVELS, tip: 'Qualidade da estrutura BVH de Ray Tracing (low reduz muito VRAM e travamentos de GPU).' },
    { key: 'rt_directional_shadows', section: '[untested]', group: 'rt_perf', label: 'Sombras Solares RT', control: 'select', options: Q_LEVELS, tip: 'Qualidade das sombras direcionais por Ray Tracing.' },
    { key: 'rt_local_shadows', section: '[untested]', group: 'rt_perf', label: 'Sombras Locais RT', control: 'select', options: Q_LEVELS, tip: 'Qualidade das sombras locais por Ray Tracing.' },
    { key: 'rt_lod_light_shadows', section: '[untested]', group: 'rt_perf', label: 'Sombras RT Distantes (LOD)', control: 'segmented', options: TRI_STATE, tip: 'Desligar economiza bastante GPU em cenas abertas da cidade.' },
    { key: 'tree_tessellation_enabled', section: '[untested]', group: 'rt_perf', label: 'Tesselação de Árvores', control: 'segmented', options: TRI_STATE, tip: 'Desligar reduz fortemente o custo em áreas com muita vegetação.' },
    { key: 'object_detail_distance', section: '[untested]', group: 'rt_perf', label: 'Distância de Objetos (LOD)', control: 'select', options: ['default', '0.25', '0.5', '0.75', '1', '1.5', '2'], tip: 'Escala de distância de detalhe de objetos (0.5 reduz draw calls e RAM).' },
    { key: 'small_cull_threshold', section: '[untested]', group: 'rt_perf', label: 'Culling de Objetos Pequenos', control: 'select', options: ['default', '0', '1', '2', '4'], tip: 'Descarta objetos minúsculos distantes mais cedo (2 = ótimo ganho).' },
    { key: 'ssro_sample_count', section: '[untested]', group: 'rt_perf', label: 'Amostras SSR/SSAO', control: 'select', options: ['default', '1', '2', '4', '8'], tip: 'Quantidade de amostras de reflexo/oclusão em tela (2 = leve e limpo).' },
    { key: 'shadow_particle_shadows', section: '[untested]', group: 'rt_perf', label: 'Sombras de Partículas', control: 'segmented', options: TRI_STATE, tip: 'Sombras geradas por fumaça e partículas.' },
    { key: 'directional_screen_space_shadow_quality', section: '[untested]', group: 'rt_perf', label: 'Sombras Screen-Space', control: 'select', options: ['default', '0', '1', '2', '3'], tip: '0 desliga sombras de contato screen-space para ganhar FPS.' },
    { key: 'mirror_quality', section: '[untested]', group: 'rt_perf', label: 'Qualidade de Espelhos', control: 'select', options: Q_LEVELS, tip: 'Qualidade de reflexos em espelhos e retrovisores.' },
    { key: 'subsurface_scatter_quality', section: '[untested]', group: 'rt_perf', label: 'Subsurface Scattering', control: 'select', options: Q_LEVELS, tip: 'Dispersão de luz na pele e folhagens.' },
    { key: 'decal_quality', section: '[untested]', group: 'rt_perf', label: 'Qualidade de Decais', control: 'select', options: Q_LEVELS, tip: 'Marcas de pneu, impactos e sujeira no cenário.' },
    { key: 'deepsurface_quality', section: '[untested]', group: 'rt_perf', label: 'Deformação de Superfície', control: 'select', options: Q_LEVELS, tip: 'Profundidade em lama, areia e superfícies deformáveis.' },
    { key: 'fur_display_quality', section: '[untested]', group: 'rt_perf', label: 'Pelos / Fur', control: 'select', options: Q_LEVELS, tip: 'Detalhe de pelos de animais e tecidos.' },
    { key: 'hair_simulation_quality', section: '[untested]', group: 'rt_perf', label: 'Simulação de Cabelo', control: 'select', options: Q_LEVELS, tip: 'Física de fios de cabelo.' },
    { key: 'pom_quality', section: '[untested]', group: 'rt_perf', label: 'Parallax Occlusion (POM)', control: 'select', options: Q_LEVELS, tip: 'Relevo em calçadas, tijolos e paredes.' },
    { key: 'imposter_quality', section: '[untested]', group: 'rt_perf', label: 'Imposters Distantes', control: 'select', options: Q_LEVELS, tip: 'Qualidade de árvores e estruturas distantes.' },
    { key: 'lens_flares_screen_res_div_exponent', section: '[untested]', group: 'rt_perf', label: 'Resolução de Lens Flares', control: 'select', options: ['default', '0', '1', '2', '3'], tip: 'Divisor de resolução dos reflexos de lente (2 = mais leve).' }
  ];

  var GRAPHICS_GROUPS = [
    { id: 'display', title: 'Tela e Resolução' },
    { id: 'fps', title: 'FPS e Frame Generation' },
    { id: 'upscaling', title: 'Upscaling (FSR / DLSS)' },
    { id: 'latency', title: 'Latência de Driver' },
    { id: 'post', title: 'Pós-processamento e Memória de Textura' },
    { id: 'quality', title: 'Qualidade Visual [untested]' },
    { id: 'experimental', title: 'Opções Experimentais' },
    { id: 'rt_perf', title: 'RT Leve & Otimizações Ultra FPS [untested]' }
  ];

  var HOTKEYS = [
    { label: 'F8 (Recomendado)', value: '119' },
    { label: 'F7', value: '118' },
    { label: 'F4', value: '115' },
    { label: 'F9', value: '120' },
    { label: 'Insert', value: '45' }
  ];

  var LANGUAGES = [
    { label: 'Português (BR)', value: 'pt-BR' },
    { label: 'English (US)', value: 'en-US' },
    { label: 'Español', value: 'es-ES' },
    { label: 'Français', value: 'fr-FR' },
    { label: 'Italiano', value: 'it-IT' },
    { label: 'Türkçe', value: 'tr-TR' },
    { label: '中文 (CN)', value: 'zh-CN' }
  ];

  var FOOTBALL_CLUB_PRESETS = [
    { id: 'gremio-tricolor', name: 'Grêmio Tricolor 2026', pattern: 'stripes_v', colorPrimary: '#0D80BF', colorSecondary: '#10141A', colorTrim: '#F5F7FA', badgeText: 'GFPA', sponsorText: 'IMORTAL' },
    { id: 'gremio-branca', name: 'Grêmio Branca (Reserva)', pattern: 'chest_band', colorPrimary: '#F5F7FA', colorSecondary: '#0D80BF', colorTrim: '#10141A', badgeText: 'GFPA', sponsorText: 'TRICOLOR' },
    { id: 'gremio-black', name: 'Grêmio Black Edition', pattern: 'stripes_v', colorPrimary: '#11161F', colorSecondary: '#0A5E91', colorTrim: '#38BDF8', badgeText: 'GFPA', sponsorText: 'ARENA' },
    { id: 'inter', name: 'Internacional (Colorado)', pattern: 'solid', colorPrimary: '#C8102E', colorSecondary: '#9E0B22', colorTrim: '#FFFFFF', badgeText: 'SCI', sponsorText: 'COLORADO' },
    { id: 'flamengo', name: 'Flamengo Rubro-Negro', pattern: 'stripes_h', colorPrimary: '#C51624', colorSecondary: '#111114', colorTrim: '#F5F5F7', badgeText: 'CRF', sponsorText: 'MENGO' },
    { id: 'corinthians', name: 'Corinthians Alvinegro', pattern: 'solid', colorPrimary: '#F5F7FA', colorSecondary: '#111418', colorTrim: '#111418', badgeText: 'SCCP', sponsorText: 'TIMAO' },
    { id: 'palmeiras', name: 'Palmeiras Alviverde', pattern: 'solid', colorPrimary: '#006437', colorSecondary: '#004A28', colorTrim: '#F5F7FA', badgeText: 'SEP', sponsorText: 'VERDAO' },
    { id: 'saopaulo', name: 'São Paulo Tricolor', pattern: 'chest_band', colorPrimary: '#F5F7FA', colorSecondary: '#C8102E', colorTrim: '#111418', badgeText: 'SPFC', sponsorText: 'SOBERANO' },
    { id: 'brasil', name: 'Seleção Brasileira Canarinho', pattern: 'solid', colorPrimary: '#F7D117', colorSecondary: '#009C3B', colorTrim: '#002776', badgeText: 'BRA', sponsorText: 'BRASIL' },
    { id: 'custom', name: 'Personalizado (Suas Cores)', pattern: 'sash', colorPrimary: '#0D80BF', colorSecondary: '#10141A', colorTrim: '#FF368F', badgeText: 'VICE', sponsorText: 'LEONIDA FC' }
  ];

  var store = {
    page: 'inicio',
    loading: true,
    gameRunning: false,
    playBusy: false,
    logExpanded: false,
    gfxSearch: '',
    showAllIncompatible: false,
    selectedCacheTarget: 'cache',
    logs: [],
    bootstrap: null,
    hardware: null,
    config: null,
    savedConfigJson: '',
    runtimes: [],
    modModes: [],
    suite: null,
    graphicsSaved: {},
    graphicsDraft: {},
    graphicsPath: '',
    graphicsExists: false,
    profiles: [],
    activeProfileId: '',
    uiPrefs: {
      theme: 'vice-neon',
      accentColor: '#FF368F',
      effectIntensity: 'medium',
      animations: true,
      density: 'comfortable',
      sidebarCollapsed: false,
      lowPowerMode: false,
      showBanner: true
    },
    saves: [],
    caches: null,
    updateInfo: null,
    updateDownloading: false,
    updateProgress: { pct: 0, text: '' },
    radarItems: [],
    radarLoading: false,
    streamMods: null,
    jerseyBusy: false,
    jerseyForm: {
      clubId: 'gremio-tricolor',
      clubName: 'Grêmio Tricolor 2026',
      pattern: 'stripes_v',
      colorPrimary: '#0D80BF',
      colorSecondary: '#10141A',
      colorTrim: '#F5F7FA',
      playerName: 'JASON',
      playerNumber: '10',
      badgeText: 'GFPA',
      sponsorText: 'IMORTAL',
      character: 'Jason',
      resolution: 1024
    }
  };

  function getVendorKey() {
    var hw = store.hardware;
    if (!hw) return 'unknown';
    if (hw.isAmd) return 'amd';
    if (hw.isNvidia) return 'nvidia';
    if (hw.isIntel) return 'intel';
    return 'unknown';
  }

  function getActiveRuntimeKey() {
    if (!store.config) return 'auto';
    var idx = store.config.runtime;
    var map = ['auto', 'nextena', 'darner', 'larpcity', 'larp-amd', 'vodka', 'custom', 'victory-bogdy', 'kelvaroq', 'lmb', 'clancy'];
    return map[idx] || 'auto';
  }

  function isSettingsIniSupportedByRuntime() {
    var rt = getActiveRuntimeKey();
    return rt === 'larpcity' || rt === 'larp-amd' || rt === 'vodka' || rt === 'victory-bogdy' || rt === 'kelvaroq' || rt === 'lmb' || rt === 'clancy' || rt === 'custom';
  }

  function isGraphicsOptionVisible(item) {
    if (store.showAllIncompatible) return true;
    var vendor = getVendorKey();
    var rt = getActiveRuntimeKey();
    if (item.vendors && item.vendors.indexOf(vendor) === -1) return false;
    if (item.runtimes && item.runtimes.indexOf(rt) === -1) return false;
    return true;
  }

  function getFilteredOptions(item) {
    if (!item.filterOptionsByVendor || store.showAllIncompatible) return item.options;
    var vendor = getVendorKey();
    if (vendor === 'amd' || vendor === 'intel') {
      return item.options.filter(function (o) { return o !== 'dlss'; });
    }
    return item.options;
  }

  function getGraphicsDiff() {
    var diffs = [];
    for (var i = 0; i < GRAPHICS_SCHEMA.length; i++) {
      var k = GRAPHICS_SCHEMA[i].key;
      var oldV = (store.graphicsSaved[k] || 'default').toLowerCase();
      var newV = (store.graphicsDraft[k] || 'default').toLowerCase();
      if (oldV !== newV) {
        diffs.push({ key: k, label: GRAPHICS_SCHEMA[i].label, from: store.graphicsSaved[k] || 'default', to: store.graphicsDraft[k] || 'default' });
      }
    }
    return diffs;
  }

  function hasConfigChanges() {
    if (!store.config || !store.savedConfigJson) return false;
    return JSON.stringify(store.config) !== store.savedConfigJson;
  }

  /* Honest qualitative + calibrated VRAM/FPS estimator (never pretends to be a benchmark) */
  function estimateGraphicsImpact() {
    var hw = store.hardware;
    var g = store.graphicsDraft || {};
    var vramCap = hw && hw.vramGb > 0 ? hw.vramGb : 0;

    var resMap = { '1280x720': 6.0, '1664x936': 7.4, '1920x1080': 8.8, '2560x1440': 11.4, '3840x2160': 15.2 };
    var resVal = g.resolution && resMap[g.resolution] ? resMap[g.resolution] : 8.8;
    var texDelta = g.texture_detail === '1 level down' ? -1.4 : (g.texture_detail === '2 levels down' ? -2.6 : 0);

    var qWeight = { low: -0.35, medium: 0, high: 0.45, ultra: 0.95 };
    var qKeys = ['texture_quality', 'global_illumination_quality', 'directional_shadow_quality', 'reflection_quality', 'volumetrics_quality'];
    var qDelta = 0;
    for (var i = 0; i < qKeys.length; i++) {
      var v = (g[qKeys[i]] || 'default').toLowerCase();
      if (qWeight[v] !== undefined) qDelta += qWeight[v];
    }

    var fgMult = g.frame_generation === '2x' ? 2 : (g.frame_generation === '3x' ? 3 : (g.frame_generation === '4x' ? 4 : 1));
    var fgVram = fgMult > 1 ? 0.65 : 0;
    var estVram = Math.max(4.0, +(resVal + texDelta + qDelta + fgVram).toFixed(1));

    var warnings = [];
    if (fgMult > 1 && g.upscaler === 'off') {
      warnings.push('Frame Generation requer upscaler FSR ou DLSS ativo para operar corretamente.');
    }
    if (getVendorKey() === 'amd' && (g.upscaler === 'dlss' || g.frame_generator === 'dlss')) {
      warnings.push('DLSS não é compatível com GPUs AMD Radeon; utilize FSR.');
    }
    if (vramCap > 0 && estVram > vramCap * 0.9) {
      warnings.push('Consumo estimado próximo ao limite de VRAM (' + vramCap.toFixed(1) + ' GB). Considere "1 level down" em Texturas.');
    }

    // Qualitative impact if hardware is unknown or very low VRAM
    if (!hw || vramCap <= 0) {
      return {
        calibrated: false,
        vramText: 'Indisponível',
        vramPct: 0,
        vramSeverity: 'info',
        fpsBaseText: 'Qualitativo',
        fpsFgText: fgMult > 1 ? (fgMult + 'x FG') : 'Sem FG',
        impactLevel: qDelta > 1.5 || resVal >= 11.4 ? 'Alto' : (qDelta < 0 ? 'Leve' : 'Moderado'),
        warnings: warnings
      };
    }

    // Reference heuristic anchored loosely to VRAM tier + resolution + upscaler mode (explicitly labeled as estimate)
    var upFactor = { 'ultra performance': 1.38, 'performance': 1.25, 'balanced': 1.15, 'quality': 1.06, 'off': 0.90 }[(g.upscaler_mode || 'default').toLowerCase()] || 1.0;
    var resFactor = { '1280x720': 1.35, '1664x936': 1.15, '1920x1080': 1.0, '2560x1440': 0.74, '3840x2160': 0.48 }[g.resolution || '1920x1080'] || 1.0;
    var gpuBase = vramCap >= 15 ? 36 : (vramCap >= 11 ? 30 : 22);
    var fpsBase = Math.max(12, Math.min(60, Math.round((gpuBase * resFactor * upFactor) - qDelta * 2.5)));
    var cap = parseInt(g.frame_rate, 10);
    if (!isNaN(cap) && cap > 0) fpsBase = Math.min(fpsBase, cap);
    var fpsFg = fgMult > 1 ? Math.round(fpsBase * fgMult) : fpsBase;
    var pct = Math.min(100, Math.round((estVram / vramCap) * 100));
    var sev = pct >= 90 ? 'err' : (pct >= 76 ? 'warn' : 'ok');

    return {
      calibrated: true,
      vramText: estVram.toFixed(1).replace('.', ',') + ' GB',
      vramCapText: vramCap.toFixed(1).replace('.', ',') + ' GB',
      vramPct: pct,
      vramSeverity: sev,
      fpsBaseText: '~' + fpsBase,
      fpsFgText: fgMult > 1 ? ('~' + fpsFg) : 'Off',
      fgMult: fgMult,
      impactLevel: pct >= 85 ? 'Alto' : (pct >= 62 ? 'Moderado' : 'Leve'),
      warnings: warnings
    };
  }

  function buildPresetValues(presetName) {
    var hw = store.hardware || { isNvidia: false, isAmd: true, vramGb: 16 };
    var highVram = hw.vramGb >= 12.0;
    var out = {};
    for (var i = 0; i < GRAPHICS_SCHEMA.length; i++) out[GRAPHICS_SCHEMA[i].key] = 'default';

    if (presetName === 'padroes') return out;

    if (presetName === 'ultra-fps') {
      out.resolution = '1920x1080';
      out.frame_rate = '60';
      out.upscaler = hw.isNvidia ? 'dlss' : 'fsr';
      out.upscaler_mode = 'balanced';
      out.upscaler_sharpening = '0.8';
      out.frame_generation = hw.isNvidia ? '4x' : '3x';
      out.frame_generator = hw.isNvidia ? 'dlss' : 'mvfg';
      out.antilag2 = hw.isAmd ? 'on' : 'default';
      out.reflex = hw.isNvidia ? 'boost' : 'default';
      out.texture_detail = highVram ? 'full' : '1 level down';
      out.motion_blur = 'off';
      out.texture_quality = highVram ? 'high' : 'medium';
      out.lighting_quality = 'high';
      out.directional_shadow_quality = 'medium';
      out.global_illumination_quality = 'medium';
      out.reflection_quality = 'medium';
      out.volumetrics_quality = 'medium';
      out.water_quality = 'medium';
      out.local_shadow_quality = 'low';
      out.mirror_quality = 'low';
      out.particle_quality = 'low';
      out.subsurface_scatter_quality = 'low';
      out.async_compute_enabled = 'on';
      out.vrs_enabled = 'on';
      out.bvh_quality = 'low';
      out.rt_directional_shadows = 'low';
      out.rt_local_shadows = 'low';
      out.rt_lod_light_shadows = 'off';
      out.shadow_particle_shadows = 'off';
      out.directional_screen_space_shadow_quality = '0';
      out.ssro_sample_count = '2';
      out.tree_tessellation_enabled = 'off';
      out.grass_lod = '0.5';
      out.object_detail_distance = '0.5';
      out.small_cull_threshold = '2';
      out.lens_flares_screen_res_div_exponent = '2';
      out.decal_quality = 'low';
      out.deepsurface_quality = 'low';
      out.fur_display_quality = 'low';
      out.hair_simulation_quality = 'low';
      out.pom_quality = 'low';
      out.imposter_quality = 'low';
      return out;
    }

    if (presetName === 'desempenho') {
      out.resolution = '1664x936';
      out.frame_rate = '60';
      out.upscaler = hw.isNvidia ? 'dlss' : 'fsr';
      out.upscaler_mode = 'performance';
      out.upscaler_sharpening = '0.4';
      out.frame_generation = '2x';
      out.frame_generator = hw.isNvidia ? 'dlss' : 'fsr';
      out.antilag2 = hw.isAmd ? 'on' : 'default';
      out.reflex = hw.isNvidia ? 'boost' : 'default';
      out.texture_detail = '1 level down';
      out.motion_blur = 'off';
      out.texture_quality = 'medium';
      out.global_illumination_quality = 'low';
      out.lighting_quality = 'medium';
      out.directional_shadow_quality = 'low';
      out.local_shadow_quality = 'low';
      out.reflection_quality = 'low';
      out.water_quality = 'medium';
      out.volumetrics_quality = 'low';
      out.particle_quality = 'low';
      out.grass_lod = '0.5';
      return out;
    }

    if (presetName === 'equilibrado') {
      out.resolution = '1920x1080';
      out.frame_rate = '60';
      out.upscaler = hw.isNvidia ? 'dlss' : 'fsr';
      out.upscaler_mode = 'balanced';
      out.upscaler_sharpening = '0.4';
      out.frame_generation = '2x';
      out.frame_generator = hw.isNvidia ? 'dlss' : 'fsr';
      out.antilag2 = hw.isAmd ? 'on' : 'default';
      out.reflex = hw.isNvidia ? 'on' : 'default';
      out.texture_detail = highVram ? 'full' : '1 level down';
      out.motion_blur = 'off';
      out.texture_quality = 'medium';
      out.global_illumination_quality = 'medium';
      out.lighting_quality = 'medium';
      out.directional_shadow_quality = 'medium';
      out.local_shadow_quality = 'medium';
      out.reflection_quality = 'medium';
      out.water_quality = 'medium';
      out.volumetrics_quality = 'medium';
      out.particle_quality = 'medium';
      out.grass_lod = '1';
      return out;
    }

    if (presetName === 'qualidade') {
      out.resolution = highVram ? '2560x1440' : '1920x1080';
      out.frame_rate = '60';
      out.upscaler = hw.isNvidia ? 'dlss' : 'fsr';
      out.upscaler_mode = 'quality';
      out.upscaler_sharpening = '0.4';
      out.frame_generation = '2x';
      out.frame_generator = hw.isNvidia ? 'dlss' : 'fsr';
      out.antilag2 = hw.isAmd ? 'on' : 'default';
      out.reflex = hw.isNvidia ? 'on' : 'default';
      out.texture_detail = 'full';
      out.motion_blur = 'off';
      out.texture_quality = 'ultra';
      out.global_illumination_quality = 'high';
      out.lighting_quality = 'high';
      out.directional_shadow_quality = 'high';
      out.local_shadow_quality = 'high';
      out.reflection_quality = 'high';
      out.water_quality = 'high';
      out.volumetrics_quality = 'high';
      out.particle_quality = 'high';
      out.grass_lod = '1.5';
      return out;
    }

    // gpu-ideal (matches existing C# ApplyRecommendedGraphicsPreset behavior)
    out.resolution = highVram ? '1920x1080' : '1664x936';
    out.frame_rate = '60';
    out.upscaler = hw.isNvidia ? 'dlss' : 'fsr';
    out.upscaler_mode = highVram ? 'quality' : 'balanced';
    out.upscaler_sharpening = '0.4';
    out.frame_generation = '2x';
    out.frame_generator = hw.isNvidia ? 'dlss' : 'fsr';
    out.antilag2 = hw.isAmd ? 'on' : 'default';
    out.reflex = hw.isNvidia ? 'on' : 'default';
    out.texture_detail = highVram ? 'full' : '1 level down';
    out.motion_blur = 'off';
    out.first_person = 'off';
    var q = highVram ? 'high' : 'medium';
    out.texture_quality = q;
    out.global_illumination_quality = q;
    out.lighting_quality = q;
    out.directional_shadow_quality = q;
    out.local_shadow_quality = 'medium';
    out.reflection_quality = q;
    out.water_quality = q;
    out.volumetrics_quality = 'medium';
    out.particle_quality = q;
    out.grass_lod = '1';
    return out;
  }

  global.ViceState = {
    THEMES: THEMES,
    ACCENT_SWATCHES: ACCENT_SWATCHES,
    GRAPHICS_SCHEMA: GRAPHICS_SCHEMA,
    GRAPHICS_GROUPS: GRAPHICS_GROUPS,
    HOTKEYS: HOTKEYS,
    LANGUAGES: LANGUAGES,
    FOOTBALL_CLUB_PRESETS: FOOTBALL_CLUB_PRESETS,
    store: store,
    getVendorKey: getVendorKey,
    getActiveRuntimeKey: getActiveRuntimeKey,
    isSettingsIniSupportedByRuntime: isSettingsIniSupportedByRuntime,
    isGraphicsOptionVisible: isGraphicsOptionVisible,
    getFilteredOptions: getFilteredOptions,
    getGraphicsDiff: getGraphicsDiff,
    hasConfigChanges: hasConfigChanges,
    estimateGraphicsImpact: estimateGraphicsImpact,
    buildPresetValues: buildPresetValues
  };
})(window);
