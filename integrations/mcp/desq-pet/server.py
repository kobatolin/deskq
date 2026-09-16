"""desq-pet MCP server（Streamable HTTP sidecar）。

由 deskq 以子进程拉起（Core/McpSidecar.cs），把 MCP 工具调用翻译为 deskq
Debug API（loopback）调用。认证为静态 Bearer token（复用 hermes_token），
由 deskq 经环境变量注入，本进程不读 config.json、不碰 DPAPI。

环境变量：
  DESKQ_MCP_BIND   监听地址（默认 127.0.0.1；局域网暴露用 0.0.0.0 或具体 IP）
  DESKQ_MCP_PORT   监听端口（默认 12641）
  DESKQ_API_BASE   deskq Debug API 基地址（默认 http://127.0.0.1:12580/api）
  DESKQ_MCP_TOKEN  Bearer token（空则跳过校验，仅限 loopback 场景）

依赖：Python >= 3.10，pip install mcp httpx
手动运行（调试用）：python server.py
端点：POST /mcp（MCP Streamable HTTP），GET /health（免认证探活）
"""

from __future__ import annotations

import json
import os

import httpx
from mcp.server.mcpserver import MCPServer

BIND = os.environ.get("DESKQ_MCP_BIND", "127.0.0.1")
PORT = int(os.environ.get("DESKQ_MCP_PORT", "12641"))
API_BASE = os.environ.get("DESKQ_API_BASE", "http://127.0.0.1:12580/api").rstrip("/")
TOKEN = os.environ.get("DESKQ_MCP_TOKEN") or None

mcp = MCPServer(
    "desq-pet",
    instructions=(
        "Windows 桌面宠物 deskq 的控制接口。可以推送通知（气泡/表情/朗读）、"
        "播放动作、开始/打断交互（work/rest/fun 等读条行为）、购买与使用物品，"
        "并读取桌宠的体力/心情/好感/等级、当前动画、对话与推送记录。"
        "emotion 与 action 的可用取值先调 list_capabilities 获取。"
    ),
)


# ---------------------------------------------------------------- upstream

def _request(method: str, path: str, payload: dict | None = None):
    """调用 deskq Debug API，统一错误映射（deskq {ok,error} → 异常）。"""
    try:
        resp = httpx.request(method, f"{API_BASE}{path}", json=payload, timeout=10.0)
    except (httpx.ConnectError, httpx.ConnectTimeout):
        raise RuntimeError(f"deskq 未运行或 Debug API 不可达（{API_BASE}）")
    try:
        data = resp.json()
    except json.JSONDecodeError:
        raise RuntimeError(f"deskq 返回了非 JSON 响应（HTTP {resp.status_code}）")
    if not data.get("ok"):
        raise RuntimeError(f"deskq 错误: {data.get('error', '未知')}")
    return data.get("data")


def _get(path: str):
    return _request("GET", path)


def _post(path: str, payload: dict):
    return _request("POST", path, payload)


# ---------------------------------------------------------------- tools: 推送与表现

@mcp.tool()
def notify(text: str, emotion: str | None = None, emotion_duration: int | None = None,
           duration: int | None = None, tts: bool = False) -> str:
    """推送一条通知到桌宠：气泡显示文字，可选心情图标与 TTS 朗读，并记入推送记录。

    text: 通知文字（建议不超过 200 字）
    emotion: 心情图标 key（如 happiness/joy/love，取值见 list_capabilities）
    emotion_duration: 心情图标显示秒数（省略用桌宠默认）
    duration: 气泡停留秒数（省略按字数自动）
    tts: 是否朗读 text
    """
    body: dict = {"text": text, "tts": tts}
    if emotion is not None:
        body["emotion"] = emotion
    if emotion_duration is not None:
        body["emotion_duration"] = emotion_duration
    if duration is not None:
        body["duration"] = duration
    _post("/notify", body)
    return "已推送"


@mcp.tool()
def say(text: str) -> str:
    """让桌宠用气泡说一句话（不入推送记录，不朗读）。"""
    _post("/say", {"text": text})
    return "已显示"


@mcp.tool()
def speak(text: str) -> str:
    """让桌宠朗读一段文字（TTS，需桌宠已启用语音）。"""
    _post("/tts", {"text": text})
    return "已朗读"


@mcp.tool()
def show_expression(key: str, duration: int | None = None) -> str:
    """弹出心情图标。key 取值见 list_capabilities 的 emotions。"""
    body: dict = {"key": key}
    if duration is not None:
        body["duration"] = duration
    _post("/expression", body)
    return f"已显示表情 {key}"


@mcp.tool()
def play_animation(status: str) -> str:
    """切换桌宠动画（两段式 ID，如 action/standing；取值见 list_capabilities 的 actions）。

    自动状态机可能在冷却结束后自行切走，属正常行为。
    """
    data = _post("/animation", {"status": status})
    if not data.get("applied"):
        raise RuntimeError(f"动画切换失败（未命中回落链），当前仍为 {data.get('current')}")
    return f"已切换到 {data.get('current')}"


# ---------------------------------------------------------------- tools: 交互与经济

@mcp.tool()
def start_interaction(category: str, id: str) -> str:
    """开始一个交互（读条行为，如 work/rest/fun 分类下的项目）。

    category/id 取值见 list_capabilities 的 interactions；条件不满足或占用中会报错并附原因。
    """
    _post("/interaction", {"category": category, "id": id})
    return f"已开始 {category}/{id}"


