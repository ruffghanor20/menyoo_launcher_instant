# Decisão Técnica — WebView2 Evergreen Runtime vs. Fixed Version

## Comparativo Avaliado

| Critério | **Evergreen Runtime (Escolhido)** | Fixed Version Embutida |
| :--- | :--- | :--- |
| **Impacto no tamanho do All-in-One `.exe`** | **+0,33 MB** (somente SDK `1.0.2903.40`: `Core.dll` + `WinForms.dll` + `WebView2Loader.dll` = `808 KB` descomprimidos) | **+160 a 180 MB comprimidos** (~450 MB descomprimidos), elevando o `.exe` de `266 MB` para `~440 MB` |
| **Impacto na 1ª extração (pasta limpa)** | **~6,2 s** (inalterado) | Estima-se **18–25 s** e centenas de arquivos extras no disco |
| **Atualizações de segurança do Chromium** | Automáticas via Windows Update / Microsoft Edge | Exige recompilar e republicar o launcher inteiro a cada CVE |
| **Disponibilidade em Windows 10/11** | Pré-instalado em 100% dos Windows 11 e Windows 10 atualizados | Independe do Windows |
| **Autonomia offline / máquina sem runtime** | **100% preservada via Fallback automático WinForms** + detecção opcional de `bin\webview2-fixed\` | Nativa |

## Decisão Registrada

Adotamos **WebView2 Evergreen Runtime como padrão**, combinado com duas camadas de resiliência:

1. **Suporte automático a Fixed Version drop-in:** antes de consultar o Evergreen, `WebViewHostForm.DetectBrowserRuntimeFolder()` verifica se existe `bin\webview2-fixed\msedgewebview2.exe`. Se presente, usa a versão fixa automaticamente sem alterar código.
2. **Detecção explícita + Fallback automático para WinForms (zero tela branca / zero crash):**
   - `Program.Main` isola todas as referências ao WebView2 em `TryRunWebViewUi` (`[MethodImpl(MethodImplOptions.NoInlining)]`) e registra `AssemblyResolve` + `SetDllDirectory(bin\webview2)`.
   - Antes de criar o controle, `CoreWebView2Environment.GetAvailableBrowserVersionString()` verifica a presença do runtime.
   - Se o runtime estiver ausente ou qualquer erro de inicialização ocorrer, o launcher informa o motivo e abre automaticamente a **UI Clássica WinForms** (também acessível via `--legacy-ui` / `--winforms` ou botão `UI Clássica`), garantindo que **nenhum usuário fique sem conseguir jogar**, mesmo totalmente offline.
