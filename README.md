# Menyoo Instant Launcher v2.5 — Vice Neon 2.0 (All-in-One NVIDIA & AMD + WebView2 + Auto-Update)

Launcher nativo Windows x64 (`.NET Framework 4.x`) **All-in-One (executável único auto-extraível)** com a nova interface **Vice Neon 2.0** em **WebView2** (com fallback automático para a UI clássica WinForms via `--legacy-ui`), **sidebar recolhível em 6 seções**, **janela redimensionável**, **editor de gráficos F10 com estimativa VRAM/FPS**, **perfis nomeados**, **gerenciador visual de saves**, **limpeza seletiva de caches (`cache\` / `cache_vodka\`)** e **atualizador automático 1-clique com validação PE + SHA-256**.

> **Download pronto para uso (NVIDIA e AMD — arquivo único):** baixe **`Menyoo_Instant_Launcher.exe`** na aba **[Releases](https://github.com/ruffghanor20/menyoo_launcher_instant/releases/latest)**, coloque em uma pasta vazia e execute! Na primeira abertura ele extrai automaticamente os emuladores (`Darner`, `Nextena`, `LarpCity`, `larp-amd`, `VODKA`), DLLs **DLSS / FSR / D3D12** e Mod Menus (**Menyoo v4.1.2**, **VISE v0.5.0**, **Kerosene**, **Controller Icons v0.8.11**, **hdr-larp v1.3.0**, **MediaRadio**), preservando saves e configurações existentes.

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
