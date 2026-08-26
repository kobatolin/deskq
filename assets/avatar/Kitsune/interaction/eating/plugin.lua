-- 用途：插件 - interaction/eating
-- Purpose: plugin - interaction/eating
-- 内容：交互注册、状态描述/偏移、P1_eat 自治规则（含 FOODS 表）
-- Content: interaction registration, status description/offset, P1_eat autonomy rule (includes FOODS table)
-- i18n：文案全部走 lang/（status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say 等 bare key）
-- i18n: all text via lang/ (bare keys such as status_desc/title/start_say.<tier>/end_say.<tier>/interrupt_say)

pet.register_status_desc("interaction/eating")
pet.register_expression_offset("interaction/eating", -104, 50)

local STARVING_SAY = pet.t(".starving_say")

pet.register_interaction("self", {
    id = "eat",
    duration = 12,
    interruptible = true,
    status = "interaction/eating",
    effects = { energy = 15, mood = 10 },
    interrupt_penalty = { energy = -3, mood = -5 },
    start_emotion = "happiness",
    end_emotion = "happiness",
    interrupt_emotion = "annoyance"
})

local FOODS = {
    { id = "onigiri",  energy = 15, mood = 5,  say = pet.t(".food_say.onigiri") },
    { id = "cake",     energy = 20, mood = 15, say = pet.t(".food_say.cake") },
    { id = "chocolate",energy = 10, mood = 20, say = pet.t(".food_say.chocolate") },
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
                pet.say(STARVING_SAY)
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

        if Autonomy.start_interaction("self", "eat", "P1_eat", "interaction=self/eat item=" .. food.id, s) then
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
