-- 用途：动画状态中文描述
-- 内容：register_status_desc，供 LLM 上下文（当前状态行与 status_hint 候选列表）
-- 依赖：pet.register_status_desc；新增 status 时应在此补充描述

pet.register_status_desc("Default/Nomal", "平常")
pet.register_status_desc("Default/Happy", "开心")
pet.register_status_desc("Default/PoorCondition", "体力不支")
pet.register_status_desc("Default/Ill", "不舒服")
pet.register_status_desc("IDEL/Boring", "无聊")
pet.register_status_desc("IDEL/Squat", "蹲着休息")
pet.register_status_desc("MOVE/walk.left", "向左走动")
pet.register_status_desc("MOVE/walk.right", "向右走动")
