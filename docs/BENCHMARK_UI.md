# Benchmark de Desempenho — WinForms (`v2.4.1`) vs. Vice Neon 2.0 WebView2 (`v2.5.0`)

**Hardware de referência medido:** AMD Ryzen 5 3600 (12T) · AMD Radeon RX 7600 XT (16 GB) · 16 GB RAM · Windows 11 · NVMe.  
Todas as medições abaixo foram obtidas diretamente no executável standalone real antes e depois da reformulação.

## Comparativo Antes vs. Depois

| Métrica | Baseline `v2.4.1` (WinForms) | Nova UI `v2.5.0` (WebView2) | Diferença / Análise |
| :--- | :---: | :---: | :--- |
| **Tamanho do Pacote All-in-One** | `266,45 MB` (`1.851` arq.) | `266,78 MB` (`1.862` arq.) | **+0,33 MB (+0,12%)** — impacto desprezível usando Evergreen + SDK 808 KB |
| **Extração Fria (pasta limpa)** | `6,22 s` | `6,19 s` | Equivalente (~6,2 s na 1ª abertura) |
| **Inicialização Quente (até janela)** | `362 ms` | **`236 ms`** | **-126 ms mais rápida** na abertura da janela host |
| **RAM do Processo Host (Working Set)** | `49,22 MB` | `58,82 MB` | +9,6 MB no processo `.NET` |
| **RAM do Processo Host (Privada)** | `27,16 MB` | `29,14 MB` | +1,98 MB |
| **RAM Processos WebView2 (`msedgewebview2.exe`)** | `0 MB` (não utilizado) | `339,8 MB` (6 subprocessos Chromium em repouso) | Trade-off esperado do Chromium; modo `ui.suspend` e `lowPowerMode` reduzem GPU/efeitos durante jogo |
| **CPU em Repouso (Host, após assentamento)** | `0,000%` | **`0,000%`** | Zero polling em repouso; sem animações permanentes |
| **Tempo de Troca de Páginas** | Instantâneo | Instantâneo (`< 16 ms` DOM local) | Zero requisições de rede ou frameworks pesados |
| **Consumo Durante Execução do Jogo** | Não medido em sessão com jogo aberto | Não medido com jogo aberto | Suspensão visual (`data-game-suspended="true"`) implementada ao iniciar emulador; medição com jogo ativo fica registrada como pendência |

## Otimização Real Aplicada Durante o Benchmark
Na primeira execução da `v2.5.0`, `app.bootstrap` varria sincronamente ~80k arquivos em `cache\` na inicialização, elevando o tempo de bootstrap e o uso de RAM/CPU transitório (`HostWS=169 MB`, `IdleCPU=8,3%`).  
**Correção estrutural aplicada:**
1. `app.bootstrap` passou a usar `InspectCachesQuick()` (sem percorrer subdiretórios na abertura).
2. `saves.list` e `cache.inspect` carregam sob demanda (lazy) somente ao abrir a aba **Saves & Manutenção**, usando `DirectoryInfo.EnumerateFiles()` (sem segundo `stat()` por arquivo).
3. Resultado imediato medido: `HostWS` caiu de `169,17 MB` → **`58,82 MB`**, `HostPriv` caiu de `145,22 MB` → **`29,14 MB`** e `IdleCPU` caiu de `8,333%` → **`0,000%`**.
