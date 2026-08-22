-- 用途：插件 - interaction/coding
-- 内容：交互注册、状态描述/偏移、work 自治选项（order=1，优先尝试）

pet.register_status_desc("interaction/coding", "写代码")
pet.register_expression_offset("interaction/coding", -104, 50)

pet.register_interaction("打工", {
    id = "coding", title = "写代码", duration = 20,
    require_level = 2,
    effects = { money = 30, exp = 15, energy = -20, mood = -10 },
    status = "interaction/coding",

    start_say = {
        default = { "开始搬砖……", "写代码去" },
        know = { "这功能有点复杂", "DEBUG 到眼花" },
        friend = { "汝监督我效率更高", "来一起 review 啊~" },
        love = { "写个 bug 都是想汝的形状", "为了汝的效率加班也甜" }
    },
    start_emotion = "stare",

    end_say = {
        default = { "代码写完了", "又进步了一点" },
        know = { "这功能终于跑通了", "DEBUG 到眼花" },
        friend = { "汝看得懂我写的吗？", "来一起 review 啊~" },
        love = { "写个 bug 都是爱汝的形状", "为了汝的效率加班也甜" }
    },
    end_emotion = "smile"
})

Autonomy.register_option("work", {
    order = 1,
    interaction = { category = "打工", id = "coding" }
})
