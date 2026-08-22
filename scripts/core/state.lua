-- 用途：桌宠核心状态机 v2
-- 内容：评分制 get_status，支持时段权重、冷却机制、好感度分层台词
-- 依赖：pet 相关 API；返回值 {status=, mood=, say=}
-- 注意：本工程 MoonSharp 环境在函数内访问 pcall 似乎解析为 nil（已踩坑），因此全部用裸 API 调用

-- ========== 工具函数 ==========

local function now_hour()
    return pet.time_hour()
end

local function time_slot(h)
    h = h or now_hour()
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

-- ========== 时段权重表 ==========
-- 结构：{slot, {{keyword, bonus}, ...}}，用 numeric for 遍历
local TIME_WEIGHTS = {
    morning   = { {"sleeping", -200}, {"study", 30}, {"working", 20}, {"eating", 40}, {"playing", -10} },
    afternoon = { {"sleeping", -100}, {"playing", 20}, {"working", 30}, {"eating", 20} },
    evening   = { {"sleeping", 10}, {"playing", 30}, {"eating", 30}, {"footbath", 20}, {"listeningmusic", 20} },
    night     = { {"sleeping", 80}, {"study", -20}, {"playing", -30}, {"working", -50}, {"footbath", 30} },
}

local function time_bonus(status, slot)
    slot = slot or time_slot()
    local weights = TIME_WEIGHTS[slot]
    if not weights then return 0 end
    for i = 1, #weights do
        local entry = weights[i]
        if string.find(status, entry[1], 1, true) then
            return entry[2]
        end
    end
    return 0
end

