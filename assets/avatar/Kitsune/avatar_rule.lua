-- 用途：Kitsune avatar pack 资源清单与加载 hook
-- 内容：默认状态、状态描述、表情清单（key→中文描述）、per-action 心情图标偏移
-- 依赖：pet.set_default_status / pet.register_expression / pet.register_status_desc / pet.register_expression_offset

pet.set_default_status("action/standing")

-- 动作中文描述（用于 LLM 上下文 status_hint 候选列表）
-- action/  由状态机随机选择；interaction/ 只能由交互/商店/autonomy 显式触发
pet.register_status_desc("action/standing", "站立")
pet.register_status_desc("action/sitting", "坐着休息")
pet.register_status_desc("action/drinking_tea", "喝茶")
pet.register_status_desc("action/peeking", "探头好奇")
pet.register_status_desc("action/readingbook", "看书")
pet.register_status_desc("action/footbath", "泡脚放松")
pet.register_status_desc("action/feelinghigh", "情绪高涨")
pet.register_status_desc("action/feelingdown", "情绪低落")
pet.register_status_desc("action/feelingbad", "不舒服")

pet.register_status_desc("interaction/sleeping", "睡觉")
pet.register_status_desc("interaction/study_napping", "学习打盹")
pet.register_status_desc("interaction/eating", "开心吃东西")
pet.register_status_desc("interaction/listeningmusic", "听音乐")
pet.register_status_desc("interaction/playing_videogame", "玩游戏")
pet.register_status_desc("interaction/walk", "散步")
pet.register_status_desc("interaction/bath", "洗澡")
pet.register_status_desc("interaction/coding", "写代码")
pet.register_status_desc("interaction/working_leafets", "发传单")

-- 心情图标偏移补偿（叠加在宠物右上角默认锚点上）：
-- standing 帧 386×386，内容 bbox (109,20)-(296,365)，右透明带 90px，
-- dx=-104 使图标落主体右缘外 4px，dy=+50 下移至肩部高度，不遮挡人物。
-- 其余动作为占位素材，暂时复用相同偏移，后续按实际 bbox 精调。
local DEFAULT_DX, DEFAULT_DY = -104, 50

local function offset_all(prefix, names)
    for i = 1, #names do
        pet.register_expression_offset(prefix .. names[i], DEFAULT_DX, DEFAULT_DY)
    end
end

offset_all("action/", {
    "standing", "sitting", "drinking_tea", "peeking",
    "readingbook", "footbath", "feelinghigh", "feelingdown", "feelingbad"
})

offset_all("interaction/", {
    "sleeping", "study_napping", "eating", "listeningmusic",
    "playing_videogame", "walk", "bath", "coding", "working_leafets"
})

pet.register_expression("joy", "开心")
pet.register_expression("anger", "生气")
pet.register_expression("stare", "注视")
pet.register_expression("boredom", "无聊")
pet.register_expression("doubt", "疑惑")
pet.register_expression("love", "爱慕")
pet.register_expression("smile", "微笑")
pet.register_expression("anger_2", "愤怒")
pet.register_expression("staringblanks", "发呆")
pet.register_expression("annoyance", "烦躁")
pet.register_expression("happiness", "幸福")
