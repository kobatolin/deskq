-- 用途：商店商品 - 草莓蛋糕
-- 内容：30 金，food 类，入仓库；投喂后体力 +30 心情 +10，并获得 flag ate_cake
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "cake", title = "草莓蛋糕", kind = "food", price = 30,
    effects = { energy = 30, mood = 10 },
    flag = "ate_cake",
    say = "蛋糕！幸福感满满"
})
