-- 用途：插件 - action/standing
-- Purpose: plugin - action/standing
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)

pet.register_status_desc("action/standing")
pet.register_expression_offset("action/standing", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/standing",
    cooldown_sec = 15,
    say = SAY,
    score = function(s, f)
        return 18
    end
})
