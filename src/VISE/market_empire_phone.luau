-- MarketEmpire v3.1 — In-Game Phone App for GTA VI (VISE v0.6.0 Game UI v1)
-- Instala o icone "Market" na tela inicial do celular do Jason/Lucia e renderiza
-- todas as abas (Bolsa Leonida, Roupas, Relogios, Armas & Coletes, Veiculos, Meu Closet)
-- com sincronizacao bidirecional em tempo real com MarketEmpire.exe + MarketEmpireSensor.dll.
--
-- Controles no celular / overlay:
--   Abrir no celular do jogo: D-Pad ate o icone "Market" -> A (ou tecla F7 atalho rapido)
--   Cima / Baixo: navegar itens | A / Enter: comprar, equipar ou entregar | B / Backspace: voltar

local PhoneApp = require("phone_app")
local GameUI = require("game_ui")
local ViseHelpers = require("vise_helpers")

local APP_ID = "market_empire"
local APP_LABEL = "Market"
local ICON_PATH = "assets/market_empire_icon.png"

local STOCKS = {
    { sym = "AAGS", name = "Amalgamated Air", price = 62.25, open = 62.40, shares = 0 },
    { sym = "AMMU", name = "Ammu-Nation Corp", price = 128.13, open = 129.82, shares = 0 },
    { sym = "BCRZ", name = "Bawsaq Cruises", price = 91.36, open = 92.28, shares = 0 },
    { sym = "BRAV", name = "Bravado Motors", price = 146.92, open = 144.33, shares = 0 },
    { sym = "BTBX", name = "ByteBox Leonida", price = 161.62, open = 166.04, shares = 0 },
    { sym = "HARM", name = "Harbor Maritime", price = 153.91, open = 151.01, shares = 0 },
    { sym = "KEXP", name = "Keys Express", price = 96.02, open = 95.12, shares = 0 },
    { sym = "LMDX", name = "Leonida Media X", price = 210.71, open = 209.64, shares = 0 },
    { sym = "OPLZ", name = "Ocean Plaza", price = 262.24, open = 174.92, shares = 0 },
    { sym = "PGTR", name = "Pegassi Transp.", price = 116.48, open = 116.84, shares = 0 },
    { sym = "VAPX", name = "Vapid Motors", price = 132.89, open = 130.39, shares = 0 },
    { sym = "VSAF", name = "Vice Safe Sec.", price = 82.88, open = 83.64, shares = 0 },
}

