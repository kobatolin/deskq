-- 用途：插件 - interaction/walk
-- Purpose: plugin - interaction/walk
-- 内容：交互注册、状态描述/偏移、comfort 与 bored 自治选项
-- Content: interaction registration, status description/offset, comfort and bored autonomy options
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/walk")
pet.register_expression_offset("interaction/walk", -104, 50)

local COMFORT_SAY = pet.t(".comfort_say")
local BORED_SAY = pet.t(".bored_say")

pet.register_interaction("fun", {
    id = "walk", duration = 10,
    effects = { mood = 10, favorability = 3, energy = -5 },
    status = "interaction/walk",
    start_emotion = "joy",
    end_emotion = "happiness"
})

Autonomy.register_option("comfort", {
    weight = 20,
    interaction = { category = "fun", id = "walk" },
    fallback = { status = "interaction/walk", mood = 8, energy = -1, say = COMFORT_SAY }
})

Autonomy.register_option("bored", {
    interaction = { category = "fun", id = "walk" },
    fallback = { status = "interaction/walk", say = BORED_SAY }
})
