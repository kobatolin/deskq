-- 用途：交互 - 休息/洗澡
-- 内容：20s 可打断（惩罚心情 -8）；清洁度概念（flag: just_bathed），体力 +10 心情 +15
-- 依赖：pet.register_interaction

pet.register_interaction("休息", {
    id = "bath", title = "洗澡", duration = 20,
    interruptible = true,
    interrupt_penalty = { mood = -8 },
    effects = { energy = 10, mood = 15 },
    status = "interaction/bath",

    start_say = {
        default = { "我去冲一下……", "先放点热水~" },
        know = { "今天想洗久一点", "水温别太热……" },
        friend = { "汝等我一下哦", "不许偷看！" },
        love = { "洗香香再来找汝", "想跟汝一起洗……才、才没有！" }
    },
    start_emotion = "smile",

    end_say = {
        default = { "泡泡脚真舒服~", "放松一下jiojio" },
        know = { "水温刚刚好~", "jiojio 酥了……" },
        friend = { "汝也来泡？脚伸过来~", "泡脚是最廉价的幸福" },
        love = { "帮汝捏捏肩？……先泡脚", "jiojio 泡软了好捏~" }
    },
    end_emotion = "happiness",

    interrupt_say = "泡泡都还没冲掉……",
    interrupt_emotion = "annoyance"
})

-- 洗澡后设置 flag，影响状态机评分
pet.on("interaction_complete", function(id)
    if id == "bath" then
        pet.set_flag("just_bathed", true)
        pet.set_num("_bathed_at", pet.time_now())
    end
end)
