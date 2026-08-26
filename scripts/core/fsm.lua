-- Purpose: generic custom state machine framework (short performance sequences / long-term replacement of the daily state machine)
-- Content: Fsm.define/start/stop/transition/current/active; timeout transitions use pet.after,
--       on_tick uses pet.every; state nodes can be persisted via persist (pet.store) and restored after restart;
--       while active sets flag _fsm_active so the main state machine (state.lua) and autonomy yield;
--       when all FSMs stop, refreshes the main state machine cooldown (current state's _last_ timestamp + autonomy global cooldown restart)
-- Depends: pet.* (incl. after/every/cancel_timer/store_*) / Events (scripts/core/events.lua);
--       numeric for loops only (MoonSharp ipairs/pairs limitations)

Fsm = {}

local DEFS = {}        -- name -> def
local DEF_LIST = {}    -- name array (pairs unavailable, maintain an array copy)
local RUNTIME = {}     -- name -> { state, timer_id, beat_id, data, event_handles }
local ACTIVE = {}      -- array of running fsm names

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

-- ========== Definition ==========

-- def = {
--   states = { [id] = {
--     status = "action/xxx",        -- set_status on enter (optional)
--     timeout = seconds, next = "id", -- timed automatic transition (optional, requires pet.after)
--     on_enter = fn(ctx, from), on_exit = fn(ctx, to),   -- optional
--     on_tick = fn(ctx), tick_interval = seconds (default 1),  -- optional; returning a string = transition target
--     on_event = fn(ctx, event, ...),                    -- optional; returning a string = transition target
--   } },
--   initial = "id",                 -- initial state (required)
--   persist = true,                 -- write current node to pet.store, auto-restore after restart (optional)
--   events = { "chat", "hermes" },  -- list of events routed to on_event (optional)
-- }
function Fsm.define(name, def)
    if type(name) ~= "string" or type(def) ~= "table" or type(def.states) ~= "table" then
        pet.log(pet.t("log.fsm.invalid_def"))
        return false
    end
    if type(def.initial) ~= "string" or not def.states[def.initial] then
        pet.log(pet.t("log.fsm.no_initial"):gsub("{0}", tostring(name)))
        return false
    end
    DEFS[name] = def
    DEF_LIST[#DEF_LIST + 1] = name
    pet.log(pet.t("log.fsm.defined"):gsub("{0}", tostring(name)))
    return true
end

-- ========== State enter/exit ==========

local enter_state  -- forward declaration (do_exit and enter_state call each other)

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
        pet.log(pet.t("log.fsm.unknown_state"):gsub("{0}", tostring(name)):gsub("{1}", tostring(sid)))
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
    -- on_enter may already have transition/stop (re-entry); if state changed, don't schedule this state's timers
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

-- ========== Lifecycle ==========

function Fsm.start(name)
    local def = DEFS[name]
    if not def then
        pet.log(pet.t("log.fsm.undefined"):gsub("{0}", tostring(name)))
        return false
    end
    local r = rt(name)
    if r.state then return true end  -- already running
    local initial = def.initial
    if def.persist then
        local saved = pet.store_get("_fsm_" .. name)
        if type(saved) == "string" and def.states[saved] then
            initial = saved
        end
    end
    ACTIVE[#ACTIVE + 1] = name
    pet.set_flag("_fsm_active", true)
    -- Event routing: current state's on_event(ctx, event, ...); returning a string = transition target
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
        -- Refresh main state machine cooldown: set_status during the FSM does not fire status_changed,
        -- so _last_<status> and the autonomy global cooldown are stale; reset them all here
        -- to avoid the candidate framework jumping immediately on a stale cooldown and autonomy firing right away
        local cur = pet.get_status()
        if cur and cur ~= "" then
            pet.set_num("_last_" .. cur, pet.time_now())
        end
        pet.set_num("_autonomy_last_any", pet.time_now())
        pet.log(pet.t("log.fsm.all_stopped"))
    end
    return true
end

-- ========== Transition and query ==========

function Fsm.transition(name, sid)
    local def = DEFS[name]
    local r = rt(name)
    if not def or not r.state then
        pet.log(pet.t("log.fsm.not_running"):gsub("{0}", tostring(name)))
        return false
    end
    if not def.states[sid] then
        pet.log(pet.t("log.fsm.unknown_state"):gsub("{0}", tostring(name)):gsub("{1}", tostring(sid)))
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

-- ========== Restart recovery ==========

pet.on("startup", function()
    for i = 1, #DEF_LIST do
        local name = DEF_LIST[i]
        local def = DEFS[name]
        if def.persist then
            local saved = pet.store_get("_fsm_" .. name)
            if type(saved) == "string" and def.states[saved] then
                pet.log(pet.t("log.fsm.restored"):gsub("{0}", tostring(name)):gsub("{1}", tostring(saved)))
                Fsm.start(name)
            end
        end
    end
end)
