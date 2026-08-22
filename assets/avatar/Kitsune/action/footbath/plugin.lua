-- 用途：插件 - action/footbath
-- 内容：状态描述、表情偏移、状态机候选
-- 注意：原 state.lua 的 TIME_WEIGHTS 对 footbath 有 evening+20/night+30 加成，已合并进本 score

pet.register_status_desc("action/footbath", "泡脚放松")
pet.register_expression_offset("action/footbath", -104, 50)

register_action_candidate({
    status = "action/footbath", mood = "smile",
    cooldown_sec = 100,
    say = {
        default = { "泡泡脚真舒服~", "放松一下jiojio" },
        know = { "水温刚刚好~", "jiojio 酥了……" },
        friend = { "汝也来泡？脚伸过来~", "泡脚是最廉价的幸福" },
        love = { "帮汝捏捏肩？……先泡脚", "jiojio 泡软了好捏~" }
    },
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
