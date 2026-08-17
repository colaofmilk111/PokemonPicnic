"""Risk-control helpers for email-code captcha protection."""

from __future__ import annotations

import hashlib
import json
import logging
import secrets
import time
from dataclasses import asdict, dataclass
from html import escape
from typing import Any

from fastapi import HTTPException, Request, status

from app.config import settings
from app.services import redis_store

logger = logging.getLogger(__name__)


@dataclass
class CaptchaSession:
    session_id: str
    purpose: str
    identifier_hash: str
    ip: str
    user_agent_hash: str
    expires_at: float
    risk_ticket: str | None = None
    consumed: bool = False


@dataclass
class RiskTicket:
    ticket: str
    purpose: str
    identifier_hash: str
    ip: str
    user_agent_hash: str
    expires_at: float
    consumed: bool = False


_sessions: dict[str, CaptchaSession] = {}
_tickets: dict[str, RiskTicket] = {}
_send_events: list[tuple[float, str, str]] = []
_login_failures: dict[str, tuple[int, float]] = {}

_CONSUME_TICKET_LUA = """
local value = redis.call("GET", KEYS[1])
if not value then
  return "missing"
end
local data = cjson.decode(value)
if data["purpose"] ~= ARGV[1]
  or data["identifier_hash"] ~= ARGV[2]
  or data["ip"] ~= ARGV[3]
  or data["user_agent_hash"] ~= ARGV[4] then
  return "mismatch"
end
redis.call("DEL", KEYS[1])
return "ok"
"""


def identifier_for(purpose: str, email: str | None, username: str | None) -> str:
    value = email if email else username
    return f"{purpose}:{(value or '').strip().lower()}"


def _hash(value: str) -> str:
    return hashlib.sha256(value.encode("utf-8")).hexdigest()


def user_agent_hash(request: Request) -> str:
    return _hash(request.headers.get("user-agent", ""))


def now_ts() -> float:
    return time.time()


def _risk_ttl_seconds() -> int:
    return max(60, settings.risk_ticket_expire_minutes * 60)


def _json_dumps(value: dict[str, Any]) -> str:
    return json.dumps(value, ensure_ascii=False, separators=(",", ":"))


def _session_key(session_id: str) -> str:
    return f"risk:captcha_session:{session_id}"


def _ticket_key(ticket: str) -> str:
    return f"risk:ticket:{ticket}"


def _login_failure_key(ip: str, username: str) -> str:
    return f"risk:login_fail:{ip}:{_hash(identifier_for('login', None, username))}"


def _session_from_raw(raw: str | None) -> CaptchaSession | None:
    if not raw:
        return None
    try:
        return CaptchaSession(**json.loads(raw))
    except Exception:
        return None


def _ticket_from_raw(raw: str | None) -> RiskTicket | None:
    if not raw:
        return None
    try:
        return RiskTicket(**json.loads(raw))
    except Exception:
        return None


def _redis():
    return redis_store.risk_redis()


def _redis_set_session(session: CaptchaSession) -> bool:
    client = _redis()
    if client is None:
        return False
    client.setex(_session_key(session.session_id), _risk_ttl_seconds(), _json_dumps(asdict(session)))
    return True


def _redis_get_session(session_id: str) -> CaptchaSession | None:
    client = _redis()
    if client is None:
        return None
    return _session_from_raw(client.get(_session_key(session_id)))


def _redis_set_ticket(ticket: RiskTicket) -> bool:
    client = _redis()
    if client is None:
        return False
    ttl = max(1, int(ticket.expires_at - now_ts()))
    client.setex(_ticket_key(ticket.ticket), ttl, _json_dumps(asdict(ticket)))
    return True


def _redis_get_ticket(ticket: str) -> RiskTicket | None:
    client = _redis()
    if client is None:
        return None
    return _ticket_from_raw(client.get(_ticket_key(ticket)))


def _redis_incr_with_ttl(key: str, ttl_seconds: int) -> int | None:
    client = _redis()
    if client is None:
        return None
    pipe = client.pipeline()
    pipe.incr(key)
    pipe.ttl(key)
    count, ttl = pipe.execute()
    if int(ttl) < 0:
        client.expire(key, ttl_seconds)
    return int(count)


def captcha_is_enabled() -> bool:
    return bool(settings.aliyun_captcha_enabled)


def cleanup() -> None:
    now = now_ts()
    for session_id in [key for key, item in _sessions.items() if item.expires_at < now or item.consumed]:
        _sessions.pop(session_id, None)
    for ticket in [key for key, item in _tickets.items() if item.expires_at < now or item.consumed]:
        _tickets.pop(ticket, None)
    cutoff = now - 86400
    del _send_events[: len([item for item in _send_events if item[0] < cutoff])]
    for key in [key for key, item in _login_failures.items() if item[1] < now]:
        _login_failures.pop(key, None)


