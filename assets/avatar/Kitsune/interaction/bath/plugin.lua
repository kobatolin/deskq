-- 用途：插件 - interaction/bath
-- Purpose: plugin - interaction/bath
-- 内容：交互注册、状态描述/偏移、comfort 自治选项、洗澡后设置 just_bathed flag
-- Content: interaction registration, status description/offset, comfort autonomy option, sets just_bathed flag after bathing
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/bath")
pet.register_expression_offset("interaction/bath", -104, 50)

local COMFORT_SAY = pet.t(".comfort_say")

pet.register_interaction("rest", {
    id = "bath", duration = 20,
    interruptible = true,
    interrupt_penalty = { mood = -8 },
    effects = { energy = 10, mood = 15 },
    status = "interaction/bath",
    start_emotion = "smile",
    end_emotion = "happiness",
    interrupt_emotion = "annoyance"
})

Autonomy.register_option("comfort", {
    weight = 15,
    interaction = { category = "rest", id = "bath" },
    fallback = { status = "interaction/bath", mood = 12, energy = -3, say = COMFORT_SAY }
})

pet.on("interaction_complete", function(id)
    if id == "bath" then
        pet.set_flag("just_bathed", true)
        pet.set_num("_bathed_at", pet.time_now())
    end
end)
