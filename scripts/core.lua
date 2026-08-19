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

-- TTS 文本过滤示例：剔除 emoji（代理对 U+10000 以上）、
-- U+2600-27BF 符号区与 FE0F 变体选择符，压缩连续空白。
-- 返回值即最终播报文本；返回空串则不播报。
-- 注意：MoonSharp 的 string.byte 对非 Latin-1 字符不可靠，
-- 取字符码请用 pet.char_code(text, i)（1 起始，越界返回 -1）。
function filter_tts(text)
    local out = {}
    local i = 1
    local n = string.len(text)
    while i <= n do
        local b = pet.char_code(text, i)
        if b >= 0xD800 and b <= 0xDBFF then
            i = i + 2
        elseif (b >= 0x2600 and b <= 0x27BF) or b == 0xFE0F then
            i = i + 1
        else
            table.insert(out, string.sub(text, i, i))
            i = i + 1
        end
    end
    local s = table.concat(out)
    s = string.gsub(s, "%s+", " ")
    return s
end
