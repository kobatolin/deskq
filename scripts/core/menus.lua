-- Purpose: tray right-click menu
-- Content: registers current time slot / act cute / pat head / feed / greet menus
-- Depends: pet.register_menu / pet.say / pet.show_expression / pet.add_stat / pet.time_hour / pet.t / pet.t_list
-- i18n: all text comes from lang JSON (key prefix menu.*); frozen via pet.t at load time (language switch requires restart)

local T = pet.t
local T_LIST = pet.t_list

local ACT_CUTE_SAYS = T_LIST("menu.act_cute.says")
local PATHEAD_SAYS = T_LIST("menu.pat_head.says")

function time_slot(h)
    h = h or pet.time_hour()
    if h >= 5 and h < 11 then return "morning" end
    if h >= 11 and h < 17 then return "afternoon" end
    if h >= 17 and h < 22 then return "evening" end
    return "night"
end

pet.register_menu(T("menu.time_slot.title"), function()
    local slot = time_slot()
    local name = T("menu.time_slot." .. slot)
    if name == "menu.time_slot." .. slot then name = T("menu.time_slot.unknown") end
    pet.say(string.format(T("menu.time_slot.say"), name))
end)

pet.register_menu(T("menu.act_cute.title"), function()
    pet.say(ACT_CUTE_SAYS[math.random(#ACT_CUTE_SAYS)])
    pet.show_expression("love")
    pet.add_stat("favorability", 1)
end)

pet.register_menu(T("menu.pat_head.title"), function()
    pet.say(PATHEAD_SAYS[math.random(#PATHEAD_SAYS)])
    pet.show_expression("happiness")
    pet.add_stat("mood", 5)
    pet.add_stat("favorability", 2)
end)

pet.register_menu(T("menu.feed.title"), function()
    local count = pet.item_count("onigiri")
    if count > 0 then
        pet.take_item("onigiri", 1)
        pet.add_stat("energy", 15)
        pet.add_stat("mood", 5)
        pet.set_status("interaction/eating")
        pet.set_num("_autonomy_hold_until", pet.time_now() + 30)
        pet.say(T("menu.feed.say_full"))
    else
        pet.say(T("menu.feed.say_empty"))
        pet.show_expression("annoyance")
    end
end)

pet.register_menu(T("menu.greet.title"), function()
    pet.say(T("menu.greet.say"))
    pet.show_expression("joy")
end)

pet.register_menu({ title = T("menu.copy_hermes.title"), menu = "tray" }, function()
    local info = pet.hermes_info()
    if not info.enabled then
        pet.say(T("menu.copy_hermes.disabled"))
        return
    end
    local text = "POST http://127.0.0.1:" .. info.port .. "/notify\nX-Deskq-Token: " .. info.token
    pet.copy_to_clipboard(text)
    pet.say(T("menu.copy_done"))
end)

pet.register_menu({ title = T("menu.copy_mcp.title"), menu = "tray" }, function()
    local info = pet.hermes_info()
    if not info.mcp_enabled then
        pet.say(T("menu.copy_mcp.disabled"))
        return
    end
    -- bind of 127.0.0.1 is only reachable locally; LAN clients need mcp_bind set to 0.0.0.0 or a specific IP
    local host = info.mcp_bind == "0.0.0.0" and T("menu.mcp.local_ip") or info.mcp_bind
    local text = "MCP Streamable HTTP: http://" .. host .. ":" .. info.mcp_port .. "/mcp\nAuthorization: Bearer " .. info.token
    pet.copy_to_clipboard(text)
    pet.say(T("menu.copy_done"))
end)