def create_captcha_session(
    *,
    purpose: str,
    email: str | None,
    username: str | None,
    ip: str,
    ua_hash: str,
) -> CaptchaSession:
    cleanup()
    session = CaptchaSession(
        session_id=secrets.token_urlsafe(24),
        purpose=purpose,
        identifier_hash=_hash(identifier_for(purpose, email, username)),
        ip=ip,
        user_agent_hash=ua_hash,
        expires_at=now_ts() + settings.risk_ticket_expire_minutes * 60,
    )
    if not _redis_set_session(session):
        _sessions[session.session_id] = session
    return session


def verify_captcha_session(
    *,
    session_id: str,
    captcha_verify_param: str,
    ip: str,
    ua_hash: str,
) -> str:
    cleanup()
    client = _redis()
    session = _redis_get_session(session_id) if client is not None else _sessions.get(session_id)
    if session is None or session.expires_at < now_ts():
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证已过期，请重新验证")
    if session.consumed:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证已使用，请重新验证")
    # Unity Editor flow creates the session from Unity, then verifies in an external
    # browser with a different User-Agent. Keep the ticket bound to the original
    # Unity UA, but allow the browser to submit the provider callback from same IP.
    _ = ua_hash
    if session.ip != ip:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证环境不匹配，请重新验证")
    if session.risk_ticket:
        return session.risk_ticket

    _verify_aliyun_captcha(captcha_verify_param, ip)
    ticket = _issue_ticket(session)
    session.risk_ticket = ticket
    if client is not None:
        _redis_set_session(session)
    logger.info(
        "captcha_verified purpose=%s identifier=%s ip=%s ua=%s",
        session.purpose,
        session.identifier_hash[:12],
        session.ip,
        session.user_agent_hash[:12],
    )
    return ticket


def _issue_ticket(session: CaptchaSession) -> str:
    ticket = secrets.token_urlsafe(32)
    record = RiskTicket(
        ticket=ticket,
        purpose=session.purpose,
        identifier_hash=session.identifier_hash,
        ip=session.ip,
        user_agent_hash=session.user_agent_hash,
        expires_at=now_ts() + settings.risk_ticket_expire_minutes * 60,
    )
    if not _redis_set_ticket(record):
        _tickets[ticket] = record
    return ticket


def consume_risk_ticket(
    *,
    ticket: str | None,
    purpose: str,
    email: str | None,
    username: str | None,
    ip: str,
    ua_hash: str,
) -> None:
    if not captcha_is_enabled():
        return
    cleanup()
    if not ticket:
        raise HTTPException(status.HTTP_428_PRECONDITION_REQUIRED, detail="请先完成安全验证")
    identifier_hash = _hash(identifier_for(purpose, email, username))
    client = _redis()
    if client is not None:
        result = client.eval(
            _CONSUME_TICKET_LUA,
            1,
            _ticket_key(ticket),
            purpose,
            identifier_hash,
            ip,
            ua_hash,
        )
        if result == "ok":
            return
        if result == "missing":
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证已过期，请重新验证")
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证不匹配，请重新验证")

    record = _tickets.get(ticket)
    if record is None or record.expires_at < now_ts():
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证已过期，请重新验证")
    if record.consumed:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证已使用，请重新验证")
    if (
        record.purpose != purpose
        or record.identifier_hash != identifier_hash
        or record.ip != ip
        or record.user_agent_hash != ua_hash
    ):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证不匹配，请重新验证")
    record.consumed = True


def check_send_limits(*, ip: str, purpose: str, email: str | None, username: str | None) -> None:
    cleanup()
    now = now_ts()
    identifier_hash = _hash(identifier_for(purpose, email, username))
    client = _redis()
    if client is not None:
        minute_count = _redis_incr_with_ttl(f"risk:send:ip:minute:{ip}", 60)
        hour_count = _redis_incr_with_ttl(f"risk:send:ip:hour:{ip}", 3600)
        day_count = _redis_incr_with_ttl(f"risk:send:identifier:day:{identifier_hash}", 86400)
        if (minute_count or 0) > settings.risk_ip_minute_limit:
            raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, detail="请求过于频繁，请稍后再试")
        if (hour_count or 0) > settings.risk_ip_hour_limit:
            raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, detail="请求过于频繁，请稍后再试")
        if (day_count or 0) > settings.risk_identifier_day_limit:
            raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, detail="今日验证码请求次数已达上限")
        return

    minute_count = sum(1 for ts, event_ip, _ in _send_events if event_ip == ip and ts >= now - 60)
    hour_count = sum(1 for ts, event_ip, _ in _send_events if event_ip == ip and ts >= now - 3600)
    day_count = sum(1 for ts, _, event_identifier in _send_events if event_identifier == identifier_hash and ts >= now - 86400)
    if minute_count >= settings.risk_ip_minute_limit:
        raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, detail="请求过于频繁，请稍后再试")
    if hour_count >= settings.risk_ip_hour_limit:
        raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, detail="请求过于频繁，请稍后再试")
    if day_count >= settings.risk_identifier_day_limit:
        raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, detail="今日验证码请求次数已达上限")
    _send_events.append((now, ip, identifier_hash))


