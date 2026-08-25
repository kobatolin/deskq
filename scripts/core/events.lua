-- 用途：增强事件总线（priority / once / filter）
-- 内容：Events.on / Events.off；对 pet.on 的包装——同一事件只向 C# 注册一次真实 handler，
--       内部按 priority 升序派发（数字小者先执行，默认 100），once 触发后自动注销，
--       filter 返回 false 则跳过该 handler。存量 pet.on 直调不受影响，两套可混用
-- 依赖：pet.on / pet.log；全部用 numeric for 遍历（MoonSharp ipairs/pairs 限制）

Events = {}

-- event -> handler 数组 { fn, priority, once, filter }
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

-- 注册钩子。opts 可选：{ priority = 数字（小者先，默认 100）, once = bool, filter = fn }
-- 返回 handle，供 Events.off 注销
function Events.on(event, fn, opts)
    if type(event) ~= "string" or type(fn) ~= "function" then
        pet.log("events: 非法注册，跳过")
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

-- 注销（handle 为 Events.on 返回值）。返回是否找到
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

-- 某事件当前注册的 handler 数（调试用）
function Events.count(event)
    local list = REGISTRY[event]
    return list and #list or 0
end
