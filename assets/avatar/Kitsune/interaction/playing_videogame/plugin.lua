-- 用途：插件 - interaction/playing_videogame
-- Purpose: plugin - interaction/playing_videogame
-- 内容：交互注册、状态描述/偏移、bored 自治选项
-- Content: interaction registration, status description/offset, bored autonomy option
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/playing_videogame")
pet.register_expression_offset("interaction/playing_videogame", -104, 50)

local BORED_SAY = pet.t(".bored_say")

pet.register_interaction("fun", {
    id = "gaming", duration = 15,
    require_item = "gamepad",
    effects = { mood = 20, favorability = 5, energy = -10 },
    status = "interaction/playing_videogame",
    start_emotion = "joy",
    end_emotion = "happiness"
})

Autonomy.register_option("bored", {
    require_item = "gamepad",
    interaction = { category = "fun", id = "gaming" },
    fallback = { status = "interaction/playing_videogame", say = BORED_SAY }
})
