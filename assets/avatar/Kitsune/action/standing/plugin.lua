-- 用途：插件 - action/standing
-- 内容：状态描述、表情偏移、状态机候选

pet.register_status_desc("action/standing", "站立")
pet.register_expression_offset("action/standing", -104, 50)

register_action_candidate({
    status = "action/standing",
    cooldown_sec = 15,
    say = {
        default = { "随便站站", "发呆中", "……" },
        know = { "站累了……", "思考狐生" },
        friend = { "在想中午吃什么~", "待机中，可随时唤醒" },
        love = { "在等汝跟我说话……", "汝不看我的时候……我也在看汝" }
    },
    score = function(s, f)
        return 18
    end
})
