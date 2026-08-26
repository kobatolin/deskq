-- 用途：物品插件 - tool/sketchbook（素描本）
-- 内容：50 金，tool 类入仓库；前置道具预留（画画类交互）
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.tool.sketchbook.*）
-- Purpose: item plugin - tool/sketchbook (sketchbook)
-- Content: 50 gold, tool type goes to inventory; reserved as a prerequisite item (drawing-type interactions)
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.tool.sketchbook.*)

pet.register_shop_item({
    id = "sketchbook", kind = "tool", price = 50,
    on_buy = function()
        pet.log("item/sketchbook: on_buy")
    end
})
