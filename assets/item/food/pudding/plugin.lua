-- 用途：物品插件 - food/pudding（布丁）
-- 内容：18 金，food 类入仓库；投喂后体力 +8 心情 +18，甜点主攻心情
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.pudding.*）
-- Purpose: item plugin - food/pudding (pudding)
-- Content: 18 gold, food type goes to inventory; on feed energy +8 mood +18, dessert focused on mood
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.pudding.*)

pet.register_shop_item({
    id = "pudding", kind = "food", price = 18,
    effects = { energy = 8, mood = 18 },
    status = "interaction/eating",
    emotion = "love",
    on_buy = function()
        pet.log("item/pudding: on_buy")
    end,
    on_use = function()
        pet.log("item/pudding: on_use")
    end
})
