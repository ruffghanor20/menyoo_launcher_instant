# Atualizações v2.5.6 — Pesquisa e Integrações da Madrugada (18/12/2026)

> **Versão:** `v2.5.6` (`feature/vice-neon-ui-v2`)  
> **Hardware de referência:** AMD Ryzen 5 3600 · AMD Radeon RX 7600 XT 16 GB (RDNA 3) · 16 GB RAM · Windows 11  
> **Standalone EXE:** `Menyoo_Instant_Launcher.exe` (`355,95 MB` · `2.482 entradas`)  
> **SHA-256 do EXE:** `387B8D7B394BB0D50014F113C8DBAB9F01754122E4C8808F7C7D49D62521DD0C`

---

## 1. Atualizações Upstream Verificadas (SHA-256) e Integradas

| Componente | Anterior | Nova Versão | Fonte Oficial | SHA-256 Verificado |
|---|---|---|---|---|
| **PandaMart (+ Bolsa 3D + Fix Story \$1B)** | `v6` | **`v6.5`** | `Leering/PandaMart` | `61BFCB81BAA28AB407196C636F27651A4C60692EABB42CCC4F1501FDFE98084E` |
| **VISE (Core / Luau / VFS / Locales)** | `v0.6.0` | **`v0.8.0`** | `letilav0/VISE` | `307B6FFC63B6CDB5E80CEF568051075104BA65164B2D52C5B6FD64345B084982` |
| **hdr-larp (ReShade Addon)** | `v1.3.0` | **`v1.4.0`** | `sov87/hdr-larp` | `ACE77940FB80A50DA1929C8279C8867FA14CB22B22D351CC74A5DDE79368EA21` |
| **VIctory-Bogdy** | `v2.5.0` | **`v2.6.0`** | `git.victorybogdy.com` | `8C6A7CB6ED12ABF28EAEEB76273EDDF9E7939765C4CC6CDB3ADDC8F69DA16E4C` |
| **larp-more-better (`LMB`)** | *(novo)* | **`v0.6.3`** | `larp-more-better/larp-more-better` | `EEE480E0A40017EA2A8523C6638CE36A11C5576791C55975E8AD9DA1DDC24048` |
| **VODKA** | `v0.7.5` | **`v0.7.7`** | `skuza-oss/vodka` | `33ADEF9BF127396137A40876E6FF0EAE59DA65CA95745C61224234DB10961971` |
| **VODKA-RDNA** | `v1.4.0` | **`v1.4.1`** | `VGLALALA/vodka-rdna` | `C3E189D847B7343B54243DB480B13E946F72A5FD5FD2C24F9510C5457277E9F1` |

---

## 2. Principais Alterações no Launcher (`v2.5.6`)

- **Novo motor `larp-more-better v0.6.3` (`RT_LMB = 9`):**
  - Detecção automática, card dedicado em **Emulador & Engine**, empacotamento em `bin\runtimes\lmb\` e cache isolado `cache_lmb\`.
  - Perfil automático sem `LARP_SHADER_REPLACE` (usa tradução nativa zero-HLSL do LMB v0.6.3), `LARP_HEAP_PASS_CLAIM=0`, `LARP_DEEP_BARRIERS=0`, `LARP_COPY_BATCH_BARRIERS=0` e wave width nativo em RDNA 3.
- **VIctory-Bogdy `v2.6.0`:**
  - Adicionado `BOGDY_AMD_NIGHT_BARRIER=1` automático em GPUs AMD Radeon para mitigar flicker noturno e stutters.
- **PandaMart `v6.5` (Pandakea 662 móveis + PandaMed Platinum + Bolsa Leonida 3D):**
  - `LauncherService.cs` atualizado para `phonemod-v6.5.dll` (download oficial `v6.5` com verificação PE `MZ` + `SHA256SUMS.txt`, preferência pela build customizada local em `bin\pandamart\phonemod-v6.5.dll`, desativação automática de `phonemod-v6.dll` antiga para evitar conflito).
  - Build customizada local (`151,3 MB`, fora do ZIP do EXE para manter o executável em `355,95 MB`) traz o fix do banco Story \$1B do Jason/Lucia (`0x26457c8e` + `0x33894998`) e drivers econômicos em tempo real na Bolsa Leonida 3D (`GET_WANTED`, `IN_ANY_VEHICLE` e compras de propriedades no PandaMart).
- **VISE `v0.8.0` & `hdr-larp v1.4.0`:**
  - Sincronização de `plugins\locales\` do VISE v0.8.0 e desativação automática de `scripts\reminder.luau` → `reminder.luau.disabled`.
  - Atualização de `hdr-larp v1.4.0` em `bin\reshade-addons\larp-hdr.addon64`.
- **DMCA Upstream (16/12/2026):**
  - `LarpCity/larp`, `iceboerg00/larp-amd` e `gamingwithhomie/larp` estão bloqueados por DMCA no GitHub; as builds locais `LarpCity v1.3.1-amd` e `larp-amd v4.7.3` permanecem preservadas localmente e embarcadas no EXE standalone.

---

## 3. Mods Comunitários Catalogados para Avaliação Futura (Não Instalados)

- `superkaly33-ui/velocimetro-neon-vise-2` (velocímetro neon em Luau para VISE)
- `KelboLive/VIceBench` (benchmark automatizado para VODKA / LMB / LarpCity)
- `gipopo/Project-Genesis-GTA6` (mod menu brasileiro em desenvolvimento, sem release binária oficial ainda)
- `weiyechen923/Better-Radio-Releases` (rádio NetEase Cloud Music)
- `Pocket iOS` / `Homestead` (sem release binária pública oficial; mobília e casas já atendidas pelo Pandakea do PandaMart v6.5)

---

## 4. Validação Executada

- **PandaMart v6.5 Rust tests:** `shopmarket` **4/4 PASS** · `shopmoney` **23/23 PASS** (`27/27 PASS`).
- **Suíte `tests\Run-LauncherTests.ps1`:** **8/8 PASS (`FAIL=0`)**:
  - `CLI.--probe`, `CLI.--check-update`, `CLI.--bundle-info`: **PASS**
  - `SelfTest`: **17/17 PASS** (`Failed=0`)
  - `Fallback.WinFormsLegacyUI`: **PASS**
  - `WebView2.RealScreenshots8Views`: **8/8 PASS**
  - `Benchmark.WebView2WarmAndIdle`: `WarmStartMs=336 | HostWS=60.36MB | HostPriv=30.96MB | WebView2Procs=6 (339.24MB) | IdleCPU=0%`
  - `Standalone.CleanPCExtractAndBoot`: `ColdSec=8.24 | Missing=0 | NoPersonalLeak=True`
- **Pendente:** teste in-game pelo usuário antes de promover para release estável `v2.5.6` no GitHub (release `v2.5.5` mantida como estável até lá).
