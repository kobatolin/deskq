-- 用途：通用自定义状态机框架（短期演出序列 / 长期替代日常状态机）
-- 内容：Fsm.define/start/stop/transition/current/active；timeout 转移走 pet.after，
--       on_tick 走 pet.every；状态节点可经 persist 持久化（pet.store）重启恢复；
--       激活期间置 flag _fsm_active 让主状态机（state.lua）与 autonomy 让位，
--       全部停止时刷新主状态机冷却（当前状态 _last_ 时间戳 + autonomy 全局冷却重启）
-- 依赖：pet.*（含 after/every/cancel_timer/store_*）/ Events（scripts/core/events.lua）；
--       全部用 numeric for 遍历（MoonSharp ipairs/pairs 限制）

Fsm = {}

local DEFS = {}        -- name -> def
local DEF_LIST = {}    -- name 数组（pairs 不可用，维护数组副本）
local RUNTIME = {}     -- name -> { state, timer_id, beat_id, data, event_handles }
local ACTIVE = {}      -- 运行中的 fsm name 数组

local function rt(name)
    local r = RUNTIME[name]
    if not r then
        r = { state = nil, timer_id = 0, beat_id = 0, data = {}, event_handles = {} }
        RUNTIME[name] = r
    end
    return r
end

local function make_ctx(name)
    return { name = name, data = rt(name).data }
end

local function active_index(name)
    for i = 1, #ACTIVE do
        if ACTIVE[i] == name then return i end
    end
    return 0
end

-- ========== 定义 ==========

