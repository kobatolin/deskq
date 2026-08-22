-- 用途：交互 - 娱乐/听音乐
-- 内容：10s 可打断（无惩罚）；心情 +10，体力 -5，泡脚放松
-- 依赖：pet.register_interaction

pet.register_interaction("娱乐", {
    id = "music", title = "听音乐", duration = 10,
    interruptible = true,
    effects = { mood = 10, energy = -5 },
    status = "action/listeningmusic",
    say = "这首歌真好听"
})
