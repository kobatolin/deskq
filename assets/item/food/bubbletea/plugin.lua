-- 用途：物品插件 - food/bubbletea（奶茶）
-- 内容：15 金，food 类入仓库；投喂后体力 +10、心情 +10，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.bubbletea.*）
-- Purpose: item plugin - food/bubbletea (bubble tea)
-- Content: 15 gold, food type goes to inventory; on feed energy +10, mood +10, plays eating animation, pops mood icon
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.bubbletea.*)

pet.register_shop_item({
    id = "bubbletea", kind = "food", price = 15,
    effects = { energy = 10, mood = 10 },
    status = "interaction/eating",
    emotion = "happiness"
})