@mcp.tool()
def cancel_interaction() -> str:
    """请求打断当前进行中的交互。可打断项按比例结算并附带惩罚；不可打断会返回原因。"""
    data = _post("/interaction/cancel", {})
    if not data.get("cancelled"):
        raise RuntimeError("当前交互不可打断或无进行中交互")
    return "已打断"


@mcp.tool()
def use_item(item: str) -> str:
    """使用仓库中的一件食物（消耗 1 个并应用效果，如恢复体力）。"""
    _post("/inventory/use", {"item": item})
    return f"已使用 {item}"


@mcp.tool()
def buy_item(id: str) -> str:
    """从商店购买一件商品（需金钱足够；商品清单见 list_capabilities 的 shop）。"""
    _post("/shop/buy", {"id": id})
    return f"已购买 {id}"


@mcp.tool()
def set_flag(name: str, value: bool) -> str:
    """设置一个布尔 flag，供桌宠 Lua 脚本读取（agent → 脚本的状态传递）。"""
    _post("/flags", {"name": name, "value": value})
    return f"flag {name}={value}"


# ---------------------------------------------------------------- tools: 读取

@mcp.tool()
def get_state() -> dict:
    """读取桌宠总览：stats（体力/饱食/水分/心情/好感/等级/经验/金钱）、flags、当前动画、
    当前表情、进行中的交互、TTS 状态、窗口状态等。"""
    return _get("/state")


@mcp.tool()
def get_stats() -> dict:
    """读取桌宠数值：energy/hunger/thirst/mood/favorability/level/exp/money 与升级所需经验。"""
    return _get("/stats")


@mcp.tool()
def list_capabilities() -> dict:
    """获取能力清单：emotions（表情 key）、actions（可播放动画）、
    interactions（可开始的交互，按分类）、shop（在售商品）。"""
    return {
        "emotions": _get("/expressions"),
        "actions": [s for s in _get("/animations")
                    if s.lower().startswith("action/")],
        "interactions": _get("/interactions"),
        "shop": _get("/shop"),
    }


@mcp.tool()
def read_dialogue(limit: int = 20, before_id: int | None = None) -> list:
    """读取桌宠与主人的对话记录（id 升序；before_id 向前翻页）。"""
    q = f"?limit={limit}"
    if before_id is not None:
        q += f"&before_id={before_id}"
    return _get(f"/dialogue{q}")


@mcp.tool()
def read_pushlog(limit: int = 20, before_id: int | None = None) -> list:
    """读取推送记录（notify 历史，含 emotion/TTS 标记；id 升序，before_id 向前翻页）。"""
    q = f"?limit={limit}"
    if before_id is not None:
        q += f"&before_id={before_id}"
    return _get(f"/pushlog{q}")


@mcp.tool()
def get_logs(limit: int = 50) -> list:
    """读取桌宠内存环形日志（Lua/LLM/API 错误排查用）。"""
    return _get(f"/logs?limit={limit}")


# ---------------------------------------------------------------- http 包装

class BearerAndHealthMiddleware:
    """纯 ASGI 中间件：GET /health 免认证探活；其余请求校验 Authorization: Bearer。"""

    def __init__(self, app, token: str | None):
        self.app = app
        self.token = token

    async def __call__(self, scope, receive, send):
        if scope["type"] != "http":
            await self.app(scope, receive, send)
            return

        if scope.get("path") == "/health" and scope.get("method") == "GET":
            await self._respond(send, 200, {
                "ok": True,
                "service": "desq-mcp",
                "auth_required": self.token is not None,
                "endpoint": "/mcp",
            })
            return

        if self.token is not None:
            headers = dict(scope.get("headers") or [])
            auth = headers.get(b"authorization", b"").decode("utf-8", "replace")
            if auth != f"Bearer {self.token}":
                await self._respond(send, 401, {"ok": False, "error": "Token 无效"})
                return

        await self.app(scope, receive, send)

    @staticmethod
    async def _respond(send, status: int, payload: dict):
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        await send({
            "type": "http.response.start",
            "status": status,
            "headers": [(b"content-type", b"application/json; charset=utf-8"),
                        (b"content-length", str(len(body)).encode())],
        })
        await send({"type": "http.response.body", "body": body})


def main() -> None:
    import uvicorn

    # 必须将实际监听地址传给 streamable_http_app(host=...)，
    # 否则 SDK 默认按 127.0.0.1 开启 DNS rebinding 保护，
    # 导致局域网 IP 访问时返回 421 Invalid Host。
    # Pass the real bind address to streamable_http_app(host=...) so the SDK
    # does not default to 127.0.0.1-only DNS rebinding protection, which would
    # reject LAN IPs with 421 Invalid Host.
    app = BearerAndHealthMiddleware(
        mcp.streamable_http_app(json_response=True, stateless_http=True, host=BIND), TOKEN)
    print(f"desq-pet MCP server: http://{BIND}:{PORT}/mcp "
          f"(auth={'on' if TOKEN else 'off'}) upstream={API_BASE}", flush=True)
    uvicorn.run(app, host=BIND, port=PORT, log_level="warning")


if __name__ == "__main__":
    main()
