-- 用途：插件 - action/peeking
-- 内容：状态描述、表情偏移（该动作暂无状态机候选，仅作为 LLM/交互间切换用）

pet.register_status_desc("action/peeking", "探头好奇")
pet.register_expression_offset("action/peeking", -104, 50)
