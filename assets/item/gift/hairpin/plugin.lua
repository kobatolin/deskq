-- 用途：物品插件 - gift/hairpin（星星发卡）
-- 内容：45 金，gift 类购买即生效：心情 +8 好感 +12
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.gift.hairpin.*）
-- Purpose: item plugin - gift/hairpin (star hairpin)
-- Content: 45 gold, gift type takes effect on purchase: mood +8 favorability +12
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.gift.hairpin.*)

pet.register_shop_item({
    id = "hairpin", kind = "gift", price = 45,
    effects = { mood = 8, favorability = 12 },
    status = "action/feelinghigh",
    emotion = "happiness"
})
