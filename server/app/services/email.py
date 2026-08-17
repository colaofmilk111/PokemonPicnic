"""邮箱验证码服务：生成 6 位随机码、存储(sha256)、5 分钟内校验、SMTP 发送。

开发模式（mail_dev_mode 或未配置 SMTP）：不真发邮件，把验证码打印到服务端日志，
并在 send_code 返回值里带回，便于本地联调。
"""

from __future__ import annotations

import hashlib
import secrets
import smtplib
from datetime import datetime, timedelta, timezone
from email.mime.multipart import MIMEMultipart
from email.mime.text import MIMEText

from fastapi import HTTPException, status
from sqlalchemy import delete, select
from sqlalchemy.orm import Session

from app.config import settings
from app.models.email_code import EmailCode


def _now() -> datetime:
    return datetime.now(timezone.utc)


def _as_utc(dt: datetime) -> datetime:
    """DB 取出的 DateTime 可能无时区（按 UTC 写入），统一视为 UTC。"""
    if dt.tzinfo is None:
        return dt.replace(tzinfo=timezone.utc)
    return dt.astimezone(timezone.utc)


def _cleanup_expired(db: Session) -> int:
    """删除已用/过期的验证码记录（housekeeping，避免 email_codes 表无限增长）。

    每次 send-code 顺手执行一次；表很小，开销可忽略。
    """
    cutoff = _now().replace(tzinfo=None)  # 与 DB 的 naive UTC 存储保持一致
    result = db.execute(
        delete(EmailCode).where(
            (EmailCode.consumed == True) | (EmailCode.expires_at < cutoff)  # noqa: E712
        )
    )
    db.commit()
    return result.rowcount or 0


def generate_code() -> str:
    """6 位随机数字（允许前导 0）。"""
    return f"{secrets.randbelow(1_000_000):06d}"


def _hash(code: str) -> str:
    return hashlib.sha256(code.encode()).hexdigest()


def send_code(db: Session, email: str, purpose: str, username: str | None = None) -> str | None:
    """生成并发送验证码。返回 code（仅 dev 模式），否则 None。"""
    # 冷却：同邮箱+用途距上次发送不足阈值则拒绝
    latest = db.scalar(
        select(EmailCode)
        .where(EmailCode.email == email, EmailCode.purpose == purpose)
        .order_by(EmailCode.created_at.desc())
        .limit(1)
    )
    if latest is not None:
        age = (_now() - _as_utc(latest.created_at)).total_seconds()
        if age < settings.code_send_cooldown_seconds:
            wait = int(settings.code_send_cooldown_seconds - age)
            raise HTTPException(
                status.HTTP_429_TOO_MANY_REQUESTS,
                detail=f"请求过于频繁，请 {wait} 秒后再试",
            )

    code = generate_code()
    now = _now()
    record = EmailCode(
        email=email,
        purpose=purpose,
        code_hash=_hash(code),
        created_at=now,  # 显式 UTC，避免依赖 DB 时区
        expires_at=now + timedelta(minutes=settings.code_expire_minutes),
    )
    db.add(record)
    db.commit()
    _cleanup_expired(db)  # 顺手清理过期/已用记录，避免表无限增长

    _deliver(email, code, purpose, username=username)
    return code if settings.mail_dev_mode else None


def verify_code(db: Session, email: str, purpose: str, code: str) -> None:
    """校验验证码：必须存在、未过期、未消耗、未超尝试次数、hash 匹配。成功后置为已消耗。"""
    record = db.scalar(
        select(EmailCode)
        .where(
            EmailCode.email == email,
            EmailCode.purpose == purpose,
            EmailCode.consumed == False,  # noqa: E712
        )
        .order_by(EmailCode.created_at.desc())
        .limit(1)
    )
    if record is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="请先获取验证码")

    if _now() > _as_utc(record.expires_at):
        record.consumed = True
        db.commit()
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="验证码已过期，请重新获取")

    record.attempts += 1
    if record.attempts > settings.code_max_attempts:
        record.consumed = True
        db.commit()
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="错误次数过多，请重新获取验证码")

    if not secrets.compare_digest(record.code_hash, _hash(code)):
        db.commit()
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="验证码不正确")

    record.consumed = True
    db.commit()


def _deliver(to: str, code: str, purpose: str, username: str | None = None) -> None:
    """发送邮件；未配置 SMTP 或 dev 模式时只打印。"""
    action = "注册账号" if purpose == "register" else "重置密码"
    subject = f"【PokemonPicnic】你的{action}验证码"
    username_line = f"<p>本次操作的账号用户名：<strong>{username}</strong></p>" if username else ""
    html = (
        f"<div style='font-family:sans-serif'>"
        f"<p>你好！你的{action}验证码是：</p>"
        f"{username_line}"
        f"<h2 style='letter-spacing:4px'>{code}</h2>"
        f"<p>验证码 5 分钟内有效，请勿向他人泄露。如非本人操作请忽略此邮件。</p>"
        f"</div>"
    )

    if settings.mail_dev_mode or not settings.smtp_host:
        print(f"[MAIL-DEV] -> {to} | {action}" + (f" | 用户名: {username}" if username else "") + f" | 验证码: {code}")
        return

    sender = settings.smtp_from or settings.smtp_username
    msg = MIMEMultipart("alternative")
    msg["From"] = f"{settings.mail_from_name} <{sender}>"
    msg["To"] = to
    msg["Subject"] = subject
    msg.attach(MIMEText(html, "html", "utf-8"))

    if settings.smtp_use_ssl:
        with smtplib.SMTP_SSL(settings.smtp_host, settings.smtp_port, timeout=15) as s:
            s.login(settings.smtp_username, settings.smtp_password)
            s.sendmail(sender, [to], msg.as_string())
    else:
        with smtplib.SMTP(settings.smtp_host, settings.smtp_port, timeout=15) as s:
            if settings.smtp_use_tls:
                s.starttls()
            s.login(settings.smtp_username, settings.smtp_password)
            s.sendmail(sender, [to], msg.as_string())
