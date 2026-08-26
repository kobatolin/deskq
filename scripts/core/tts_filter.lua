-- Purpose: TTS text filtering
-- Content: filter_tts; strips emoji (surrogate pairs, U+10000 and above), the U+2600-27BF symbol block and the FE0F variation selector, and collapses consecutive whitespace
-- Depends: pet.char_code (MoonSharp string.byte is unreliable for non-Latin-1, see ISSUE.md)
-- Note: MoonSharp pattern matching compares by low byte, so %s and character classes can mangle CJK (e.g. U+5E0C, low byte 0x0C=\f);
--       therefore whitespace collapsing is done manually inside the character loop; using string.gsub with %s/character classes is forbidden
-- Description: the return value is the final spoken text; returning an empty string means nothing is spoken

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
