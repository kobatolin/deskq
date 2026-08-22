-- 用途：交互 - 打工/发传单
-- 内容：10s 不可打断；金钱 +10 经验 +5，体力 -10 心情 -5，站立派单
-- 依赖：pet.register_interaction

pet.register_interaction("打工", {
    id = "flyer", title = "发传单", duration = 10,
    effects = { money = 10, exp = 5, energy = -10, mood = -5 },
    status = "action/working_leafets",
    say = "发完传单啦，赚了点零花钱"
})
