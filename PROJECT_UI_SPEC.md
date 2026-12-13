# Menyoo Instant Launcher — Especificação Completa do Projeto & Inventário de UI (`v2.4.1`)

Documento de referência técnica e funcional para planejamento da **reformulação de UI/UX** do **Menyoo Instant Launcher (Suite Leonida)**. Contém o mapeamento exato de todas as telas, controles, opções, arquivos de configuração, automações internas e pontos de melhoria identificados no código atual ([src/Menyoo_Instant_Launcher.cs](src/Menyoo_Instant_Launcher.cs)).

---

## 1. Visão Geral do Projeto

| Item | Detalhe |
| :--- | :--- |
| **Nome / Versão Atual** | `Menyoo Instant Launcher v2.4.1` (Suite Leonida) |
| **Repositório GitHub** | `ruffghanor20/menyoo_launcher_instant` (`main`) |
| **Stack Atual** | C# 5 / `.NET Framework 4.x` (`csc.exe`), **WinForms** nativo x64, zero dependências externas |
| **Arquivos do Repositório** | `src/Menyoo_Instant_Launcher.cs` (~3.945 linhas), `build.ps1`, `package_standalone.ps1`, `assets/launcher.ico`, `README.md` |
| **Formato de Distribuição** | **Executável Único All-in-One (`~266 MB`)**: stub WinForms (`~130 KB`) + payload ZIP (`1.851` arquivos) anexado após o PE com trailer `MILPK24\0` (24 bytes) |
| **Dimensão Atual da Janela** | Fixa `904 × 778` px (`FixedSingle`, sem redimensionamento) |
| **Paleta Atual** | Fundo `#0C1218`, Cards `#141D27`, Inputs `#1C2836`, Borda `#283E4E`, Esmeralda `#10B981`, Ciano `#00D4FF`, Verde `#34E89E`, Roxo `#946CFF`, Âmbar `#FFB946` |

### Flags de Linha de Comando (CLI Headless)
Executáveis sem abrir a janela principal (usados em testes/automação):
- `--probe` — Imprime versão, repo, GPU DXGI, VendorId, Arquitetura, VRAM, RAM, Commit/Pagefile, Threads, MultiGPU, `TDR_Delay`, `HAGS` e recomendação automática.
- `--check-update` — Consulta `api.github.com/repos/ruffghanor20/menyoo_launcher_instant/releases/latest` e informa se há versão mais nova e o link direto do `.exe`.
- `--bundle-info` — Inspeciona o trailer `MILPK24\0` do executável (offset, tamanho do payload em bytes/MB e contagem de entradas ZIP).

---

## 2. Estrutura Atual da Interface (Mapa de Telas)

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ HEADER (76px)   Título + Subtítulo Emuladores/Mods     [Pill Update GitHub]  │
├──────────────────────────────────────────────────────────────────────────────┤
│ NAV BAR (42px)  [▶ Jogar] [🎨 Gráficos F10] [🧩 Mod Menu] [🔄 Atualiz. & PC] │
├──────────────────────────────────────────────────────────────────────────────┤
│                                                                              │
│                       ÁREA DE CONTEÚDO DA ABA (554px)                        │
│                                                                              │
├──────────────────────────────────────────────────────────────────────────────┤
│ FOOTER (68px)   [TDR 15s] [Heap NV*] [Importar Save] [Logs] [Cache]  [JOGAR] │
└──────────────────────────────────────────────────────────────────────────────┘
  * Botão "Heap NV" aparece somente quando a GPU detectada é NVIDIA.