-- ========== 候选动作表 ==========
local CANDIDATES = {
    {
        status = "action/sleeping", mood = "annoyance",
        cooldown_sec = 120,
        say = {
            default = { "撑不住了……先睡了", "晚安……", "好累，休息一下" },
            know = { "今天也辛苦了，先睡吧", "眼皮好重……" },
            friend = { "抱……抱枕……zzz", "梦里见啦~" },
            love = { "一起睡好不好……", "枕着尾巴睡最舒服了……zzz" }
        },
        score = function(s, f)
            local sc = (100 - s.energy) * 0.8
            if s.energy <= 10 then sc = sc + 500 end
            if s.energy <= 25 then sc = sc + 100 end
            if time_slot() == "night" then sc = sc + 40 end
            return sc
        end
    },
    {
        status = "action/sitting", mood = "boredom",
        cooldown_sec = 30,
        say = {
            default = { "坐一会儿吧", "歇会儿……" },
            know = { "腿麻了……", "坐下喘口气" },
            friend = { "椅子的温度刚刚好~", "瘫.jpg" },
            love = { "要一起坐吗？挤挤~", "腿上空空的……" }
        },
        score = function(s, f)
            local sc = math.max(0, 100 - s.energy) * 1.0
            if s.energy <= 30 then sc = sc + 200 end
            if s.energy <= 15 then sc = sc + 100 end
            if s.energy >= 40 and s.mood <= 30 then sc = sc + 20 end
            return sc
        end
    },
    {
        status = "action/feelingbad", mood = "annoyance",
        cooldown_sec = 90,
        say = {
            default = { "身体不太舒服……", "头好昏……" },
            know = { "是不是着凉了……", "有点反胃……" },
            friend = { "需要抱抱……", "想喝热的东西……" },
            love = { "汝不在的时候……更难受了", "要摸摸头才会好……" }
        },
        score = function(s, f)
            local sc = math.max(0, 20 - s.mood) * 35
            sc = sc + math.max(0, 15 - s.energy) * 4
            if f and f.sick then sc = sc + 200 end
            return sc
        end
    },
    {
        status = "action/feelingdown", mood = "boredom",
        cooldown_sec = 60,
        say = {
            default = { "有点没精神……", "唉……", "无聊透顶" },
            know = { "今天提不起劲……", "什么都不想做" },
            friend = { "想找人聊聊天……", "发呆中，勿扰" },
            love = { "汝不陪我的话……会更低落的", "想被汝摸摸……" }
        },
        score = function(s, f)
            return math.max(0, 40 - s.mood) * 3.5
        end
    },
    {
        status = "action/drinking_tea", mood = "smile",
        cooldown_sec = 60,
        say = {
            default = { "泡杯茶歇一会儿~", "喝茶放松一下" },
            know = { "这茶还不错的样子", "咕噜咕噜……" },
            friend = { "汝要一起喝吗？", " tea time ~" },
            love = { "这杯给汝……骗汝的，我自己喝~", "汝嘴角沾了茶叶哦" }
        },
        score = function(s, f)
            local sc = 0
            if s.energy >= 40 then sc = sc + 20 end
            sc = sc + math.max(0, 60 - s.mood) * 0.7
            local slot = time_slot()
            if slot == "afternoon" or slot == "evening" then sc = sc + 15 end
            return sc
        end
    },
    {
        status = "action/readingbook", mood = "smile",
        cooldown_sec = 45,
        say = {
            default = { "看会儿书吧", "学点新知识~" },
            know = { "这本书有点意思", "记个笔记……" },
            friend = { "汝推荐的书看完了哦", "知识就是力量~" },
            love = { "给汝念一段？……算了汝会睡着的", "书里写的还不如汝有趣" }
        },
        score = function(s, f)
            local sc = 0
            if s.mood >= 40 then sc = sc + 15 end
            if s.energy >= 40 then sc = sc + 15 end
            sc = sc + math.max(0, s.favorability) * 0.08
            local slot = time_slot()
            if slot == "morning" or slot == "afternoon" then sc = sc + 15 end
            return sc
        end
    },
    {
        status = "action/eating", mood = "happiness",
        cooldown_sec = 90,
        say = {
            default = { "好吃的！", "补充能量~" },
            know = { "这顿不错~", "肚子终于不叫了" },
            friend = { "分汝一口？……不", "好吃到摇尾巴~" },
            love = { "啊——张嘴~……骗汝的", "汝喂的才最好吃" }
        },
        score = function(s, f)
            local sc = math.max(0, 70 - s.energy) * 0.8
            sc = sc + math.max(0, s.mood - 40) * 0.5
            local slot = time_slot()
            if slot == "morning" then sc = sc + 30 end
            if slot == "afternoon" then sc = sc + 20 end
            if slot == "evening" then sc = sc + 40 end
            return sc
        end
    },
    {
        status = "action/feelinghigh", mood = "happiness",
        cooldown_sec = 45,
        say = {
            default = { "今天状态超好！", "开心到飞起~" },
            know = { "嘿嘿~心情不错", "想唱歌~" },
            friend = { "来high five！", "今天诸事皆宜~" },
            love = { "因为汝在所以开心~", "想转圈圈~" }
        },
        score = function(s, f)
            local sc = 0
            if s.energy >= 85 and s.mood >= 80 then sc = sc + 160 end
            sc = sc + math.max(0, s.mood - 70) * 0.7
            sc = sc + math.max(0, s.favorability - 30) * 0.3
            if f and f.just_bathed then sc = sc + 15 end
            local slot = time_slot()
            if slot == "night" then sc = sc - 30 end
            return sc
        end
    },
    {
        status = "action/peeking", mood = "joy",
        cooldown_sec = 30,
        say = {
            default = { "咦？那是什么？", "看看那边~" },
            know = { "那边有动静……", "什么东西在发光？" },
            friend = { "汝在看什么？让我也看看~", "好奇宝宝上线" },
            love = { "汝在看别的？……吃醋了", "发现汝偷看我~" }
        },
        score = function(s, f)
            local sc = 0
            if s.mood >= 70 then sc = sc + 45 end
            if s.energy >= 50 then sc = sc + 12 end
            sc = sc + math.max(0, s.favorability - 20) * 0.25
            if time_slot() == "afternoon" then sc = sc + 15 end
            return sc
        end
    },
    {
        status = "action/footbath", mood = "smile",
        cooldown_sec = 100,
        say = {
            default = { "泡泡脚真舒服~", "放松一下jiojio" },
            know = { "水温刚刚好~", "jiojio 酥了……" },
            friend = { "汝也来泡？脚伸过来~", "泡脚是最廉价的幸福" },
            love = { "帮汝捏捏肩？……先泡脚", "jiojio 泡软了好捏~" }
        },
        score = function(s, f)
            local sc = 0
            if s.energy <= 70 and s.mood >= 40 then sc = sc + 35 end
            sc = sc + math.max(0, 80 - s.energy) * 0.4
            local slot = time_slot()
            if slot == "evening" or slot == "night" then sc = sc + 25 end
            return sc
        end
    },
    {
        status = "action/listeningmusic", mood = "smile",
        cooldown_sec = 60,
        say = {
            default = { "听首歌~", "音乐时间" },
            know = { "这首旋律不错", "节奏感~" },
            friend = { "汝歌单借我~", "一起听？戴耳机~" },
            love = { "这首歌像汝……", "汝的声音比歌好听" }
        },
        score = function(s, f)
            local sc = 0
            if s.mood >= 50 then sc = sc + 28 end
            if s.energy >= 40 then sc = sc + 8 end
            local slot = time_slot()
            if slot == "evening" or slot == "night" then sc = sc + 15 end
            return sc
        end
    },
    {
        status = "action/playing_videogame", mood = "joy",
        cooldown_sec = 60,
        say = {
            default = { "来一局！", "这把稳了" },
            know = { "操作拉满~", "速通！", "Rage quit……才怪" },
            friend = { "带汝飞？手柄借我", "这局输了就睡觉" },
            love = { "双人模式~汝当2P", "输了的人亲赢家一口~" }
        },
        score = function(s, f)
            local sc = 0
            if s.mood >= 60 and s.energy >= 60 then sc = sc + 32 end
            local slot = time_slot()
            if slot == "afternoon" or slot == "evening" then sc = sc + 10 end
            if slot == "morning" then sc = sc - 10 end
            return sc
        end
    },
    {
        status = "action/working_leafets", mood = "boredom",
        cooldown_sec = 90,
        say = {
            default = { "发传单去了……", "打工赚钱" },
            know = { "为了生活……", "努力搬砖" },
            friend = { "赚钱买好吃的~", "这单干完就休息" },
            love = { "赚够钱给汝买礼物……", "为了我们的未来……" }
        },
        score = function(s, f)
            local sc = 0
            if s.energy >= 35 and s.money <= 80 then sc = sc + 22 end
            if s.energy >= 35 and s.money <= 30 then sc = sc + 40 end
            local slot = time_slot()
            if slot == "morning" or slot == "afternoon" then sc = sc + 10 end
            if slot == "night" then sc = sc - 20 end
            return sc
        end
    },
    {
        status = "action/study_napping", mood = "boredom",
        cooldown_sec = 50,
        say = {
            default = { "学累了，打个盹", "假装在学习" },
            know = { "知识它不进脑子……", "书看着看着就困了" },
            friend = { "这题我会……zzz", "学习五分钟，睡觉两小时" },
            love = { "汝教我的话……可能学得进去", "被汝盯着没法偷懒……" }
        },
        score = function(s, f)
            local sc = 0
            if s.energy <= 55 and s.mood >= 30 then sc = sc + 30 end
            if s.energy <= 40 then sc = sc + 20 end
            if time_slot() == "afternoon" then sc = sc + 15 end
            return sc
        end
    },
    {
        status = "action/standing",
        cooldown_sec = 15,
        say = {
            default = { "随便站站", "发呆中", "……" },
            know = { "站累了……", "思考狐生" },
            friend = { "在想中午吃什么~", "待机中，可随时唤醒" },
            love = { "在等汝跟我说话……", "汝不看我的时候……我也在看汝" }
        },
        score = function(s, f)
            return 18
        end
    }
}

