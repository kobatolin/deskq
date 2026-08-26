-- 用途：插件 - action/drinking_tea
-- Purpose: plugin - action/drinking_tea
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)

pet.register_status_desc("action/drinking_tea")
pet.register_expression_offset("action/drinking_tea", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/drinking_tea", mood = "smile",
    cooldown_sec = 60,
    say = SAY,
    score = function(s, f)
        local sc = 0
        if s.energy >= 40 then sc = sc + 20 end
        sc = sc + math.max(0, 60 - s.mood) * 0.7
        local slot = time_slot()
        if slot == "afternoon" or slot == "evening" then sc = sc + 15 end
        return sc
    end
})
