-- 用途：物品插件 - tool/novel（小说）
-- 内容：60 金，tool 类入仓库；可作为读书类交互/动作的前置道具
-- 依赖：pet.register_shop_item；icon.png 暂为红色占位素材

pet.register_shop_item({
    id = "novel", title = "小说", kind = "tool", price = 60,
    desc = "追了很久的长篇小说，新的一卷，今晚熬夜也要看完",
    say = "这本书咱追了好久了",
    on_buy = function()
        pet.log("item/novel: on_buy")
    end
})
