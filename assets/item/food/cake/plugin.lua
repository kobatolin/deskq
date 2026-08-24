-- 用途：物品插件 - food/cake（草莓蛋糕）
-- 内容：30 金，food 类入仓库；投喂后体力 +30 心情 +10，播放吃东西动画，置 ate_cake flag
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "cake", title = "草莓蛋糕", kind = "food", price = 30,
    desc = "奶油上躺着一颗红草莓，松软香甜，是幸福的形状",
    effects = { energy = 30, mood = 10 },
    status = "interaction/eating",
    flag = "ate_cake",
    say = "蛋糕！幸福感满满",
    emotion = "happiness"
})
