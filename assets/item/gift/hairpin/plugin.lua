-- 用途：物品插件 - gift/hairpin（星星发卡）
-- 内容：45 金，gift 类购买即生效：心情 +8 好感 +12
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "hairpin", title = "星星发卡", kind = "gift", price = 45,
    desc = "闪闪发亮的星星发卡，别在发间，走路都会发光",
    effects = { mood = 8, favorability = 12 },
    status = "action/feelinghigh",
    say = "帮我戴上？……好看吗？",
    emotion = "happiness"
})
