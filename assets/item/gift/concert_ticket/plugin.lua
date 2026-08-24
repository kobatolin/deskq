-- 用途：物品插件 - gift/concert_ticket（演唱会门票）
-- 内容：80 金，gift 类购买即生效：心情 +25 好感 +8，心情大幅提振
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "concert_ticket", title = "演唱会门票", kind = "gift", price = 80,
    desc = "偶像的演唱会门票，前排好位置，一起去尖叫吧",
    effects = { mood = 25, favorability = 8 },
    status = "action/feelinghigh",
    say = "哇！咱想看好久了！一起去！",
    emotion = "joy"
})
