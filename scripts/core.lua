-- desq 核心脚本：状态机规则 + 示例菜单

function get_status(stats, flags)
    if stats.energy <= 20 then
        return "Default/PoorCondition"
    end
    if stats.mood >= 70 and stats.energy >= 60 then
        return "Default/Happy"
    end
    return "Default/Nomal"
end

pet.on("startup", function()
    pet.say("desq 启动完成")
end)

pet.on("status_changed", function(status)
    -- 状态切换钩子
end)

pet.register_menu("喂食", function()
    pet.add_stat("energy", 15)
    pet.add_stat("exp", 5)
    pet.say("唔姆唔姆……体力恢复了")
end)

pet.register_menu("打招呼", function()
    pet.say("你好呀")
end)
