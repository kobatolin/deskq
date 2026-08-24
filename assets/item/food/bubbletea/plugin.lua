-- 用途：物品插件 - food/bubbletea（奶茶）
-- 内容：15 金，food 类入仓库；投喂后体力 +10、心情 +10，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材

pet.register_shop_item({
    id = "bubbletea", title = "奶茶", kind = "food", price = 15,
    desc = "咕嘟咕嘟的珍珠奶茶，Q 弹有嚼劲，甜到心尖尖上",
    effects = { energy = 10, mood = 10 },
    status = "interaction/eating",
    say = "咕嘟咕嘟……珍珠好 Q 弹",
    emotion = "happiness"
})
