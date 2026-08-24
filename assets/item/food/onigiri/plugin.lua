-- 用途：物品插件 - food/onigiri（饭团）
-- 内容：10 金，food 类入仓库；投喂后体力 +15，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 占位素材（可选）

pet.register_shop_item({
    id = "onigiri", title = "饭团", kind = "food", price = 10,
    desc = "海苔裹着热腾腾的米饭，捏成三角的小幸福，咬一口元气满满",
    effects = { energy = 15 },
    status = "interaction/eating",
    say = "啊呜啊呜……饭团真好吃",
    emotion = "happiness",
    on_buy = function()
        pet.log("item/onigiri: on_buy")
    end,
    on_use = function()
        pet.log("item/onigiri: on_use")
    end
})
