-- 用途：桌宠自主决策系统
-- 内容：饿了/困了/情绪低落/无聊时，自己决定做什么；瞬时执行、冷却、hold 锁、交互中不抢
-- 依赖：pet.* API；注意 MoonSharp 函数内 pcall/ipairs/pairs 为 nil，全部用 numeric for + 裸调用

local TICK_INTERVAL = 30

-- ========== 工具函数 ==========

local function now()
    return pet.time_now()
end

local function time_slot()
    local h = pet.time_hour()
    if h >= 5 and h < 11 then return "morning" end
    if h >= 11 and h < 17 then return "afternoon" end
    if h >= 17 and h < 22 then return "evening" end
    return "night"
end

local function is_holding()
    return now() < pet.get_num("_autonomy_hold_until")
end

local function hold_for(sec)
    pet.set_num("_autonomy_hold_until", now() + sec)
end

local function cooldown_ok(key, sec)
    return now() - pet.get_num("_autonomy_last_" .. key) >= sec
end

local function mark_cooldown(key)
    pet.set_num("_autonomy_last_" .. key, now())
end

local function mark_status_cooldown(status)
    -- 因为 Lua 直接 set_status 不会触发 C# status_changed，get_status 的 _last_<status> 冷却会漏
    pet.set_num("_last_" .. status, now())
end

