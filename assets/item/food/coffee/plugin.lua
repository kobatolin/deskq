-- 用途：物品插件 - food/coffee（咖啡）
-- 内容：12 金，food 类入仓库；投喂后水分 +8 心情 +3，提神小饮
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.coffee.*）
-- Purpose: item plugin - food/coffee (coffee)
-- Content: 12 gold, food type goes to inventory; on feed thirst +8 mood +3, a refreshing pick-me-up drink
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.coffee.*)

pet.register_shop_item({
    id = "coffee", kind = "food", price = 12,
    effects = { thirst = 8, mood = 3 },
    status = "interaction/eating",
    emotion = "smile",
    on_buy = function()
        pet.log("item/coffee: on_buy")
    end,
    on_use = function()
        pet.log("item/coffee: on_use")
    end
})
