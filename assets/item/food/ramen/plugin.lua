-- 用途：物品插件 - food/ramen（拉面）
-- 内容：25 金，food 类入仓库；投喂后饱食 +25 心情 +5，顶饱型主食
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.ramen.*）
-- Purpose: item plugin - food/ramen (ramen)
-- Content: 25 gold, food type goes to inventory; on feed hunger +25 mood +5, filling staple food
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.ramen.*)

pet.register_shop_item({
    id = "ramen", kind = "food", price = 25,
    effects = { hunger = 25, mood = 5 },
    status = "interaction/eating",
    emotion = "happiness",
    on_buy = function()
        pet.log("item/ramen: on_buy")
    end,
    on_use = function()
        pet.log("item/ramen: on_use")
    end
})
