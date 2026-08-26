-- 用途：物品插件 - food/cake（草莓蛋糕）
-- 内容：30 金，food 类入仓库；投喂后体力 +30 心情 +10，播放吃东西动画，置 ate_cake flag
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.cake.*）
-- Purpose: item plugin - food/cake (strawberry cake)
-- Content: 30 gold, food type goes to inventory; on feed energy +30 mood +10, plays eating animation, sets ate_cake flag
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.cake.*)

pet.register_shop_item({
    id = "cake", kind = "food", price = 30,
    effects = { energy = 30, mood = 10 },
    status = "interaction/eating",
    flag = "ate_cake",
    emotion = "happiness"
})
