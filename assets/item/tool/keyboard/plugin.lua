-- 用途：物品插件 - tool/keyboard（键盘）
-- 内容：150 金，tool 类入仓库收藏（同 gamepad，暂无使用效果）
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材

pet.register_shop_item({
    id = "keyboard", title = "键盘", kind = "tool", price = 150,
    desc = "哒哒作响的机械键盘，敲起来节奏感十足，码字都带风",
    say = "哒哒哒，新键盘敲起来真带劲",
    on_buy = function()
        pet.log("item/keyboard: on_buy")
    end
})
