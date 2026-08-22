-- 用途：自主决策用吃东西交互
-- 内容：P1 饿了偷吃时，take_item 后启动此读条，让吃饭也有进度和可打断体验
-- 依赖：pet.register_interaction

pet.register_interaction("自主", {
    id = "eat",
    title = "吃东西",
    duration = 12,
    interruptible = true,
    status = "action/eating",
    effects = { energy = 15, mood = 10 },
    interrupt_penalty = { energy = -3, mood = -5 },
    say = "啊呜啊呜……好吃~",
    interrupt_say = "饭被打翻了……"
})
