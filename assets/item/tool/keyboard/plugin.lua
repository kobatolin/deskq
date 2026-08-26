-- 用途：物品插件 - tool/keyboard（键盘）
-- 内容：150 金，tool 类入仓库收藏（同 gamepad，暂无使用效果）
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.tool.keyboard.*）
-- Purpose: item plugin - tool/keyboard (keyboard)
-- Content: 150 gold, tool type goes to inventory as a collectible (same as gamepad, no use effect for now)
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.tool.keyboard.*)

pet.register_shop_item({
    id = "keyboard", kind = "tool", price = 150,
    on_buy = function()
        pet.log("item/keyboard: on_buy")
    end
})
