-- 用途：插件 - interaction/fortune
-- Purpose: plugin - interaction/fortune
-- 内容：每日运势占卜——每天一次，随机抽取大吉/中吉/小吉/凶，以及彩蛋「运势：狐狸」，并发放小奖励
-- Content: Daily fortune divination - once per day, randomly draw daikichi/chukichi/shokichi/kyou, plus the easter egg "Fortune: Fox", and give a small reward

local DAY_SECONDS = 86400
local FLAG_NAME = "fortune_daily"
local STORE_KEY = "fortune_last_day"

-- 计算当前日期序号（用于"每天一次"判断）
-- Compute the current day index (used for the once-per-day check)
local function today_index()
    return math.floor(pet.time_now() / DAY_SECONDS)
end

-- 跨天时重新开放占卜入口
-- Reopen the divination entry when the day rolls over
local function refresh_daily_flag()
    local today = today_index()
    local last = pet.store_get(STORE_KEY, -1)
    if today ~= last then
        pet.set_flag(FLAG_NAME, true)
    end
end

-- i18n 文案必须在插件加载顶层缓存；回调内 "." 前缀糖失效
-- i18n texts must be cached at plugin load top level; the "." sugar does not work inside callbacks
local TITLE = pet.t(".title")
local ALREADY_SAY = pet.t(".already_today")
local RESULT_DAI = pet.t_list(".result.daikichi")
local RESULT_CHU = pet.t_list(".result.chukichi")
local RESULT_SHO = pet.t_list(".result.shokichi")
local RESULT_KYO = pet.t_list(".result.kyou")
local RESULT_FOX = pet.t_list(".result.kitsune")

local function random_line(lines)
    if lines == nil or #lines == 0 then
        return ""
    end
    return lines[math.random(#lines)]
end

local function draw_fortune()
    local today = today_index()
    local last = pet.store_get(STORE_KEY, -1)

    -- 防御性检查：如果当日已占卜，只提示不结算
    -- Defensive check: if already drawn today, just prompt without settlement
    if today == last then
        pet.say(ALREADY_SAY)
        return
    end

    -- 先消耗次数，再抽签，避免重入或异常导致可重复领取
    -- Consume the daily chance before drawing so re-entry or errors cannot be exploited
    pet.store_set(STORE_KEY, today)
    pet.set_flag(FLAG_NAME, false)

    local roll = math.random(100)
    local line = ""
    local emotion = "smile"

    if roll <= 15 then
        -- 大吉 15%：金钱 +50
        -- Daikichi 15%: money +50
        pet.add_stat("money", 50)
        line = random_line(RESULT_DAI)
        emotion = "love"
    elseif roll <= 40 then
        -- 中吉 25%：金钱 +20
        -- Chukichi 25%: money +20
        pet.add_stat("money", 20)
        line = random_line(RESULT_CHU)
        emotion = "happiness"
    elseif roll <= 75 then
        -- 小吉 35%：心情 +10
        -- Shokichi 30%: mood +10
        pet.add_stat("mood", 10)
        line = random_line(RESULT_SHO)
        emotion = "smile"
    elseif roll <= 95 then
        -- 凶 20%：安慰饭团 +1
        -- Kyou 20%: consolation onigiri +1
        pet.give_item("onigiri", 1)
        line = random_line(RESULT_KYO)
        emotion = "boredom"
    else
        -- 彩蛋 5%：运势狐狸，金钱 +88，好感 +5
        -- Easter egg 5%: Fortune Fox, money +88, favorability +5
        pet.add_stat("money", 88)
        pet.add_stat("favorability", 5)
        line = random_line(RESULT_FOX)
        emotion = "joy"
    end

    pet.say(line)
    pet.show_expression(emotion, 4)
end

pet.register_interaction("fun", {
    id = "fortune",
    title = TITLE,
    duration = 6,
    interruptible = true,
    require_flag = FLAG_NAME,
    status = "action/peeking",
    start_emotion = "stare",
    llm_ratio = 0,
    run = draw_fortune
})

refresh_daily_flag()

pet.on("tick", function(dt)
    refresh_daily_flag()
end)
