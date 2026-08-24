-- 用途：物品插件 - tool/gamepad（游戏手柄）
-- 内容：100 金，tool 类入仓库；是交互「玩游戏」的前置道具
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "gamepad", title = "游戏手柄", kind = "tool", price = 100,
    desc = "手感一流的游戏手柄，按键清脆，开黑上分的好伙伴",
    say = "有了手柄就可以一起玩游戏了",
    on_buy = function()
        pet.log("item/gamepad: on_buy")
    end
})
