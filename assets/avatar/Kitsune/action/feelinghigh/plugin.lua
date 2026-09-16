-- 用途：插件 - action/feelinghigh
-- Purpose: plugin - action/feelinghigh
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)

pet.register_status_desc("action/feelinghigh")
pet.register_expression_offset("action/feelinghigh", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/feelinghigh", mood = "happiness",
    cooldown_sec = 45,
    say = SAY,
    score = function(s, f)
        local sc = 0
        if s.energy >= 85 and s.mood >= 80 and s.hunger >= 60 and s.thirst >= 60 then sc = sc + 160 end
        sc = sc + math.max(0, s.mood - 70) * 0.7
        sc = sc + math.max(0, s.favorability - 30) * 0.3
        if f and f.just_bathed then sc = sc + 15 end
        local slot = time_slot()
        if slot == "night" then sc = sc - 30 end
        return sc
    end
})
