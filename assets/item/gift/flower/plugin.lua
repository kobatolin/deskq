-- 用途：物品插件 - gift/flower（一束花）
-- 内容：20 金，gift 类购买即生效：心情 +5 好感 +10，触发情绪高涨动画与心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.gift.flower.*）
-- Purpose: item plugin - gift/flower (a bunch of flowers)
-- Content: 20 gold, gift type takes effect on purchase: mood +5 favorability +10, triggers feeling-high animation and mood icon
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.gift.flower.*)

pet.register_shop_item({
    id = "flower", kind = "gift", price = 20,
    effects = { mood = 5, favorability = 10 },
    status = "action/feelinghigh",
    emotion = "love"
})