local CLOTHES = {
    { id = "fw_01732501", hash32 = "0x01732501", name = "Black Shoes #01", price = 2250, cat = "calcados" },
    { id = "fw_0b451c21", hash32 = "0x0b451c21", name = "Brown Shoes #01", price = 2300, cat = "calcados" },
    { id = "fw_05d5fe54", hash32 = "0x05d5fe54", name = "Black Shoes #03", price = 2300, cat = "calcados" },
    { id = "fw_045cc76a", hash32 = "0x045cc76a", name = "Blue Shorts #01", price = 850, cat = "calcas" },
    { id = "fw_081b3b77", hash32 = "0x081b3b77", name = "Blue Shorts #02", price = 850, cat = "calcas" },
    { id = "fw_b82a70d7", hash32 = "0xb82a70d7", name = "Blue Patterned Shorts #01", price = 900, cat = "calcas" },
    { id = "fw_5b9b6240", hash32 = "0x5b9b6240", name = "Black Sweatshirt #01", price = 1300, cat = "camisas" },
    { id = "fw_a0c081ae", hash32 = "0xa0c081ae", name = "Green Sweatshirt", price = 1350, cat = "camisas" },
    { id = "fw_36de53f1", hash32 = "0x36de53f1", name = "Khaki Crewneck Sweatshirt #02", price = 1400, cat = "camisas" },
    { id = "fw_4a477fca", hash32 = "0x4a477fca", name = "Black Patterned Tank Top #01", price = 450, cat = "camisetas" },
    { id = "fw_567c37d8", hash32 = "0x567c37d8", name = "Brown Casual Tank Top #01", price = 450, cat = "camisetas" },
    { id = "fw_d06bf44f", hash32 = "0xd06bf44f", name = "Black Patterned Tank Top #02", price = 450, cat = "camisetas" },
    { id = "fw_10763b8b", hash32 = "0x10763b8b", name = "Blue Patterned Hat", price = 750, cat = "chapeus" },
    { id = "fw_085c3941", hash32 = "0x085c3941", name = "Black Hat #01", price = 750, cat = "chapeus" },
    { id = "fw_1e0a56b3", hash32 = "0x1e0a56b3", name = "Black Hat #03", price = 800, cat = "chapeus" },
    { id = "fw_233e9bb6", hash32 = "0x233e9bb6", name = "Black Track Jacket #01", price = 3000, cat = "jaquetas" },
    { id = "fw_33cc5326", hash32 = "0x33cc5326", name = "Black Track Jacket #03", price = 3100, cat = "jaquetas" },
    { id = "fw_4ccbb1a8", hash32 = "0x4ccbb1a8", name = "Black Blazer Jacket #01", price = 3150, cat = "jaquetas" },
    { id = "fw_622a89d9", hash32 = "0x622a89d9", name = "Grey Casual Gloves", price = 650, cat = "luvas" },
    { id = "fw_1c8a71e2", hash32 = "0x1c8a71e2", name = "Blue Gloves #01", price = 700, cat = "luvas" },
    { id = "fw_53a416ea", hash32 = "0x53a416ea", name = "White Gloves #01", price = 700, cat = "luvas" },
    { id = "fw_5e75d4f2", hash32 = "0x5e75d4f2", name = "Black Mask #01", price = 1500, cat = "mascaras" },
    { id = "fw_324d2df4", hash32 = "0x324d2df4", name = "Black Tactical Mask #01", price = 1500, cat = "mascaras" },
    { id = "fw_6fa0a94b", hash32 = "0x6fa0a94b", name = "Black Mask #02", price = 1500, cat = "mascaras" },
    { id = "fw_601680f2", hash32 = "0x601680f2", name = "Blue Patterned Skirt", price = 1650, cat = "vestidos" },
    { id = "fw_7e24bd0e", hash32 = "0x7e24bd0e", name = "Blue Striped Skirt", price = 1700, cat = "vestidos" },
    { id = "fw_51009d31", hash32 = "0x51009d31", name = "Cream Pencil Skirt #01", price = 1700, cat = "vestidos" },
}

local WATCHES = {
    { id = "fw_4fe62ba4", hash32 = "0x4fe62ba4", name = "Watch #11", price = 6700, cat = "relogios" },
    { id = "fw_617aea39", hash32 = "0x617aea39", name = "Watch #13", price = 6900, cat = "relogios" },
    { id = "fw_690c0c9b", hash32 = "0x690c0c9b", name = "Watch #14", price = 6950, cat = "relogios" },
    { id = "fw_6f88a32d", hash32 = "0x6f88a32d", name = "Watch #15", price = 7050, cat = "relogios" },
    { id = "fw_41542866", hash32 = "0x41542866", name = "Black Shades #08", price = 950, cat = "oculos" },
    { id = "fw_f8089477", hash32 = "0xf8089477", name = "Cream Shades #01", price = 950, cat = "oculos" },
    { id = "fw_187c3314", hash32 = "0x187c3314", name = "Brown Square Shades #01", price = 1000, cat = "oculos" },
    { id = "fw_fada7f2b", hash32 = "0xfada7f2b", name = "Cream Shades #02", price = 1000, cat = "oculos" },
    { id = "fw_1cb4ef9c", hash32 = "0x1cb4ef9c", name = "Backpack #01", price = 2350, cat = "bolsas" },
    { id = "fw_1f0413a1", hash32 = "0x1f0413a1", name = "Backpack #02", price = 2350, cat = "bolsas" },
    { id = "fw_00e75d4a", hash32 = "0x00e75d4a", name = "Duffel Bag #001", price = 2350, cat = "bolsas" },
    { id = "fw_a12b21d8", hash32 = "0xa12b21d8", name = "Backpack #03", price = 2400, cat = "bolsas" },
}

