-- 用途：TTS 文本过滤
-- 内容：filter_tts，剔除 emoji（代理对 U+10000 以上）、U+2600-27BF 符号区与 FE0F 变体选择符
-- 依赖：pet.char_code（MoonSharp string.byte 对非 Latin-1 不可靠，见 ISSUE.md）
-- 说明：返回值即最终播报文本；返回空串则不播报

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
