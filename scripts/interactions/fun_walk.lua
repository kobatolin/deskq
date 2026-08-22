-- 用途：交互 - 娱乐/散步
-- 内容：10s 不可打断；心情 +10 好感 +3，体力 -5
-- 依赖：pet.register_interaction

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
