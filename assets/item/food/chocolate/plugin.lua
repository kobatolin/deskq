-- 用途：物品插件 - food/chocolate（巧克力）
-- 内容：25 金，food 类入仓库；投喂后体力 +10 心情 +20（甜食快乐）
-- 依赖：pet.register_shop_item

pet.register_shop_item({
    id = "chocolate", title = "巧克力", kind = "food", price = 25,
    effects = { energy = 10, mood = 20 },
    status = "interaction/eating",
    say = "巧克力是正义！……就是有点甜",
    emotion = "happiness"
})
