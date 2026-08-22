-- 用途：插件 - action/feelingdown
-- 内容：状态描述、表情偏移、状态机候选

pet.register_status_desc("action/feelingdown", "情绪低落")
pet.register_expression_offset("action/feelingdown", -104, 50)

register_action_candidate({
    status = "action/feelingdown", mood = "boredom",
    cooldown_sec = 60,
    say = {
        default = { "有点没精神……", "唉……", "无聊透顶" },
        know = { "今天提不起劲……", "什么都不想做" },
        friend = { "想找人聊聊天……", "发呆中，勿扰" },
        love = { "汝不陪我的话……会更低落的", "想被汝摸摸……" }
    },
    score = function(s, f)
        return math.max(0, 40 - s.mood) * 3.5
    end
})
