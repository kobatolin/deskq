-- 用途：桌宠自主决策系统
-- 内容：饿了/困了/情绪低落/无聊时自主决策，优先走读条交互，失败回落瞬时 action 切换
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
    -- Lua 直接 set_status 不触发 C# status_changed，get_status 的 _last_<status> 冷却会漏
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

local function log_decision(rule, detail, s)
    local flags = ""
    if pet.get_flag("_autonomy_starving") then flags = flags .. "starving " end
    if pet.get_flag("just_bathed") then flags = flags .. "just_bathed " end
    pet.log(string.format("autonomy: rule=%s %s energy=%.1f mood=%.1f favor=%.1f flags=[%s]",
        rule, detail or "", s.energy or 0, s.mood or 0, s.favorability or 0, flags))
end

-- ========== 规则数据 ==========

local FOODS = {
    { id = "onigiri",  energy = 15, mood = 5,  say = "自己拿了个饭团吃~" },
    { id = "cake",     energy = 20, mood = 15, say = "偷偷吃了块蛋糕……" },
    { id = "chocolate",energy = 10, mood = 20, say = "巧克力不能放太久，我先吃了~" },
}

local COMFORTS = {
    -- 先交互；失败的走兜底瞬时动作
    { type = "interaction", category = "娱乐", id = "music", weight = 30,
      fallback = { status = "action/listeningmusic", mood = 10, energy = 0, say = "自己放了首歌听……" } },
    { type = "interaction", category = "娱乐", id = "walk", weight = 20,
      fallback = { status = "action/peeking", mood = 8, energy = -1, say = "看看窗外转移心情……" } },
    { type = "interaction", category = "休息", id = "bath", weight = 15,
      fallback = { status = "action/footbath", mood = 12, energy = -3, say = "自己泡个脚放松下……" } },
    -- 瞬时安慰：想念用户（好感度门槛）
    { type = "instant", status = "action/sitting", mood = 5, energy = 0,
      say = "汝不在的时候……有点寂寞", weight = 10, require_favorability = 50 },
}

local BOREDOM_ACTIVITIES = {
    { type = "interaction", category = "娱乐", id = "music",
      fallback = { status = "action/listeningmusic", say = "听首歌~" } },
    { type = "interaction", category = "娱乐", id = "walk",
      fallback = { status = "action/peeking", say = "咦？外面有什么？" } },
    { type = "interaction", category = "娱乐", id = "gaming",
      fallback = { status = "action/playing_videogame", say = "来一局！" } },
    { type = "interaction", category = "休息", id = "nap",
      fallback = { status = "action/study_napping", say = "自己趴一会儿……" } },
}

-- ========== 决策规则 ==========

local function try_sleep(s)
    if s.energy >= 35 then return false end
    local slot = time_slot()
    if s.energy >= 15 and slot ~= "night" and slot ~= "evening" then return false end
    if not cooldown_ok("sleep", 300) then return false end

    local reason = pet.start_interaction("休息", "sleep")
    if reason == "ok" then
        mark_cooldown("sleep")
        log_decision("P0_sleep", "interaction=休息/sleep", s)
        return true
    end

    -- 回落：强制倒头睡
    if s.energy < 15 then
        hold_for(240)
        pet.set_status("action/sleeping")
        pet.add_stat("energy", 20)
        pet.say("撑不住了……自己睡了……")
        mark_status_cooldown("action/sleeping")
    else
        hold_for(120)
        pet.set_status("action/study_napping")
        pet.add_stat("energy", 10)
        pet.say("自己趴一会儿……")
        mark_status_cooldown("action/study_napping")
    end
    mark_cooldown("sleep")
    log_decision("P0_sleep", "fallback instant", s)
    return true
end

