# GUIDE - 桌宠项目目标

## 项目概述
Windows 平台桌面宠物，支持 TTS 语音、接入 OpenAI 兼容 LLM endpoint 进行对话，具备数值养成系统与 Lua 脚本扩展能力。

## 技术栈
- **语言/框架**: C# + WinForms (.NET 8)
- **Lua 嵌入**: MoonSharp
- **持久化**: SQLite
- **TTS**: System.Speech (SAPI)，接口预留后续 TTS 模型 API
- **LLM**: OpenAI 兼容 endpoint（可配置 base_url，兼容 hermes/openclaw）
- **发布**: `dotnet publish -r win-x64 --self-contained` 单文件

## 主要功能
- 桌面透明异形窗口：可拖动位置、可置顶/隐藏、右键功能菜单
- 数值系统：`体力` / `心情` / `等级+经验` / `好感度`
- 状态机：数值 + flag 组合驱动不同 status，规则由 Lua 脚本定义
- 动画：两段式状态 `<category>/<variant>`（如 `Default/Nomal`），直接映射 avatar 目录结构
- 资源：VPet 风格 PNG 序列帧（1000×1000 RGBA），帧时长编码在文件名 `名字_序号_时长ms.png`
- 帧加载：按需加载当前动画（全量预载约需 11GB 内存，不可行），解码缩放至显示尺寸缓存，切换动画释放旧帧
- Lua 扩展：递归加载 scripts 目录，注册功能/操作与状态机规则
- Lua 扩展：递归加载 scripts 目录，注册功能/操作与状态机规则
- 持久化：SQLite，可清理、可导入导出（带 schema 版本）
- LLM 对话：JSON 格式输出（reply/emotion/status_hint/action），字数限制，本地 JSON 缓存对话；系统提示人设段可由 config.json `user_prompt` 自定义
- TTS：SAPI 朗读 LLM 回复，抽象 ITtsEngine 接口；音色可选（config.json `tts_voice` / 托盘 / API）
- TTS 文本过滤管线：原文 → config `tts_strip_pattern` 正则 → Lua `filter_tts(text)`（示例实现 emoji 剔除）→ TTS
- 悬停状态卡：悬停 `hover_card_delay_ms`（默认 800ms）显示 Lv + 体力/心情/好感/经验状态条；便贴纸主题
- UI 主题系统：`themes/<name>/theme.css` + PNG 素材（轻量 CSS 子集 + 九宫格），`ui_theme` 配置可换肤，渲染接口 `IStatusCardRenderer` 预留扩展
- 右下角系统托盘

## 关键设计决策
1. 状态机规则在 Lua 中，输出两段式 status `category/variant`；回落链：`variant → Nomal → Default/Nomal`
2. LLM 输出强制 JSON schema，解析失败重试 1 次，再失败正则兜底提取纯文本
3. API key 使用 Windows DPAPI (ProtectedData) 加密存储
4. 动画帧时长逐帧解析自文件名（默认 125ms），数字子目录按序拼接为单段动画
5. Lua 沙箱禁用 os/io，仅暴露 pet.* API；取字符码用 `pet.char_code`（MoonSharp `string.byte` 对非 Latin-1 字符不可靠，见 ISSUE.md）

## 目录结构
```
desq/
├─ Core/          PetWindow / Animator / Stats / StateMachine / TrayService / Persistence
├─ Scripting/     LuaHost / pet.* API
├─ Llm/           LlmClient / DialogueSchema / ChatCache
├─ Tts/           ITtsEngine / SapiTts
└─ assets/avatar/<category>/<variant>/*.png   # VPet 风格序列帧，vup 资源子集
```

## 资源说明
- 占位资源来自 `ref/0000_core/pet/vup`（VPet 风格），拷贝子集：Default / IDEL / MOVE(walk.left, walk.right)
- 目录约定：`<category>/<variant>/[数字子目录/]名字_序号_时长ms.png`
- info.lps（VPet 分层动画描述）暂不解析，预留

## 里程碑
- M1 骨架：透明窗 + PNG 动画 + 拖动/置顶/托盘
- M2 数值+Lua：Stats、Lua 沙箱、状态机脚本化、右键菜单注册
- M3 持久化：SQLite、导入导出
- M4 LLM+TTS：对话气泡、JSON schema、SAPI 朗读
- M4.5 调试 API：localhost HTTP 接口供 agent 自动化测试（详见 DBGAPI.md）

## 风险排序
1. 透明窗点击穿透与拖动手感
2. LLM JSON 格式稳定性
3. Lua 沙箱边界
