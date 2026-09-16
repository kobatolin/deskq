# deskq

![License](https://img.shields.io/badge/license-MIT-blue)
![Platform](https://img.shields.io/badge/platform-Windows-blue)
![.NET](https://img.shields.io/badge/.NET-10-blue)

[中文](README_zh-cn.md)

A Windows desktop pet written in C# WinForms, driven by a Lua-scripted state machine and animated with PNG sprite sequences.

It can sit on the desktop, react to stats and time of day, chat through an OpenAI-compatible LLM endpoint, speak via SAPI or Edge-TTS, and receive push notifications from local agents through an agent push API (developed with Hermes; other agents such as OpenClaw work as well) or MCP.

## Vibe Coding Disclosure

This project is developed with AI-assisted "vibe coding". Requirements, testing and acceptance are human-driven; there are no unit tests. The repository keeps `PLAN.md`, `TODO.md` and `ISSUE.md` as the development process archive. The acceptance criteria are a clean build with zero warnings and passing the Debug API smoke tests.

## Features

- Transparent layered WinForms window: drag, topmost toggle, system tray menu, no activation focus steal.
- Sprite animation: RGBA PNG sequences with frame duration encoded in file names; loaded on demand, released on switch.
- Stats system: energy, hunger (food), thirst (water), mood, favorability, level, exp, money.
- Lua-scripted state machine: each pack provides `action/<name>/plugin.lua` candidates; score, mood, lines and cooldown are plugin-driven.
- Interactions: work / rest / play with progress bar, interruptible, with proportional rewards and penalties.
- Shop and inventory: items are plugins under `assets/item/<kind>/<id>/` (food, gift, tool).
- LLM chat: OpenAI-compatible endpoint, two modes (`chat` and `responses`), JSON reply schema, local chat cache, chat log and push log windows.
- TTS: SAPI local engine or Edge-TTS online neural voices, with language-based voice filtering and a Lua TTS filter hook.
- Lua extension framework: timers, persistent KV store, custom FSM, position/screen/system probes, menu/action/interaction/item registration.
- Internationalization: embedded `zh-cn` and `en`, with patch language packs under `lang/`.
- Theming: `themes/<name>/theme.css` plus PNG nine-patch assets.
- Agent push API on `127.0.0.1:12640` by default (built with Hermes; usable by other agents like OpenClaw).
- MCP Streamable HTTP sidecar on `127.0.0.1:12641` by default.
- Debug HTTP API on `127.0.0.1:12580` for automation and smoke tests.

## Tech Stack

- C# / WinForms / WPF on .NET 10
- Lua runtime: [MoonSharp](https://www.moonsharp.org/)
- Persistence: SQLite via `Microsoft.Data.Sqlite`
- TTS: `System.Speech` (SAPI) and Edge-TTS online endpoint
- LLM: OpenAI-compatible endpoint (configurable `base_url`, `model`, `api_key`)

## Third-Party Libraries

| Library | Version | Purpose | License |
|---|---|---|---|
| MoonSharp | 2.0.0 | Lua scripting runtime | MIT |
| Microsoft.Data.Sqlite | 10.0.11 | SQLite access | MIT |
| System.Speech | 10.0.11 | SAPI TTS | MIT |
| `mcp` (Python, optional) | 2.x | MCP sidecar | MIT |
| `httpx` (Python, optional) | latest | HTTP client for sidecar | BSD-like |

Everything else is the .NET 10 runtime or Windows BCL. Edge-TTS is a Microsoft online service and is not a bundled library.

## Requirements

- Windows 10 or Windows 11
- .NET 10 SDK (for build)
- Optional: Python 3.10+ if you want to use the MCP sidecar (`pip install mcp httpx`)

## Build and Run

```powershell
git clone https://github.com/kobatolin/deskq.git
cd deskq
dotnet build desq.csproj
dotnet run --project desq.csproj
```

For a single-file self-contained release build:

```powershell
dotnet publish desq.csproj -r win-x64 -c Release --self-contained
```

The executable is `bin\Debug\net10.0-windows\desq.exe` (or `publish\` after publish).

## Configuration Quick Start

The release package includes a clean offline template `config.template.json` next to the executable. Copy or rename it to `config.json` to use the safe default settings:

```json
{
  "base_url": "http://localhost:8642/v1",
  "model": "hermes-agent",
  "api_mode": "responses",
  "conversation": "desq",
  "api_key_enc": "",
  "tts_enabled": true,
  "tts_engine": "sapi",
  "ui_theme": "default",
  "ui_language": null,
  "avatar_pack": "Kitsune",
  "debug_api_enabled": false,
  "hermes_enabled": false,
  "mcp_enabled": false
}
```

- `api_key` is encrypted with Windows DPAPI and stored as `api_key_enc`; never commit plain keys.
- `api_mode` can be `chat` (stateless) or `responses` (server-side conversation maintained by Hermes).
- `tts_engine` can be `sapi` (local) or `edge` (online).
- All network listeners (`debug_api_enabled`, `hermes_enabled`, `mcp_enabled`) are set to `false` by default. Set them to `true` when you want to enable Debug API, agent push, or MCP.

## Extending

- **Avatar pack**: add a folder under `assets/avatar/<pack>/` with `avatar_rule.lua`, `action/`, `interaction/`, and `expression/`.
- **Action / interaction**: create `plugin.lua` in the corresponding folder and register candidates or interactions through the `pet.*` API.
- **Item**: create `assets/item/<kind>/<id>/plugin.lua` where `<kind>` is `food`, `gift`, or `tool`.

See [LUA-API.md](LUA-API.md) for the full plugin API contract.

## Documentation

These documents are in Chinese.

- [GUIDE.md](GUIDE.md): project goals and design decisions.
- [LUA-API.md](LUA-API.md): Lua plugin API and event contracts.
- [DBGAPI.md](DBGAPI.md): Debug HTTP endpoints for automation and smoke tests.
- [AGENTS.md](AGENTS.md): agent/developer workflow notes.
- [integrations/mcp/desq-pet/README.md](integrations/mcp/desq-pet/README.md): MCP sidecar setup.

## License

The source code is released under the [MIT License](LICENSE).

The default avatar pack "Kitsune" uses an original character design created by the author; the PNG sprite frames are generated from that design via img2img AI tools. Item icons and theme assets bundled in this repository are generated via txt2img AI tools.
