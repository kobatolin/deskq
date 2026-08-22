-- 用途：Kitsune avatar pack 资源清单与加载 hook
-- 内容：默认状态、状态描述、表情清单（key→中文描述）、per-action 心情图标偏移
-- 依赖：pet.set_default_status / pet.register_expression / pet.register_status_desc / pet.register_expression_offset

pet.set_default_status("action/standing")

-- 动作中文描述（用于 LLM 上下文 status_hint 候选列表）
pet.register_status_desc("action/standing", "站立")
pet.register_status_desc("action/sitting", "坐着休息")
pet.register_status_desc("action/sleeping", "睡觉")
pet.register_status_desc("action/footbath", "泡脚放松")
pet.register_status_desc("action/drinking_tea", "喝茶")
pet.register_status_desc("action/peeking", "探头好奇")
pet.register_status_desc("action/eating", "开心吃东西")
pet.register_status_desc("action/readingbook", "看书")
pet.register_status_desc("action/study_napping", "学习打盹")
pet.register_status_desc("action/listeningmusic", "听音乐")
pet.register_status_desc("action/playing_videogame", "玩游戏")
pet.register_status_desc("action/working_leafets", "发传单")
pet.register_status_desc("action/feelinghigh", "情绪高涨")
pet.register_status_desc("action/feelingdown", "情绪低落")
pet.register_status_desc("action/feelingbad", "不舒服")

-- 心情图标偏移补偿（叠加在宠物右上角默认锚点上）：
-- standing 帧 386×386，内容 bbox (109,20)-(296,365)，右透明带 90px，
-- dx=-104 使图标落主体右缘外 4px，dy=+50 下移至肩部高度，不遮挡人物。
-- 其余动作为占位素材，暂时复用相同偏移，后续按实际 bbox 精调。
local DEFAULT_DX, DEFAULT_DY = -104, 50
pet.register_expression_offset("action/standing", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/sitting", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/sleeping", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/footbath", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/drinking_tea", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/peeking", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/eating", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/readingbook", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/study_napping", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/listeningmusic", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/playing_videogame", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/working_leafets", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/feelinghigh", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/feelingdown", DEFAULT_DX, DEFAULT_DY)
pet.register_expression_offset("action/feelingbad", DEFAULT_DX, DEFAULT_DY)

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
