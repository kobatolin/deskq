-- 用途：交互 - 休息/睡觉
-- 内容：30s 可打断（惩罚心情 -10）；体力 +50 心情 +10，睡觉
-- 依赖：pet.register_interaction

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
