-- 用途：自主决策用吃东西交互
-- 内容：P1 饿了偷吃时，take_item 后启动此读条，让吃饭也有进度和可打断体验
-- 依赖：pet.register_interaction

pet.register_interaction("自主", {
    id = "eat",
    title = "吃东西",
    duration = 12,
    interruptible = true,
    status = "interaction/eating",
    effects = { energy = 15, mood = 10 },
    interrupt_penalty = { energy = -3, mood = -5 },

    start_say = {
        default = { "吃饭饭~", "啊呜啊呜~" },
        know = { "正好饿了", "这顿不错~" },
        friend = { "不给汝吃~", "好吃到摇尾巴~" },
        love = { "啊——张嘴~骗汝的", "汝喂的才最好吃" }
    },
    start_emotion = "happiness",

    end_say = {
        default = { "好吃的！", "补充能量~" },
        know = { "这顿不错~", "肚子终于不叫了" },
        friend = { "分汝一口？……不", "好吃到摇尾巴~" },
        love = { "啊——张嘴~……骗汝的", "汝喂的才最好吃" }
    },
    end_emotion = "happiness",

    interrupt_say = "饭被打翻了……",
    interrupt_emotion = "annoyance"
})
