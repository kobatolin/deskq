-- 用途：插件 - action/feelinghigh
-- 内容：状态描述、表情偏移、状态机候选

pet.register_status_desc("action/feelinghigh", "情绪高涨")
pet.register_expression_offset("action/feelinghigh", -104, 50)

register_action_candidate({
    status = "action/feelinghigh", mood = "happiness",
    cooldown_sec = 45,
    say = {
        default = { "今天状态超好！", "开心到飞起~" },
        know = { "嘿嘿~心情不错", "想唱歌~" },
        friend = { "来high five！", "今天诸事皆宜~" },
        love = { "因为汝在所以开心~", "想转圈圈~" }
    },
    score = function(s, f)
        local sc = 0
        if s.energy >= 85 and s.mood >= 80 then sc = sc + 160 end
        sc = sc + math.max(0, s.mood - 70) * 0.7
        sc = sc + math.max(0, s.favorability - 30) * 0.3
        if f and f.just_bathed then sc = sc + 15 end
        local slot = time_slot()
        if slot == "night" then sc = sc - 30 end
        return sc
    end
})