def login_failure_count(*, ip: str, username: str) -> int:
    cleanup()
    key = _login_failure_key(ip, username)
    client = _redis()
    if client is not None:
        value = client.get(key)
        return int(value or 0)
    count, expires_at = _login_failures.get(key, (0, 0.0))
    return count if expires_at >= now_ts() else 0


def record_login_failure(*, ip: str, username: str) -> int:
    cleanup()
    key = _login_failure_key(ip, username)
    client = _redis()
    ttl = max(60, settings.risk_login_failure_ttl_seconds)
    if client is not None:
        count = _redis_incr_with_ttl(key, ttl)
        return int(count or 0)
    current, _ = _login_failures.get(key, (0, 0.0))
    current += 1
    _login_failures[key] = (current, now_ts() + ttl)
    return current


def clear_login_failures(*, ip: str, username: str) -> None:
    key = _login_failure_key(ip, username)
    client = _redis()
    if client is not None:
        client.delete(key)
        return
    _login_failures.pop(key, None)


def captcha_session_status(session_id: str, ip: str, ua_hash: str) -> dict[str, Any]:
    cleanup()
    client = _redis()
    session = _redis_get_session(session_id) if client is not None else _sessions.get(session_id)
    if session is None:
        return {"status": "expired", "risk_ticket": None}
    if session.ip != ip or session.user_agent_hash != ua_hash:
        return {"status": "mismatch", "risk_ticket": None}
    if session.risk_ticket:
        if client is not None:
            client.delete(_session_key(session_id))
        else:
            session.consumed = True
        return {"status": "verified", "risk_ticket": session.risk_ticket}
    return {"status": "pending", "risk_ticket": None}


def captcha_page_html(session_id: str, verify_url: str) -> str:
    scene = escape(settings.aliyun_captcha_scene_id)
    prefix = escape(settings.aliyun_captcha_prefix)
    session = escape(session_id)
    verify = escape(verify_url)
    if not captcha_is_enabled():
        body = "<p>当前未启用安全验证。</p>"
    elif not scene or not prefix:
        body = "<p>缺少 ALIYUN_CAPTCHA_SCENE_ID 或 ALIYUN_CAPTCHA_PREFIX 配置。</p>"
    else:
        body = f"""
        <div id="captcha-element"></div>
        <button id="captcha-button" type="button">开始安全验证</button>
        <p id="status">请完成拼图验证。</p>
        <script>
          window.AliyunCaptchaConfig = {{
            region: "cn",
            prefix: "{prefix}"
          }};
        </script>
        <script src="https://o.alicdn.com/captcha-frontend/aliyunCaptcha/AliyunCaptcha.js"></script>
        <script>
        const sessionId = "{session}";
        const verifyUrl = "{verify}";
        let captcha = null;
        function finish(ticket) {{
          const message = {{ type: "pokemonpicnic_captcha", sessionId, riskTicket: ticket || "" }};
          if (window.parent && window.parent !== window) window.parent.postMessage(message, "*");
          if (window.opener) window.opener.postMessage(message, "*");
          document.getElementById("status").textContent = "验证完成，可以回到游戏。";
        }}
        async function success(captchaVerifyParam) {{
          document.getElementById("status").textContent = "正在确认验证结果…";
          const resp = await fetch(verifyUrl, {{
            method: "POST",
            headers: {{ "Content-Type": "application/json" }},
            body: JSON.stringify({{ captcha_session_id: sessionId, captcha_verify_param: captchaVerifyParam }})
          }});
          const data = await resp.json().catch(() => ({{}}));
          if (resp.ok && data.risk_ticket) {{
            finish(data.risk_ticket);
            return {{ captchaResult: true, bizResult: true }};
          }}
          document.getElementById("status").textContent = data.detail || "验证失败，请重试。";
          if (captcha && typeof captcha.show === "function") captcha.show();
        }}
        function fail(result) {{
          console.error(result);
          document.getElementById("status").textContent = "验证未通过，请重试。";
        }}
        function getInstance(instance) {{
          captcha = instance;
        }}
        function onError(errorInfo) {{
          const code = errorInfo && errorInfo.code ? errorInfo.code : "";
          const msg = errorInfo && errorInfo.msg ? errorInfo.msg : "验证码初始化失败，请检查配置。";
          document.getElementById("status").textContent = code ? `${{msg}} (${{code}})` : msg;
        }}
        window.onload = function () {{
          if (typeof initAliyunCaptcha !== "function") {{
            document.getElementById("status").textContent = "验证码组件加载失败，请检查网络。";
            return;
          }}
          initAliyunCaptcha({{
            SceneId: "{scene}",
            mode: "popup",
            element: "#captcha-element",
            button: "#captcha-button",
            success,
            fail,
            getInstance,
            onError,
            slideStyle: {{ width: 360, height: 40 }},
            language: "cn"
          }});
        }};
        </script>
        """
    return f"""<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width,initial-scale=1" />
  <title>PokemonPicnic 安全验证</title>
  <style>
    body {{ font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif; padding: 32px; color: #222; }}
    #captcha-button {{ margin-top: 16px; padding: 10px 18px; border: 0; border-radius: 6px; background: #2f6fd6; color: white; cursor: pointer; }}
    #status {{ margin-top: 18px; color: #555; }}
  </style>
</head>
<body>
  <h2>PokemonPicnic 安全验证</h2>
  {body}
</body>
</html>"""