local WEAPONS = {
    { id = "wp_25eae03c", hash32 = "0x25eae03c", name = "Sticky Bomb", price = 1550, qty = 5, cat = "explosivo" },
    { id = "wp_a2fb1cae", hash32 = "0xa2fb1cae", name = "Gas Can", price = 1650, qty = 5, cat = "explosivo" },
    { id = "wp_517ab3f0", hash32 = "0x517ab3f0", name = "Molotov", price = 1650, qty = 5, cat = "explosivo" },
    { id = "wp_a856495a", hash32 = "0xa856495a", name = "Aluminum Bat", price = 500, qty = 1, cat = "melee" },
    { id = "wp_98e79c22", hash32 = "0x98e79c22", name = "Chef's Knife", price = 500, qty = 1, cat = "melee" },
    { id = "wp_1d1eabbb", hash32 = "0x1d1eabbb", name = "Golf Club (Iron)", price = 500, qty = 1, cat = "melee" },
    { id = "it_0d05319f", hash32 = "0x0d05319f", name = "Assault Rifle Ammo", price = 950, qty = 50, cat = "municao" },
    { id = "it_7ee6caa1", hash32 = "0x7ee6caa1", name = "Coil Shocker Charge", price = 950, qty = 50, cat = "municao" },
    { id = "it_171f0cf9", hash32 = "0x171f0cf9", name = "Flare Gun Ammo", price = 950, qty = 50, cat = "municao" },
    { id = "wp_1fef3cbd", hash32 = "0x1fef3cbd", name = "Hauners H-AT", price = 37400, qty = 1, cat = "pesada" },
    { id = "wp_cecd88ab", hash32 = "0xcecd88ab", name = "Arras Flasher", price = 40050, qty = 1, cat = "pesada" },
    { id = "wp_5aae9333", hash32 = "0x5aae9333", name = "Machine Gun", price = 45300, qty = 1, cat = "pesada" },
    { id = "wp_a0f6d6a7", hash32 = "0xa0f6d6a7", name = "Scorpio Nipper .38", price = 2250, qty = 1, cat = "pistola" },
    { id = "wp_b46f4efe", hash32 = "0xb46f4efe", name = "Girardi ES18", price = 2400, qty = 1, cat = "pistola" },
    { id = "wp_58a6daa2", hash32 = "0x58a6daa2", name = "Klose K17 MCD", price = 2500, qty = 1, cat = "pistola" },
    { id = "wp_817f229b", hash32 = "0x817f229b", name = "Zhang Wu Type 9", price = 13350, qty = 1, cat = "rifle" },
    { id = "wp_5694b416", hash32 = "0x5694b416", name = "Wortham W-22", price = 14700, qty = 1, cat = "rifle" },
    { id = "wp_1cdd313e", hash32 = "0x1cdd313e", name = "Hillinger Heathen", price = 15200, qty = 1, cat = "rifle" },
    { id = "wp_8a47693c", hash32 = "0x8a47693c", name = "Goodwin Comshot 12", price = 10100, qty = 1, cat = "shotgun" },
    { id = "wp_63701876", hash32 = "0x63701876", name = "Duke 1922", price = 10250, qty = 1, cat = "shotgun" },
    { id = "wp_2e40179c", hash32 = "0x2e40179c", name = "Girardi AZ1200", price = 10250, qty = 1, cat = "shotgun" },
    { id = "wp_3db03763", hash32 = "0x3db03763", name = "Shrewsbury SM-69", price = 6850, qty = 1, cat = "smg" },
    { id = "wp_a96d4140", hash32 = "0xa96d4140", name = "Scorpio Akulus", price = 7350, qty = 1, cat = "smg" },
    { id = "wp_78f78bad", hash32 = "0x78f78bad", name = "AdB PD-90", price = 8050, qty = 1, cat = "smg" },
    { id = "wp_6ee185ac", hash32 = "0x6ee185ac", name = "Mason & Keen Longshot", price = 26600, qty = 1, cat = "sniper" },
    { id = "wp_2f824957", hash32 = "0x2f824957", name = "Fairview FF-SR", price = 28850, qty = 1, cat = "sniper" },
    { id = "wp_29eb8ae0", hash32 = "0x29eb8ae0", name = "Fairview Kalinga .50", price = 34700, qty = 1, cat = "sniper" },
    { id = "it_11b52f05", hash32 = "0x11b52f05", name = "Adrenaline", price = 1800, qty = 3, cat = "tatico" },
    { id = "it_d2801c3f", hash32 = "0xd2801c3f", name = "First Aid Kit", price = 1800, qty = 3, cat = "tatico" },
    { id = "it_38586be1", hash32 = "0x38586be1", name = "Pure Manifestick", price = 1800, qty = 3, cat = "tatico" },
}

