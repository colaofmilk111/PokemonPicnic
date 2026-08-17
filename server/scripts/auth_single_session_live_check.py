"""Live API check that a second login invalidates the first token."""

from __future__ import annotations

import argparse
import json
import sys
import time
from pathlib import Path
from urllib import error, request

from sqlalchemy import delete

SERVER_ROOT = Path(__file__).resolve().parents[1]
if str(SERVER_ROOT) not in sys.path:
    sys.path.insert(0, str(SERVER_ROOT))

from app.core.security import hash_password  # noqa: E402
from app.database import SessionLocal  # noqa: E402
from app.models.player import Player  # noqa: E402
from app.models.player_pokemon import (  # noqa: E402
    PlayerPokedexSpecies,
    PlayerPokemon,
    PlayerSpeciesAffection,
)


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def request_json(
    method: str,
    url: str,
    payload: dict | None = None,
    token: str | None = None,
) -> tuple[int, dict]:
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    headers = {"Accept": "application/json", "Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = request.Request(url, data=data, method=method, headers=headers)
    for attempt in range(20):
        try:
            with request.urlopen(req, timeout=20) as response:
                return response.status, json.loads(response.read() or b"{}")
        except error.HTTPError as exc:
            return exc.code, json.loads(exc.read() or b"{}")
        except error.URLError:
            if attempt >= 19:
                raise
            time.sleep(0.25)
    raise AssertionError("unreachable request retry state")


def cleanup_player(player_id: int) -> None:
    with SessionLocal() as db:
        db.execute(delete(PlayerSpeciesAffection).where(PlayerSpeciesAffection.player_id == player_id))
        db.execute(delete(PlayerPokedexSpecies).where(PlayerPokedexSpecies.player_id == player_id))
        db.execute(delete(PlayerPokemon).where(PlayerPokemon.player_id == player_id))
        db.execute(delete(Player).where(Player.id == player_id))
        db.commit()


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://127.0.0.1:8000/api/v1")
    args = parser.parse_args()

    suffix = str(int(time.time() * 1000))
    username = f"pp_single_login_{suffix}"[:32]
    password = "Single-login-check-2026"
    with SessionLocal() as db:
        player = Player(
            username=username,
            email=f"{username}@example.test",
            password_hash=hash_password(password),
            coins=300,
            berries={},
            ingredients={},
        )
        db.add(player)
        db.commit()
        db.refresh(player)
        player_id = player.id

    try:
        login_url = f"{args.base_url.rstrip('/')}/auth/login"
        session_url = f"{args.base_url.rstrip('/')}/auth/session"
        credentials = {"username": username, "password": password}

        first_status, first_login = request_json("POST", login_url, credentials)
        second_status, second_login = request_json("POST", login_url, credentials)
        require(first_status == 200 and first_login.get("access_token"), "first login failed")
        require(second_status == 200 and second_login.get("access_token"), "second login failed")

        old_status, old_body = request_json("GET", session_url, token=first_login["access_token"])
        new_status, _ = request_json("GET", session_url, token=second_login["access_token"])
        require(old_status == 401, f"old token returned {old_status}, expected 401")
        require("其他设备" in str(old_body.get("detail", "")), "old token returned no replacement detail")
        require(new_status == 200, f"new token returned {new_status}, expected 200")
    finally:
        cleanup_player(player_id)

    print("[PASS] live second-login replacement check completed")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
