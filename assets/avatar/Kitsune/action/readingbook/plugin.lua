-- 用途：插件 - action/readingbook
-- Purpose: plugin - action/readingbook
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)

pet.register_status_desc("action/readingbook")
pet.register_expression_offset("action/readingbook", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/readingbook", mood = "smile",
    cooldown_sec = 45,
    say = SAY,
    score = function(s, f)
        local sc = 0
        if s.mood >= 40 then sc = sc + 15 end
        if s.energy >= 40 then sc = sc + 15 end
        sc = sc + math.max(0, s.favorability) * 0.08
        local slot = time_slot()
        if slot == "morning" or slot == "afternoon" then sc = sc + 15 end
        return sc
    end
})
