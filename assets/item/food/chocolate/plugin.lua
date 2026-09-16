-- 用途：物品插件 - food/chocolate（巧克力）
-- 内容：25 金，food 类入仓库；投喂后饱食 +10 心情 +20（甜食快乐）
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.chocolate.*）
-- Purpose: item plugin - food/chocolate (chocolate)
-- Content: 25 gold, food type goes to inventory; on feed hunger +10 mood +20 (sweet treat happiness)
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.chocolate.*)

pet.register_shop_item({
    id = "chocolate", kind = "food", price = 25,
    effects = { hunger = 10, mood = 20 },
    status = "interaction/eating",
    emotion = "happiness"
})
