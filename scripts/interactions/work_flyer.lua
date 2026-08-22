-- 用途：交互 - 打工/发传单
-- 内容：10s 不可打断；金钱 +10 经验 +5，体力 -10 心情 -5，站立派单
-- 依赖：pet.register_interaction

pet.register_interaction("打工", {
    id = "flyer", title = "发传单", duration = 10,
    effects = { money = 10, exp = 5, energy = -10, mood = -5 },
    status = "interaction/working_leafets",

    start_say = {
        default = { "去发传单了……", "赚点外快" },
        know = { "站一会儿就有钱", "风吹得耳朵凉" },
        friend = { "给汝买奶茶的钱~", "赚点外快~" },
        love = { "为了汝，站多久都行", "赚钱给汝买好吃的" }
    },
    start_emotion = "boredom",

    end_say = {
        default = { "传单发完啦", "站了好久腿酸" },
        know = { "今天收入还行", "风吹得耳朵凉" },
        friend = { "给汝也买杯奶茶？", "赚点外快~" },
        love = { "赚钱给汝买好吃的", "虽然累但想到汝就不累了" }
    },
    end_emotion = "smile"
})
