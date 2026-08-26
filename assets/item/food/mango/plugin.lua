-- 用途：物品插件 - food/mango（芒果）
-- 内容：15 金，food 类入仓库；投喂后体力 +12 心情 +8，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.mango.*）
-- Purpose: item plugin - food/mango (mango)
-- Content: 15 gold, food type goes to inventory; on feed energy +12 mood +8, plays eating animation, pops mood icon
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.mango.*)

pet.register_shop_item({
    id = "mango", kind = "food", price = 15,
    effects = { energy = 12, mood = 8 },
    status = "interaction/eating",
    emotion = "happiness",
    on_buy = function()
        pet.log("item/mango: on_buy")
    end,
    on_use = function()
        pet.log("item/mango: on_use")
    end
})
