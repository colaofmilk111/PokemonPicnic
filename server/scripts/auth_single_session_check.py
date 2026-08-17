"""Focused checks for one active login session per player."""

from __future__ import annotations

import sys
from pathlib import Path
from types import SimpleNamespace

from fastapi import HTTPException

SERVER_ROOT = Path(__file__).resolve().parents[1]
if str(SERVER_ROOT) not in sys.path:
    sys.path.insert(0, str(SERVER_ROOT))

from app.core import deps  # noqa: E402
from app.core.security import create_access_token  # noqa: E402
from app.models.account import Account  # noqa: E402
from app.models.player import Player  # noqa: E402
from app.services import login_sessions  # noqa: E402


class FakeDb:
    def __init__(self, account, player):
        self.account = account
        self.player = player

    def get(self, model, row_id: int):
        if model is Player:
            return self.player if row_id == self.player.id else None
        if model is Account:
            return self.account if row_id == self.account.id else None
        return None


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def require_replaced(token: str, db: FakeDb) -> None:
    try:
        deps.get_current_player(token=token, db=db)
    except HTTPException as exc:
        require(exc.status_code == 401, "replaced token must return 401")
        require("其他设备" in str(exc.detail), "replaced token must explain why it was rejected")
        return
    raise AssertionError("replaced token remained valid")


def main() -> int:
    account = SimpleNamespace(id=7, login_session_id=None, selected_player_id=42)
    player = SimpleNamespace(
        id=42,
        account_id=account.id,
        slot_index=1,
        deleted_at=None,
        account=account,
    )
    db = FakeDb(account, player)

    legacy_token = create_access_token(player.id)
    require(deps.get_current_player(token=legacy_token, db=db) is player, "legacy token compatibility")

    login_sessions.rotate_session(account)
    first_token = login_sessions.issue_save_token(account, player)
    first_account_token = login_sessions.issue_account_token(account)
    require(deps.get_current_player(token=first_token, db=db) is player, "first save token")
    require(deps.get_current_account(token=first_account_token, db=db) is account, "first account token")
    require_replaced(legacy_token, db)

    login_sessions.rotate_session(account)
    second_token = login_sessions.issue_save_token(account, player)
    require(deps.get_current_player(token=second_token, db=db) is player, "second save token")
    require_replaced(first_token, db)

    login_sessions.revoke_access_tokens(account)
    require_replaced(second_token, db)

    print("[PASS] single active login session checks completed")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
