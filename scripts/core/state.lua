-- 用途：桌宠核心逻辑
-- 内容：评分制状态机 get_status（系数累加 + 粘性防抖 + 随机抖动）
--        每个候选动作自带 mood（心情图标）和 say（台词池），状态切换/停留闲聊由 C# StateMachine 触发
-- 依赖：pet 相关 API；返回值 {status=, mood=, say=} 兼容旧纯 string 返回

local CANDIDATES = {
    {
        status = "action/sleeping", mood = "annoyance",
        say = { "撑不住了……先睡了", "晚安……", "好累，休息一下" },
        score = function(s)
            return (100 - s.energy) * 0.8
                + (s.energy <= 10 and 500 or 0)
        end
    },
    {
        status = "action/sitting", mood = "boredom",
        say = { "坐一会儿吧", "歇会儿……" },
        score = function(s)
            return math.max(0, 100 - s.energy) * 1.2
                + (s.energy <= 30 and 300 or 0)
        end
    },
    {
        status = "action/feelingbad", mood = "annoyance",
        say = { "身体不太舒服……", "头好昏……" },
        score = function(s)
            return math.max(0, 20 - s.mood) * 40
                + math.max(0, 15 - s.energy) * 5
        end
    },
    {
        status = "action/feelingdown", mood = "boredom",
        say = { "有点没精神……", "唉……", "无聊透顶" },
        score = function(s)
            return math.max(0, 40 - s.mood) * 4
        end
    },
    {
        status = "action/drinking_tea", mood = "smile",
        say = { "泡杯茶歇一会儿~", "喝茶放松一下" },
        score = function(s)
            return (s.energy >= 40 and 20 or 0)
                + math.max(0, 60 - s.mood) * 0.8
        end
    },
    {
        status = "action/readingbook", mood = "smile",
        say = { "看会儿书吧", "学点新知识~" },
        score = function(s)
            return (s.mood >= 40 and 15 or 0)
                + (s.energy >= 40 and 15 or 0)
                + math.max(0, s.favorability) * 0.1
        end
    },
    {
        status = "action/eating", mood = "happiness",
        say = { "好吃的！", "补充能量~" },
        score = function(s)
            return math.max(0, s.energy - 60) * 1.0
                + math.max(0, s.mood - 60) * 1.0
        end
    },
    {
        status = "action/feelinghigh", mood = "happiness",
        say = { "今天状态超好！", "开心到飞起~" },
        score = function(s)
            return (s.energy >= 85 and s.mood >= 80 and 180 or 0)
                + math.max(0, s.mood - 70) * 0.8
        end
    },
    {
        status = "action/peeking", mood = "joy",
        say = { "咦？那是什么？", "看看那边~" },
        score = function(s)
            return (s.mood >= 70 and 50 or 0)
                + (s.energy >= 50 and 15 or 0)
                + math.max(0, s.favorability - 20) * 0.3
        end
    },
    {
        status = "action/footbath", mood = "smile",
        say = { "泡泡脚真舒服~", "放松一下jiojio" },
        score = function(s)
            return (s.energy <= 70 and s.mood >= 40 and 40 or 0)
                + math.max(0, 80 - s.energy) * 0.5
        end
    },
    {
        status = "action/listeningmusic", mood = "smile",
        say = { "听首歌~", "音乐时间" },
        score = function(s)
            return (s.mood >= 50 and 30 or 0)
                + (s.energy >= 40 and 10 or 0)
        end
    },
    {
        status = "action/playing_videogame", mood = "joy",
        say = { "来一局！", "这把稳了" },
        score = function(s)
            return (s.mood >= 60 and s.energy >= 60 and 35 or 0)
        end
    },
    {
        status = "action/working_leafets", mood = "boredom",
        say = { "发传单去了……", "打工赚钱" },
        score = function(s)
            return (s.energy >= 30 and s.money <= 50 and 25 or 0)
        end
    },
    {
        status = "action/study_napping", mood = "boredom",
        say = { "学累了，打个盹", "假装在学习" },
        score = function(s)
            return (s.energy <= 55 and s.mood >= 30 and 35 or 0)
        end
    },
    {
        status = "action/standing",
        say = { "随便站站", "发呆中" },
        score = function(s)
            return 25
        end
    }
}

function get_status(stats, flags, current, opts)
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
        local sc = c.score(stats)
        if c.status == current then
            sc = sc + sticky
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
    if best and best.say and #best.say > 0 then
        result.say = best.say[math.random(#best.say)]
    end
    return result
end

pet.on("startup", function()
    pet.say("desq 启动完成")
end)

pet.on("status_changed", function(status)
    -- 状态切换钩子（如需额外副作用可在此注册）
end)

pet.register_menu("打招呼", function()
    pet.say("你好呀")
    pet.show_expression("joy")
end)
