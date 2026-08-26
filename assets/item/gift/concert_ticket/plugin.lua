-- 用途：物品插件 - gift/concert_ticket（演唱会门票）
-- 内容：80 金，gift 类购买即生效：心情 +25 好感 +8，心情大幅提振
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.gift.concert_ticket.*）
-- Purpose: item plugin - gift/concert_ticket (concert ticket)
-- Content: 80 gold, gift type takes effect on purchase: mood +25 favorability +8, major mood boost
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.gift.concert_ticket.*)

pet.register_shop_item({
    id = "concert_ticket", kind = "gift", price = 80,
    effects = { mood = 25, favorability = 8 },
    status = "action/feelinghigh",
    emotion = "joy"
})