local VEHICLES = {
    { id = "nero", hash64 = "0x98616824b640027a", name = "Truffade Nero Custom", price = 3850000, cat = "super" },
    { id = "entity", hash64 = "0x96f79e5e3405b7e9", name = "Overflod Entity MT", price = 3650000, cat = "super" },
    { id = "vagner", hash64 = "0x53a3f4ae497e0c3b", name = "Dewbauchee Vagner", price = 3450000, cat = "super" },
    { id = "krieger", hash64 = "0xe37cf089bdafe9f0", name = "Benefactor Krieger", price = 3250000, cat = "super" },
    { id = "osiris", hash64 = "0xb6d4dcd1e5accbe0", name = "Pegassi Osiris", price = 2950000, cat = "super" },
    { id = "tigon", hash64 = "0xab50f48174204e80", name = "Lampadati Tigon", price = 2850000, cat = "super" },
    { id = "emerus", hash64 = "0x9132b1fa6b156c7c", name = "Progen Emerus", price = 2750000, cat = "super" },
    { id = "torero", hash64 = "0x541613f9417c82ba", name = "Pegassi Torero XO", price = 2650000, cat = "super" },
    { id = "itali", hash64 = "0xfc18ef4cce88602d", name = "Grotti Itali RSX", price = 2595000, cat = "esportivo" },
    { id = "cheetah", hash64 = "0xa7f6af9f0637077c", name = "Grotti Cheetah '95", price = 1950000, cat = "classico" },
    { id = "zorrusso", hash64 = "0xe2db600c92ac9f01", name = "Pegassi Zorrusso", price = 1925000, cat = "super" },
    { id = "comet", hash64 = "0xf061c09618df81f2", name = "Pfister Comet S2 Cabrio", price = 1878000, cat = "esportivo" },
    { id = "banshee", hash64 = "0x4892be1f9e76de37", name = "Bravado Banshee", price = 1850000, cat = "esportivo" },
    { id = "schafter", hash64 = "0x503d4b6178ed53ff", name = "Benefactor Schafter V12", price = 1450000, cat = "luxo" },
    { id = "tempesta", hash64 = "0xc5dfeb180225a12a", name = "Pegassi Tempesta", price = 1329000, cat = "super" },
    { id = "buccaneer", hash64 = "0x5e9e7a5f19dc7a1a", name = "Albany Buccaneer Custom", price = 390000, cat = "muscle" },
}

local state = {
    cash = tonumber(vise.storage.get("cached_cash")) or 0,
    sync_online = false,
    sync_age = 999.0,
    last_snap_seq = -1,
    last_ack_seq = tonumber(vise.storage.get("last_ack_seq")) or 0,
    cmd_seq = tonumber(vise.storage.get("cmd_seq")) or 0,
    status_line = "Aguardando MarketEmpire.exe...",
    screen = "home", -- home | stocks | stock_detail | clothes | watches | weapons | vehicles | closet
    selected_stock_idx = 1,
    closet = {},
    owned_weapons = {},
    owned_vehicles = {},
}

