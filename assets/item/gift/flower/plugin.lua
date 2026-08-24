-- 用途：物品插件 - gift/flower（一束花）
-- 内容：20 金，gift 类购买即生效：心情 +5 好感 +10，触发情绪高涨动画与心情图标
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "flower", title = "一束花", kind = "gift", price = 20,
    desc = "带着晨露的鲜花，包成满满一束心意，送给最重要的人",
    effects = { mood = 5, favorability = 10 },
    status = "action/feelinghigh",
    say = "哇，是送给我的吗？好开心！",
    emotion = "love"
})
