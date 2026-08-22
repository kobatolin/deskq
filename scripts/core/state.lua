-- 用途：桌宠核心逻辑
-- 内容：get_status 状态机规则（string 或 {status=, mood=} 返回）、startup/status_changed 事件、打招呼菜单
-- 依赖：pet.get_status/pet.on/pet.register_menu；状态串与 avatar pack（默认 Kitsune）耦合

function get_status(stats, flags)
    -- 体力过低：坐着休息
    if stats.energy <= 20 then
        return { status = "action/sitting", mood = "annoyance" }
    end
    -- 心情很差：泡脚放松一下
    if stats.mood <= 30 then
        return { status = "action/footbath", mood = "boredom" }
    end
    -- 心情体力双高：开心吃东西
    if stats.energy >= 90 and stats.mood >= 80 then
        return { status = "action/eating", mood = "happiness" }
    end
    -- 心情较好且体力充沛：探头好奇
    if stats.mood >= 70 and stats.energy >= 60 then
        return { status = "action/peeking", mood = "joy" }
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
