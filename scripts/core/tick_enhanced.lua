-- Purpose: enhanced tick decay logic
-- Content: replaces Stats.Tick's simple linear decay; introduces non-linear decay, time-of-day decay multipliers, current activity effects, and natural favorability growth
-- Depends: pet.on / pet.add_stat / pet.get_stats / pet.get_status / pet.get_flag / pet.set_flag / pet.get_num / pet.time_now
-- Note: C# Stats.Tick now only fires the tick event; decay is fully taken over by this script

local TICK_INTERVAL_SEC = 30
local BATHED_DURATION_SEC = 1800

local function decay_rate(value)
    if value >= 80 then return 1.2 end
    if value >= 50 then return 1.0 end
    if value >= 30 then return 0.7 end
    return 0.4
end

local function now_hour()
    return pet.time_hour()
end

local function time_multiplier(stat_name)
    local h = now_hour()
    if stat_name == "energy" then
        if h >= 0 and h < 6 then return 1.5 end
        if h >= 14 and h < 17 then return 0.8 end
    end
    if stat_name == "mood" then
        if h >= 13 and h < 16 then return 1.3 end
        if h >= 20 and h < 24 then return 0.8 end
    end
    return 1.0
end

local function activity_effect(current_status)
    current_status = current_status or ""
    local e_eff, m_eff, h_eff, t_eff = 0, 0, 0, 0

    if string.find(current_status, "working", 1, true)
        or string.find(current_status, "study", 1, true)
        or string.find(current_status, "coding", 1, true) then
        e_eff = e_eff - 0.5
        m_eff = m_eff - 0.3
        -- Physical work also burns food and water slowly
        h_eff = h_eff - 0.2
        t_eff = t_eff - 0.3
    end

    if string.find(current_status, "sleep", 1, true)
        or string.find(current_status, "nap", 1, true) then
        e_eff = e_eff + 0.8
    end

    if string.find(current_status, "game", 1, true)
        or string.find(current_status, "play", 1, true) then
        m_eff = m_eff + 0.5
        e_eff = e_eff - 0.4
    end

    return e_eff, m_eff, h_eff, t_eff
end

local function favorability_bonus(favorability)
    if favorability >= 60 then return 0.3 end
    if favorability >= 30 then return 0.15 end
    return 0
end

local function enhanced_tick()
    local s = pet.get_stats()
    if type(s) ~= "table" then return end

    local current_status = pet.get_status() or ""

    -- Expiry check for the post-bath refreshed effect
    if pet.get_flag("just_bathed") then
        local bathed_at = pet.get_num("_bathed_at")
        if pet.time_now() - bathed_at > BATHED_DURATION_SEC then
            pet.set_flag("just_bathed", false)
        end
    end

    -- Base decay: thirst dries fastest, hunger slower than energy
    local base_energy = 1.0 * decay_rate(s.energy or 50) * time_multiplier("energy")
    local base_hunger = 0.8 * decay_rate(s.hunger or 50)
    local base_thirst = 1.2 * decay_rate(s.thirst or 50)
    local base_mood = 1.0 * decay_rate(s.mood or 50) * time_multiplier("mood")
    local act_e, act_m, act_h, act_t = activity_effect(current_status)

    pet.add_stat("energy", -base_energy + act_e)
    pet.add_stat("hunger", -base_hunger + act_h)
    pet.add_stat("thirst", -base_thirst + act_t)
    pet.add_stat("mood", -base_mood + act_m - favorability_bonus(s.favorability or 0))

    -- Favorability grows naturally only when the pet is rested, fed and hydrated
    if (s.mood or 0) >= 60 and (s.energy or 0) >= 50
        and (s.hunger or 0) >= 40 and (s.thirst or 0) >= 40 then
        pet.add_stat("favorability", 1.0 / 60.0)
    end
end

pet.on("tick", function(dt)
    enhanced_tick()
end)

pet.on("startup", function()
    enhanced_tick()
end)
