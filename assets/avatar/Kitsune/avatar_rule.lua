-- 用途：Kitsune avatar pack 资源清单与加载 hook
-- Purpose: Kitsune avatar pack resource manifest and loading hook
-- 内容：默认状态、表情清单（desc 走 lang/ 的 expression.<key> 键）
-- Content: default status, expression list (desc via expression.<key> keys in lang/)
-- 依赖：pet.set_default_status / pet.register_expression
-- Dependencies: pet.set_default_status / pet.register_expression

pet.set_default_status("action/standing")

pet.register_expression("joy")
pet.register_expression("anger")
pet.register_expression("stare")
pet.register_expression("boredom")
pet.register_expression("doubt")
pet.register_expression("love")
pet.register_expression("smile")
pet.register_expression("anger_2")
pet.register_expression("staringblanks")
pet.register_expression("annoyance")
pet.register_expression("happiness")
