-- 用途：插件 - action/drinking_tea
-- Purpose: plugin - action/drinking_tea
-- 内容：状态描述（lang/ status_desc）、表情偏移、状态机候选（say 走 lang/ say.<tier>）、self/drink 交互与 P1_drink 自治规则（含 DRINKS 表）
-- Content: status description (lang/ status_desc), expression offset, state machine candidate (say via lang/ say.<tier>), self/drink interaction and P1_drink autonomy rule (includes DRINKS table)
-- i18n：drink 交互的 title/start_say.<tier>/end_say.<tier>/interrupt_say 走本目录 lang/ bare key 约定
-- i18n: the drink interaction's title/start_say.<tier>/end_say.<tier>/interrupt_say use this directory's lang/ bare key convention

pet.register_status_desc("action/drinking_tea")
pet.register_expression_offset("action/drinking_tea", -104, 50)

local SAY = {
    default = pet.t_list(".say.default"),
    know = pet.t_list(".say.know"),
    friend = pet.t_list(".say.friend"),
    love = pet.t_list(".say.love")
}

register_action_candidate({
    status = "action/drinking_tea", mood = "smile",
    cooldown_sec = 60,
    say = SAY,
    score = function(s, f)
        local sc = 0
        if s.energy >= 40 then sc = sc + 20 end
        -- 口渴时想喝茶
        -- Craves tea when thirsty
        sc = sc + math.max(0, 60 - (s.thirst or 50)) * 1.0
        sc = sc + math.max(0, 60 - s.mood) * 0.7
        local slot = time_slot()
        if slot == "afternoon" or slot == "evening" then sc = sc + 15 end
        return sc
    end
})

local PARCHED_SAY = pet.t(".parched_say")

pet.register_interaction("self", {
    id = "drink",
    duration = 10,
    interruptible = true,
    status = "action/drinking_tea",
    effects = { thirst = 15, mood = 5 },
    interrupt_penalty = { thirst = -3 },
    start_emotion = "smile",
    end_emotion = "smile",
    interrupt_emotion = "annoyance"
})

local DRINKS = {
    { id = "coffee",    thirst = 10, mood = 5,  say = pet.t(".drink_say.coffee") },
    { id = "bubbletea", thirst = 12, mood = 10, say = pet.t(".drink_say.bubbletea") },
}

Autonomy.register_rule({
    id = "P1_drink",
    priority = 1,
    cooldown_sec = 120,
    check = function(s)
        if (s.thirst or 50) >= 40 then return false end
        if not Autonomy.rule_cooldown_ok("drink", 120) then return false end

        local available = {}
        local n = 0
        for i = 1, #DRINKS do
            local d = DRINKS[i]
            if pet.item_count(d.id) > 0 then
                n = n + 1
                available[n] = d
            end
        end

        if n == 0 then
            if not pet.get_flag("_autonomy_parched") then
                pet.set_flag("_autonomy_parched", true)
                pet.say(PARCHED_SAY)
                pet.show_expression("annoyance")
                Autonomy.mark_rule_cooldown("drink")
                Autonomy.mark_global_cooldown()
                Autonomy.log_decision("P1_drink", "no drink complain", s)
            end
            return false
        end

        local drink = Autonomy.random_pick(available)
        if not drink then return false end
        if not pet.take_item(drink.id, 1) then return false end

        if Autonomy.start_interaction("self", "drink", "P1_drink", "interaction=self/drink item=" .. drink.id, s) then
            pet.set_flag("_autonomy_parched", false)
            Autonomy.mark_rule_cooldown("drink")
            return true
        end

        -- 交互启动失败时的即时兜底
        -- Instant fallback when the interaction fails to start
        pet.add_stat("thirst", drink.thirst)
        pet.add_stat("mood", drink.mood)
        pet.set_status("action/drinking_tea")
        pet.say(drink.say)
        pet.set_flag("_autonomy_parched", false)
        Autonomy.hold_for(50)
        Autonomy.mark_rule_cooldown("drink")
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision("P1_drink", "fallback instant item=" .. drink.id, s)
        return true
    end
})
