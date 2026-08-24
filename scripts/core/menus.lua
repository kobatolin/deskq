-- 用途：托盘右键菜单
-- 内容：注册当前时段/撒娇/摸摸头/喂食/打招呼菜单
-- 依赖：pet.register_menu / pet.say / pet.show_expression / pet.add_stat / pet.time_hour

function time_slot(h)
    h = h or pet.time_hour()
    if h >= 5 and h < 11 then return "morning" end
    if h >= 11 and h < 17 then return "afternoon" end
    if h >= 17 and h < 22 then return "evening" end
    return "night"
end

pet.register_menu("当前时段", function()
    local slot = time_slot()
    local names = { morning = "早晨", afternoon = "下午", evening = "晚上", night = "深夜" }
    pet.say("现在是" .. (names[slot] or "未知时段") .. "~")
end)

pet.register_menu("撒娇", function()
    local says = {
        "汝在忙吗？",
        "陪陪我嘛~",
        "尾巴摇得好累……",
        "汝不理我的话，我就要捣乱了~"
    }
    pet.say(says[math.random(#says)])
    pet.show_expression("love")
    pet.add_stat("favorability", 1)
end)

pet.register_menu("摸摸头", function()
    local says = {
        "呜……好舒服~",
        "耳朵被碰到了……！",
        "再摸一下嘛~",
        "汝的手……暖暖的……"
    }
    pet.say(says[math.random(#says)])
    pet.show_expression("happiness")
    pet.add_stat("mood", 5)
    pet.add_stat("favorability", 2)
end)

pet.register_menu("喂食", function()
    local count = pet.item_count("onigiri")
    if count > 0 then
        pet.take_item("onigiri", 1)
        pet.add_stat("energy", 15)
        pet.add_stat("mood", 5)
        pet.set_status("interaction/eating")
        pet.set_num("_autonomy_hold_until", pet.time_now() + 30)
        pet.say("啊呜啊呜……饭团真好吃~")
    else
        pet.say("仓库里没有饭团了……汝去买嘛~")
        pet.show_expression("annoyance")
    end
end)

pet.register_menu("打招呼", function()
    pet.say("你好呀")
    pet.show_expression("joy")
end)

pet.register_menu({ title = "复制 Hermes Token", menu = "tray" }, function()
    local info = pet.hermes_info()
    if not info.enabled then
        pet.say("Hermes 推送未启用")
        return
    end
    local text = "POST http://127.0.0.1:" .. info.port .. "/notify\nX-Deskq-Token: " .. info.token
    pet.copy_to_clipboard(text)
    pet.say("已复制到剪贴板~")
end)

pet.register_menu({ title = "复制 MCP 连接信息", menu = "tray" }, function()
    local info = pet.hermes_info()
    if not info.mcp_enabled then
        pet.say("MCP 服务未启用")
        return
    end
    -- bind 为 127.0.0.1 时仅本机可达；局域网客户端需把 mcp_bind 改为 0.0.0.0 或具体 IP
    local host = info.mcp_bind == "0.0.0.0" and "<本机IP>" or info.mcp_bind
    local text = "MCP Streamable HTTP: http://" .. host .. ":" .. info.mcp_port .. "/mcp\nAuthorization: Bearer " .. info.token
    pet.copy_to_clipboard(text)
    pet.say("已复制到剪贴板~")
end)
