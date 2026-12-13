# Reformulação da UI — Menyoo Instant Launcher | VICE NEON 2.0

## 1. Auditoria Inicial (Etapa A)

| Item | Estado Encontrado |
| :--- | :--- |
| **Repositório** | `https://github.com/ruffghanor20/menyoo_launcher_instant` |
| **Branch base** | `main` (`ece0a08`) → nova branch `feature/vice-neon-ui-v2` |
| **Versão de referência** | `v2.4.1` (All-in-One PE-ZIP standalone) |
| **Compilador / Runtime** | `.NET Framework 4.x` (`csc.exe` C# 5, x64) |
| **WebView2 Runtime (Host)** | Microsoft Edge WebView2 Runtime `157.0.4341.60` (instalado no Windows 11) |
| **WebView2 SDK (.NET 4.x)** | `Microsoft.Web.WebView2 1.0.2903.40` (`Core.dll` 604 KB + `WinForms.dll` 38 KB + `WebView2Loader.dll` 166 KB = **808 KB** total, `ImageRuntime=v4.0.30319`) |
| **Hardware de Referência** | AMD Ryzen 5 3600 (12T) · AMD Radeon RX 7600 XT (15,9 GB VRAM, RDNA 3) · 15,9 GB RAM / 52,9 GB Commit · TDR 15s · HAGS OFF · Windows 11 · NVMe |

### Baseline Medido (`v2.4.1` WinForms)
- **Tamanho do pacote standalone:** `279.391.382` bytes (`266,45 MB`, `1.851` entradas no payload)
- **Extração fria (pasta limpa):** `6,22 s` (1ª execução)
- **Inicialização quente:** `362 ms`
- **RAM em repouso:** `49,22 MB` Working Set (`27,16 MB` privada)
- **CPU em repouso:** `0,000%`

## 2. Registro de Divergências entre Documentação, Protótipo e Código Real

1. **Valores fictícios no protótipo:** `prototipo/index.html` exibia valores estáticos (`HAGS ligado`, `RX 7600 XT`, `~64 FPS`, `Save atual/importado Exemplo`). Na implementação real, **nenhum valor fictício é usado** — todos os dados vêm do backend C# (`HardwareInfo`, `LauncherService`, `SettingsIniStore`, `SavesManager`, `CacheManager`).
2. **Precedência `display` vs `borderless`:** O código real injeta `LARP_DISPLAY_MODE` / `VICTORY_WINDOW_MODE` a partir de `launcher.ini` (`display`), o qual prevalece sobre `borderless` em `settings.ini`. Mantivemos o comportamento real e documentamos a precedência na interface.
3. **Estratégia de integridade de atualização:** A `v2.4.1` validava apenas tamanho mínimo (`> 40 KB`) e assinatura PE `MZ`. Na `v2.5.0`, mantivemos a compatibilidade total e adicionamos verificação **SHA-256 automática** sempre que a Release publicar `SHA256SUMS*.txt` anexo.
4. **C# 5 / `.NET Framework 4.x`:** O projeto compila com `csc.exe` nativo (sem Visual Studio/MSBuild obrigatório). Toda a nova arquitetura modular (`src/Services/`, `src/UI/Host/`, `src/UI/Bridge/`) preserva compatibilidade integral com `build.ps1` e `package_standalone.ps1`.
5. **Fallback WinForms obrigatório:** A UI WinForms `v2.4.1` (`LauncherForm`) é preservada integralmente via `--legacy-ui` / `--winforms` e ativada automaticamente como recuperação caso o WebView2 Runtime esteja ausente ou falhe ao inicializar.

## 3. Plano de Execução & Progresso

- [x] **Etapa A — Auditoria:** Repositório, ZIP de requisitos, DLLs WebView2 `.NET 4.x`, branch `feature/vice-neon-ui-v2` e baseline `v2.4.1` medido.
- [x] **Etapa B — Nova Interface (VICE NEON 2.0):** Design System (`tokens.css`, `layout.css`, `components.css`), SVG icons sem emojis, 6 telas completas, personalização de 6 temas + cor customizada, busca/filtros/estimador de gráficos, gerenciador visual de saves e cache seletivo.
- [x] **Etapa C — Integração WebView2 & Ponte Segura:** `LauncherService.cs`, `BridgeRouter.cs` (lista fechada + validação + origem `https://app.vice.local/` + progresso), `WebViewHostForm.cs` (dark titlebar, virtual host `app.vice.local`, fallback automático WinForms, suspensão leve durante jogo), persistência atômica `launcher-ui.json`.
- [x] **Etapa D — Testes, Benchmarks & Screenshots:** Suíte automatizada `tests/Run-LauncherTests.ps1` (`8/8 PASS`, `10/10` self-tests C# de segurança/junction/save/settings.ini, 8 screenshots reais em `docs/screenshots/`, benchmark real antes vs. depois com otimização de bootstrap lazy).
- [x] **Etapa E — Documentação, GitHub & Release:** Relatórios preenchidos em `docs/`, push da branch `feature/vice-neon-ui-v2`, Pull Request para `main` e atualização da Release conforme solicitado.
