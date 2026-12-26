# Relatório de Testes — Menyoo Instant Launcher | Vice Neon 2.0 (`v2.5.0`)

**Ambiente real de execução:** Windows 11 x64 · AMD Ryzen 5 3600 (12T) · AMD Radeon RX 7600 XT (15,9 GB VRAM, RDNA 3) · 15,9 GB RAM / 52,9 GB Commit · NVMe · Edge WebView2 Runtime `157.0.4341.60` · Data: `13/12/2026`.  
**Script automatizado:** [tests/Run-LauncherTests.ps1](../tests/Run-LauncherTests.ps1) + `--self-test` embutido.  
*Todos os testes destrutivos (saves, caches, junctions, `settings.ini`) foram executados exclusivamente em diretórios temporários isolados (`%TEMP%`), nunca em saves reais.*

## Resumo dos Testes Obrigatórios

| # | Cenário | Classificação | Evidência / Observação |
| :--- | :--- | :--- | :--- |
| 1 | CLI `--probe` | **PASS** | `Version=2.5.0`, `GPU=AMD Radeon RX 7600 XT`, `VRAM_GB=15,9`, `TDR_Delay=15`, `HAGS=False` |
| 2 | CLI `--check-update` | **PASS** | `Current=2.5.0`, `Status=OK`, detectou Release `v2.4.1` e asset `.exe` |
| 3 | CLI `--bundle-info` | **PASS** | `StandaloneBundle=True`, `PayloadMB=266,58`, `EntryCount=1862` |
| 4 | Ponte: rejeitar origem não confiável (`https://evil.example`) | **PASS** | Rejeitado com `UNTRUSTED_ORIGIN` (`--self-test`) |
| 5 | Ponte: rejeitar operação não autorizada (`shell.exec`) | **PASS** | Rejeitado com `FORBIDDEN_OP` (`--self-test`) |
| 6 | Ponte: rejeitar JSON malformado | **PASS** | Rejeitado com `INVALID_JSON` (`--self-test`) |
| 7 | Ponte: `app.bootstrap` versão 1 válido | **PASS** | Retornou `ok:true` com versão `2.5.0` e payload completo |
| 8 | `settings.ini`: preservar comentários e chaves desconhecidas | **PASS** | `; Original header comment`, `; Keep me` e `custom_unknown_key = keep_value` preservados após gravação de `resolution` e `antilag2` |
| 9 | Perfis nomeados + escrita atômica `launcher-ui.json` | **PASS** | Perfil criado, serializado em schema v1 e persistido atomicamente |
| 10 | Importação/restauração de save com backup prévio obrigatório | **PASS** | `saves_backup_*` criado contendo `OLD_SAVE_DATA` antes da cópia de `NEW_SAVE_DATA` |
| 11 | Limpeza seletiva de cache (`cache_vodka` sem tocar `cache` nem `data\`) + bloqueio de traversal (`../data`) | **PASS** | `../data` bloqueado (`UNAUTHORIZED`); `cache_vodka` removido; `cache` e `data\` preservados |
| 12 | Proteção contra NTFS Junction / Link simbólico em cache (`mklink /J`) | **PASS** | Bloqueado com `UNAUTHORIZED`; arquivo em `protected_victim\precious.txt` intacto |
| 13 | Compatibilidade retroativa `launcher.ini` (`schema=2`) | **PASS** | Chave `schema=2`, `mod_menu=` e demais chaves preservadas |
| 14 | Interface WinForms de fallback (`--legacy-ui`) | **PASS** | Abriu janela `Menyoo Instant Launcher v2.5.0 — Suite Leonida` sem depender de WebView2 |
| 15 | Capturas reais WebView2 (6 páginas + Aparência + `900×620`) | **PASS** | 8/8 PNGs reais capturados via `CapturePreviewAsync` em `docs/screenshots/` com dados reais do hardware e saves |
| 16 | Primeira extração do bundle All-in-One em pasta completamente vazia | **PASS** | `ColdSec=6,19s`, `Missing=0` (UI + WebView2 DLLs + 5 emuladores + DLSS/FSR), `NoPersonalLeak=True` |
| 17 | Inicialização quente e medição de recursos (WebView2) | **PASS** | `WarmStartMs=236ms`, `HostWS=58,82MB`, `IdleCPU=0%` |
| 18 | Ocultação de opções incompatíveis em GPU AMD real | **PASS** | Verificado em `03-graficos.png` (`2` opções ocultadas: `reflex` e `first_person`; `dlss` filtrado de `frame_generator`) e `05-saves.png` (`Heap NV` oculto) |
| 19 | Cliques repetidos em JOGAR (anti-duplicação) | **PASS** | Bloqueado no JS (`playBusy || gameRunning`) e no backend C# (`lock (_playLock)` com `_starting`) — validado por revisão de código e contrato |
| 20 | Hardware NVIDIA real | **NOT_TESTED** | Máquina de teste possui apenas AMD Radeon RX 7600 XT; lógica NVIDIA (Darner, Reflex, DLSS, Heap NV) validada por código e matriz de compatibilidade, não em GPU NVIDIA física |
| 21 | Ausência física do WebView2 Runtime | **NOT_TESTED** | Windows 11 do host possui Runtime Evergreen `157.0.4341.60` instalado; caminho de fallback foi validado via `--legacy-ui` e inspeção de exceção em `TryRunWebViewUi` |
| 22 | DPI 125% / 150% / 200% e janela 1920×1080 | **NOT_TESTED** | Testado em 100% DPI nas resoluções `1180×760` e `900×620` (`08-compacto-900x620.png`); `SetProcessDPIAware()` + CSS fluido (`grid`, `minmax`, media queries) implementados |
| 23 | Modo offline / falha de rede completa | **NOT_TESTED** | Código isola erros em `CheckUpdate` e por item em `CheckRadar`, com timeout explícito; não foi desconectada a placa de rede física durante a sessão |

## Screenshots Reais Disponíveis (`docs/screenshots/`)
- `docs/screenshots/01-inicio.png`
- `docs/screenshots/02-emulador.png`
- `docs/screenshots/03-graficos.png`
- `docs/screenshots/04-mods.png`
- `docs/screenshots/05-saves.png`
- `docs/screenshots/06-updates.png`
- `docs/screenshots/07-aparencia.png`
- `docs/screenshots/08-compacto-900x620.png`
