# ISSUE - 问题记录

> 格式：`[日期] 标题` → 现象 / 原因 / 解决方案 / 状态

暂无

---

[2026-08-18] vup 资源全量预加载不可行
- 现象：原计划"预加载所有 status 目录 PNG 到内存"
- 原因：vup 资源 506MB / 2909 张 1000×1000 RGBA PNG，解码后约 11GB 内存
- 解决方案：改为按需加载当前动画，解码时缩放至显示尺寸缓存，切换动画释放旧帧
- 状态：已解决（设计调整）

[2026-08-18] vup 帧命名不规范
- 现象：个别文件名无前缀下划线（如 `从右边爬上000_125.png`）
- 解决方案：宽松解析——取文件名末尾 `_数字.png` 为时长，前面数字为序号；失败则字典序 + 默认 125ms
- 状态：已解决（设计调整）

[2026-08-18] SDK 版本变更
- 现象：计划书定 .NET 8，环境仅安装 .NET SDK 10.0.400
- 解决方案：TargetFramework 定为 net10.0-windows
- 状态：已解决

[2026-08-18] 动画循环后窗口跳回左上角
- 现象：动画播放一循环后，窗口位置重置到屏幕 (0,0)
- 原因：`UpdateLayeredWindow` 的 `pptDst` 传入 (0,0)，每帧调用都会重定位窗口
- 解决方案：`pptDst` 改传 NULL，保持窗口当前位置（PetWindow.cs NativeMethods.SetLayeredBitmap）
- 状态：已修复

[2026-08-18] 导出数据报 IOException 文件被占用
- 现象：导出 zip 时 desq.db "being used by another process"
- 原因：Microsoft.Data.Sqlite 默认连接池在连接 Dispose 后仍持有文件句柄
- 解决方案：连接串加 `Pooling=False`；导出改用 `VACUUM INTO` 生成临时快照再打包（Persistence.cs ExportZip）
- 状态：已修复

[2026-08-19] MoonSharp string.byte 对非 Latin-1 字符不可用
- 现象：Lua `filter_tts` 用 `string.byte` 逐字符判断 emoji，过滤完全不生效且无报错
- 原因：MoonSharp 的 `string.byte` 内部按 8 位编码转换，超出 Latin-1 的字符一律返回 63（`?`）；中文/emoji 均无法取到真实码值
- 解决方案：沙箱新增 `pet.char_code(text, i)`（C# 侧直接返回 UTF-16 码元，1 起始越界 -1），core.lua `filter_tts` 改用它判断代理对与符号区
- 状态：已修复

[2026-08-19] qwen3 思考链耗尽 max_tokens 导致回复为空
- 现象：real 模式对话返回 `reply:""`，无错误日志
- 原因：qwen3:4b 思考链极长（实测约 2000 token），max_tokens=300 全耗在 reasoning 上，content 为空（finish_reason=length）；Ollama OpenAI 兼容端点忽略 `think:false` 与 `/no_think`
- 解决方案：max_tokens 调至 4096、HttpClient 超时 60s→180s（响应延迟约 1-2 分钟）。根治需走 Ollama 原生 /api/chat（支持 think:false）或换非思考模型，归"多 provider LLM 抽象"预留项
- 状态：已规避（待根治）

[2026-08-19] 读条窗内容超出底框 / 对话气泡左上溢出
- 现象：交互读条小窗的标题/百分比贴到纸底边缘甚至超出；对话气泡文本左上角略微溢出边框
- 原因：读条窗用纸素材直接 `DrawImage` 整体拉伸（圆角边框变形、无九宫格），内容内边距不足；气泡用 Label+1px 边框自绘，文本测量与排版不一致
- 解决方案：抽出 `Ui/Gdi`（九宫格/圆角共用），读条窗改九宫格绘制并重排版（标题 y=8、进度条与百分比同行右置、窗高 56）；气泡改全自绘——TextRenderer 精确测量定窗体尺寸，圆角白底+边框+文本内缩（BubbleService.cs）
- 状态：已修复
