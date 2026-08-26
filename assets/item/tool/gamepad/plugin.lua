-- 用途：物品插件 - tool/gamepad（游戏手柄）
-- 内容：100 金，tool 类入仓库；是交互「玩游戏」的前置道具
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.tool.gamepad.*）
-- Purpose: item plugin - tool/gamepad (gamepad)
-- Content: 100 gold, tool type goes to inventory; prerequisite item for the "play games" interaction
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.tool.gamepad.*)

pet.register_shop_item({
    id = "gamepad", kind = "tool", price = 100,
    on_buy = function()
        pet.log("item/gamepad: on_buy")
    end
})
