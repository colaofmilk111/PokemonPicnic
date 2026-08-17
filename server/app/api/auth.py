"""认证：发送验证码、注册(邮箱+验证码)、登录、找回密码、当前用户。"""

from __future__ import annotations

from fastapi import APIRouter, Depends, HTTPException, Request, status
from fastapi.responses import HTMLResponse
from sqlalchemy import select
from sqlalchemy.exc import IntegrityError
from sqlalchemy.orm import Session

from app.config import settings
from app.core.deps import get_current_account, get_current_player
from app.core.security import hash_password, verify_password
from app.database import get_db
from app.models.account import Account
from app.models.player import Player
from app.schemas.player import (
    CaptchaSessionRequest,
    CaptchaSessionResult,
    CaptchaSessionStatusResult,
    CaptchaVerifyRequest,
    CaptchaVerifyResult,
    LoginRequest,
    MultiSlotLoginResult,
    MessageResult,
    PlayerOut,
    PlayerWithToken,
    PlayerCapabilities,
    RegisterRequest,
    ResetPasswordRequest,
    SaveSlotListResult,
    SaveSlotRequest,
    SaveSlotSelectResult,
    SendCodeRequest,
    SendCodeResult,
)
from app.services import client_ip, login_sessions, risk_control, save_slots
from app.services import email as email_service
from app.services import pokemon_progress

router = APIRouter()


def _to_out(player: Player, db: Session) -> PlayerOut:
    pokemon_progress.ensure_starters(db, player)
    account = player.account or db.get(Account, player.account_id)
    if account is None:
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="账号不存在")
    permissions = account.permissions if isinstance(account.permissions, dict) else {}
    return PlayerOut(
        id=player.id,
        username=account.username,
        email=account.email,
        coins=player.coins,
        berries=dict(player.berries or {}),
        ingredients=dict(player.ingredients or {}),
        session_state=player.session_state,
        capabilities=PlayerCapabilities(
            can_view_business_debug=bool(permissions.get("business_debug"))
        ),
        p5=pokemon_progress.build_p5_state(db, player),
        created_at=player.created_at,
    )


def _find_account_by_identifier(
    db: Session,
    *,
    email: str | None = None,
    username: str | None = None,
) -> Account | None:
    if email:
        return db.scalar(select(Account).where(Account.email == email))
    if username:
        return db.scalar(select(Account).where(Account.username == username.strip()))
    return None


@router.post("/captcha/session", response_model=CaptchaSessionResult)
def create_captcha_session(payload: CaptchaSessionRequest, request: Request):
    if not risk_control.captcha_is_enabled():
        return CaptchaSessionResult(enabled=False)
    ip = client_ip.get_client_ip(request)
    session = risk_control.create_captcha_session(
        purpose=payload.purpose,
        email=str(payload.email) if payload.email else None,
        username=payload.username,
        ip=ip,
        ua_hash=risk_control.user_agent_hash(request),
    )
    verify_url = str(request.url_for("captcha_page")).split("?")[0] + f"?session_id={session.session_id}"
    return CaptchaSessionResult(
        enabled=True,
        session_id=session.session_id,
        verify_url=verify_url,
        expires_in_seconds=settings.risk_ticket_expire_minutes * 60,
    )


@router.get("/captcha/session/{session_id}", response_model=CaptchaSessionStatusResult)
def get_captcha_session_status(session_id: str, request: Request):
    status_result = risk_control.captcha_session_status(
        session_id,
        client_ip.get_client_ip(request),
        risk_control.user_agent_hash(request),
    )
    return CaptchaSessionStatusResult(**status_result)


@router.get("/captcha/page", response_class=HTMLResponse, name="captcha_page")
def captcha_page(session_id: str, request: Request):
    verify_url = str(request.url_for("verify_captcha"))
    return HTMLResponse(risk_control.captcha_page_html(session_id, verify_url))


@router.post("/captcha/verify", response_model=CaptchaVerifyResult, name="verify_captcha")
def verify_captcha(payload: CaptchaVerifyRequest, request: Request):
    ticket = risk_control.verify_captcha_session(
        session_id=payload.captcha_session_id,
        captcha_verify_param=payload.captcha_verify_param,
        ip=client_ip.get_client_ip(request),
        ua_hash=risk_control.user_agent_hash(request),
    )
    return CaptchaVerifyResult(risk_ticket=ticket)


