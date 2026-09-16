-- Purpose: pet autonomous decision system v3 (pluggable framework)
-- Content: cooldown/hold infrastructure + Autonomy API + 3 generic rules (comfort/work/bored)
-- Depends: pet.* API; uses raw API calls only, avoiding MoonSharp pcall/ipairs/pairs issues inside functions

local TICK_INTERVAL = 30
local WORK_COOLDOWN_SEC = 600

-- ========== Utility functions ==========

local function now()
    return pet.time_now()
end

local function is_holding()
    return now() < pet.get_num("_autonomy_hold_until")
end

local function rule_cooldown_ok(key, sec)
    return now() - pet.get_num("_autonomy_last_" .. key) >= sec
end

local function global_cooldown_ok()
    local cd = pet.get_config_num("autonomy_cooldown_sec")
    if cd <= 0 then return true end
    return now() - pet.get_num("_autonomy_last_any") >= cd
end

Autonomy = {
    now = now,
    is_holding = is_holding,

    -- Shared decision gate: true while a scripted takeover (FSM) or an autonomy hold lock is active.
    -- Both state.lua's get_status and the autonomy main loop must yield when this returns true.
    decision_blocked = function()
        return pet.get_flag("_fsm_active") or is_holding()
    end,

    hold_for = function(sec)
        pet.set_num("_autonomy_hold_until", now() + sec)
    end,

    rule_cooldown_ok = rule_cooldown_ok,

    mark_rule_cooldown = function(key)
        pet.set_num("_autonomy_last_" .. key, now())
    end,

    mark_global_cooldown = function()
        pet.set_num("_autonomy_last_any", now())
    end,

    global_cooldown_ok = global_cooldown_ok,

    random_pick = function(list)
        if #list == 0 then return nil end
        return list[math.random(#list)]
    end,

    weighted_pick = function(list, favorability)
        local total = 0
        local n = #list
        for i = 1, n do
            local it = list[i]
            if (it.require_favorability or 0) <= favorability then
                total = total + (it.weight or 1)
            end
        end
        if total <= 0 then return nil end
        local pick = math.random() * total
        for i = 1, n do
            local it = list[i]
            if (it.require_favorability or 0) <= favorability then
                pick = pick - (it.weight or 1)
                if pick <= 0 then return it end
            end
        end
        return list[n]
    end,

    start_interaction = function(category, id, rule, detail, s)
        local reason = pet.start_interaction(category, id)
        if reason == "ok" then
            pet.set_num("_autonomy_pending", 1)
            Autonomy.mark_global_cooldown()
            Autonomy.log_decision(rule, detail, s)
            return true
        end
        return false
    end,

    log_decision = function(rule, detail, s)
        s = s or {}
        local flags = ""
        if pet.get_flag("_autonomy_starving") then flags = flags .. "starving " end
        if pet.get_flag("_autonomy_parched") then flags = flags .. "parched " end
        if pet.get_flag("just_bathed") then flags = flags .. "just_bathed " end
        pet.log(string.format("autonomy: rule=%s %s energy=%.1f hunger=%.1f thirst=%.1f mood=%.1f favor=%.1f money=%d flags=[%s]",
            rule, detail or "", s.energy or 0, s.hunger or 0, s.thirst or 0, s.mood or 0, s.favorability or 0, s.money or 0, flags))
    end,

    apply_fallback = function(fb, rule, detail, s, hold_sec)
        if type(fb) ~= "table" then return false end
        hold_sec = hold_sec or 60
        Autonomy.hold_for(hold_sec)
        if fb.energy then pet.add_stat("energy", fb.energy) end
        if fb.hunger then pet.add_stat("hunger", fb.hunger) end
        if fb.thirst then pet.add_stat("thirst", fb.thirst) end
        if fb.mood then pet.add_stat("mood", fb.mood) end
        if fb.status then
            pet.set_status(fb.status)
            if fb.say then pet.say(fb.say) end
        elseif fb.say then
            pet.say(fb.say)
        end
        Autonomy.mark_rule_cooldown(rule)
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision(rule, "fallback instant" .. (detail and (" " .. detail) or ""), s)
        return true
    end,

    try_interaction_or_fallback = function(opt, rule, detail, s, hold_sec)
        if type(opt) ~= "table" then return false end
        if opt.interaction then
            local int = opt.interaction
            local cat, id = int.category, int.id
            local int_detail = (detail or "") .. " interaction=" .. cat .. "/" .. id
            if Autonomy.start_interaction(cat, id, rule, int_detail, s) then
                Autonomy.mark_rule_cooldown(rule)
                return true
            end
            -- fall back if interaction fails to start
            if opt.fallback then
                Autonomy.apply_fallback(opt.fallback, rule, detail, s, hold_sec)
                Autonomy.mark_rule_cooldown(rule)
                return true
            end
            return false
        elseif opt.fallback then
            Autonomy.apply_fallback(opt.fallback, rule, detail, s, hold_sec)
            Autonomy.mark_rule_cooldown(rule)
            return true
        end
        return false
    end
}

-- ========== Rule and option registries ==========

local RULES = {}
local OPTIONS = {}

function Autonomy.register_rule(rule)
    if type(rule) ~= "table" or type(rule.id) ~= "string" or type(rule.check) ~= "function" then
        pet.log(pet.t("log.autonomy.invalid_rule"))
        return
    end
    rule.priority = tonumber(rule.priority) or 0
    local pos = #RULES + 1
    for i = 1, #RULES do
        if rule.priority < RULES[i].priority then
            pos = i
            break
        end
    end
    table.insert(RULES, pos, rule)
    pet.log(pet.t("log.autonomy.rule_registered"):gsub("{0}", tostring(rule.id)):gsub("{1}", tostring(rule.priority)))
end

function Autonomy.register_option(flag, opt)
    if type(flag) ~= "string" or type(opt) ~= "table" then
        pet.log(pet.t("log.autonomy.invalid_option"))
        return
    end
    opt.order = tonumber(opt.order) or 0
    local list = OPTIONS[flag]
    if not list then
        list = {}
        OPTIONS[flag] = list
    end
    local pos = #list + 1
    for i = 1, #list do
        if opt.order < list[i].order then
            pos = i
            break
        end
    end
    table.insert(list, pos, opt)
end

function Autonomy.option_count(flag)
    local list = OPTIONS[flag]
    return list and #list or 0
end

-- ========== Event hooks ==========

pet.on("interaction_complete", function(id)
    if pet.get_num("_autonomy_pending") ~= 1 then return end
    pet.set_num("_autonomy_pending", 0)
    pet.set_flag("_autonomy_return_idle", true)
    pet.log("autonomy: interaction_complete id=" .. (id or "?") .. " -> return_idle")
end)

pet.on("startup", function()
    pet.set_num("_autonomy_last_any", now())
    pet.log("autonomy: startup global cooldown started, cd=" .. pet.get_config_num("autonomy_cooldown_sec"))
    pet.log(pet.t("log.autonomy.rules_registered"):gsub("{0}", tostring(#RULES)))
end)

-- ========== Generic rules ==========

Autonomy.register_rule({
    id = "P2_comfort",
    priority = 3,
    cooldown_sec = 180,
    check = function(s)
        if s.mood >= 30 then return false end
        if s.energy < 20 then return false end
        if not rule_cooldown_ok("comfort", 180) then return false end

        local opts = OPTIONS["comfort"] or {}
        local avail = {}
        local n = 0
        local favor = s.favorability or 0
        for i = 1, #opts do
            local it = opts[i]
            if (it.require_favorability or 0) <= favor then
                n = n + 1
                avail[n] = it
            end
        end

        local c = Autonomy.weighted_pick(avail, favor)
        if not c then return false end

        local ok = Autonomy.try_interaction_or_fallback(c, "P2_comfort",
            "weight=" .. (c.weight or 1), s, 90)
        return ok
    end
})

Autonomy.register_rule({
    id = "P5_work",
    priority = 4,
    cooldown_sec = WORK_COOLDOWN_SEC,
    check = function(s)
        if s.money > 50 then return false end
        if s.energy < 40 then return false end
        if (s.hunger or 0) < 30 or (s.thirst or 0) < 30 then return false end
        if s.mood < 30 then return false end
        if not rule_cooldown_ok("work", WORK_COOLDOWN_SEC) then return false end

        local opts = OPTIONS["work"] or {}
        for i = 1, #opts do
            local it = opts[i]
            if (it.require_favorability or 0) > (s.favorability or 0) then
                goto continue
            end
            if it.interaction then
                local int = it.interaction
                if Autonomy.start_interaction(int.category, int.id, "P5_work",
                        "interaction=" .. int.category .. "/" .. int.id, s) then
                    Autonomy.mark_rule_cooldown("work")
                    return true
                end
            end
            ::continue::
        end
        Autonomy.log_decision("P5_work", "skip (all work options failed)", s)
        return false
    end
})

Autonomy.register_rule({
    id = "P4_bored",
    priority = 5,
    cooldown_sec = 60,
    check = function(s)
        if s.mood < 40 or s.energy < 50 then return false end

        local current = pet.get_status() or ""
        if current ~= "action/standing" then
            pet.set_num("_standing_since", 0)
            return false
        end

        local standing_since = pet.get_num("_standing_since")
        if standing_since == 0 then
            pet.set_num("_standing_since", now())
            return false
        end
        if now() - standing_since < 120 then return false end
        if not rule_cooldown_ok("bored", 60) then return false end

        local opts = OPTIONS["bored"] or {}
        local avail = {}
        local n = 0
        local favor = s.favorability or 0
        for i = 1, #opts do
            local it = opts[i]
            if (it.require_favorability or 0) <= favor and
               (not it.require_item or pet.item_count(it.require_item) > 0) then
                n = n + 1
                avail[n] = it
            end
        end

        local act = Autonomy.random_pick(avail)
        if not act then
            pet.set_num("_standing_since", 0)
            return false
        end

        local ok = Autonomy.try_interaction_or_fallback(act, "P4_bored", "", s, 60)
        if ok then
            pet.set_num("_standing_since", 0)
            Autonomy.mark_rule_cooldown("bored")
        end
        return ok
    end
})

-- ========== Main loop ==========

local function autonomy_check()
    if Autonomy.decision_blocked() then return end
    if pet.is_interacting() then return end
    if not global_cooldown_ok() then return end

    local s = pet.get_stats()
    if type(s) ~= "table" then return end

    for i = 1, #RULES do
        local rule = RULES[i]
        local ok, _ = rule.check(s)
        if ok then
            return
        end
    end
end

pet.on("tick", function(dt)
    autonomy_check()
end)
