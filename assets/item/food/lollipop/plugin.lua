-- 用途：物品插件 - food/lollipop（棒棒糖）
-- 内容：5 金，food 类入仓库；投喂后心情 +5，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.food.lollipop.*）
-- Purpose: item plugin - food/lollipop (lollipop)
-- Content: 5 gold, food type goes to inventory; on feed mood +5, plays eating animation, pops mood icon
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.food.lollipop.*)

pet.register_shop_item({
    id = "lollipop", kind = "food", price = 5,
    effects = { mood = 5 },
    status = "interaction/eating",
    emotion = "happiness"
})
