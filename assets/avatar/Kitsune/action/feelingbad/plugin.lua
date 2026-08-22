-- 用途：插件 - action/feelingbad
-- 内容：状态描述、表情偏移、状态机候选

pet.register_status_desc("action/feelingbad", "不舒服")
pet.register_expression_offset("action/feelingbad", -104, 50)

register_action_candidate({
    status = "action/feelingbad", mood = "annoyance",
    cooldown_sec = 90,
    say = {
        default = { "身体不太舒服……", "头好昏……" },
        know = { "是不是着凉了……", "有点反胃……" },
        friend = { "需要抱抱……", "想喝热的东西……" },
        love = { "汝不在的时候……更难受了", "要摸摸头才会好……" }
    },
    score = function(s, f)
        local sc = math.max(0, 20 - s.mood) * 35
        sc = sc + math.max(0, 15 - s.energy) * 4
        if f and f.sick then sc = sc + 200 end
        return sc
    end
})
