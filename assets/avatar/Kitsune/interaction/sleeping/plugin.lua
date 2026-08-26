-- 用途：插件 - interaction/sleeping
-- Purpose: plugin - interaction/sleeping
-- 内容：交互注册、状态描述/偏移、P0_sleep 自治规则
-- Content: interaction registration, status description/offset, P0_sleep autonomy rule
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/sleeping")
pet.register_expression_offset("interaction/sleeping", -104, 50)

local FORCE_SLEEP_SAY = pet.t(".force_sleep_say")
local NAP_SAY = pet.t(".nap_say")

pet.register_interaction("rest", {
    id = "sleep", duration = 30,
    interruptible = true,
    interrupt_penalty = { mood = -10 },
    effects = { energy = 50, mood = 10 },
    status = "interaction/sleeping",
    start_emotion = "boredom",
    end_emotion = "smile",
    interrupt_emotion = "annoyance"
})

Autonomy.register_rule({
    id = "P0_sleep",
    priority = 0,
    cooldown_sec = 300,
    check = function(s)
        if s.energy >= 35 then return false end
        local slot = time_slot()
        if s.energy >= 15 and slot ~= "night" and slot ~= "evening" then return false end
        if not Autonomy.rule_cooldown_ok("sleep", 300) then return false end

        if Autonomy.start_interaction("rest", "sleep", "P0_sleep", "interaction=rest/sleep", s) then
            Autonomy.mark_rule_cooldown("sleep")
            return true
        end

        -- 强制倒头睡
        -- Forced to fall asleep on the spot
        if s.energy < 15 then
            Autonomy.hold_for(240)
            pet.set_status("interaction/sleeping")
            pet.add_stat("energy", 20)
            pet.say(FORCE_SLEEP_SAY)
            Autonomy.mark_status_cooldown("interaction/sleeping")
        else
            Autonomy.hold_for(120)
            pet.set_status("interaction/study_napping")
            pet.add_stat("energy", 10)
            pet.say(NAP_SAY)
            Autonomy.mark_status_cooldown("interaction/study_napping")
        end
        Autonomy.mark_rule_cooldown("sleep")
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision("P0_sleep", "fallback instant", s)
        return true
    end
})
