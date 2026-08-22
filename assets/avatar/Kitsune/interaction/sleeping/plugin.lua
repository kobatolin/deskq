-- 用途：插件 - interaction/sleeping
-- 内容：交互注册、状态描述/偏移、P0_sleep 自治规则

pet.register_status_desc("interaction/sleeping", "睡觉")
pet.register_expression_offset("interaction/sleeping", -104, 50)

pet.register_interaction("休息", {
    id = "sleep", title = "睡觉", duration = 30,
    interruptible = true,
    interrupt_penalty = { mood = -10 },
    effects = { energy = 50, mood = 10 },
    status = "interaction/sleeping",

    start_say = {
        default = { "先睡一会儿……", "晚安……zzz" },
        know = { "今天也辛苦了，先睡吧", "眼皮好重……" },
        friend = { "抱紧尾巴睡觉~", "梦里也许有汝~" },
        love = { "一起睡好不好……", "枕着汝的膝盖睡……" }
    },
    start_emotion = "boredom",

    end_say = {
        default = { "撑不住了……先睡了", "晚安……", "好累，休息一下" },
        know = { "今天也辛苦了，先睡吧", "眼皮好重……" },
        friend = { "抱……抱枕……zzz", "梦里见啦~" },
        love = { "一起睡好不好……", "枕着尾巴睡最舒服了……zzz" }
    },
    end_emotion = "smile",

    interrupt_say = "睡到一半被叫醒，好难受……",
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

        if Autonomy.start_interaction("休息", "sleep", "P0_sleep", "interaction=休息/sleep", s) then
            Autonomy.mark_rule_cooldown("sleep")
            return true
        end

        -- 强制倒头睡
        if s.energy < 15 then
            Autonomy.hold_for(240)
            pet.set_status("interaction/sleeping")
            pet.add_stat("energy", 20)
            pet.say("撑不住了……自己睡了……")
            Autonomy.mark_status_cooldown("interaction/sleeping")
        else
            Autonomy.hold_for(120)
            pet.set_status("interaction/study_napping")
            pet.add_stat("energy", 10)
            pet.say("自己趴一会儿……")
            Autonomy.mark_status_cooldown("interaction/study_napping")
        end
        Autonomy.mark_rule_cooldown("sleep")
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision("P0_sleep", "fallback instant", s)
        return true
    end
})
