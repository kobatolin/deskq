-- 用途：物品插件 - food/lollipop（棒棒糖）
-- 内容：5 金，food 类入仓库；投喂后心情 +5，播放吃东西动画，弹心情图标
-- 依赖：pet.register_shop_item；icon.png 为商店 UI 素材

pet.register_shop_item({
    id = "lollipop", title = "棒棒糖", kind = "food", price = 5,
    desc = "草莓味的棒棒糖，含在嘴里，烦恼都变甜了",
    effects = { mood = 5 },
    status = "interaction/eating",
    say = "甜甜的……是草莓味！",
    emotion = "happiness"
})
