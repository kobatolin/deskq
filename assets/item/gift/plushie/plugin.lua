-- 用途：物品插件 - gift/plushie（毛绒玩偶）
-- 内容：60 金，gift 类购买即生效：心情 +10 好感 +15，触发情绪高涨动画
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "plushie", title = "毛绒玩偶", kind = "gift", price = 60,
    desc = "软乎乎的毛绒玩偶，抱在怀里，今晚的梦里都是它",
    effects = { mood = 10, favorability = 15 },
    status = "action/feelinghigh",
    say = "软乎乎的……今晚抱着它睡觉！",
    emotion = "love"
})
