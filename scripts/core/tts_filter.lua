-- 用途：TTS 文本过滤
-- 内容：filter_tts，剔除 emoji（代理对 U+10000 以上）、U+2600-27BF 符号区与 FE0F 变体选择符，压缩连续空白
-- 依赖：pet.char_code（MoonSharp string.byte 对非 Latin-1 不可靠，见 ISSUE.md）
-- 注意：MoonSharp 模式匹配按低字节比较，%s 与字符类会误伤中文（如"希"0x5E0C 低字节 0x0C=\f），
--       因此空白压缩在字符循环内手动完成，禁止使用 string.gsub 的 %s/字符类
-- 说明：返回值即最终播报文本；返回空串则不播报

function filter_tts(text)
    local out = {}
    local i = 1
    local n = string.len(text)
    local last_space = true
    while i <= n do
        local b = pet.char_code(text, i)
        if b >= 0xD800 and b <= 0xDBFF then
            i = i + 2
        elseif (b >= 0x2600 and b <= 0x27BF) or b == 0xFE0F then
            i = i + 1
        elseif b == 32 or (b >= 9 and b <= 13) then
            if not last_space then
                table.insert(out, " ")
                last_space = true
            end
            i = i + 1
        else
            table.insert(out, string.sub(text, i, i))
            last_space = false
            i = i + 1
        end
    end
    local s = table.concat(out)
    if last_space and string.len(s) > 0 then
        s = string.sub(s, 1, string.len(s) - 1)
    end
    return s
end