@router.post("/send-code", response_model=SendCodeResult)
def send_code(payload: SendCodeRequest, request: Request, db: Session = Depends(get_db)):
    """发送 6 位验证码到邮箱（register / reset）。dev 模式下响应里带 dev_code。

    前置校验（拦截在发码之前，避免浪费一次邮件发送）：
    - register：邮箱未被注册、用户名（若提供）未被占用
    - reset：邮箱必须已注册
    """
    ip = client_ip.get_client_ip(request)
    email_value = str(payload.email) if payload.email else None
    risk_control.consume_risk_ticket(
        ticket=payload.risk_ticket,
        purpose=payload.purpose,
        email=email_value,
        username=payload.username,
        ip=ip,
        ua_hash=risk_control.user_agent_hash(request),
    )
    risk_control.check_send_limits(ip=ip, purpose=payload.purpose, email=email_value, username=payload.username)

    if payload.purpose == "register":
        if db.scalar(select(Account).where(Account.email == payload.email)):
            raise HTTPException(status.HTTP_409_CONFLICT, detail="该邮箱已注册")
        if payload.username and db.scalar(select(Account).where(Account.username == payload.username)):
            raise HTTPException(status.HTTP_409_CONFLICT, detail="用户名已被占用")
        send_to = payload.email
        username_for_mail = None
    else:  # reset
        account = _find_account_by_identifier(db, email=payload.email, username=payload.username)
        if account is None:
            raise HTTPException(status.HTTP_404_NOT_FOUND, detail="用户名或邮箱未注册")
        send_to = account.email
        username_for_mail = account.username

    code = email_service.send_code(db, send_to, payload.purpose, username=username_for_mail)
    return SendCodeResult(dev_code=code)


@router.post("/register", response_model=PlayerWithToken, status_code=status.HTTP_201_CREATED)
def register(payload: RegisterRequest, db: Session = Depends(get_db)):
    # 1) 校验验证码（purpose=register）
    email_service.verify_code(db, payload.email, "register", payload.code)
    # 2) 唯一性
    if db.scalar(select(Account).where(Account.username == payload.username)):
        raise HTTPException(status.HTTP_409_CONFLICT, detail="用户名已被占用")
    if db.scalar(select(Account).where(Account.email == payload.email)):
        raise HTTPException(status.HTTP_409_CONFLICT, detail="该邮箱已注册")
    # 3) Create the account and its primary save while retaining legacy player identity columns.
    account = Account(
        username=payload.username,
        email=payload.email,
        password_hash=hash_password(payload.password),
        permissions=None,
    )
    db.add(account)
    try:
        db.flush()
        player = Player(
            account_id=account.id,
            slot_index=1,
            slot_name="存档 1",
            is_main=True,
            username=payload.username,
            email=payload.email,
            password_hash=account.password_hash,
            coins=300,
            berries={},
            ingredients={},
        )
        db.add(player)
        db.flush()
        account.selected_player_id = player.id
        db.commit()
    except IntegrityError:
        # 并发兜底：两个请求同时穿过预检时，DB 唯一约束仍能拦住，并返回干净的 409
        db.rollback()
        raise HTTPException(status.HTTP_409_CONFLICT, detail="用户名或邮箱已被占用")
    db.refresh(player)
    pokemon_progress.ensure_starters(db, player)

    login_sessions.rotate_session(account)
    token = login_sessions.issue_save_token(account, player)
    account_token = login_sessions.issue_account_token(account)
    db.commit()
    out = _to_out(player, db)
    return PlayerWithToken(
        **out.model_dump(),
        access_token=token,
        account_token=account_token,
        save_slots=save_slots.list_slot_summaries(db, account.id),
    )


