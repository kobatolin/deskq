-- 用途：插件 - action/readingbook
-- 内容：状态描述、表情偏移、状态机候选

pet.register_status_desc("action/readingbook", "看书")
pet.register_expression_offset("action/readingbook", -104, 50)

register_action_candidate({
    status = "action/readingbook", mood = "smile",
    cooldown_sec = 45,
    say = {
        default = { "看会儿书吧", "学点新知识~" },
        know = { "这本书有点意思", "记个笔记……" },
        friend = { "汝推荐的书看完了哦", "知识就是力量~" },
        love = { "给汝念一段？……算了汝会睡着的", "书里写的还不如汝有趣" }
    },
    score = function(s, f)
        local sc = 0
        if s.mood >= 40 then sc = sc + 15 end
        if s.energy >= 40 then sc = sc + 15 end
        sc = sc + math.max(0, s.favorability) * 0.08
        local slot = time_slot()
        if slot == "morning" or slot == "afternoon" then sc = sc + 15 end
        return sc
    end
})
