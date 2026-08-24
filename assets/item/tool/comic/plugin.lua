-- 用途：物品插件 - tool/comic（漫画书）
-- 内容：50 金，tool 类入仓库收藏（同 gamepad，暂无使用效果）
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材

pet.register_shop_item({
    id = "comic", title = "漫画书", kind = "tool", price = 50,
    desc = "最新一期的漫画，窝在被窝里看，快乐就是这么简单",
    say = "今晚可以窝在被窝里看漫画了",
    on_buy = function()
        pet.log("item/comic: on_buy")
    end
})