def _verify_aliyun_captcha(captcha_verify_param: str, ip: str) -> None:
    if not captcha_is_enabled():
        return
    if not captcha_verify_param:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="缺少安全验证参数")
    if not (
        settings.aliyun_captcha_scene_id
        and settings.aliyun_captcha_access_key_id
        and settings.aliyun_captcha_access_key_secret
    ):
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, detail="安全验证服务未配置")
    try:
        from alibabacloud_captcha20230305.client import Client as CaptchaClient
        from alibabacloud_captcha20230305 import models as captcha_models
        from alibabacloud_tea_openapi import models as open_api_models
    except ImportError as exc:
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, detail="安全验证 SDK 未安装") from exc

    config = open_api_models.Config(
        access_key_id=settings.aliyun_captcha_access_key_id,
        access_key_secret=settings.aliyun_captcha_access_key_secret,
    )
    config.endpoint = settings.aliyun_captcha_endpoint
    client = CaptchaClient(config)
    request = captcha_models.VerifyIntelligentCaptchaRequest(
        captcha_verify_param=captcha_verify_param,
        scene_id=settings.aliyun_captcha_scene_id,
    )
    for attr in ("remote_ip", "user_ip", "ip"):
        if hasattr(request, attr):
            setattr(request, attr, ip)
            break
    try:
        response = client.verify_intelligent_captcha(request)
    except Exception as exc:
        code = getattr(exc, "code", "")
        data = getattr(exc, "data", None) or {}
        detail = _captcha_provider_error_detail(code, data)
        logger.warning(
            "captcha_verify_failed provider_error=%s code=%s request_id=%s action=%s",
            type(exc).__name__,
            code,
            data.get("RequestId") if isinstance(data, dict) else None,
            (data.get("AccessDeniedDetail") or {}).get("AuthAction") if isinstance(data, dict) else None,
        )
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, detail=detail) from exc
    if not _captcha_response_ok(response):
        logger.info("captcha_rejected ip=%s response=%s", ip, _captcha_response_summary(response))
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="安全验证未通过，请重试")


def _captcha_provider_error_detail(code: str, data: Any) -> str:
    if code == "Forbidden.NoPermission":
        action = ""
        if isinstance(data, dict):
            action = (data.get("AccessDeniedDetail") or {}).get("AuthAction") or ""
        if action:
            return f"安全验证服务账号缺少权限：{action}"
        return "安全验证服务账号缺少权限"
    return "安全验证服务暂不可用，请稍后再试"


def _captcha_response_summary(response: Any) -> dict[str, Any]:
    body = getattr(response, "body", response)
    result = getattr(body, "result", None)
    return {
        "status_code": getattr(response, "status_code", None),
        "code": getattr(body, "code", None),
        "message": getattr(body, "message", None),
        "request_id": getattr(body, "request_id", None),
        "success": getattr(body, "success", None),
        "verify_result": getattr(result, "verify_result", None),
        "verify_code": getattr(result, "verify_code", None),
    }


def _captcha_response_ok(response: Any) -> bool:
    body = getattr(response, "body", response)
    result = getattr(body, "result", None)
    if result is None and isinstance(body, dict):
        result = body.get("result", body)
    if result is None:
        result = body
    if isinstance(result, dict):
        for key in ("verifyResult", "verify_result", "success", "passed"):
            if key in result:
                return bool(result[key])
    for attr in ("verify_result", "verifyResult", "success", "passed"):
        if hasattr(result, attr):
            return bool(getattr(result, attr))
    return False
