-- 用途：交互 - 娱乐/听音乐
-- 内容：10s 可打断（无惩罚）；心情 +10，体力 -5，听音乐放松
-- 依赖：pet.register_interaction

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
