-- 用途：物品插件 - gift/plushie（毛绒玩偶）
-- 内容：60 金，gift 类购买即生效：心情 +10 好感 +15，触发情绪高涨动画
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.gift.plushie.*）
-- Purpose: item plugin - gift/plushie (plushie)
-- Content: 60 gold, gift type takes effect on purchase: mood +10 favorability +15, triggers feeling-high animation
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.gift.plushie.*)

pet.register_shop_item({
    id = "plushie", kind = "gift", price = 60,
    effects = { mood = 10, favorability = 15 },
    status = "action/feelinghigh",
    emotion = "love"
})