local home_registered = false
local home_retry_timer = 0.0
local poll_timer = 0.0

local function fmt_money(v)
    local n = math.floor(tonumber(v) or 0)
    local neg = n < 0
    if neg then n = -n end
    local s = tostring(n)
    local out = s:reverse():gsub("(%d%d%d)", "%1."):reverse():gsub("^%.", "")
    return (neg and "-$" or "$") .. out
end

local function json_esc(s)
    return tostring(s or ""):gsub("\\", "\\\\"):gsub('"', '\\"'):gsub("[%c]", " ")
end

local function notify_game(title, body)
    if type(GameUI) == "table" and type(GameUI.notice) == "function" then
        pcall(GameUI.notice, "toast", title, body)
    end
    vise.log("[MarketEmpire] " .. tostring(title) .. ": " .. tostring(body))
end

local function send_bridge_cmd(action, id, hash, price, qty, label, cat)
    state.cmd_seq = state.cmd_seq + 1
    local payload = string.format(
        '{"seq":%d,"action":"%s","id":"%s","hash":"%s","price":%d,"qty":%d,"label":"%s","cat":"%s"}',
        state.cmd_seq,
        json_esc(action),
        json_esc(id),
        json_esc(hash),
        math.floor(tonumber(price) or 0),
        math.floor(tonumber(qty) or 1),
        json_esc(label),
        json_esc(cat)
    )
    vise.storage.set("cmd_seq", state.cmd_seq)
    vise.storage.set("cmd_payload", payload)
    state.status_line = "Enviado: " .. tostring(label or action)
    notify_game("MarketEmpire", "Processando: " .. tostring(label or action))
end

local function extract_str(raw, key)
    local pat = '"' .. key .. '"%s*:%s*"([^"]*)"'
    return string.match(raw, pat)
end

local function extract_num(raw, key)
    local pat = '"' .. key .. '"%s*:%s*(-?%d+%.?%d*)'
    local m = string.match(raw, pat)
    if m then return tonumber(m) end
    return nil
end

local function parse_pipe_list(raw, key)
    local encoded = extract_str(raw, key)
    local out = {}
    if not encoded or #encoded == 0 then return out end
    for entry in string.gmatch(encoded, "[^;]+") do
        local fields = {}
        for part in string.gmatch(entry .. "|", "(.-)|") do
            table.insert(fields, part)
        end
        if #fields >= 2 then
            table.insert(out, fields)
        end
    end
    return out
end

local app
local rebuild_rows

local function apply_live_snapshot(raw)
    if type(raw) ~= "string" or #raw < 20 then return end
    if not string.find(raw, '"market_empire_phone_v1"', 1, true) then return end

    local seq = extract_num(raw, "seq")
    if not seq or seq == state.last_snap_seq then
        state.sync_online = true
        state.sync_age = 0.0
        return
    end
    state.last_snap_seq = seq
    state.sync_online = true
    state.sync_age = 0.0

    local cash = extract_num(raw, "cash")
    if cash ~= nil then
        state.cash = cash
        vise.storage.set("cached_cash", cash)
    end

    -- Stocks compact encoding: SYM|price|open|shares;...
    local srows = parse_pipe_list(raw, "stocks_packed")
    if #srows > 0 then
        for _, f in ipairs(srows) do
            local sym = f[1]
            local pr = tonumber(f[2])
            local op = tonumber(f[3])
            local sh = tonumber(f[4])
            for _, st in ipairs(STOCKS) do
                if st.sym == sym then
                    if pr then st.price = pr end
                    if op then st.open = op end
                    if sh then st.shares = sh end
                    break
                end
            end
        end
    end

    -- Closet compact encoding: id|hash32|name|cat;...
    local crows = parse_pipe_list(raw, "closet_packed")
    if #crows > 0 then
        local list = {}
        for _, f in ipairs(crows) do
            table.insert(list, { id = f[1], hash32 = f[2], name = f[3] or f[1], cat = f[4] or "roupa" })
        end
        state.closet = list
    end

    -- Owned weapons & vehicles compact IDs
    local wown = extract_str(raw, "armory_ids")
    if wown then
        state.owned_weapons = {}
        for wid in string.gmatch(wown, "[^,]+") do state.owned_weapons[wid] = true end
    end
    local vown = extract_str(raw, "garage_ids")
    if vown then
        state.owned_vehicles = {}
        for vid in string.gmatch(vown, "[^,]+") do state.owned_vehicles[vid] = true end
    end

    local ack_seq = extract_num(raw, "ack_seq")
    local ack_msg = extract_str(raw, "ack_msg")
    if ack_seq and ack_seq > state.last_ack_seq and ack_msg and #ack_msg > 0 then
        state.last_ack_seq = ack_seq
        vise.storage.set("last_ack_seq", ack_seq)
        state.status_line = ack_msg
        notify_game("MarketEmpire", ack_msg)
    end

    if app and app.visible then
        rebuild_rows()
    end