```

Além da janela principal, existe uma tela auxiliar de inicialização:
- **`BundleExtractForm` (`510 × 178`, modal sem botões de fechar):** aparece **apenas** na 1ª execução do `.exe` All-in-One (ou após um auto-update com novo payload) enquanto extrai `bin/`, `mods/`, `tools/` e `MediaRadio/` (~6 segundos). Nas aberturas seguintes, o arquivo `bin\.bundle_stamp` bate e a janela principal abre direto (~0,3s).

---

## 3. Inventário Completo de Funcionalidades e Opções

### 3.1. Cabeçalho Global (Header)
| Controle | Tipo | Comportamento |
| :--- | :--- | :--- |
| Título & Subtítulo | `Label` | Exibe versão atual (`v2.4.1`) e resumo dos 5 emuladores + Menyoo/VISE |
| Pill de Status GitHub (`_btnHeaderUpdate`) | `Button` | Checagem silenciosa em background ao abrir (`Shown`). Estados: `Checando GitHub...` → `✔ v2.4.1 Atualizado` (verde) / `⬆ Nova Versao vX.Y.Z!` (âmbar) / `GitHub: Offline`. Clicar leva direto para a Aba **Atualizações & PC** |

---

### 3.2. Aba 0 — `▶ Jogar & Emulador`

#### Card 1: Hardware Detectado (DXGI Real)
| Controle / Dado | Tipo | Descrição |
| :--- | :--- | :--- |
| Resumo de Hardware (`_lblHardware`) | `Label` | GPU (via `System32\dxgi.dll` real, ignorando proxy `dxgi.dll` do Menyoo), VRAM dedicada (GB), Arquitetura (`RDNA 2/3/4`, `RTX/GTX`, `Arc`), indicador `[2 GPUs: dGPU forcada]`, RAM física, CPU threads e status `HAGS: ON/OFF` |
| Recomendação Automática (`_lblAutoSummary`) | `Label` | Resume o melhor emulador + console (`Series S / Series X`) + Upscaler / Heap NVIDIA para o hardware detectado |
| Status TDR (`_lblTdrStatus`) | `Label` | `✔ TDR GPU: 15s` (se `>= 10s`) ou `⚠ TDR GPU: 2s` |
| `Auto-Configurar PC` (`_btnAutoConfig`) | `Button` | Reaplica a configuração recomendada (emulador, console, PSO 8ms, workers conforme CPU, Wave32 em AMD RDNA 2/3, Ray Tracing em NVIDIA 12GB+, Menyoo F8 pt-BR) |

#### Card 2: Pasta / Executável do Título
| Controle | Tipo | Descrição |
| :--- | :--- | :--- |
| Caminho do Título (`_txtGameDir`) | `TextBox` | Aceita pasta ou `.exe` direto (resolve automaticamente `*_master.exe` ou maior `.exe` válido da pasta) |
| `Selecionar...` (`_btnBrowse`) | `Button` | Abre `OpenFileDialog` filtrando `*.exe` e salva em `game-dir.txt` + `launcher.ini` |
| Validação (`_lblGameStatus`) | `Label` | `✔ Executavel validado (<nome>.exe)` ou aviso âmbar |

#### Card 3: Emulador / Port Atualizado
| Controle | Tipo | Opções Exatas |
| :--- | :--- | :--- |
| Seletor de Emulador (`_cmbRuntime`) | `ComboBox` | **0.** `Auto` (Nextena v1.2.0 AMD/Intel \| Darner 12.12 NVIDIA)<br>**1.** `Nextena v1.2.0` (Zero Preload + Fast Tex Stream)<br>**2.** `Darner v2026.12.12.03` (Zero Preload + DLSS/FSR)<br>**3.** `LarpCity v1.3.1-amd` (Estável AMD/NV + F10 PT-BR + Mods)<br>**4.** `larp-amd v4.7.2` (AMD Radeon Dedicado + HDR10)<br>**5.** `VODKA v0.7.0` (NVIDIA DLSS/FG + Radeon Exp. + F9/F10 + FOV)<br>**6.** `Outro Emulador (Personalizado)...` |
| Caminho Personalizado (`_txtCustomRuntime`) | `TextBox` | Habilitado apenas no modo `Personalizado` (nos demais mostra o caminho detectado de LarpCity/larp-amd/VODKA) |
| `Escolher .exe` (`_btnBrowseRuntime`) | `Button` | Seleciona qualquer executável compatível (`larp.exe`, `darner.exe`, `victory.exe`, `vodka.exe`, etc.) |
| Dica do Motor (`_lblRtHint`) | `Label` | Exibe status de disponibilidade e características do emulador escolhido |

> **Resolução de caminhos embutidos vs. externos:** `LarpCity`, `larp-amd` e `VODKA` procuram primeiro nas pastas existentes do usuário (`Downloads\Larp`, `Downloads\larp-amd-fix-4.7.2`, `Downloads\Vodka`) e, se ausentes (ex.: PC novo usando o `.exe` All-in-One), usam automaticamente `bin\runtimes\{larpcity,larp-amd,vodka}\`.

#### Card 4: Desempenho, Compilação & Execução
| Controle | Tipo | Opções / Valores | Salvo em |
| :--- | :--- | :--- | :--- |
| Atalho `Abrir Graficos Avancados (F10) →` | `Button` | Pula para a Aba 1 | — |
| Perfil do Console (`_cmbConsole`) | `ComboBox` | `Xbox Series S (1080p — Mais Estavel)` \| `Xbox Series X (4K — 12+ GB VRAM)` | `launcher.ini` (`console`) |
| Modo de Tela (`_cmbDisplay`) | `ComboBox` | `Janela (Padrao)` \| `Borderless` | `launcher.ini` (`display`) |
| Orçamento PSO/Frame (`_cmbPsoBudget`) | `ComboBox` | `8 ms (Padrao)` \| `16 ms (Medio)` \| `0 ms (Esperar)` | `launcher.ini` (`pso_budget`) |
| Workers (`_cmbWorkers`) | `ComboBox` | `2 (Estavel)` \| `4 (Rapido)` \| `6 (Max)` | `launcher.ini` (`workers`) |
| VRS Hardware (`_cmbVrs`) | `ComboBox` | `Desligado` \| `2x1 (Balanceado)` \| `2x2 (Desempenho)` *(usado no Nextena)* | `launcher.ini` (`vrs`) |
| `Pular Intro (-skipToIIS)` (`_chkSkipIntro`) | `CheckBox` | Ativa `-- -skipToIIS` (Larp/VODKA) e `VICTORY_SKIP_INTRO=1` (Nextena) | `launcher.ini` (`skip_intro`) |
| `AMD Wave32 + FSR 3.1` (`_chkAmdWave32`) | `CheckBox` | Força `Wave=32` e `FSR=3` para estabilidade/cores em RDNA 2/3 | `launcher.ini` (`amd_wave32`) |
| `Ray Tracing BVH` (`_chkRayTracing`) | `CheckBox` | Define `VICTORY_BVH_BUILDER=1` (Nextena; no Larp é controlado pelo F10) | `launcher.ini` (`ray_tracing`) |

#### Card 5: Atalhos & Log ao Vivo
| Controle | Tipo | Descrição |
| :--- | :--- | :--- |
| Barra de Atalhos (`_lblShortcuts`) | `Label` | Atualiza dinamicamente conforme o emulador e o Mod Menu escolhidos |
| Console de Log (`_txtLog`) | `TextBox` (read-only) | Exibe diagnóstico inicial + filtro de eventos importantes do emulador em execução (`build`, `FSR`, `DLSS`, `wave lanes`, `ERROR`, `fps`, `pipelines`, `AMD GPU`, `ViceHook`, `Menyoo`). O log integral é gravado em `logs\instant-<modo>-<data>.log` |

---

### 3.3. Aba 1 — `🎨 Gráficos Avançados (F10)`

Lê e grava diretamente em `data\<TitleID>\settings.ini` (padrão `7952987A`) via `SettingsIniStore.SaveMerging`, **preservando todos os comentários originais e chaves extras**.

#### Barra Superior de Ações
| Controle | Ação |
| :--- | :--- |
| Status (`_lblGfxStatus`) | Mostra se `settings.ini` foi lido ou hora do último salvamento |
| `Preset GPU Ideal` | Aplica automaticamente perfil otimizado conforme GPU/VRAM (`dlss` + `reflex=on` em NVIDIA vs `fsr` + `antilag2=on` em AMD; `1080p`/`high`/`full` se VRAM >= 12 GB ou `936p`/`medium`/`1 level down` se < 12 GB) e salva |
| `Padroes` | Reseta todas as 28 opções para `default` (valores originais do título) e salva |
| `Abrir .ini` | Abre `settings.ini` no editor padrão do Windows |
| `💾 Salvar Graficos` | Grava todas as 28 chaves no `settings.ini` |

#### Seção `[picture]` — 16 Opções (Grade 4×4)
| Chave no `settings.ini` | Rótulo Atual | Valores Disponíveis |
| :--- | :--- | :--- |
| `resolution` | Resolução de Saída | `default`, `1280x720`, `1664x936`, `1920x1080`, `2560x1440`, `3840x2160` |
| `frame_rate` | Limite de FPS | `default`, `30`, `40`, `60` |
| `upscaler` | Upscaler | `default`, `off`, `fsr`, `dlss` |
| `upscaler_mode` | Modo Upscaler | `default`, `quality`, `balanced`, `performance`, `ultra performance` |
| `frame_generation` | Frame Generation | `default`, `off`, `2x`, `3x`, `4x` |
| `frame_generator` | Gerador de Quadros | `default`, `fsr`, `dlss` |
| `upscaler_sharpening` | Nitidez (Sharpening) | `default`, `off`, `0.2`, `0.4`, `0.6`, `0.8`, `1` |
| `exposure` | Exposição (Brilho EV) | `default`, `-1.0`, `-0.5`, `-0.25`, `0.0`, `+0.25`, `+0.5`, `+1.0` |
| `antilag2` | AMD Anti-Lag 2 | `default`, `off`, `on` |
| `reflex` | NVIDIA Reflex | `default`, `off`, `on`, `boost` |
| `texture_detail` | Detalhe Texturas (VRAM) | `default`, `full`, `1 level down`, `2 levels down` |
| `motion_blur` | Motion Blur | `default`, `off`, `on` |
| `taa` | Anti-Aliasing (TAA) | `default`, `0`, `1`, `2` |
| `borderless` | Tela Sem Bordas | `default`, `off`, `on` |
| `sync_interval` | VSync (Sync Interval) | `default`, `1`, `2`, `3`, `4` |
| `first_person` | Câmera 1ª Pessoa (VODKA) | `default`, `off`, `on` |

#### Seção `[untested]` — 12 Opções (Grade 4×3)
| Chave no `settings.ini` | Rótulo Atual | Valores Disponíveis |
| :--- | :--- | :--- |
| `graphics_quality_preset` | Preset Gráfico do Título | `default`, `0`, `1`, `2`, `3` |
| `texture_quality` | Qualidade de Texturas | `default`, `low`, `medium`, `high`, `ultra` |
| `global_illumination_quality` | Iluminação Global (GI) | `default`, `low`, `medium`, `high`, `ultra` |
| `lighting_quality` | Iluminação Geral | `default`, `low`, `medium`, `high`, `ultra` |
| `directional_shadow_quality` | Sombras do Sol | `default`, `low`, `medium`, `high`, `ultra` |
| `local_shadow_quality` | Sombras Locais | `default`, `low`, `medium`, `high`, `ultra` |
| `reflection_quality` | Reflexos | `default`, `low`, `medium`, `high`, `ultra` |
| `water_quality` | Qualidade da Água | `default`, `low`, `medium`, `high`, `ultra` |
| `volumetrics_quality` | Volumétricos (Neblina/Luz) | `default`, `low`, `medium`, `high`, `ultra` |
| `particle_quality` | Partículas | `default`, `low`, `medium`, `high`, `ultra` |
| `grass_lod` | Distância da Grama (LOD) | `default`, `0.25`, `0.5`, `0.75`, `1`, `1.5`, `2` |
| `async_compute_enabled` | Async Compute GPU | `default`, `off`, `on` |

---

### 3.4. Aba 2 — `🧩 Mod Menu & Suite`

#### Card 1: Seletor de Mod Menu Único (Zero Sobreposição)
| Controle | Tipo | Opções |
| :--- | :--- | :--- |
| Mod Menu Ativo (`_cmbModMenu`) | `ComboBox` | **0.** `Apenas Menyoo DX12 v4.1.2 (SDK v5 c/ MarketEmpire v3.1)`<br>**1.** `Apenas Kerosene v0.10.1-alpha (via ViceHook 0.3.2)`<br>**2.** `Apenas VISE v0.5.0 Menu (Natives + Luau + VFS + Compat)`<br>**3.** `Menyoo v4.1.2 + VISE v0.5.0 Scripts/VFS (Sem Menu VISE)`<br>**4.** `Nenhum Mod Menu (Jogo Limpo / So MediaRadio)` |
| Tecla Menyoo (`_cmbHotkey`) | `ComboBox` | `F8 (Recomendado)` (`119`), `F7` (`118`), `F4` (`115`), `F9` (`120`), `Insert` (`45`) — gravada em `menyooConfig.ini` (`open_key`) |
| Idioma (`_cmbLanguage`) | `ComboBox` | `pt-BR`, `en-US`, `es-ES`, `fr-FR`, `it-IT`, `tr-TR`, `zh-CN` — gravado em `menyooConfig.ini` (`language`) e enviado via `LARP_LANGUAGE` |
| Dica do Modo (`_lblModHint`) | `Label` | Explica quais overlays ficam ativos e quais são desativados reversivelmente (`.menyoo_disabled` / `.disabled`) |

> **Comportamento automático no Play:** o launcher sincroniza a cadeia completa de 4 arquivos (`dxgi.dll` + `button-icons-chain.dll` + `larp-button-icons.art` + `larp-button-icons.ini`), atualiza `menyooStuff\plugins\MarketEmpireSensor.dll`, alterna `Kerosene.asi` / `vise-menu.asi` / `vise_core.dll` e nunca deixa dois menus sobrepostos.

#### Card 2: Suite Leonida & Complementos Instalados
| Controle | Função |
| :--- | :--- |
| Status (`_lblLeonidaMods`) | Indica presença local de `MarketEmpire v3.1`, `MediaRadio`, `VISE 0.5.0` e `hdr-larp 1.3.0` |
| `📈 Abrir MarketEmpire v3.1` (`_btnMarketEmpire`) | Inicia `Desktop\MarketEmpire_Mod\MarketEmpire.exe` (desabilitado se ausente) |
| `🎵 Abrir Radio YT / Spotify` (`_btnMediaRadio`) | Inicia `MediaRadio\MediaRadio_Companion.exe` |
| `🎮 Instalar Icones Controle` (`_btnIconsMod`) | Inicia `tools\GTA_VI_Button_Icons_Installer.exe` |

#### Card 3: Guia Rápido de Atalhos em Jogo
Painel estático de consulta (`Menyoo F8 / RB+Baixo`, `Larp/VODKA F10 e F9`, `MarketEmpire F6/F7`, `Darner/Nextena F1`, `Alt+Enter`).

---

### 3.5. Aba 3 — `🔄 Atualizações & PC`

#### Card 1: Atualizador Oficial do Launcher (GitHub Releases)
| Controle | Comportamento |
| :--- | :--- |
| Status (`_lblUpdStatus`) | Versão instalada vs. última Release de `ruffghanor20/menyoo_launcher_instant` + progresso ao vivo em `%` e `MB` durante download |
| `🔍 Verificar Atualizacoes Agora` (`_btnUpdCheck`) | Consulta API GitHub em thread separada (TLS 1.2) |
| `⬇ Baixar e Atualizar EXE (1-Clique)` (`_btnUpdDownload`) | Baixa `Menyoo_Instant_Launcher.exe` via stream `HttpWebRequest` para `.new`, valida tamanho `> 40 KB` e assinatura PE `MZ`, executa `.cmd` temporário para trocar o `.exe` ao fechar e reabrir preservando saves/caches/configs |
| `🌐 Abrir Releases no GitHub` (`_btnUpdOpenGitHub`) | Abre a página da Release no navegador |
| Notas da Release (`_txtUpdNotes`) | Exibe tag, título, URL do `.exe` e changelog da Release |

#### Card 2: Radar de Emuladores & Mods + Diagnóstico Local
| Controle | Comportamento |
| :--- | :--- |
| `📡 Checar Versoes de Emuladores & Mods` (`_btnRadarCheck`) | Consulta em paralelo as versões upstream mais recentes de: `LarpCity/larp`, `LarpAmd/larp-amd`, `DarnerApp/Darner`, `letilav0/VISE`, `thyaguster/gta-vi-controller-icons-mod`, `sov87/hdr-larp` (GitHub) e `vodka/vodka` (Gitea), comparando **Local vs. Remoto** |
| `🖥 Mostrar Diagnostico Local` | Mostra GPU/VRAM/Arquitetura, RAM/Pagefile, CPU/TDR/HAGS e existência de cada um dos 5 emuladores + MarketEmpire + VISE + hdr-larp |
| Log do Radar (`_txtRadarLog`) | Área de saída monoespaçada |

---

### 3.6. Rodapé Global Persistente (Footer)
Visível em **todas as abas**:

| Botão | Visibilidade | Ação |
| :--- | :--- | :--- |
| `TDR 15s` (`_btnTdr`) | Sempre | Solicita UAC (`runas`) e ajusta `TdrLevel=3`, `TdrDelay=15`, `TdrDdiDelay=15` no Registro |
| `Heap NV (1024M/2048M)` (`_btnNvProfile`) | Somente NVIDIA | Solicita UAC e executa `darner.exe nv-profile --mb <1024|2048> --exe nextena_victory.exe` |
| `Importar Save` (`_btnImportSave`) | Sempre | Busca automática de saves existentes em `%LOCALAPPDATA%\{victory,larp,darner,DexNom Runtime}`, `Downloads\{Larp,larp-amd-*}` e pastas irmãs; ordena por data mais recente; alerta se o save local for mais novo; cria backup `saves_backup_<data>` antes de copiar; permite escolha manual de pasta |
| `Logs` (`_btnLogs`) | Sempre | Abre a pasta `logs\` no Explorer |
| `Limpar Cache` (`_btnClearCache`) | Sempre | Remove apenas `cache\` com confirmação (preserva `data\` / saves) |
| `▶ INICIAR JOGO` (`_btnPlay`) | Sempre (CTA principal) | Salva config, força dGPU em laptops híbridos (`UserGpuPreferences`), sincroniza cadeia DXGI/Menyoo/VISE/Kerosene, monta env vars, inicia o emulador capturando stdout/stderr e alerta automaticamente sobre `Heap NV` / `TDR` se o jogo sair com código `-2005270523` (`DXGI_ERROR_DEVICE_REMOVED`) |

---

## 4. Persistência & Mapa de Variáveis de Ambiente

### Arquivos Lidos / Gravados pelo Launcher
| Arquivo | Dono / Escopo | Conteúdo |
| :--- | :--- | :--- |
| `launcher.ini` | Launcher (`schema=2`) | `title_exe`, `runtime`, `custom_runtime`, `console`, `display`, `pso_budget`, `workers`, `vrs`, `skip_intro`, `amd_wave32`, `ray_tracing`, `mod_menu`, `hotkey`, `language` |
| `game-dir.txt` | Launcher / Compatibilidade | Diretório raiz do título |
| `data\<TitleID>\settings.ini` | Larp / VODKA (`F10`) + Aba 1 | 28 opções gráficas (`[picture]` e `[untested]`) |
| `bin\menyooStuff\menyooConfig.ini` | Menyoo DX12 | `open_key` e `language` (sincronizado também no emulador externo escolhido) |
| `bin\.bundle_stamp` | Auto-Extrator All-in-One | `v2.4.1\|<offset>\|<length>` para pular reextração nas aberturas seguintes |
| `logs\instant-<modo>-<data>.log` | Sessão de jogo | Saída completa stdout/stderr (ANSI removido) |

### Variáveis de Ambiente Injetadas no `OnPlayClick`
- **Nextena (`VICTORY_*`):** `GAME_DIR`, `CACHE_DIR`, `DATA_DIR`, `FIDELITYFX_DIR`, `PIPELINE_WARMUP_FRAMES=300`, `PIPELINE_WAIT_MS`, `PIPELINE_WORKERS`, `PORT_PLACE_RETRY=1`, `FAST_TEX_STREAM=1`, `TEXTURE_NO_WAIT=1`, `DSTORAGE_COALESCE=1`, `DSTORAGE_STAGING_MB=64`, `WINDOW_MODE`, `SKIP_INTRO`, `VRS`, `BVH_BUILDER`, `AMBIENT/AIR/FLOOR`, `FSR_PC=1`, `HOST_RDNA`, `HOST_WAVE=32`, `FSR_VERSION=3|4`.
- **Darner (`DARNER_*`):** `HOME`, `GAME_DIR`, `CACHE_DIR`, `DATA_DIR`.
- **LarpCity / larp-amd / VODKA (`LARP_*`):** `GAME_DIR`, `CACHE_DIR` (`cache_vodka` isolado no VODKA), `DATA_DIR`, `FSR_PATH`, `DLSS_PATH`, `SHADER_REPLACE`, `PIPELINE_WAIT_MS`, `PRELOAD_THREADS`, `DSTORAGE_WORKERS`, `DSTORAGE_STAGING_MB=64`, `DISPLAY_MODE`, `TRAINER=1`, `DS_TRIGGERS=1`, `PROMPTS=auto`, `NO_MODS=0`, `LANGUAGE`; em AMD: `COMPILER_GUARD=1`, `BVH_FENCES=1`, `HOST_MAX_WAVE=32`, `FSR_VERSION=3`; em VODKA + AMD: `LAZY_PIPELINES=1`, `PRELOAD_THREADS=2`, `PIPELINE_WORKERS=2`, `IN_WORLD_PIPELINE_WORKERS=1`.
- **Menyoo (`MENYOO_DX12*`):** `MENYOO_DX12=1|0`, `MENYOO_DX12_LIVE_HOOKS=1|0`, `MENYOO_DX12_DIR`.

---

## 5. Diagnóstico de UX & Pontos para a Reformulação da UI

Para organizar a nova interface de forma mais limpa, intuitiva e sem poluição visual, vale observar os principais pontos de atrito hoje:

1. **Controles sobrepostos ou espalhados entre abas:**
   - `Modo de Tela` (`Janela / Borderless`) está na **Aba 0** (`launcher.ini`) **e** `borderless` está na **Aba 1** (`settings.ini`) — podem confundir qual vence (env var `LARP_DISPLAY_MODE` vence o `settings.ini`).
   - `Perfil do Console` (`Series S 1080p / Series X 4K`) está na **Aba 0**, enquanto `Resolução de Saída` está na **Aba 1**.
   - **Sugestão:** Consolidar tudo de vídeo/exibição em um único lugar ou deixar um indicador claro de precedência (`Emulador` vs `settings.ini`).

2. **Opções que dependem do Emulador ou da GPU aparecem sempre juntas:**
   - `AMD Anti-Lag 2` e `AMD Wave32` não servem em NVIDIA; `NVIDIA Reflex` e `Heap NV` não servem em AMD.
   - `VRS Hardware` e `Ray Tracing BVH` só afetam o **Nextena**; `Câmera 1ª Pessoa` é recurso do **VODKA**; `settings.ini` (Aba 1 inteira) é lido por **LarpCity / larp-amd / VODKA**, não por Nextena/Darner.
   - **Sugestão:** Esconder, agrupar ou marcar com badge contextual (`Só AMD`, `Só NVIDIA`, `Só Larp/VODKA`, `Só Nextena`) conforme o hardware e o emulador selecionado.

3. **Controles binários (`off/on`) usando `ComboBox` em vez de Toggles modernos:**
   - Opções como `Motion Blur`, `Borderless`, `Anti-Lag 2`, `Async Compute`, `1ª Pessoa` hoje usam dropdowns de 3 opções (`default / off / on`). Um **Segmented Control (`Padrão | Off | On`)** ou **Switch estilizado** deixa a tela muito mais limpa e escaneável.

4. **Densidade alta na Aba 1 (`28` combos de uma vez):**
   - Dividir **Gráficos** em sub-seções com rolagem suave ou sub-abas (ex.: **Tela & Upscaling**, **Qualidade Visual**, **Avançado / Experimental**) melhora muito a legibilidade e evita sensação de "planilha".

5. **Fluxo de 1º Uso (Onboarding) vs. Uso Diário:**
   - Quem abre pela 1ª vez precisa de 3 passos óbvios: **(1) Pasta do Jogo → (2) Conferir GPU/Emulador/TDR/Heap NV → (3) Jogar**.
   - Quem já configurou quer abrir o launcher, ver **1 tela Home limpa** (Resumo do Perfil Ativo + Botão grande **JOGAR** + Acesso rápido a MarketEmpire/Radio + Log compacto) e só ir às configurações quando quiser ajustar algo.

6. **Limpeza de Cache por Emulador:**
   - Hoje `Limpar Cache` apaga apenas `cache\` e não oferece opção para limpar `cache_vodka\` separadamente.

7. **Limitação visual do WinForms padrão vs. alternativas:**
   - **Opção A — WinForms custom-drawn (mantém `.exe` nativo 100% zero dependências .NET Framework 4.x):** sidebar lateral escura (estilo *ReVictory / Heroic / Playnite*), cards com cantos arredondados via GDI+ anti-aliased, switches/pills customizados, janela redimensionável ou proporção widescreen (`1040×680`).
   - **Opção B — WebView2 (HTML/CSS/JS moderno dentro do `.exe`, igual ao MarketEmpire):** liberdade total de design (glassmorphism, animações, ícones SVG, layout responsivo, busca de opções), exigindo WebView2 Runtime (já presente no Windows 10/11 e já usado pelo `MediaRadio` e `Controller Icons`).

---

## 6. Proposta Inicial de Nova Arquitetura de Informação (Para Validação)

| Seção (Sidebar Esquerda) | O que agrupa |
| :--- | :--- |
| **🏠 Início (Play)** | Card herói do jogo + Status do Executável + Perfil ativo (GPU, Emulador, Console, Mod Menu) + Botão **▶ JOGAR** em destaque + Atalhos rápidos (`MarketEmpire`, `MediaRadio`) + Console de log expansível |
| **⚙️ Emulador & Engine** | Escolha entre os 5 emuladores (cards comparativos com tags `Recomendado p/ sua GPU`, `Zero-Preload`, `DLSS/FSR`) + Perfil Console + PSO Budget + Workers + Skip Intro + Opções específicas do motor (Wave32 / VRS / RT) |
| **🎨 Gráficos (F10)** | **Sub-abas ou grupos roláveis:** *(1) Tela, FPS & Upscaling (FSR/DLSS/FG)* · *(2) Latência & Pós-processo* · *(3) Qualidade Visual (`[untested]`)* + Presets rápidos (`Desempenho`, `Equilibrado`, `Qualidade`, `Padrão`) |
| **🧩 Mods & Suite** | Cards visuais mutuamente exclusivos para Mod Menu (`Menyoo v4.1.2`, `VISE v0.5.0`, `Kerosene`, `Menyoo + VISE Scripts`, `Limpo`) + Tecla/Idioma + Apps da Suite (`MarketEmpire`, `MediaRadio`, `Controller Icons`) + Guia de atalhos |
| **💾 Saves & Manutenção** | `Importar Save` (com lista visual dos saves encontrados e datas), `Abrir Logs`, `Limpar Cache` (seletivo: `cache\` e `cache_vodka\`), `TDR 15s`, `Heap NV` e Diagnóstico de Hardware (DXGI / RAM / Pagefile / HAGS) |
| **🔄 Atualizações** | Auto-update 1-clique do Launcher (com changelog formatado e progresso) + Radar Upstream de emuladores/mods |

---

## 7. Decisões para Definir Antes de Codificar a Nova UI

- [ ] **Tecnologia da nova UI:** WinForms estilizado (zero dependências extras, 1 arquivo `.cs`) **ou** WebView2 HTML/CSS/JS (visual nível app moderno)?
- [ ] **Navegação:** Sidebar lateral fixa (estilo *ReVictory* / *Discord* / *Steam*) **ou** Abas no topo?
- [ ] **Tamanho da janela:** Compacta fixa (ex.: `980×660`) **ou** redimensionável com scroll nas páginas de configuração?
- [ ] **Tema visual:** Manter **Dark Emerald / Cyan** (Suite Leonida), migrar para **Vice Neon (Rosa/Ciano)** ou **Carbon / Amber** (estilo *ReVictory*)?
- [ ] **Nível de simplificação:** Esconder automaticamente opções incompatíveis com a GPU/emulador atual (com toggle `"Mostrar opções avançadas"`)?
- [ ] **Funcionalidades novas desejadas nessa reformulação:** (ex.: perfis salvos nomeados, seletor de `cache_vodka`, gerenciador visual de saves, editor de `settings.ini` com preview de impacto em VRAM/FPS?)
