-- 用途：插件 - action/sitting
-- 内容：状态描述、表情偏移、状态机候选、comfort 瞬时兜底选项

pet.register_status_desc("action/sitting", "坐着休息")
pet.register_expression_offset("action/sitting", -104, 50)

register_action_candidate({
    status = "action/sitting", mood = "boredom",
    cooldown_sec = 30,
    say = {
        default = { "坐一会儿吧", "歇会儿……" },
        know = { "腿麻了……", "坐下喘口气" },
        friend = { "椅子的温度刚刚好~", "瘫.jpg" },
        love = { "要一起坐吗？挤挤~", "腿上空空的……" }
    },
    score = function(s, f)
        local sc = math.max(0, 100 - s.energy) * 1.0
        if s.energy <= 30 then sc = sc + 200 end
        if s.energy <= 15 then sc = sc + 100 end
        if s.energy >= 40 and s.mood <= 30 then sc = sc + 20 end
        return sc
    end
})

Autonomy.register_option("comfort", {
    weight = 10,
    require_favorability = 50,
    fallback = { status = "action/sitting", mood = 5, energy = 0, say = "汝不在的时候……有点寂寞" }
})
