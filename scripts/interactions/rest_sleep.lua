-- 用途：交互 - 休息/睡觉
-- 内容：30s 可打断（惩罚心情 -10）；体力 +50 心情 +10，坐着睡觉
-- 依赖：pet.register_interaction

pet.register_interaction("休息", {
    id = "sleep", title = "睡觉", duration = 30,
    interruptible = true,
    interrupt_penalty = { mood = -10 },
    interrupt_say = "睡到一半被叫醒，好难受……",
    effects = { energy = 50, mood = 10 },
    status = "action/sleeping",
    say = "睡了个好觉！"
})
