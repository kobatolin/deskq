-- 用途：插件 - interaction/bath
-- 内容：交互注册、状态描述/偏移、comfort 自治选项、洗澡后设置 just_bathed flag

pet.register_status_desc("interaction/bath", "洗澡")
pet.register_expression_offset("interaction/bath", -104, 50)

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

Autonomy.register_option("comfort", {
    weight = 15,
    interaction = { category = "休息", id = "bath" },
    fallback = { status = "interaction/bath", mood = 12, energy = -3, say = "自己泡个脚放松下……" }
})

pet.on("interaction_complete", function(id)
    if id == "bath" then
        pet.set_flag("just_bathed", true)
        pet.set_num("_bathed_at", pet.time_now())
    end
end)
