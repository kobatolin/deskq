-- 用途：物品插件 - food/ramen（拉面）
-- 内容：25 金，food 类入仓库；投喂后体力 +25 心情 +5，顶饱型主食
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "ramen", title = "拉面", kind = "food", price = 25,
    desc = "热气腾腾的豚骨拉面，汤头浓郁，吸溜一口超满足",
    effects = { energy = 25, mood = 5 },
    status = "interaction/eating",
    say = "吸溜吸溜……汤都喝完了！",
    emotion = "happiness",
    on_buy = function()
        pet.log("item/ramen: on_buy")
    end,
    on_use = function()
        pet.log("item/ramen: on_use")
    end
})
