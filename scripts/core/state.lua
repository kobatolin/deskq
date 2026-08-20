-- 用途：桌宠核心逻辑
-- 内容：get_status 状态机规则（string 或 {status=, mood=} 返回）、startup/status_changed 事件、打招呼菜单
-- 依赖：pet.get_status/pet.on/pet.register_menu；状态串与 avatar pack（默认 Kitsune）耦合

function get_status(stats, flags)
    if stats.energy <= 20 then
        return { status = "action/standing", mood = "annoyance" }
    end
    if stats.mood <= 30 then
        return { status = "action/standing", mood = "boredom" }
    end
    if stats.mood >= 70 and stats.energy >= 60 then
        return { status = "action/standing", mood = "joy" }
    end
    return "action/standing"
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
