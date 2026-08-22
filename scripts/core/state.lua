-- 用途：桌宠核心逻辑
-- 内容：get_status 状态机规则（string 或 {status=, mood=} 返回）、startup/status_changed 事件、打招呼菜单
-- 依赖：pet.get_status/pet.on/pet.register_menu；状态串与 avatar pack（默认 Kitsune）耦合

function get_status(stats, flags)
    -- 体力见底：直接睡觉
    if stats.energy <= 10 then
        return { status = "action/sleeping", mood = "annoyance" }
    end
    -- 体力过低：坐着休息
    if stats.energy <= 30 then
        return { status = "action/sitting", mood = "boredom" }
    end
    -- 心情极差：不舒服
    if stats.mood <= 15 then
        return { status = "action/feelingbad", mood = "annoyance" }
    end
    -- 心情较差：情绪低落
    if stats.mood <= 35 then
        return { status = "action/feelingdown", mood = "boredom" }
    end
    -- 心情一般、体力尚可：喝茶放松
    if stats.mood <= 55 and stats.energy >= 50 then
        return { status = "action/drinking_tea", mood = "smile" }
    end
    -- 心情体力双高：情绪高涨
    if stats.energy >= 90 and stats.mood >= 85 then
        return { status = "action/feelinghigh", mood = "happiness" }
    end
    -- 心情较好且体力充沛：探头好奇
    if stats.mood >= 75 and stats.energy >= 60 then
        return { status = "action/peeking", mood = "joy" }
    end
    -- 精力充沛：开心吃东西
    if stats.energy >= 80 and stats.mood >= 70 then
        return { status = "action/eating", mood = "happiness" }
    end
    -- 平静且有体力：看书/学习
    if stats.mood >= 45 and stats.energy >= 50 then
        return { status = "action/readingbook", mood = "smile" }
    end
    -- 默认站立
    return { status = "action/standing" }
end

pet.on("startup", function()
    pet.say("desq 启动完成")
end)

pet.on("status_changed", function(status)
    -- 状态切换钩子
end)

pet.register_menu("打招呼", function()
    pet.say("你好呀")
    pet.show_expression("joy")
end)