end

local function apply_local_armor()
    local ok, ped = pcall(ViseHelpers.player_ped)
    if ok and ped then
        pcall(ViseHelpers.set_ped_armour_all_zones, ped, 100)
        notify_game("Ammu-Nation", "Colete Balistico 100% equipado!")
    end
end

rebuild_rows = function()
    if not app then return end
    local sync_tag = state.sync_online and "ON" or "LOCAL"
    app.subtitle = fmt_money(state.cash) .. " | " .. sync_tag

    local rows = {}

    if state.screen == "home" then
        table.insert(rows, { kind = "header", label = "MarketEmpire v3.1" })
        table.insert(rows, { kind = "info", label = "Saldo: " .. fmt_money(state.cash) })
        table.insert(rows, {
            kind = "action", label = "Bolsa Leonida", detail = tostring(#STOCKS) .. " acoes",
            on_select = function() state.screen = "stocks"; rebuild_rows() end,
        })
        table.insert(rows, {
            kind = "action", label = "Loja de Roupas", detail = tostring(#CLOTHES) .. " itens",
            on_select = function() state.screen = "clothes"; rebuild_rows() end,
        })
        table.insert(rows, {
            kind = "action", label = "Relogios & Acessorios", detail = tostring(#WATCHES) .. " itens",
            on_select = function() state.screen = "watches"; rebuild_rows() end,
        })
        table.insert(rows, {
            kind = "action", label = "Armas & Coletes", detail = tostring(#WEAPONS + 1) .. " itens",
            on_select = function() state.screen = "weapons"; rebuild_rows() end,
        })
        table.insert(rows, {
            kind = "action", label = "Veiculos", detail = tostring(#VEHICLES) .. " modelos",
            on_select = function() state.screen = "vehicles"; rebuild_rows() end,
        })
        table.insert(rows, {
            kind = "action", label = "Meu Closet", detail = tostring(#state.closet) .. " pecas",
            on_select = function() state.screen = "closet"; rebuild_rows() end,
        })
        table.insert(rows, { kind = "info", label = state.status_line })

    elseif state.screen == "stocks" then
        table.insert(rows, { kind = "header", label = "Bolsa Leonida" })
        for i, st in ipairs(STOCKS) do
            local pct = 0.0
            if st.open and st.open > 0 then pct = ((st.price - st.open) / st.open) * 100.0 end
            local sign = pct >= 0 and "+" or ""
            local det = string.format("$%.1f (%s%.1f%%)", st.price, sign, pct)
            if st.shares > 0 then det = tostring(st.shares) .. "x " .. det end
            local idx = i
            table.insert(rows, {
                kind = "action",
                label = st.sym .. " - " .. st.name,
                detail = det,
                on_select = function()
                    state.selected_stock_idx = idx
                    state.screen = "stock_detail"
                    rebuild_rows()
                end,
            })
        end

    elseif state.screen == "stock_detail" then
        local st = STOCKS[state.selected_stock_idx] or STOCKS[1]
        table.insert(rows, { kind = "header", label = st.sym .. " | " .. st.name })
        table.insert(rows, { kind = "info", label = string.format("Cotacao: $%.2f | Posicao: %d", st.price, st.shares) })
        table.insert(rows, {
            kind = "action", label = "Comprar 1 acao", detail = fmt_money(st.price),
            on_select = function() send_bridge_cmd("stock_buy", st.sym, "", math.floor(st.price), 1, "Comprar 1x " .. st.sym, "stock") end,
        })
        table.insert(rows, {
            kind = "action", label = "Comprar 10 acoes", detail = fmt_money(st.price * 10),
            on_select = function() send_bridge_cmd("stock_buy", st.sym, "", math.floor(st.price * 10), 10, "Comprar 10x " .. st.sym, "stock") end,
        })
        table.insert(rows, {
            kind = "action", label = "Comprar 100 acoes", detail = fmt_money(st.price * 100),
            on_select = function() send_bridge_cmd("stock_buy", st.sym, "", math.floor(st.price * 100), 100, "Comprar 100x " .. st.sym, "stock") end,
        })
        table.insert(rows, {
            kind = "action", label = "Vender 1 acao", detail = fmt_money(st.price),
            on_select = function() send_bridge_cmd("stock_sell", st.sym, "", math.floor(st.price), 1, "Vender 1x " .. st.sym, "stock") end,
        })
        table.insert(rows, {
            kind = "action", label = "Vender Tudo", detail = tostring(st.shares) .. "x",
            on_select = function() send_bridge_cmd("stock_sell_all", st.sym, "", math.floor(st.price), math.max(1, st.shares), "Vender Tudo " .. st.sym, "stock") end,
        })

    elseif state.screen == "clothes" then
        table.insert(rows, { kind = "header", label = "Loja de Roupas" })
        for _, it in ipairs(CLOTHES) do
            local item = it
            table.insert(rows, {
                kind = "action", label = item.name, detail = fmt_money(item.price),
                on_select = function()
                    send_bridge_cmd("buy_wardrobe", item.id, item.hash32, item.price, 1, item.name, item.cat)
                end,
            })
        end

    elseif state.screen == "watches" then
        table.insert(rows, { kind = "header", label = "Relogios & Acessorios" })
        for _, it in ipairs(WATCHES) do
            local item = it
            table.insert(rows, {
                kind = "action", label = item.name, detail = fmt_money(item.price),
                on_select = function()
                    send_bridge_cmd("buy_wardrobe", item.id, item.hash32, item.price, 1, item.name, item.cat)
                end,
            })
        end

    elseif state.screen == "weapons" then
        table.insert(rows, { kind = "header", label = "Armas & Coletes" })
        table.insert(rows, {
            kind = "action", label = "Colete Balistico 100%", detail = "$2.500",
            on_select = function()
                apply_local_armor()
                send_bridge_cmd("buy_armor", "armor_100", "0x0", 2500, 1, "Colete Balistico 100%", "tatico")
            end,
        })
        for _, it in ipairs(WEAPONS) do
            local item = it
            local owned = state.owned_weapons[item.id] == true
            table.insert(rows, {
                kind = "action",
                label = item.name,
                detail = owned and "EQUIPAR" or fmt_money(item.price),
                on_select = function()
                    send_bridge_cmd(owned and "equip_weapon" or "buy_weapon", item.id, item.hash32, item.price, item.qty or 1, item.name, item.cat)
                end,
            })
        end

    elseif state.screen == "vehicles" then
        table.insert(rows, { kind = "header", label = "Concessionaria Leonida" })
        for _, it in ipairs(VEHICLES) do
            local item = it
            local owned = state.owned_vehicles[item.id] == true
            table.insert(rows, {
                kind = "action",
                label = item.name,
                detail = owned and "ENTREGAR" or fmt_money(item.price),
                on_select = function()
                    send_bridge_cmd(owned and "deliver_vehicle" or "buy_vehicle", item.id, item.hash64, item.price, 1, item.name, item.cat)
                end,
            })
        end

    elseif state.screen == "closet" then
        table.insert(rows, { kind = "header", label = "Meu Closet (" .. tostring(#state.closet) .. ")" })
        if #state.closet == 0 then
            table.insert(rows, { kind = "info", label = "Abra o MarketEmpire.exe para sincronizar" })
            table.insert(rows, { kind = "info", label = "suas pecas compradas em portfolio.json." })
        else
            for _, it in ipairs(state.closet) do
                local item = it
                table.insert(rows, {
                    kind = "action",
                    label = item.name,
                    detail = "EQUIPAR",
                    on_select = function()
                        send_bridge_cmd("equip_wardrobe", item.id, item.hash32, 0, 1, item.name, item.cat)
                    end,
                })
            end
        end
    end

    app:set_rows(rows)
end

local function open_app()
    state.screen = "home"
    app.visible = true
    rebuild_rows()
end

app = PhoneApp.create_app({
    id = APP_ID,
    title = "MarketEmpire",
    subtitle = "Vice Neon Phone",
    theme = {
        bg = { 0.05, 0.06, 0.10, 0.96 },
        header_bg = { 0.10, 0.12, 0.20, 0.98 },
        accent = { 1.00, 0.21, 0.56, 1.00 },
        row_bg = { 0.09, 0.11, 0.17, 0.94 },
        row_selected = { 0.00, 0.65, 0.78, 0.96 },
        text = { 0.96, 0.97, 1.00, 1.00 },
        muted = { 0.62, 0.67, 0.78, 1.00 },
        danger = { 1.00, 0.33, 0.42, 1.00 },
        border = { 0.20, 0.25, 0.36, 0.92 },
    },
    on_back = function()
        if state.screen == "stock_detail" then
            state.screen = "stocks"
            rebuild_rows()
        elseif state.screen ~= "home" then
            state.screen = "home"
            rebuild_rows()
        else
            app.visible = false
        end
    end,
    rows = {},
})

rebuild_rows()

local function try_register_home_tile()
    if home_registered then return end
    if type(vise.gameui) ~= "table" or not vise.gameui.available() then return end
    local id, err = PhoneApp.register_home({
        id = APP_ID,
        label = APP_LABEL,
        icon_path = ICON_PATH,
        on_open = function()
            open_app()
        end,
    })
    if id ~= nil then
        home_registered = true
        vise.log("[MarketEmpire] Icone 'Market' registrado na tela inicial do celular (id=" .. tostring(id) .. ").")
    elseif err then
        vise.log("[MarketEmpire] Aguardando grade do celular: " .. tostring(err))
    end
end

vise.on_tick(function(dt)
    local safe_dt = ViseHelpers.safe_dt(dt, 0.1)
    pcall(GameUI.update)

    if not home_registered then
        home_retry_timer = home_retry_timer - safe_dt
        if home_retry_timer <= 0.0 then
            home_retry_timer = 5.0
            try_register_home_tile()
        end
    end

    -- Atalho rapido opcional (F7) alem do icone nativo no celular
    if vise.input.just_pressed("F7") then
        if app.visible then
            app.visible = false
        else
            open_app()
        end
    end

    -- Sincronizacao em tempo real (1s) com MarketEmpire.exe via bridge JSON
    poll_timer = poll_timer + safe_dt
    if poll_timer >= 0.75 then
        poll_timer = 0.0
        state.sync_age = state.sync_age + 0.75
        if state.sync_age > 6.0 then
            state.sync_online = false
        end
        if type(vise.menu) == "table" and type(vise.menu.poll_cmd) == "function" then
            local ok, raw = pcall(vise.menu.poll_cmd)
            if ok and type(raw) == "string" and #raw > 0 then
                apply_live_snapshot(raw)
            end
        end
    end

    if app.visible then
        app:handle_input()
    end
end)

vise.ui.on_hud(function()
    if app.visible then
        app:draw()
    end
end)
