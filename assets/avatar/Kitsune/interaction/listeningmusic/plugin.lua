-- 用途：插件 - interaction/listeningmusic
-- 内容：交互注册、状态描述/偏移、comfort 与 bored 自治选项

pet.register_status_desc("interaction/listeningmusic", "听音乐")
pet.register_expression_offset("interaction/listeningmusic", -104, 50)

pet.register_interaction("娱乐", {
    id = "music", title = "听音乐", duration = 10,
    interruptible = true,
    effects = { mood = 10, energy = -5 },
    status = "interaction/listeningmusic",

    start_say = {
        default = { "放首歌听~", "来点音乐" },
        know = { "这首旋律应该不错" },
        friend = { "汝也听听？" },
        love = { "这首歌像汝一样温柔", "汝的声音比歌好听" }
    },
    start_emotion = "smile",

    end_say = {
        default = { "听首歌~", "音乐时间" },
        know = { "这首旋律不错", "节奏感~" },
        friend = { "汝歌单借我~", "一起听？戴耳机~" },
        love = { "这首歌像汝……", "汝的声音比歌好听" }
    },
    end_emotion = "happiness",

    interrupt_say = "歌被打断了……",
    interrupt_emotion = "annoyance"
})

Autonomy.register_option("comfort", {
    weight = 30,
    interaction = { category = "娱乐", id = "music" },
    fallback = { status = "interaction/listeningmusic", mood = 10, energy = 0, say = "自己放了首歌听……" }
})

Autonomy.register_option("bored", {
    interaction = { category = "娱乐", id = "music" },
    fallback = { status = "interaction/listeningmusic", say = "听首歌~" }
})
