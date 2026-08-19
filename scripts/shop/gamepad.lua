-- 用途：商店商品 - 游戏手柄
-- 内容：100 金，tool 类，入仓库；是交互「玩游戏」的前置道具
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "gamepad", title = "游戏手柄", kind = "tool", price = 100,
    say = "有了手柄就可以一起玩游戏了"
})