-- def = {
--   states = { [id] = {
--     status = "action/xxx",        -- 进入时 set_status（可选）
--     timeout = 秒, next = "id",     -- 定时自动转移（可选，需 pet.after）
--     on_enter = fn(ctx, from), on_exit = fn(ctx, to),   -- 可选
--     on_tick = fn(ctx), tick_interval = 秒（默认 1），  -- 可选；返回字符串 = 转移目标
--     on_event = fn(ctx, event, ...),                    -- 可选；返回字符串 = 转移目标
--   } },
--   initial = "id",                 -- 初始状态（必填）
--   persist = true,                 -- 当前节点写 pet.store，重启后自动恢复（可选）
--   events = { "chat", "hermes" },  -- 要路由给 on_event 的事件清单（可选）
-- }
function Fsm.define(name, def)
    if type(name) ~= "string" or type(def) ~= "table" or type(def.states) ~= "table" then
        pet.log("fsm: 非法定义，跳过")
        return false
    end
    if type(def.initial) ~= "string" or not def.states[def.initial] then
        pet.log("fsm: " .. name .. " 缺少有效 initial，跳过")
        return false
    end
    DEFS[name] = def
    DEF_LIST[#DEF_LIST + 1] = name
    pet.log("fsm: 已定义 " .. name)
    return true
end

-- ========== 状态进出 ==========

local enter_state  -- 前向声明（do_exit 与 enter_state 互相调用）

local function do_exit(name, def, to)
    local r = rt(name)
    if not r.state then return end
    if r.timer_id > 0 then pet.cancel_timer(r.timer_id) r.timer_id = 0 end
    if r.beat_id > 0 then pet.cancel_timer(r.beat_id) r.beat_id = 0 end
    local st = def.states[r.state]
    if st and st.on_exit then
        st.on_exit(make_ctx(name), to)
    end
end

enter_state = function(name, def, sid, from)
    local r = rt(name)
    local st = def.states[sid]
    if not st then
        pet.log("fsm: " .. name .. " 未知状态 " .. sid)
        return
    end
    r.state = sid
    if def.persist then
        pet.store_set("_fsm_" .. name, sid)
    end
    if st.status then
        pet.set_status(st.status)
    end
    if st.on_enter then
        st.on_enter(make_ctx(name), from)
    end
    -- on_enter 里可能已 transition/stop（重入），状态变了就不再调度本状态的定时器
    if r.state ~= sid then return end
    if st.timeout and st.next then
        r.timer_id = pet.after(st.timeout, function()
            if rt(name).state == sid then
                Fsm.transition(name, st.next)
            end
        end)
    end
    if st.on_tick then
        r.beat_id = pet.every(st.tick_interval or 1, function()
            if rt(name).state ~= sid then return end
            local target = st.on_tick(make_ctx(name))
            if type(target) == "string" then
                Fsm.transition(name, target)
            end
        end)
    end
end

-- ========== 生命周期 ==========

function Fsm.start(name)
    local def = DEFS[name]
    if not def then
        pet.log("fsm: 未定义 " .. name)
        return false
    end
    local r = rt(name)
    if r.state then return true end  -- 已在运行
    local initial = def.initial
    if def.persist then
        local saved = pet.store_get("_fsm_" .. name)
        if type(saved) == "string" and def.states[saved] then
            initial = saved
        end
    end
    ACTIVE[#ACTIVE + 1] = name
    pet.set_flag("_fsm_active", true)
    -- 事件路由：当前状态的 on_event(ctx, event, ...)，返回字符串 = 转移目标
    if type(def.events) == "table" then
        for i = 1, #def.events do
            local ev = def.events[i]
            local h = Events.on(ev, function(...)
                local rr = rt(name)
                local cur = rr.state and DEFS[name].states[rr.state]
                if cur and cur.on_event then
                    local target = cur.on_event(make_ctx(name), ev, ...)
                    if type(target) == "string" then
                        Fsm.transition(name, target)
                    end
                end
            end)
            r.event_handles[#r.event_handles + 1] = { event = ev, handle = h }
        end
    end
    pet.log("fsm: start " .. name .. " -> " .. initial)
    enter_state(name, def, initial, nil)
    return true
end

function Fsm.stop(name)
    local def = DEFS[name]
    local r = rt(name)
    if not r.state then return false end
    if def then
        do_exit(name, def, nil)
    end
    r.state = nil
    if def and def.persist then
        pet.store_delete("_fsm_" .. name)
    end
    for i = 1, #r.event_handles do
        Events.off(r.event_handles[i].event, r.event_handles[i].handle)
    end
    r.event_handles = {}
    local idx = active_index(name)
    if idx > 0 then table.remove(ACTIVE, idx) end
    pet.log("fsm: stop " .. name)
    if #ACTIVE == 0 then
        pet.set_flag("_fsm_active", false)
        -- 刷新主状态机冷却：FSM 期间的 set_status 不触发 status_changed，
        -- _last_<status> 与 autonomy 全局冷却都已过期，这里统一重置，
        -- 避免交还后候选框架按陈旧冷却立即跳变、autonomy 立即触发
        local cur = pet.get_status()
        if cur and cur ~= "" then
            pet.set_num("_last_" .. cur, pet.time_now())
        end
        pet.set_num("_autonomy_last_any", pet.time_now())
        pet.log("fsm: 全部停止，主状态机/自主决策冷却已刷新")
    end
    return true
end

-- ========== 转移与查询 ==========

function Fsm.transition(name, sid)
    local def = DEFS[name]
    local r = rt(name)
    if not def or not r.state then
        pet.log("fsm: " .. name .. " 未运行，无法转移")
        return false
    end
    if not def.states[sid] then
        pet.log("fsm: " .. name .. " 未知状态 " .. sid)
        return false
    end
    if r.state == sid then return true end
    local from = r.state
    do_exit(name, def, sid)
    enter_state(name, def, sid, from)
    pet.log("fsm: " .. name .. " " .. from .. " -> " .. sid)
    return true
end

function Fsm.current(name)
    return rt(name).state
end

function Fsm.active(name)
    return active_index(name) > 0
end

-- ========== 重启恢复 ==========

pet.on("startup", function()
    for i = 1, #DEF_LIST do
        local name = DEF_LIST[i]
        local def = DEFS[name]
        if def.persist then
            local saved = pet.store_get("_fsm_" .. name)
            if type(saved) == "string" and def.states[saved] then
                pet.log("fsm: 恢复持久状态机 " .. name .. " @ " .. saved)
                Fsm.start(name)
            end
        end
    end
end)
