-- 用途：交互 - 娱乐/散步
-- 内容：10s 不可打断；心情 +10 好感 +3，体力 -5
-- 依赖：pet.register_interaction

pet.register_interaction("娱乐", {
    id = "walk", title = "散步", duration = 10,
    effects = { mood = 10, favorability = 3, energy = -5 },
    status = "action/peeking",
    say = "外面的风好舒服~"
})