-- ========== 主函数 ==========

function get_status(stats, flags, current, opts)
    -- 自主决策 hold 锁：autonomy.lua 执行后锁定一段时间，防止 StateMachine 立即覆盖
    local hold_until = pet.get_num("_autonomy_hold_until")
    if type(hold_until) == "number" and pet.time_now() < hold_until then
        return { status = current ~= "" and current or "action/standing" }
    end

    local sticky = 12
    local jitter = 8
    if type(opts) == "table" then
        if type(opts.sticky) == "number" then sticky = opts.sticky end
        if type(opts.jitter) == "number" then jitter = opts.jitter end
    end

    current = current or ""
    local slot = time_slot()

    local best = nil
    local bestScore = -math.huge

    for i = 1, #CANDIDATES do
        local c = CANDIDATES[i]
        local sc = c.score(stats, flags)

        if c.status == current then
            sc = sc + sticky
        end

        sc = sc + time_bonus(c.status, slot)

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

pet.register_menu("当前时段", function()
    local slot = time_slot()
    local names = { morning = "早晨", afternoon = "下午", evening = "晚上", night = "深夜" }
    pet.say("现在是" .. (names[slot] or "未知时段") .. "~")
end)

pet.register_menu("撒娇", function()
    local says = {
        "汝在忙吗？",
        "陪陪我嘛~",
        "尾巴摇得好累……",
        "汝不理我的话，我就要捣乱了~"
    }
    pet.say(says[math.random(#says)])
    pet.show_expression("love")
    pet.add_stat("favorability", 1)
end)

pet.register_menu("摸摸头", function()
    local says = {
        "呜……好舒服~",
        "耳朵被碰到了……！",
        "再摸一下嘛~",
        "汝的手……暖暖的……"
    }
    pet.say(says[math.random(#says)])
    pet.show_expression("happiness")
    pet.add_stat("mood", 5)
    pet.add_stat("favorability", 2)
end)

pet.register_menu("喂食", function()
    local count = pet.item_count("onigiri")
    if count > 0 then
        pet.take_item("onigiri", 1)
        pet.add_stat("energy", 15)
        pet.add_stat("mood", 5)
        pet.set_status("action/eating")
        pet.say("啊呜啊呜……饭团真好吃~")
    else
        pet.say("仓库里没有饭团了……汝去买嘛~")
        pet.show_expression("annoyance")
    end
end)

pet.register_menu("打招呼", function()
    pet.say("你好呀")
    pet.show_expression("joy")
end)