@router.post("/login", response_model=PlayerWithToken | MultiSlotLoginResult)
def login(payload: LoginRequest, request: Request, db: Session = Depends(get_db)):
    account = payload.username.strip()
    ip = client_ip.get_client_ip(request)
    captcha_passed = False
    if risk_control.captcha_is_enabled() and risk_control.login_failure_count(ip=ip, username=account) >= 5:
        risk_control.consume_risk_ticket(
            ticket=payload.risk_ticket,
            purpose="login",
            email=None,
            username=account,
            ip=ip,
            ua_hash=risk_control.user_agent_hash(request),
        )
        captcha_passed = True
    q = select(Account).where(Account.email == account) if "@" in account else select(Account).where(Account.username == account)
    account_row = db.scalar(q)
    if account_row is None or not verify_password(payload.password, account_row.password_hash):
        failure_count = risk_control.record_login_failure(ip=ip, username=account)
        if risk_control.captcha_is_enabled() and failure_count >= 5 and not captcha_passed:
            raise HTTPException(status.HTTP_428_PRECONDITION_REQUIRED, detail="登录失败次数较多，请先完成安全验证")
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="用户名/邮箱或密码错误")

    risk_control.clear_login_failures(ip=ip, username=account)
    login_sessions.rotate_session(account_row)
    slots = save_slots.active_slots(db, account_row.id)
    summaries = save_slots.list_slot_summaries(db, account_row.id)
    account_token = login_sessions.issue_account_token(account_row)
    if len(slots) != 1:
        account_row.selected_player_id = None
        db.commit()
        return MultiSlotLoginResult(
            account_token=account_token,
            save_slots=summaries,
            requires_slot_selection=True,
        )

    player = slots[0]
    account_row.selected_player_id = player.id
    token = login_sessions.issue_save_token(account_row, player)
    db.commit()
    out = _to_out(player, db)
    return PlayerWithToken(
        **out.model_dump(),
        access_token=token,
        account_token=account_token,
        save_slots=summaries,
        requires_slot_selection=False,
    )


@router.post("/reset-password", response_model=MessageResult)
def reset_password(payload: ResetPasswordRequest, db: Session = Depends(get_db)):
    # 1) 校验验证码（purpose=reset）
    account = _find_account_by_identifier(db, email=payload.email, username=payload.username)
    if account is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="用户名或邮箱未注册")
    email_service.verify_code(db, account.email, "reset", payload.code)
    # 2) 找回：按邮箱或用户名定位账号并重置密码
    account.password_hash = hash_password(payload.new_password)
    login_sessions.revoke_access_tokens(account)
    db.commit()
    return MessageResult(detail="密码已重置，请使用新密码登录")


@router.get("/me", response_model=PlayerOut)
def me(current: Player = Depends(get_current_player), db: Session = Depends(get_db)):
    return _to_out(current, db)


@router.get("/session", response_model=MessageResult)
def session_status(current: Player = Depends(get_current_player)):
    return MessageResult(detail="ok")


@router.get("/save-slots", response_model=SaveSlotListResult)
def get_save_slots(
    current: Account = Depends(get_current_account),
    db: Session = Depends(get_db),
):
    return SaveSlotListResult(save_slots=save_slots.list_slot_summaries(db, current.id))


@router.post("/save-slots/select", response_model=SaveSlotSelectResult)
def select_save_slot(
    payload: SaveSlotRequest,
    current: Account = Depends(get_current_account),
    db: Session = Depends(get_db),
):
    player = save_slots.select_slot(db, current, payload.slot_id)
    db.refresh(current)
    out = _to_out(player, db)
    return SaveSlotSelectResult(
        **out.model_dump(),
        access_token=login_sessions.issue_save_token(current, player),
        account_token=login_sessions.issue_account_token(current),
        save_slots=save_slots.list_slot_summaries(db, current.id),
    )


@router.post("/save-slots/create", response_model=SaveSlotListResult)
def create_save_slot(
    current: Account = Depends(get_current_account),
    db: Session = Depends(get_db),
):
    save_slots.create_slot(db, current)
    return SaveSlotListResult(save_slots=save_slots.list_slot_summaries(db, current.id))


@router.post("/save-slots/set-main", response_model=SaveSlotListResult)
def set_main_save_slot(
    payload: SaveSlotRequest,
    current: Account = Depends(get_current_account),
    db: Session = Depends(get_db),
):
    save_slots.set_main_slot(db, current, payload.slot_id)
    return SaveSlotListResult(save_slots=save_slots.list_slot_summaries(db, current.id))


@router.post("/save-slots/delete", response_model=SaveSlotListResult)
def delete_save_slot(
    payload: SaveSlotRequest,
    current: Account = Depends(get_current_account),
    db: Session = Depends(get_db),
):
    save_slots.delete_slot(db, current, payload.slot_id)
    return SaveSlotListResult(save_slots=save_slots.list_slot_summaries(db, current.id))
