-- 用途：插件 - action/peeking
-- Purpose: plugin - action/peeking
-- 内容：状态描述（lang/ status_desc）、表情偏移（该动作暂无状态机候选，仅作为 LLM/交互间切换用）
-- Content: status description (lang/ status_desc), expression offset (this action has no state machine candidate yet, only used for switching between LLM/interactions)

pet.register_status_desc("action/peeking")
pet.register_expression_offset("action/peeking", -104, 50)
