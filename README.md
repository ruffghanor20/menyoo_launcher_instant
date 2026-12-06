# Menyoo Instant Launcher — Zero-Preload DX12 (Nextena / Darner + Menyoo PT-BR)

Variante **Instant-Start (sem pré-carregamento obrigatório de shaders/pipelines)** do [menyoo_launcher](https://github.com/ruffghanor20/menyoo_launcher).

Enquanto a edição padrão baseada em `Larp` segura a entrada no menu inicial até compilar todos os ~83 mil pipelines (15–30 min na primeira execução ou após troca de driver), esta variante utiliza runtimes da arquitetura **Decision 0007 (compilação assíncrona sob demanda por workers)** — abrindo **diretamente em segundos**, compilando cada shader em segundo plano no primeiro uso com fila prioritária dedicada (`screen_budget` + `VICTORY_PIPELINE_WARMUP_FRAMES=300`) para preservar iluminação, cores e tabelas BRDF/LUT.

> **Download pronto para uso:** baixe **`Menyoo_Instant_Launcher_v1.0.0_Nextena_Darner.zip`** na aba **[Releases](https://github.com/ruffghanor20/menyoo_launcher_instant/releases/latest)**.

---

## Comparação entre as Duas Variantes

| Característica | **Instant-Start (Este Repo)** | **[Edição Larp Precompile](https://github.com/ruffghanor20/menyoo_launcher)** |
| :--- | :--- | :--- |
| **Motores incluídos** | **Nextena `v1.1.0`** (AMD/NVIDIA) + **Darner `v2026.12.04`** (NVIDIA RTX) | **Larp `v1.1.6-amd`** + **Larp `v1.1.6`** (NVIDIA DLSS) |
| **Pré-compilação na abertura** | **Nenhuma (Zero Preload)** — entra direto em segundos | Obrigatória no 1º uso / troca de driver (~83k pipelines) |
| **Como compila shaders** | **Sob demanda em workers** (`warmup 300 frames` + orçamento `8 ms`/frame) | Compilação total antes de liberar a entrada |
| **Trade-off** | Abertura instantânea; leve compilação incremental nos primeiros minutos de exploração | Espera inicial longa; quase zero compilação depois |
| **Menyoo DX12 PT-BR** | Incluído (`F8` padrão) + sincronização automática | Incluído (`F8` padrão) + sincronização automática |

---

## Principais Recursos

* **Abertura imediata sem barra de pré-carregamento:**
  * **AMD Radeon (RDNA 2 / 3 / 4) e Intel:** seleciona automaticamente **Nextena `v1.1.0`** (`bin\nextena_victory.exe`) com `VICTORY_PIPELINE_WARMUP_FRAMES=300` (protege passes de iluminação/cores na entrada) + `VICTORY_PIPELINE_WAIT_MS=8` (evita travamentos >1s) + `Wave32` + `FSR 3` + **VRS Hardware Tier 1** (`Off / 2x1 / 2x2`).
  * **NVIDIA RTX (20 / 30 / 40 / 50):** seleciona automaticamente **Darner `v2026.12.04.01`** (`bin\darner.exe`) em modo portátil (`DARNER_HOME`), com compilação sob demanda, **DLSS / FSR 3 FG** e botão de 1 clique **`Heap NV`** (`darner.exe nv-profile`).
  * **Outro Emulador Externo:** compatível com `VIctory-SandBar`, `VIctory-Hydra`, `Larp` ou qualquer `.exe` compatível (sincronizando `dxgi.dll` + `menyooStuff\` automaticamente com backup `dxgi.dll.bak`).
* **Detecção real de hardware via DXGI (`IDXGIAdapter1`):** lê VRAM dedicada real, GPU/arquitetura, RAM física, Pagefile, threads de CPU, `TdrDelay` e aplica `GpuPreference=2` automaticamente em notebooks com 2 GPUs.
* **Importação segura de Save (`Importar Save`):** detecta automaticamente saves de outras instalações (`Larp`, `VIctory`, `Darner`, `DexNom`, pastas irmãs) ordenados pela data real mais recente, avisa se o save atual for mais novo e cria backup automático (`saves_backup_<data>`).
* **100% nativo Windows 10/11 x64 (.NET Framework 4.8):** zero dependências externas e sem janelas de CMD.

---

## Como Usar (Release ZIP)

1. Baixe e extraia **`Menyoo_Instant_Launcher_v1.0.0_Nextena_Darner.zip`** em uma pasta limpa (ex.: `C:\Menyoo_Instant`).
2. Abra **`Menyoo_Instant_Launcher.exe`**.
3. Clique em **`Selecionar...`** e aponte o executável principal (`.exe`) do seu título.
4. *(Opcional — se você já tem um save)* Clique em **`Importar Save`** no rodapé.
5. *(Opcional — NVIDIA RTX)* Clique uma vez em **`Heap NV`** como Administrador.
6. Clique em **`▶ INICIAR (SEM PRELOAD)`** — o título inicia imediatamente sem espera de pré-carregamento!

### Atalhos

| Ação | Teclado | Controle (Xbox / PlayStation) |
| :--- | :--- | :--- |
| Abrir / Fechar Menyoo DX12 | `F8` *(configurável)* | `RB + Seta Esquerda` / `R1 + Seta Esquerda` |
| Navegar no menu | Setas / Numpad `8 2 4 6` | `D-Pad` |
| Selecionar / Voltar | `Enter` / `Backspace` | `A` / `B` · `✕` / `◯` |
| Menu de Configurações (Darner / VIctory) | `F1` | — |
| Painel de Estatísticas | `F3` | — |
| Tela Cheia (Borderless) | `Alt + Enter` | — |

---

## Como Compilar do Código-Fonte

```powershell
.\build.ps1
```

---

## Aviso Legal e Créditos

Este repositório e o release são ferramentas genéricas de interface e configuração; **não contêm nenhum arquivo, executável, chave, asset ou dado proprietário de terceiros**. Utilize exclusivamente com arquivos que você possui legalmente, apenas em modo *offline*.

* **Nextena (`v1.1.0`):** [xSavunBeyHD/Nextena](https://github.com/xSavunBeyHD/Nextena) (Licença GPL-3.0)
* **Darner (`v2026.12.04.01`):** [tyr0nsur/Darner](https://github.com/tyr0nsur/Darner) (Licença GPL-3.0)
* **Menyoo DX12:** [joeplenty/menyoo-dx12](https://github.com/joeplenty/menyoo-dx12) (Licença MIT)
* **Launcher:** Licença GPL-3.0-or-later ([LICENSE](LICENSE))
