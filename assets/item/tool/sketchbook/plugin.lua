-- 用途：物品插件 - tool/sketchbook（素描本）
-- 内容：50 金，tool 类入仓库；前置道具预留（画画类交互）
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "sketchbook", title = "素描本", kind = "tool", price = 50,
    desc = "空白的素描本，每一页都等着被填满，想画点什么好呢",
    say = "想画点什么……画汝怎么样？",
    on_buy = function()
        pet.log("item/sketchbook: on_buy")
    end
})
