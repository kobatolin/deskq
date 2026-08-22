-- 用途：插件 - action/drinking_tea
-- 内容：状态描述、表情偏移、状态机候选

pet.register_status_desc("action/drinking_tea", "喝茶")
pet.register_expression_offset("action/drinking_tea", -104, 50)

register_action_candidate({
    status = "action/drinking_tea", mood = "smile",
    cooldown_sec = 60,
    say = {
        default = { "泡杯茶歇一会儿~", "喝茶放松一下" },
        know = { "这茶还不错的样子", "咕噜咕噜……" },
        friend = { "汝要一起喝吗？", " tea time ~" },
        love = { "这杯给汝……骗汝的，我自己喝~", "汝嘴角沾了茶叶哦" }
    },
    score = function(s, f)
        local sc = 0
        if s.energy >= 40 then sc = sc + 20 end
        sc = sc + math.max(0, 60 - s.mood) * 0.7
        local slot = time_slot()
        if slot == "afternoon" or slot == "evening" then sc = sc + 15 end
        return sc
    end
})
