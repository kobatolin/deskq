-- 用途：插件 - interaction/study_napping
-- Purpose: plugin - interaction/study_napping
-- 内容：交互注册、状态描述/偏移、P3_nap 自治规则、bored 选项
-- Content: interaction registration, status description/offset, P3_nap autonomy rule, bored option
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/study_napping")
pet.register_expression_offset("interaction/study_napping", -104, 50)

local NAP_SAY = pet.t(".nap_say")

pet.register_interaction("rest", {
    id = "nap", duration = 15,
    interruptible = true,
    interrupt_penalty = { mood = -5 },
    effects = { energy = 20 },
    status = "interaction/study_napping",
    start_emotion = "boredom",
    end_emotion = "smile",
    interrupt_emotion = "annoyance"
})

Autonomy.register_rule({
    id = "P3_nap",
    priority = 2,
    cooldown_sec = 300,
    check = function(s)
        local slot = time_slot()
        if s.energy >= 35 then return false end
        if s.energy < 15 then return false end
        if slot ~= "night" and slot ~= "evening" then return false end
        if not Autonomy.rule_cooldown_ok("sleep", 300) then return false end

        if Autonomy.start_interaction("rest", "nap", "P3_nap", "interaction=rest/nap", s) then
            Autonomy.mark_rule_cooldown("sleep")
            return true
        end

        Autonomy.hold_for(120)
        pet.set_status("interaction/study_napping")
        pet.add_stat("energy", 10)
        pet.say(NAP_SAY)
        Autonomy.mark_rule_cooldown("sleep")
        Autonomy.mark_status_cooldown("interaction/study_napping")
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision("P3_nap", "fallback instant", s)
        return true
    end
})

Autonomy.register_option("bored", {
    interaction = { category = "rest", id = "nap" },
    fallback = { status = "interaction/study_napping", say = NAP_SAY }
})
