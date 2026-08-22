-- 用途：交互 - 休息/打盹
-- 内容：15s 可打断（惩罚心情 -5）；体力 +20，坐着打盹
-- 依赖：pet.register_interaction

pet.register_interaction("休息", {
    id = "nap", title = "打盹", duration = 15,
    interruptible = true,
    interrupt_penalty = { mood = -5 },
    interrupt_say = "唔……被吵醒了，有点困",
    effects = { energy = 20 },
    status = "action/study_napping",
    say = "眯了一会儿，精神多了"
})
