-- 用途：插件 - action/feelingbad
-- Purpose: plugin - action/feelingbad
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)

pet.register_status_desc("action/feelingbad")
pet.register_expression_offset("action/feelingbad", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/feelingbad", mood = "annoyance",
    cooldown_sec = 90,
    say = SAY,
    score = function(s, f)
        local sc = math.max(0, 20 - s.mood) * 35
        sc = sc + math.max(0, 15 - s.energy) * 4
        sc = sc + math.max(0, 15 - (s.hunger or 50)) * 4
        sc = sc + math.max(0, 15 - (s.thirst or 50)) * 4
        if f and f.sick then sc = sc + 200 end
        return sc
    end
})
