-- Purpose: pet core state machine v3 (pluggable framework)
-- Content: provides global APIs such as register_action_candidate / time_slot; get_status iterates the state candidates registered by plugins
-- Depends: pet.* API; uses raw API calls only, avoiding the MoonSharp issue where pcall resolves to nil inside functions

-- ========== Utility functions ==========

function time_slot(h)
    h = h or pet.time_hour()
    if h >= 5 and h < 11 then return "morning" end
    if h >= 11 and h < 17 then return "afternoon" end
    if h >= 17 and h < 22 then return "evening" end
    return "night"
end

-- Cooldown check: if this state was last switched to within N seconds, apply a heavy score penalty
local function cooldown_penalty(status, seconds)
    seconds = seconds or 60
    local last = pet.get_num("_last_" .. status)
    if last then
        local now = pet.time_now()
        if now - last < seconds then
            return -500
        end
    end
    return 0
end

-- Say selection: layered by favorability tier > default, using numeric for loops (avoiding MoonSharp ipairs/pairs issues)
local TIER_ORDER = { "default", "know", "friend", "love" }
local function pick_say(pool, favorability)
    favorability = favorability or 0
    local tier = "default"
    if favorability >= 70 then tier = "love"
    elseif favorability >= 40 then tier = "friend"
    elseif favorability >= 15 then tier = "know"
    end

    local candidates = {}
    local n = 0
    local function append(list)
        if not list then return end
        for j = 1, #list do
            n = n + 1
            candidates[n] = list[j]
        end
    end

    append(pool[tier])
    for i = 1, #TIER_ORDER do
        local t = TIER_ORDER[i]
        if t ~= tier then append(pool[t]) end
    end

    if n == 0 then return nil end
    return candidates[math.random(n)]
end

-- ========== Candidate registry ==========

local CANDIDATES = {}

function register_action_candidate(def)
    if type(def) ~= "table" then
        pet.log(pet.t("log.state.invalid_candidate"))
        return
    end
    if type(def.status) ~= "string" then
        pet.log(pet.t("log.state.missing_status"))
        return
    end
    if type(def.score) ~= "function" then
        pet.log(pet.t("log.state.missing_score"):gsub("{0}", tostring(def.status)))
        return
    end
    CANDIDATES[#CANDIDATES + 1] = def
end

-- ========== Main function ==========

function get_status(stats, flags, current, opts)
    -- Custom FSM takeover: candidate framework sleeps, state is driven by the Fsm framework via pet.set_status
    if pet.get_flag("_fsm_active") then
        return { status = current ~= "" and current or "action/standing" }
    end

    -- Autonomy hold lock: after autonomy acts, lock for a period to prevent StateMachine from immediately overriding
    local hold_until = pet.get_num("_autonomy_hold_until")
    if type(hold_until) == "number" and pet.time_now() < hold_until then
        return { status = current ~= "" and current or "action/standing" }
    end

    -- Force back to idle after an autonomous interaction completes (runs only once)
    if pet.get_flag("_autonomy_return_idle") then
        pet.set_flag("_autonomy_return_idle", false)
        return { status = "action/standing" }
    end

    local sticky = 12
    local jitter = 8
    if type(opts) == "table" then
        if type(opts.sticky) == "number" then sticky = opts.sticky end
        if type(opts.jitter) == "number" then jitter = opts.jitter end
    end

    current = current or ""

    local best = nil
    local bestScore = -math.huge

    for i = 1, #CANDIDATES do
        local c = CANDIDATES[i]
        local sc = c.score(stats, flags)

        if c.status == current then
            sc = sc + sticky
        end

        if c.status ~= current and c.cooldown_sec then
            sc = sc + cooldown_penalty(c.status, c.cooldown_sec)
        end

        sc = sc + math.random() * jitter

        if sc > bestScore then
            bestScore = sc
            best = c
        end
    end

    local result = { status = best and best.status or "action/standing" }
    if best and best.mood then
        result.mood = best.mood
    end
    if best and best.say then
        result.say = pick_say(best.say, stats.favorability)
    end
    return result
end

-- ========== Event hooks ==========

pet.on("startup", function()
    pet.log(pet.t("log.state.registered"):gsub("{0}", tostring(#CANDIDATES)))

    local slot = time_slot()
    local pool = pet.t_list("state.greeting." .. slot) or pet.t_list("state.greeting.morning")
    pet.say(pool[math.random(#pool)])
end)

pet.on("status_changed", function(status)
    pet.set_num("_last_" .. status, pet.time_now())
end)
