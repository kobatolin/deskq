-- 用途：物品插件 - food/mango（芒果）
-- 内容：15 金，food 类入仓库；投喂后体力 +12 心情 +8，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "mango", title = "芒果", kind = "food", price = 15,
    desc = "金黄饱满的芒果，果肉软糯多汁，热带阳光的味道",
    effects = { energy = 12, mood = 8 },
    status = "interaction/eating",
    say = "芒果！甜甜的，咱最喜欢了~",
    emotion = "happiness",
    on_buy = function()
        pet.log("item/mango: on_buy")
    end,
    on_use = function()
        pet.log("item/mango: on_use")
    end
})
