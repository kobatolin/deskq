-- 用途：插件 - interaction/listeningmusic
-- Purpose: plugin - interaction/listeningmusic
-- 内容：交互注册、状态描述/偏移、comfort 与 bored 自治选项
-- Content: interaction registration, status description/offset, comfort and bored autonomy options
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/listeningmusic")
pet.register_expression_offset("interaction/listeningmusic", -104, 50)

local COMFORT_SAY = pet.t(".comfort_say")
local BORED_SAY = pet.t(".bored_say")

pet.register_interaction("fun", {
    id = "music", duration = 10,
    interruptible = true,
    effects = { mood = 10, energy = -5 },
    status = "interaction/listeningmusic",
    start_emotion = "smile",
    end_emotion = "happiness",
    interrupt_emotion = "annoyance"
})

Autonomy.register_option("comfort", {
    weight = 30,
    interaction = { category = "fun", id = "music" },
    fallback = { status = "interaction/listeningmusic", mood = 10, energy = 0, say = COMFORT_SAY }
})

Autonomy.register_option("bored", {
    interaction = { category = "fun", id = "music" },
    fallback = { status = "interaction/listeningmusic", say = BORED_SAY }
})
