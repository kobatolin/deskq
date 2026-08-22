-- 用途：插件 - interaction/eating
-- 内容：交互注册、状态描述/偏移、P1_eat 自治规则（含 FOODS 表）

pet.register_status_desc("interaction/eating", "开心吃东西")
pet.register_expression_offset("interaction/eating", -104, 50)

pet.register_interaction("自主", {
    id = "eat",
    title = "吃东西",
    duration = 12,
    interruptible = true,
    status = "interaction/eating",
    effects = { energy = 15, mood = 10 },
    interrupt_penalty = { energy = -3, mood = -5 },

    start_say = {
        default = { "吃饭饭~", "啊呜啊呜~" },
        know = { "正好饿了", "这顿不错~" },
        friend = { "不给汝吃~", "好吃到摇尾巴~" },
        love = { "啊——张嘴~骗汝的", "汝喂的才最好吃" }
    },
    start_emotion = "happiness",

    end_say = {
        default = { "好吃的！", "补充能量~" },
        know = { "这顿不错~", "肚子终于不叫了" },
        friend = { "分汝一口？……不", "好吃到摇尾巴~" },
        love = { "啊——张嘴~……骗汝的", "汝喂的才最好吃" }
    },
    end_emotion = "happiness",

    interrupt_say = "饭被打翻了……",
    interrupt_emotion = "annoyance"
})

local FOODS = {
    { id = "onigiri",  energy = 15, mood = 5,  say = "自己拿了个饭团吃~" },
    { id = "cake",     energy = 20, mood = 15, say = "偷偷吃了块蛋糕……" },
    { id = "chocolate",energy = 10, mood = 20, say = "巧克力不能放太久，我先吃了~" },
}

Autonomy.register_rule({
    id = "P1_eat",
    priority = 1,
    cooldown_sec = 120,
    check = function(s)
        if s.energy >= 45 then return false end
        if not Autonomy.rule_cooldown_ok("eat", 120) then return false end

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
                Autonomy.mark_rule_cooldown("eat")
                Autonomy.mark_global_cooldown()
                Autonomy.log_decision("P1_eat", "no food complain", s)
            end
            return false
        end

        local food = Autonomy.random_pick(available)
        if not food then return false end
        if not pet.take_item(food.id, 1) then return false end

        if Autonomy.start_interaction("自主", "eat", "P1_eat", "interaction=自主/eat item=" .. food.id, s) then
            pet.set_flag("_autonomy_starving", false)
            Autonomy.mark_rule_cooldown("eat")
            return true
        end

        pet.add_stat("energy", food.energy)
        pet.add_stat("mood", food.mood)
        pet.set_status("interaction/eating")
        pet.say(food.say)
        pet.set_flag("_autonomy_starving", false)
        Autonomy.hold_for(50)
        Autonomy.mark_rule_cooldown("eat")
        Autonomy.mark_status_cooldown("interaction/eating")
        Autonomy.mark_global_cooldown()
        Autonomy.log_decision("P1_eat", "fallback instant item=" .. food.id, s)
        return true
    end
})
