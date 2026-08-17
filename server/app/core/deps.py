"""FastAPI 依赖：从 JWT 解析当前玩家。"""

from __future__ import annotations

from fastapi import Depends, HTTPException, status
from fastapi.security import OAuth2PasswordBearer
from sqlalchemy import select
from sqlalchemy.orm import Session

from app.core.security import JWTError, decode_token
from app.database import get_db
from app.models.account import Account
from app.models.player import Player
from app.services import login_sessions

oauth2_scheme = OAuth2PasswordBearer(tokenUrl="/api/v1/auth/login")

INVALID_CREDENTIALS_EXCEPTION = HTTPException(
    status_code=status.HTTP_401_UNAUTHORIZED,
    detail="登录已过期，请重新登录",
    headers={"WWW-Authenticate": "Bearer"},
)

SESSION_REPLACED_EXCEPTION = HTTPException(
    status_code=status.HTTP_401_UNAUTHORIZED,
    detail="账号已在其他设备登录，请重新登录",
    headers={"WWW-Authenticate": "Bearer"},
)


def get_current_player(
    token: str = Depends(oauth2_scheme),
    db: Session = Depends(get_db),
) -> Player:
    try:
        payload = decode_token(token)
        player_id = int(payload.get("sub", "0"))
    except (JWTError, ValueError):
        raise INVALID_CREDENTIALS_EXCEPTION

    player = db.get(Player, player_id)
    if player is None or player.deleted_at is not None:
        raise INVALID_CREDENTIALS_EXCEPTION
    account = db.get(Account, player.account_id)
    if account is None:
        raise INVALID_CREDENTIALS_EXCEPTION

    scope = payload.get(login_sessions.JWT_SCOPE_CLAIM)
    if scope == login_sessions.SAVE_SCOPE:
        try:
            token_account_id = int(payload.get(login_sessions.JWT_ACCOUNT_ID_CLAIM, "0"))
        except (TypeError, ValueError):
            raise INVALID_CREDENTIALS_EXCEPTION
        if token_account_id != account.id:
            raise INVALID_CREDENTIALS_EXCEPTION
        if account.selected_player_id != player.id:
            raise INVALID_CREDENTIALS_EXCEPTION
    elif scope is None:
        # Tokens issued before P5-5m only identify the migrated original save.
        if player.slot_index != 1 or account.selected_player_id != player.id:
            raise INVALID_CREDENTIALS_EXCEPTION
    else:
        raise INVALID_CREDENTIALS_EXCEPTION

    if not login_sessions.token_matches_current_session(account, payload):
        raise SESSION_REPLACED_EXCEPTION
    return player


def get_current_account(
    token: str = Depends(oauth2_scheme),
    db: Session = Depends(get_db),
) -> Account:
    try:
        payload = decode_token(token)
        if payload.get(login_sessions.JWT_SCOPE_CLAIM) != login_sessions.ACCOUNT_SCOPE:
            raise INVALID_CREDENTIALS_EXCEPTION
        account_id = int(payload.get("sub", "0"))
    except (JWTError, TypeError, ValueError):
        raise INVALID_CREDENTIALS_EXCEPTION

    account = db.get(Account, account_id)
    if account is None:
        raise INVALID_CREDENTIALS_EXCEPTION
    if not login_sessions.token_matches_current_session(account, payload):
        raise SESSION_REPLACED_EXCEPTION
    return account
