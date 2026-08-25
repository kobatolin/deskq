-- 用途：桌宠核心状态机 v3（插件化框架）
-- 内容：提供 register_action_candidate / time_slot 等全局 API；get_status 遍历插件注册的状态候选
-- 依赖：pet.* API；全部用裸 API 调用，避免 MoonSharp 函数内 pcall 解析为 nil 的问题

-- ========== 工具函数 ==========

function time_slot(h)
    h = h or pet.time_hour()
    if h >= 5 and h < 11 then return "morning" end
    if h >= 11 and h < 17 then return "afternoon" end
    if h >= 17 and h < 22 then return "evening" end
    return "night"
end

-- 冷却检查：如果该状态上次切换在 N 秒内，大幅降权
local function cooldown_penalty(status, seconds)
    seconds = seconds or 60
    local last = pet.get_num("_last_" .. status)
    if last then
        local now = pet.time_now()
        if now - last < seconds then
            return -500
        end
    end
    return 0
end

-- 台词选择：按好感度分层 > 默认，并用 numeric for 遍历（避免 MoonSharp ipairs/pairs 问题）
local TIER_ORDER = { "default", "know", "friend", "love" }
local function pick_say(pool, favorability)
    favorability = favorability or 0
    local tier = "default"
    if favorability >= 70 then tier = "love"
    elseif favorability >= 40 then tier = "friend"
    elseif favorability >= 15 then tier = "know"
    end

    local candidates = {}
    local n = 0
    local function append(list)
        if not list then return end
        for j = 1, #list do
            n = n + 1
            candidates[n] = list[j]
        end
    end

    append(pool[tier])
    for i = 1, #TIER_ORDER do
        local t = TIER_ORDER[i]
        if t ~= tier then append(pool[t]) end
    end

    if n == 0 then return nil end
    return candidates[math.random(n)]
end

-- ========== 候选注册表 ==========

local CANDIDATES = {}

function register_action_candidate(def)
    if type(def) ~= "table" then
        pet.log("state: 无效的候选定义")
        return
    end
    if type(def.status) ~= "string" then
        pet.log("state: 候选缺少 status 字段，跳过")
        return
    end
    if type(def.score) ~= "function" then
        pet.log("state: 候选 " .. def.status .. " 缺少 score 函数，跳过")
        return
    end
    CANDIDATES[#CANDIDATES + 1] = def
end

-- ========== 主函数 ==========

function get_status(stats, flags, current, opts)
    -- 自定义 FSM 接管：候选框架休眠，状态由 Fsm 框架经 pet.set_status 驱动
    if pet.get_flag("_fsm_active") then
        return { status = current ~= "" and current or "action/standing" }
    end

    -- 自主决策 hold 锁：autonomy 执行后锁定一段时间，防止 StateMachine 立即覆盖
    local hold_until = pet.get_num("_autonomy_hold_until")
    if type(hold_until) == "number" and pet.time_now() < hold_until then
        return { status = current ~= "" and current or "action/standing" }
    end

    -- 自主交互完成后强制回到 idle（只执行一次）
    if pet.get_flag("_autonomy_return_idle") then
        pet.set_flag("_autonomy_return_idle", false)
        return { status = "action/standing" }
    end

    local sticky = 12
    local jitter = 8
    if type(opts) == "table" then
        if type(opts.sticky) == "number" then sticky = opts.sticky end
        if type(opts.jitter) == "number" then jitter = opts.jitter end
    end

    current = current or ""

    local best = nil
    local bestScore = -math.huge

    for i = 1, #CANDIDATES do
        local c = CANDIDATES[i]
        local sc = c.score(stats, flags)

        if c.status == current then
            sc = sc + sticky
        end

        if c.status ~= current and c.cooldown_sec then
            sc = sc + cooldown_penalty(c.status, c.cooldown_sec)
        end

        sc = sc + math.random() * jitter

        if sc > bestScore then
            bestScore = sc
            best = c
        end
    end

    local result = { status = best and best.status or "action/standing" }
    if best and best.mood then
        result.mood = best.mood
    end
    if best and best.say then
        result.say = pick_say(best.say, stats.favorability)
    end
    return result
end

-- ========== 事件钩子 ==========

pet.on("startup", function()
    pet.log("state: 已注册 " .. #CANDIDATES .. " 个 action 候选")

    local slot = time_slot()
    local greetings = {
        morning = { "早安~", "新的一天开始了", "早上好，今天也要加油~" },
        afternoon = { "下午好~", "午后的阳光刚好", "下午也要元气满满~" },
        evening = { "晚上好~", "晚饭吃了吗？", "夜晚才是狐狸的时间~" },
        night = { "还没睡吗？", "深夜的狐火……", "晚安前的问候~" }
    }
    local pool = greetings[slot] or greetings.morning
    pet.say(pool[math.random(#pool)])
end)

pet.on("status_changed", function(status)
    pet.set_num("_last_" .. status, pet.time_now())
end)
