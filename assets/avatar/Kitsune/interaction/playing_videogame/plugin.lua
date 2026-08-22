-- 用途：插件 - interaction/playing_videogame
-- 内容：交互注册、状态描述/偏移、bored 自治选项

pet.register_status_desc("interaction/playing_videogame", "玩游戏")
pet.register_expression_offset("interaction/playing_videogame", -104, 50)

pet.register_interaction("娱乐", {
    id = "gaming", title = "玩游戏", duration = 15,
    require_item = "gamepad",
    effects = { mood = 20, favorability = 5, energy = -10 },
    status = "interaction/playing_videogame",

    start_say = {
        default = { "来一局！", "手柄就位" },
        know = { "这把我 carry", "操作拉满~" },
        friend = { "带汝飞~", "这局输了就睡觉" },
        love = { "双人模式~汝当2P", "输了的人亲赢家一口~" }
    },
    start_emotion = "joy",

    end_say = {
        default = { "来一局！", "这把稳了" },
        know = { "操作拉满~", "速通！", "Rage quit……才怪" },
        friend = { "带汝飞？手柄借我", "这局输了就睡觉" },
        love = { "双人模式~汝当2P", "输了的人亲赢家一口~" }
    },
    end_emotion = "happiness"
})

Autonomy.register_option("bored", {
    require_item = "gamepad",
    interaction = { category = "娱乐", id = "gaming" },
    fallback = { status = "interaction/playing_videogame", say = "来一局！" }
})
