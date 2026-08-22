-- 用途：交互 - 休息/打盹
-- 内容：15s 可打断（惩罚心情 -5）；体力 +20，坐着打盹
-- 依赖：pet.register_interaction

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
