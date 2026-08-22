-- 用途：交互 - 打工/写代码
-- 内容：20s 不可打断；需 Lv.2；金钱 +30 经验 +15，体力 -20 心情 -10，坐着搬砖
-- 依赖：pet.register_interaction

pet.register_interaction("打工", {
    id = "coding", title = "写代码", duration = 20,
    require_level = 2,
    effects = { money = 30, exp = 15, energy = -20, mood = -10 },
    status = "action/readingbook",
    say = "代码写完了，又进步了一点"
})
