-- 用途：Kitsune avatar pack 资源清单与加载 hook
-- 内容：默认状态、表情清单（key→中文描述）、pack 状态描述、per-action 心情图标偏移；后续 avatar 相关资源 hook 集中于此文件
-- 依赖：pet.set_default_status / pet.register_expression / pet.register_status_desc / pet.register_expression_offset

pet.set_default_status("action/standing")

pet.register_status_desc("action/standing", "站立")

-- 心情图标偏移补偿（叠加在宠物右上角默认锚点上）：
-- standing 帧 386×386，内容 bbox (109,20)-(296,365)，右透明带 90px，
-- dx=-94 使图标落主体右缘外 4px，dy=+50 下移至肩部高度，不遮挡人物
pet.register_expression_offset("action/standing", -104, 50)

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
