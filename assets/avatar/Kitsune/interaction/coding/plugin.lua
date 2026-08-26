-- 用途：插件 - interaction/coding
-- Purpose: plugin - interaction/coding
-- 内容：交互注册、状态描述/偏移、work 自治选项（order=1，优先尝试）
-- Content: interaction registration, status description/offset, work autonomy option (order=1, tried first)
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/coding")
pet.register_expression_offset("interaction/coding", -104, 50)

pet.register_interaction("work", {
    id = "coding", duration = 20,
    require_level = 2,
    effects = { money = 30, exp = 15, energy = -20, mood = -10 },
    status = "interaction/coding",
    start_emotion = "stare",
    end_emotion = "smile"
})

Autonomy.register_option("work", {
    order = 1,
    interaction = { category = "work", id = "coding" }
})
