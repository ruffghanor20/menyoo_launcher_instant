# Menyoo Instant Launcher v2.5 — Vice Neon 2.0 (All-in-One NVIDIA & AMD + WebView2 + Auto-Update)

Launcher nativo Windows x64 (`.NET Framework 4.x`) **All-in-One (executável único auto-extraível)** com a nova interface **Vice Neon 2.0** em **WebView2** (com fallback automático para a UI clássica WinForms via `--legacy-ui`), **sidebar recolhível em 6 seções**, **janela redimensionável**, **editor de gráficos F10 com estimativa VRAM/FPS**, **perfis nomeados**, **gerenciador visual de saves**, **limpeza seletiva de caches (`cache\` / `cache_vodka\`)** e **atualizador automático 1-clique com validação PE + SHA-256**.

> **Download pronto para uso (NVIDIA e AMD — arquivo único):** baixe **`Menyoo_Instant_Launcher.exe`** na aba **[Releases](https://github.com/ruffghanor20/menyoo_launcher_instant/releases/latest)**, coloque em uma pasta vazia e execute! Na primeira abertura ele extrai automaticamente os emuladores (`Darner`, `Nextena`, `LarpCity`, `larp-amd`, `VODKA`), DLLs **DLSS / FSR / D3D12** e Mod Menus (**Menyoo v4.1.2**, **VISE v0.5.0**, **Kerosene**, **Controller Icons v0.8.11**, **hdr-larp v1.3.0**, **MediaRadio**), preservando saves e configurações existentes.

---

## Novidades da v2.7.3

* **Atualização de Natal (24/12/2026) — Emulador, Plataforma & Mods (SHA-256 + PE verificados):**
  * **Clancy `v2.1.0`** (`ka1qux/clancy-larp`): correção definitiva dos travamentos/freezes introduzidos na 2.0, detecção automática em `Downloads\Clancy-2.1.0\bin\clancy.exe` com `D3D12 1.620.2`, FSR, VISE nativo (`mods\vise\`) e `cache_clancy\`;
  * **VISE `v0.9.10`** (`letilav0/VISE`, SHA-256 verificado): embutido em `bin\vise\` e sincronizado com `max_source_bytes = 524288` para comportar scripts Luau grandes (como `larp-bot v1.8.4`);
  * **hdr-larp `v1.6.0`** (`sov87/hdr-larp`): integração oficial da biblioteca RenoDX HLSL;
  * **Mods atualizados para versões estáveis:** **GTA VI Spotify Radio `v0.3.4`** *(com `auto_update = off` por segurança e fix de Defender/cortes)*, **FocusLoot `v3.1.3`**, **larp-bot `v1.8.4`** *(com `exchange_hud.luau` + tradução PT-BR)* e **Fish Market `v1.6.4`** *(guardar/vender em qualquer lugar + suporte DualSense/VODKA/LMB)*.

---

## Novidades da v2.7.2

* **Barra superior mais limpa:** removida a opção **UI Clássica** do cabeçalho da interface Vice Neon 2.0 *(mantendo apenas o fallback interno por linha de comando `--legacy-ui` caso o WebView2 não esteja disponível)*.

---

## Novidades da v2.7.1

* **Gerenciador Individual de Mods (Ativar / Desativar com 1 clique):**
  * Cada um dos **12 mods** do Pack Comunidade (`FocusLoot`, `larp-bot`, `Home Sweet Home`, `Fish Market`, `Webshooters`, `HelpMe 911`, `Fight Club VI`, `Leonida Patrol`, `Spotify Radio Nativo`, `The Contractor`, `enRAGE VI / Nêmesis` e `VI-Emotes`) agora tem seu próprio switch **Ativar / Desativar** na aba **Mods & Suite**;
  * A alternância é **100% reversível** via `.disabled`, sincronizada automaticamente entre `VODKA-RDNA`, `Clancy v2.0.1`, `LMB v0.8.1` e `Larp`, e bloqueada com aviso amigável caso o jogo esteja aberto;
  * Nova operação segura `mods.toggleCommunity` no `BridgeRouter` (allowlist estrita de IDs) e novo self-test `CommunityMods.ToggleEnableDisableRoundTrip` (`22/22` self-tests).

---

## Novidades da v2.7.0

* **Integração oficial do Clancy `v2.0.1` (`ka1qux/clancy-larp`):**
  * Detecção automática em `Downloads\Clancy-2.0.1\bin\clancy.exe`, `Downloads\Clancy\bin\clancy.exe` e `bin\runtimes\clancy\bin\clancy.exe`;
  * Suporte completo a **FSR 4 Lite/INT8**, **XeSS FG 2x–4x**, render neural **RX 7000/9000**, cache de **2 GB de texturas**, CLI `run "<exe>" --execute --console <series-s|series-x>`, saves compartilhados via `CLANCY_DATA_DIR`, cache isolado `cache_clancy\` (`CLANCY_CACHE_DIR`), `CLANCY_VISE=1/0` e `CLANCY_NO_MODS=1` (somente no modo Jogo Limpo);
  * **Proteção nativa de VISE no Clancy:** não injeta proxy `xinput1_4.dll` em `bin\` nem em `mods\vise\` (respeitando o carregamento nativo do Clancy) e detecta plugins/scripts do Pack Comunidade tanto em `rtDir\plugins` quanto em `clancyRoot\mods\vise\plugins`.
* **Pack Comunidade GTA VI expandido para 11 Mods Integrados:**
  * **Novo — The Contractor (`v2.0-beta.9.1`, `ZazaTsar/the-contractor`):** contratos estilo Hitman, disfarces (`Segurar B`) e iscas (`H/J`) via `scripts\contractor.luau` + `plugins\contractor-pay.asi`;
  * **Novo — enRAGE VI — Nêmesis (`v0.1.0-alpha.6`, `peva3/enrage-vi`) + `phone-kit v0.3.0`:** App **GRUDGE**, recrutas (poupar alvo) e provocações (`F9`) via `scripts\enrage_vi.luau` + `plugins\phone-kit.asi`;
  * **Atualizados:** **Home Sweet Home `v0.4.1`** (`Ctrl+Shift+F8 / F12`), **FocusLoot `v3.1.3-test`** (`WallQuery 20m + Foco`) e **Leonida Patrol `v1.1.13`** (`Winty-Fresh/leonida-patrol-reup`).
* **Radar Upstream & Limpeza Seletiva:** adicionados **Clancy (`v2.0.1`)**, **The Contractor (`v2.0-beta.9.1`)**, **enRAGE VI (`v0.1.0-alpha.6`)**, os 3 mods atualizados e limpeza isolada de `cache_clancy\`.

---

## Novidades da v2.6.2

* **Radar Upstream sem erro `403 Proibido` (Zero Rate Limit):**
  * Substituída a consulta massiva à `api.github.com` (limitada a 60 req/h sem token) por `HEAD /releases/latest` (redirect 302) + feed público `/releases.atom`, com fallback automático também em `--check-update` caso a API retorne `403/429`;
  * Repositórios bloqueados por DMCA (`HTTP 451`) ou removidos (`404`) agora exibem badge informativo (`DMCA/451 — cópia local preservada`) em vez de erro genérico de rede;
* **VISE `v0.9.8` embutido e sincronizado** (elimina o aviso *Outdated VISE: Update to 0.9.8*);
* **GTA VI Spotify Radio (`c4k3ss/GTA-VI-Spotify-Radio v0.3.4-rc.2`)** integrado na detecção do Pack Comunidade (9 mods), guia de atalhos e Radar Upstream.

---

## Novidades da v2.6.1

* **Mega Atualização de Emuladores, VISE & Mods (21/12/2026):**
  * **VODKA-RDNA `v1.5.0-pre.2`** (`VGLALALA/vodka-rdna`): novos passes de shader GPU (+33,5% FPS médio em AMD RDNA) + **XeSS Frame Generation 6x** experimental + 182 shaders oficiais embutidos;
  * **larp-more-better `v0.8.1`** (estável, SHA-256 verificado): reparo de texturas em streaming (12 GB+ VRAM), fix de reflexos cromados/espelhos e sombras `D16_S8`;
  * **VISE `v0.9.5`** (SHA-256 verificado): `ViceHook.dll` **0.20.0 (201 exports)**, correções de stutters/watch-poll (#378, #387), fallback DualSense sob VODKA, 128 fibras e SMS/contatos nativos;
  * **Mods atualizados:** **VI-Emotes `v2.0.1`** (fix de travamento de menus no clique + armas nas costas), **hdr-larp `v1.5.0`**, **larp-bot `v1.7.1-beta`**, **Home Sweet Home `v0.4.0`**, **HelpMe `v1.1.0`** e **GTA-6-Webshooters `1.0.5`** *(preservando PandaMart v6.5 + Bolsa Leonida 3D intactos)*.

---

## Novidades da v2.6.0

* **Integração oficial do VODKA-RDNA `v1.4.2` (`VGLALALA/vodka-rdna`):**
  * Embutido em `bin\runtimes\vodka-rdna\` com os **182 shaders oficiais** (OG VODKA v0.8.1 + 12 shaders AMD RDNA protegidos no binário) e detectado automaticamente em `Downloads\Vodka-RDNA-1.4.2\extracted\vodka.exe`;
  * Recomendado automaticamente para GPUs **AMD Radeon RDNA 2/3/4** (estável 8h+ sem `0x887A0006`, FSR 3.1 padrão em RX 7000 / FSR 4 em RX 9000, pool de 40k draw records, `LARP_EVEN_PACING=1`, `LARP_COPY_SLAB=1` e `cache_vodka\` isolado);
  * **Radar Upstream** atualizado para acompanhar `VGLALALA/vodka-rdna` (`v1.4.2`) e `letilav0/VISE` (`v0.9.0`).

---

## Novidades da v2.5.9

* **Upgrade para VISE v0.9.0 (`ViceHook 0.17.0` com 157 exports + `vise-textures.asi`):**
  * Corrige o spawn de NPCs/objetos (`spawnPedOutfit`, `spawnPed`, `spawnObject`) no **Fight Club VI**, eliminando o travamento de `250 ms/frame` (4 FPS) próximo aos clubes;
  * Habilita o **`FocusLoot.asi`** (`hookInstall`, `unloadHandlerRegister`, `logLine`) com `0` erros e mantendo compatibilidade total com **PandaMart v6.5 + Bolsa Leonida 3D**;
  * Sincroniza automaticamente `vise-textures.asi`, desativa o plugin de exemplo `hello.asi` e garante `vise.ini` com `enable_overlay = true`, `enable_luau_watch = true`, `frame_gen_compat = auto` e `max_source_bytes = 262144`.

---

## Novidades da v2.5.8

* **Pack Comunidade GTA VI (8 Mods Integrados):** detecção automática na aba **Mods & Suite Leonida**, guia rápido de atalhos e monitoramento paralelo no **Radar Upstream** para:
  * **FocusLoot (`v3.1.1`)** — `blakceyes/FocusLoot` (plugin ASI via bridge ViceHook do VISE v0.8.0)
  * **larp-bot (`v1.5.4-beta`)** — `YeokiNoewChi/larp-bot` (Tracker Hack, RAM addon e Living Weather em Luau)
  * **Home Sweet Home (`v0.3.0`)** — `sjackp/Home-Sweet-Home` (DLL nativa em `mods\`, `Ctrl+Shift+F8` / `Ctrl+Shift+F11`)
  * **Fish Market Simple (`v1.1.0`)** — `dalthran/fish-market-simple` (plugin nativo VISE v0.8.0, 64 mercados)
  * **GTA-6-Webshooters (`1.0.3`)** — `dreddsy/GTA-6-Webshooters` (Luau + animações/teias isoladas em `game_overlay\`, `LB + D-Pad Dir` ou `F8`)
  * **HelpMe (`v1.0.0`)** — `keiranross/HelpMe` (App 911 de emergências no celular via VISE Luau)
  * **Fight Club VI (`v0.3.13-beta`)** — `eyedeuh/Fight-Club-VI` (DLL nativa + 3 clubes noturnos após 22h)
  * **Leonida Patrol (`v1.1.6`)** — `Zockernext/leonida-patrol` (plugins nativos VISE + scripts de patrulha policial)
* **MarketEmpire v3.2 + VI-Emotes v1.2.1:** débito real no BuckMe/Story Bank (até $1B) via `COMMAND_LOCK`, sincronização 1-clique do **VI-Emotes v1.2.1** (`skicarver522/VI-Emotes`), `CopyFileIfChanged` (menos escritas SSD), WebView2 `MemoryUsageTargetLevel.Low` em jogo e Radar Upstream em paralelo.

---

## Novidades da v2.4.0

* **Nova Interface em 4 Abas (`904×778`):**
  1. **▶ Jogar & Emulador:** detecção DXGI real (GPU, VRAM, RAM, Pagefile, TDR e HAGS), seleção rápida de emulador/port, perfil de console (`Series S / Series X`), orçamento PSO, workers, VRS e log ao vivo.
  2. **🎨 Gráficos Avançados (F10):** leitura e gravação direta em `data\<TitleID>\settings.ini` preservando todos os comentários originais — Resolução (`720p` até `4K`), FPS cap, Upscaler (`FSR`/`DLSS`), Modo, Nitidez, Frame Generation (`2x`/`3x`/`4x`), Exposição EV, AMD Anti-Lag 2, NVIDIA Reflex, Detalhe de Texturas (VRAM), Motion Blur, TAA, Borderless, VSync, Câmera 1ª Pessoa e qualidades `[untested]` (Texturas, GI, Sombras, Reflexos, Água, Volumétricos, Partículas, Grama LOD, Async Compute) com botão **Preset GPU Ideal**.
  3. **🧩 Mod Menu & Suite:** alternância automática e reversível entre **Menyoo DX12 v4.1.2**, **Kerosene v0.10.1**, **VISE v0.5.0**, **Menyoo + VISE Scripts/VFS** ou **Jogo Limpo** — zero sobreposição de overlay, preservando a cadeia DXGI (`Controller Icons v0.8.11 → Menyoo DX12 v4.1.2 → MarketEmpireSensor v3.1`). Acesso rápido a **MarketEmpire v3.1**, **MediaRadio** e **Controller Icons**.
  4. **🔄 Atualizações & PC:** verificação automática na inicialização contra `ruffghanor20/menyoo_launcher_instant` Releases, badge de status no cabeçalho, **atualização 1-Clique do `.exe`** (substituição segura preservando saves, caches e `settings.ini`), **Radar Upstream** de versões dos emuladores/mods e diagnóstico completo do PC.

---

## Emuladores & Ports Suportados

| Emulador / Port | Versão Suportada | Destaques |
| :--- | :--- | :--- |
| **LarpCity** | `v1.3.1-amd` | Estável AMD/NVIDIA, menu `F10` em PT-BR, FSR 3.1/FG, cadeia completa de mods |
| **larp-amd** | `v4.7.2` | Foco AMD Radeon RDNA 2/3/4, HDR10, Compiler Guard, Anti-Lag 2 |
| **VODKA** | `v0.7.0` | Suporte experimental AMD Radeon (perfil isolado `cache_vodka` + `LARP_LAZY_PIPELINES=1`), menu `F10`, HUD `F9`, câmera 1ª pessoa |
| **Darner** | `v2026.12.12.03` | Zero-Preload portátil (`DARNER_HOME`), DualSense, DLSS/FSR, menu `F1`, botão `Heap NV` |
| **Nextena** | `v1.2.0` | Zero-Preload com Fast LIFO Texture Streaming, No-Wait e VRS Hardware |
| **Personalizado** | Qualquer `.exe` | Compatível com builds externas, sincronizando mods e cadeia DXGI automaticamente |

---

## Atalhos em Jogo

| Ação | Teclado | Controle (Xbox / PlayStation) |
| :--- | :--- | :--- |
| Abrir / Fechar Menyoo DX12 v4.1.2 | `F8` *(configurável)* | `RB + D-Pad Para Baixo` / `R1 + D-Pad Para Baixo` |
| Abrir / Fechar Kerosene | `F4` | `RB + D-Pad Esquerda` |
| Abrir / Fechar VISE Menu | `F4` | `L1 + D-Pad Direita` |
| Navegar no Menu | Setas / Numpad `8 2 4 6` | `D-Pad` |
| Menu Gráfico em Tempo Real (Larp / VODKA) | `F10` | — |
| HUD de FPS / VRAM (Larp / VODKA) | `F9` | — |
| MarketEmpire v3.1 (Carteira & Lojas) | `F6` / `F7` | — |
| Menu de Configurações (Darner / Nextena) | `F1` | — |
| Tela Cheia (Borderless) | `Alt + Enter` | — |

---

## CLI & Automação

```powershell
# Diagnóstico rápido de hardware DXGI, TDR, HAGS e versão
.\Menyoo_Instant_Launcher.exe --probe

# Verificar última release publicada no GitHub sem abrir a janela
.\Menyoo_Instant_Launcher.exe --check-update

# Abrir explicitamente a interface clássica WinForms de fallback
.\Menyoo_Instant_Launcher.exe --legacy-ui

# Executar suíte automatizada de testes, segurança, screenshots e benchmarks
.\tests\Run-LauncherTests.ps1
```

---

## Como Compilar do Código-Fonte

```powershell
# Compilar apenas o executável leve (sem payload embutido)
.\build.ps1

# Gerar o executável único All-in-One auto-extraível (PE + payload ZIP)
.\package_standalone.ps1
```

---

## Aviso Legal e Créditos

Este repositório e o release são ferramentas genéricas de interface e configuração; **não contêm nenhum arquivo, executável, chave, asset ou dado proprietário de terceiros**. Utilize exclusivamente com arquivos que você possui legalmente, apenas em modo *offline*.

* **LarpCity / larp-amd / VODKA / Darner / Nextena:** projetos upstream da comunidade (Licença GPL-3.0 / MIT conforme cada projeto)
* **Menyoo DX12 / VISE / Controller Icons / hdr-larp:** projetos upstream da comunidade
* **Launcher:** Licença GPL-3.0-or-later ([LICENSE](LICENSE))
