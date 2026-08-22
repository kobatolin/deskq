-- 用途：插件 - interaction/walk
-- 内容：交互注册、状态描述/偏移、comfort 与 bored 自治选项

pet.register_status_desc("interaction/walk", "散步")
pet.register_expression_offset("interaction/walk", -104, 50)

pet.register_interaction("娱乐", {
    id = "walk", title = "散步", duration = 10,
    effects = { mood = 10, favorability = 3, energy = -5 },
    status = "interaction/walk",

    start_say = {
        default = { "出去透透气~", "看看窗外" },
        know = { "外面好像有动静" },
        friend = { "汝要一起散步吗？" },
        love = { "牵着汝的手出去……咦？", "发现汝偷看我~" }
    },
    start_emotion = "joy",

    end_say = {
        default = { "咦？那是什么？", "看看那边~" },
        know = { "那边有动静……", "什么东西在发光？" },
        friend = { "汝在看什么？让我也看看~", "好奇宝宝上线" },
        love = { "汝在看别的？……吃醋了", "发现汝偷看我~" }
    },
    end_emotion = "happiness"
})

Autonomy.register_option("comfort", {
    weight = 20,
    interaction = { category = "娱乐", id = "walk" },
    fallback = { status = "interaction/walk", mood = 8, energy = -1, say = "看看窗外转移心情……" }
})

Autonomy.register_option("bored", {
    interaction = { category = "娱乐", id = "walk" },
    fallback = { status = "interaction/walk", say = "咦？外面有什么？" }
})
