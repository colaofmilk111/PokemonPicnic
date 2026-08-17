"""Single-active-login token issuance and validation."""

from __future__ import annotations

from hmac import compare_digest
from typing import Any
from uuid import uuid4

from app.core.security import create_access_token
from app.models.account import Account
from app.models.player import Player

JWT_SESSION_CLAIM = "sid"
JWT_SCOPE_CLAIM = "scope"
JWT_ACCOUNT_ID_CLAIM = "aid"
ACCOUNT_SCOPE = "account"
SAVE_SCOPE = "save"


def rotate_session(account: Account) -> str:
    session_id = str(uuid4())
    account.login_session_id = session_id
    return session_id


def issue_account_token(account: Account) -> str:
    return create_access_token(
        account.id,
        {
            JWT_SESSION_CLAIM: account.login_session_id,
            JWT_SCOPE_CLAIM: ACCOUNT_SCOPE,
        },
    )


def issue_save_token(account: Account, player: Player) -> str:
    if player.account_id != account.id:
        raise ValueError("player does not belong to account")
    return create_access_token(
        player.id,
        {
            JWT_SESSION_CLAIM: account.login_session_id,
            JWT_SCOPE_CLAIM: SAVE_SCOPE,
            JWT_ACCOUNT_ID_CLAIM: account.id,
        },
    )


def revoke_access_tokens(account: Account) -> None:
    # Keep a non-null sentinel so legacy tokens without a sid are also rejected.
    rotate_session(account)


def token_matches_current_session(account: Account, payload: dict[str, Any]) -> bool:
    current_session_id = account.login_session_id
    token_session_id = payload.get(JWT_SESSION_CLAIM)
    if current_session_id is None:
        # Compatibility for JWTs issued before single-login sessions existed.
        return token_session_id is None
    if not isinstance(token_session_id, str):
        return False
    return compare_digest(current_session_id, token_session_id)


def issue_access_token(player: Player) -> str:
    """Compatibility helper for focused legacy checks and transitional callers."""
    account = getattr(player, "account", None)
    if account is not None:
        rotate_session(account)
        return issue_save_token(account, player)
    session_id = str(uuid4())
    player.login_session_id = session_id
    return create_access_token(player.id, {JWT_SESSION_CLAIM: session_id})


__all__ = [
    "ACCOUNT_SCOPE",
    "SAVE_SCOPE",
    "JWT_ACCOUNT_ID_CLAIM",
    "JWT_SCOPE_CLAIM",
    "rotate_session",
    "issue_account_token",
    "issue_save_token",
    "issue_access_token",
    "revoke_access_tokens",
    "token_matches_current_session",
]
