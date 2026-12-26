# Matriz de Paridade Funcional — WinForms (`v2.4.1`) vs. Vice Neon 2.0 (`v2.5.0`)

| Área / Funcionalidade | WinForms `v2.4.1` | Vice Neon 2.0 `v2.5.0` (WebView2) | Status |
| :--- | :--- | :--- | :--- |
| CLI `--probe` | Saída stdout chave=valor | Contrato 100% idêntico (`Version=2.5.0`) | **PRESERVADO** |
| CLI `--check-update` | Consulta GitHub Releases | Contrato 100% idêntico | **PRESERVADO** |
| CLI `--bundle-info` | Inspeciona trailer `MILPK24\0` | Contrato 100% idêntico (`1.862` entradas) | **PRESERVADO** |
| Extração All-in-One (`bin\.bundle_stamp`) | Extrai `bin/`, `mods/`, `tools/`, `MediaRadio/` | Extrai também `bin/ui/` e `bin/webview2/` preservando saves/configs | **PRESERVADO + EVOLUÍDO** |
| Fallback UI Clássica | Principal | Mantida 100% via `--legacy-ui` / `--winforms`, botão `UI Clássica` e fallback automático se WebView2 falhar | **PRESERVADO** |
| Detecção DXGI Real (`System32\dxgi.dll`) | GPU, VRAM, Arch, RAM, Commit, Threads, TDR, HAGS | Idêntico via `HardwareInfo.Detect()` | **PRESERVADO** |
| Auto-Configurar PC | Botão no Card 1 | Botão na tela Início (`config.auto`) | **PRESERVADO** |
| Seleção de Título (`.exe`) | `TextBox` + `OpenFileDialog` + `game-dir.txt` | Botão no Hero + `game.pick` nativo + `game-dir.txt` | **PRESERVADO** |
| 5 Emuladores + Auto + Personalizado | `ComboBox` | 7 cards modernos com versão, status, origem e recomendação DXGI | **EVOLUÍDO** |
| Console / Display / PSO / Workers / VRS / RT / Wave32 / Skip Intro | Aba 0 (`launcher.ini` `schema=2`) | Aba Emulador & Engine com ocultação de opções incompatíveis sem apagar valores salvos | **EVOLUÍDO** |
| 28 opções gráficas (`settings.ini`) | 28 combos estáticos | 28 chaves agrupadas em 7 categorias + busca por nome/chave + 5 presets + diff visual + estimador VRAM/FPS + preservação de comentários/chaves extras | **EVOLUÍDO** |
| 5 modos exclusivos de Mod Menu | `ComboBox` | 5 cards exclusivos + sincronização cadeia DXGI/Menyoo/VISE/Kerosene | **EVOLUÍDO** |
| Tecla Menyoo & Idioma | `ComboBox` → `menyooConfig.ini` + `LARP_LANGUAGE` | Idêntico em Mods & Suite | **PRESERVADO** |
| Suite Leonida (`MarketEmpire`, `MediaRadio`, `Controller Icons`) | Botões na Aba 2 | Hero + Mods & Suite (`suite.launch`) | **PRESERVADO** |
| Perfis Nomeados | Não existia | Criar, aplicar, renomear e excluir em `launcher-ui.json` (escrita atômica) | **NOVO** |
| Gerenciador Visual de Saves | Diálogo simples de importação | Tabela visual (origem, data, tamanho, mais recente) + Importar, Restaurar, Backup prévio obrigatório e Excluir backup | **EVOLUÍDO** |
| Limpeza Seletiva de Cache | Apagava apenas `cache\` | Seletor `cache\`, `cache_vodka\` ou `Ambos` com tamanho/caminho exato + bloqueio de traversal e junctions/symlinks | **EVOLUÍDO** |
| TDR 15s & Heap NV (UAC) | Rodapé | Saves & Manutenção (Heap NV exibido somente em NVIDIA) | **PRESERVADO** |
| Logs ao vivo + Arquivo `logs\instant-*.log` | `TextBox` na Aba 0 | Console expansível na tela Início + push `play.log` + pasta de logs | **EVOLUÍDO** |
| Tratamento `DXGI_ERROR_DEVICE_REMOVED (-2005270523)` | `MessageBox` pós-saída | Evento `play.exited` com orientação NVIDIA (`Heap NV`) ou TDR 15s | **PRESERVADO** |
| Auto-Update 1-Clique + Radar Upstream | Aba 3 (PE `MZ` + tamanho) | Central de Atualizações + PE `MZ` + **verificação SHA-256 automática** quando `SHA256SUMS*.txt` estiver na Release + progresso real + tabela Radar isolada por item | **EVOLUÍDO** |
| Personalização de Tema/Cor/Baixo Consumo | Não existia | Drawer Aparência: 6 temas + cor personalizada + densidade + efeitos + animações + baixo consumo + banner + estado da sidebar (`launcher-ui.json`) | **NOVO** |
