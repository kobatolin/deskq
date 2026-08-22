-- 用途：交互 - 娱乐/玩游戏
-- 内容：15s 不可打断；需道具「游戏手柄」；心情 +20 好感 +5，体力 -10，探头专注
-- 依赖：pet.register_interaction；前置道具见 shop/gamepad.lua

pet.register_interaction("娱乐", {
    id = "gaming", title = "玩游戏", duration = 15,
    require_item = "gamepad",
    effects = { mood = 20, favorability = 5, energy = -10 },
    status = "action/playing_videogame",
    say = "这局打得真过瘾！"
})
