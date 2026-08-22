-- 用途：交互 - 打工/写代码
-- 内容：20s 不可打断；需 Lv.2；金钱 +30 经验 +15，体力 -20 心情 -10，坐着搬砖
-- 依赖：pet.register_interaction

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