local function try_eat(s)
    if s.energy >= 45 then return false end
    if not cooldown_ok("eat", 120) then return false end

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
        if not pet.get_flag("_autonomy_starving") then
            pet.set_flag("_autonomy_starving", true)
            pet.say("饿了……但是仓库里没有吃的了……")
            pet.show_expression("annoyance")
            mark_cooldown("eat")
            log_decision("P1_eat", "no food complain", s)
        end
        return false
    end

    local food = random_pick(available)
    if not food then return false end

    if not pet.take_item(food.id, 1) then return false end

    local reason = pet.start_interaction("自主", "eat")
    if reason == "ok" then
        pet.set_flag("_autonomy_starving", false)
        mark_cooldown("eat")
        log_decision("P1_eat", "interaction=自主/eat item=" .. food.id, s)
        return true
    end

    -- 回落：原地吃掉
    pet.add_stat("energy", food.energy)
    pet.add_stat("mood", food.mood)
    pet.set_status("action/eating")
    pet.say(food.say)
    pet.set_flag("_autonomy_starving", false)
    hold_for(50)
    mark_cooldown("eat")
    mark_status_cooldown("action/eating")
    log_decision("P1_eat", "fallback instant item=" .. food.id, s)
    return true
end

local function try_comfort(s)
    if s.mood >= 30 then return false end
    if s.energy < 20 then return false end
    if not cooldown_ok("comfort", 180) then return false end

    local c = weighted_pick(COMFORTS, s.favorability or 0)
    if not c then return false end

    if c.type == "interaction" then
        local reason = pet.start_interaction(c.category, c.id)
        if reason == "ok" then
            mark_cooldown("comfort")
            log_decision("P2_comfort", "interaction=" .. c.category .. "/" .. c.id, s)
            return true
        end
        -- 失败走 fallback
        c = c.fallback
    end

    -- 瞬时兜底
    hold_for(90)
    pet.set_status(c.status)
    pet.add_stat("mood", c.mood)
    pet.add_stat("energy", c.energy)
    pet.say(c.say)
    mark_cooldown("comfort")
    mark_status_cooldown(c.status)
    log_decision("P2_comfort", "fallback instant status=" .. c.status, s)
    return true
end

local function try_nap(s)
    local slot = time_slot()
    if s.energy >= 35 then return false end
    if s.energy < 15 then return false end -- P0 处理
    if slot ~= "night" and slot ~= "evening" then return false end
    if not cooldown_ok("sleep", 300) then return false end

    local reason = pet.start_interaction("休息", "nap")
    if reason == "ok" then
        mark_cooldown("sleep")
        log_decision("P3_nap", "interaction=休息/nap", s)
        return true
    end

    -- 回落
    hold_for(120)
    pet.set_status("action/study_napping")
    pet.add_stat("energy", 10)
    pet.say("自己趴一会儿……")
    mark_cooldown("sleep")
    mark_status_cooldown("action/study_napping")
    log_decision("P3_nap", "fallback instant", s)
    return true
end

local function try_bored(s)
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

    -- 先筛出当前能启动的交互（这里只做简单库存检查，start_interaction 会二次校验）
    local avail = {}
    local n = 0
    for i = 1, #BOREDOM_ACTIVITIES do
        local a = BOREDOM_ACTIVITIES[i]
        local ok = true
        if a.id == "gaming" and pet.item_count("gamepad") <= 0 then ok = false end
        if ok then
            n = n + 1
            avail[n] = a
        end
    end

    local act = random_pick(avail)
    if not act then
        pet.set_num("_standing_since", 0)
        return false
    end

    if act.type == "interaction" then
        local reason = pet.start_interaction(act.category, act.id)
        if reason == "ok" then
            mark_cooldown("bored")
            pet.set_num("_standing_since", 0)
            log_decision("P4_bored", "interaction=" .. act.category .. "/" .. act.id, s)
            return true
        end
        act = act.fallback
    end

    -- 瞬时兜底
    hold_for(60)
    pet.set_status(act.status)
    pet.say(act.say)
    mark_cooldown("bored")
    mark_status_cooldown(act.status)
    pet.set_num("_standing_since", 0)
    log_decision("P4_bored", "fallback instant status=" .. act.status, s)
    return true
end

-- ========== 主循环 ==========

local function autonomy_check()
    if pet.is_interacting() then return end
    if is_holding() then return end

    local s = pet.get_stats()
    if type(s) ~= "table" then return end

    if try_sleep(s) then return end
    if try_eat(s) then return end
    if try_nap(s) then return end
    if try_comfort(s) then return end
    try_bored(s)
end

pet.on("tick", function(dt)
    autonomy_check()
end)

pet.on("startup", function()
    autonomy_check()
end)
