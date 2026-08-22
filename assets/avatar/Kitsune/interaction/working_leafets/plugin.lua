-- 用途：插件 - interaction/working_leafets
-- 内容：交互注册、状态描述/偏移、work 自治选项（order=2，coding 失败后尝试）

pet.register_status_desc("interaction/working_leafets", "发传单")
pet.register_expression_offset("interaction/working_leafets", -104, 50)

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

Autonomy.register_option("work", {
    order = 2,
    interaction = { category = "打工", id = "flyer" }
})