local function random_pick(list)
    if #list == 0 then return nil end
    return list[math.random(#list)]
end

local function weighted_pick(list, favorability)
    local total = 0
    local n = #list
    for i = 1, n do
        local it = list[i]
        if (it.require_favorability or 0) <= favorability then
            total = total + it.weight
        end
    end
    if total <= 0 then return nil end
    local pick = math.random() * total
    for i = 1, n do
        local it = list[i]
        if (it.require_favorability or 0) <= favorability then
            pick = pick - it.weight
            if pick <= 0 then return it end
        end
    end
    return list[n]
end

-- ========== 规则数据 ==========

local FOODS = {
    { id = "onigiri",  energy = 15, mood = 5,  say = "自己拿了个饭团吃~" },
    { id = "cake",     energy = 20, mood = 15, say = "偷偷吃了块蛋糕……" },
    { id = "chocolate",energy = 10, mood = 20, say = "巧克力不能放太久，我先吃了~" },
}

local COMFORTS = {
    { status = "action/listeningmusic", mood = 10, energy = 0,  say = "自己放了首歌听……", weight = 30 },
    { status = "action/drinking_tea",    mood = 8,  energy = -2, say = "泡杯茶自己喝……",   weight = 20 },
    { status = "action/footbath",        mood = 12, energy = -3, say = "自己泡个脚放松下……", weight = 15 },
    { status = "action/readingbook",    mood = 6,  energy = -2, say = "看会儿书转移注意力……", weight = 15 },
    { status = "action/peeking",        mood = 8,  energy = -1, say = "看看窗外转移心情……", weight = 10 },
    { status = "action/sitting",        mood = 5,  energy = 0,  say = "汝不在的时候……有点寂寞", weight = 10, require_favorability = 50 },
}

local BOREDOM_ACTIVITIES = {
    { status = "action/readingbook",     say = "自己看会儿书吧~" },
    { status = "action/listeningmusic", say = "听首歌~" },
    { status = "action/peeking",         say = "咦？外面有什么？" },
    { status = "action/drinking_tea",   say = "泡杯茶~" },
    { status = "action/playing_videogame", say = "来一局！", require_item = "gamepad" },
}

-- ========== 决策规则 ==========

local function try_sleep()
    local s = pet.get_stats()
    if type(s) ~= "table" then return false end

    local slot = time_slot()
    if s.energy >= 35 then return false end
    if s.energy >= 15 and slot ~= "night" and slot ~= "evening" then return false end
    if not cooldown_ok("sleep", 300) then return false end

    if s.energy < 15 then
        hold_for(240)
        pet.set_status("action/sleeping")
        pet.add_stat("energy", 20)
        pet.say("撑不住了……自己睡了……")
    else
        hold_for(120)
        pet.set_status("action/study_napping")
        pet.add_stat("energy", 10)
        pet.say("自己趴一会儿……")
    end

    mark_cooldown("sleep")
    mark_status_cooldown(pet.get_status() or "action/sleeping")
    return true
end

local function try_eat()
    local s = pet.get_stats()
    if type(s) ~= "table" then return false end

    if s.energy >= 45 then return false end
    if not cooldown_ok("eat", 120) then return false end

    -- 收集仓库里有的食物
    local available = {}
    local n = 0
    for i = 1, #FOODS do
        local f = FOODS[i]
        if pet.item_count(f.id) > 0 then
            n = n + 1
            available[n] = f
        end
    end

    if n == 0 then
        -- 没食物：只抱怨一次，直到吃到食物才重置
        if not pet.get_flag("_autonomy_starving") then
            pet.set_flag("_autonomy_starving", true)
            pet.say("饿了……但是仓库里没有吃的了……")
            pet.show_expression("annoyance")
            mark_cooldown("eat")
        end
        return false
    end

    local food = random_pick(available)
    if food then
        pet.set_flag("_autonomy_starving", false)
        hold_for(50)
        pet.take_item(food.id, 1)
        pet.add_stat("energy", food.energy)
        pet.add_stat("mood", food.mood)
        pet.set_status("action/eating")
        pet.say(food.say)
        mark_cooldown("eat")
        mark_status_cooldown("action/eating")
        return true
    end

    return false
end

local function try_comfort()
    local s = pet.get_stats()
    if type(s) ~= "table" then return false end

    if s.mood >= 30 then return false end
    if s.energy < 20 then return false end
    if not cooldown_ok("comfort", 180) then return false end

    local c = weighted_pick(COMFORTS, s.favorability or 0)
    if not c then return false end

    hold_for(90)
    pet.set_status(c.status)
    pet.add_stat("mood", c.mood)
    pet.add_stat("energy", c.energy)
    pet.say(c.say)
    mark_cooldown("comfort")
    mark_status_cooldown(c.status)
    return true
end

local function try_bored()
    local s = pet.get_stats()
    if type(s) ~= "table" then return false end

    if s.mood < 40 or s.energy < 50 then return false end

    local current = pet.get_status() or ""
    if current ~= "action/standing" then
        pet.set_num("_standing_since", 0)
        return false
    end

    local standing_since = pet.get_num("_standing_since")
    if standing_since == 0 then
        pet.set_num("_standing_since", now())
        return false
    end

    if now() - standing_since < 120 then return false end
    if not cooldown_ok("bored", 60) then return false end

    local avail = {}
    local n = 0
    for i = 1, #BOREDOM_ACTIVITIES do
        local a = BOREDOM_ACTIVITIES[i]
        if (a.require_item == nil) or pet.item_count(a.require_item) > 0 then
            n = n + 1
            avail[n] = a
        end
    end

    local act = random_pick(avail)
    if not act then
        pet.set_num("_standing_since", 0)
        return false
    end

    hold_for(60)
    pet.set_status(act.status)
    pet.say(act.say)
    mark_cooldown("bored")
    mark_status_cooldown(act.status)
    pet.set_num("_standing_since", 0)
    return true
end

-- ========== 主循环 ==========

local function autonomy_check()
    if pet.is_interacting() then return end
    if is_holding() then return end

    -- 已经在吃/睡是上一轮自主决策的结果，靠 hold/cooldown 控制即可
    local current = pet.get_status() or ""
    if current == "action/eating" then return end

    if try_sleep() then return end
    if try_eat() then return end
    if try_comfort() then return end
    try_bored()
end

pet.on("tick", function(dt)
    autonomy_check()
end)

pet.on("startup", function()
    autonomy_check()
end)
