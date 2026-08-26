-- 用途：插件 - action/footbath
-- Purpose: plugin - action/footbath
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>)
-- 注意：原 state.lua 的 TIME_WEIGHTS 对 footbath 有 evening+20/night+30 加成，已合并进本 score
-- Note: the original state.lua TIME_WEIGHTS gave footbath an evening+20/night+30 bonus, now merged into this score
pet.register_status_desc("action/footbath")
pet.register_expression_offset("action/footbath", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/footbath", mood = "smile",
    cooldown_sec = 100,
    say = SAY,
    score = function(s, f)
        local sc = 0
        if s.energy <= 70 and s.mood >= 40 then sc = sc + 35 end
        sc = sc + math.max(0, 80 - s.energy) * 0.4
        local slot = time_slot()
        if slot == "evening" then sc = sc + 45 end
        if slot == "night" then sc = sc + 55 end
        return sc
    end
})
