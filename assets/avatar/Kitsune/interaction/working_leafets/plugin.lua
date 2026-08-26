-- 用途：插件 - interaction/working_leafets
-- Purpose: plugin - interaction/working_leafets
-- 内容：交互注册、状态描述/偏移、work 自治选项（order=2，coding 失败后尝试）
-- Content: interaction registration, status description/offset, work autonomy option (order=2, tried after coding fails)
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/working_leafets")
pet.register_expression_offset("interaction/working_leafets", -104, 50)

pet.register_interaction("work", {
    id = "flyer", duration = 10,
    effects = { money = 10, exp = 5, energy = -10, mood = -5 },
    status = "interaction/working_leafets",
    start_emotion = "boredom",
    end_emotion = "smile"
})

Autonomy.register_option("work", {
    order = 2,
    interaction = { category = "work", id = "flyer" }
})
