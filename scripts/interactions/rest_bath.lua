-- 用途：交互 - 休息/洗澡
-- 内容：20s 可打断（惩罚心情 -8）；清洁度概念（flag: just_bathed），体力 +10 心情 +15
-- 依赖：pet.register_interaction

pet.register_interaction("休息", {
    id = "bath", title = "洗澡", duration = 20,
    interruptible = true,
    interrupt_penalty = { mood = -8 },
    interrupt_say = "泡泡都还没冲掉……",
    effects = { energy = 10, mood = 15 },
    status = "action/footbath",
    say = "洗香香了~尾巴都蓬松了！"
})

-- 洗澡后设置 flag，影响状态机评分
pet.on("interaction_complete", function(id)
    if id == "bath" then
        pet.set_flag("just_bathed", true)
        pet.set_num("_bathed_at", pet.time_now())
    end
end)
