-- 用途：物品插件 - tool/novel（小说）
-- 内容：60 金，tool 类入仓库；可作为读书类交互/动作的前置道具
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材
-- i18n：title/desc/say 走 lang/ 目录 bare key（item.tool.novel.*）
-- Purpose: item plugin - tool/novel (novel)
-- Content: 60 gold, tool type goes to inventory; can serve as a prerequisite item for reading-type interactions/actions
-- Depends: pet.register_shop_item; icon.png is the shop UI asset
-- i18n: title/desc/say use lang/ bare keys (item.tool.novel.*)

pet.register_shop_item({
    id = "novel", kind = "tool", price = 60,
    on_buy = function()
        pet.log("item/novel: on_buy")
    end
})
