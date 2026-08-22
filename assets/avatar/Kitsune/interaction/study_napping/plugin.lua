-- 用途：插件 - interaction/study_napping
-- 内容：交互注册、状态描述/偏移、P3_nap 自治规则、bored 选项

pet.register_status_desc("interaction/study_napping", "学习打盹")
pet.register_expression_offset("interaction/study_napping", -104, 50)

pet.register_interaction("休息", {
    id = "nap", title = "打盹", duration = 15,
    interruptible = true,
    interrupt_penalty = { mood = -5 },
    effects = { energy = 20 },
    status = "interaction/study_napping",

    start_say = {
        default = { "趴一会儿……", "小憩一下" },
        know = { "脑袋好重，先趴一下" },
        friend = { "偷偷懒~", "书看不下去了……" },
        love = { "汝在的话就不困了……才怪", "被汝盯着没法偷懒……" }
    },
    start_emotion = "boredom",

    end_say = {
        default = { "学累了，打个盹", "假装在学习" },
        know = { "知识它不进脑子……", "书看着看着就困了" },
        friend = { "这题我会……zzz", "学习五分钟，睡觉两小时" },
        love = { "汝教我的话……可能学得进去", "被汝盯着没法偷懒……" }
    },
    end_emotion = "smile",

    interrupt_say = "唔……被吵醒了，有点困",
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

        if Autonomy.start_interaction("休息", "nap", "P3_nap", "interaction=休息/nap", s) then
            Autonomy.mark_rule_cooldown("sleep")
            return true
        end

        Autonomy.hold_for(120)
        pet.set_status("interaction/study_napping")
        pet.add_stat("energy", 10)
        pet.say("自己趴一会儿……")
        Autonomy.mark_rule_cooldown("sleep")
        Autonomy.mark_status_cooldown("interaction/study_napping")
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision("P3_nap", "fallback instant", s)
        return true
    end
})

Autonomy.register_option("bored", {
    interaction = { category = "休息", id = "nap" },
    fallback = { status = "interaction/study_napping", say = "自己趴一会儿……" }
})
