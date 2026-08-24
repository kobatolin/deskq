-- 用途：物品插件 - food/coffee（咖啡）
-- 内容：12 金，food 类入仓库；投喂后体力 +8 心情 +3，提神小饮
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "coffee", title = "咖啡", kind = "food", price = 12,
    desc = "现磨的醇香咖啡，苦尽甘来，一杯下肚精神抖擞",
    effects = { energy = 8, mood = 3 },
    status = "interaction/eating",
    say = "唔，有点苦……但是精神了！",
    emotion = "smile",
    on_buy = function()
        pet.log("item/coffee: on_buy")
    end,
    on_use = function()
        pet.log("item/coffee: on_use")
    end
})
