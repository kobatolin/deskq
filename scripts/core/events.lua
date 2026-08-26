-- Purpose: enhanced event bus (priority / once / filter)
-- Content: Events.on / Events.off; a wrapper around pet.on -- registers only one real handler per event with C#,
--       dispatches internally in ascending priority order (smaller number runs first, default 100), auto-unregisters once handlers after firing,
--       skips a handler when its filter returns false. Existing direct pet.on calls are unaffected; both styles can be mixed
-- Depends: pet.on / pet.log; numeric for loops only (MoonSharp ipairs/pairs limitations)

Events = {}

-- event -> handler array { fn, priority, once, filter }
local REGISTRY = {}

local function dispatch(event, ...)
    local list = REGISTRY[event]
    if not list then return end
    local i = 1
    while i <= #list do
        local h = list[i]
        local pass = true
        if h.filter then
            pass = h.filter(...)
        end
        if pass then
            h.fn(...)
        end
        if h.once then
            table.remove(list, i)
        else
            i = i + 1
        end
    end
end

-- Register a hook. opts optional: { priority = number (smaller runs first, default 100), once = bool, filter = fn }
-- Returns a handle for Events.off to unregister
function Events.on(event, fn, opts)
    if type(event) ~= "string" or type(fn) ~= "function" then
        pet.log(pet.t("log.events.invalid"))
        return nil
    end
    opts = opts or {}
    local list = REGISTRY[event]
    if not list then
        list = {}
        REGISTRY[event] = list
        pet.on(event, function(...)
            dispatch(event, ...)
        end)
    end
    local h = {
        fn = fn,
        priority = tonumber(opts.priority) or 100,
        once = opts.once == true,
        filter = opts.filter,
    }
    local pos = #list + 1
    for i = 1, #list do
        if h.priority < list[i].priority then
            pos = i
            break
        end
    end
    table.insert(list, pos, h)
    return h
end

-- Unregister (handle is the value returned by Events.on). Returns whether it was found
function Events.off(event, handle)
    local list = REGISTRY[event]
    if not list or not handle then return false end
    for i = 1, #list do
        if list[i] == handle then
            table.remove(list, i)
            return true
        end
    end
    return false
end

-- Number of handlers currently registered for an event (for debugging)
function Events.count(event)
    local list = REGISTRY[event]
    return list and #list or 0
end
