-- 用途：商店商品 - 饭团
-- 内容：10 金，food 类，入仓库；投喂后体力 +15，播放吃东西动画
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "onigiri", title = "饭团", kind = "food", price = 10,
    effects = { energy = 15 },
    status = "interaction/eating",
    say = "啊呜啊呜……饭团真好吃"
})
