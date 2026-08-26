-- 用途：插件 - action/sitting
-- Purpose: plugin - action/sitting
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)

pet.register_status_desc("action/sitting")
pet.register_expression_offset("action/sitting", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/sitting", mood = "boredom",
    cooldown_sec = 30,
    say = SAY,
    score = function(s, f)
        local sc = math.max(0, 100 - s.energy) * 1.0
        if s.energy <= 30 then sc = sc + 200 end
        if s.energy <= 15 then sc = sc + 100 end
        if s.energy >= 40 and s.mood <= 30 then sc = sc + 20 end
        return sc
    end
})

local COMFORT_SAY = pet.t(".comfort_say")

Autonomy.register_option("comfort", {
    weight = 10,
    require_favorability = 50,
    fallback = { status = "action/sitting", mood = 5, energy = 0, say = COMFORT_SAY }
})
