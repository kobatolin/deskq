-- 用途：交互 - 娱乐/玩游戏
-- 内容：15s 不可打断；需道具「游戏手柄」；心情 +20 好感 +5，体力 -10，探头专注
-- 依赖：pet.register_interaction；前置道具见 shop/gamepad.lua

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
