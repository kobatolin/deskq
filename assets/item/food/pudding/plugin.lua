-- 用途：物品插件 - food/pudding（布丁）
-- 内容：18 金，food 类入仓库；投喂后体力 +8 心情 +18，甜点主攻心情
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "pudding", title = "布丁", kind = "food", price = 18,
    desc = "Duang Duang 的焦糖布丁，滑嫩 Q 弹，一口就融化",
    effects = { energy = 8, mood = 18 },
    status = "interaction/eating",
    say = "Duang~duang~的，是幸福的味道！",
    emotion = "love",
    on_buy = function()
        pet.log("item/pudding: on_buy")
    end,
    on_use = function()
        pet.log("item/pudding: on_use")
    end
})
