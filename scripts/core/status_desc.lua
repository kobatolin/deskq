-- Purpose: animation status description registration (description text uses the status_desc.<status> keys in lang JSON)
-- Content: register_status_desc, for LLM context (current status line and status_hint candidate list)
-- Depends: pet.register_status_desc; new statuses should be registered here, with text added to lang/zh-cn.json + lang/en.json

pet.register_status_desc("Default/Nomal")
pet.register_status_desc("Default/Happy")
pet.register_status_desc("Default/PoorCondition")
pet.register_status_desc("Default/Ill")
pet.register_status_desc("IDEL/Boring")
pet.register_status_desc("IDEL/Squat")
pet.register_status_desc("MOVE/walk.left")
pet.register_status_desc("MOVE/walk.right")
