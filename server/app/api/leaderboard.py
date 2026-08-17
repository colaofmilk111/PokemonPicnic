"""排行榜：查询 + SSE 实时推送。"""

from __future__ import annotations

import asyncio
import json

from fastapi import APIRouter, Query
from sqlalchemy import desc, func, select
from sse_starlette.sse import EventSourceResponse

from app.database import SessionLocal
from app.models.account import Account
from app.models.leaderboard import LeaderboardEntry
from app.models.player import Player
from app.schemas.leaderboard import LeaderboardRow

router = APIRouter()


def _top_rows(metric: str, limit: int) -> list[LeaderboardRow]:
    """计算排行榜。'coins' 优先实时从玩家表派生；其余从 leaderboard_entries 取。"""
    db = SessionLocal()
    try:
        if metric == "coins":
            stmt = (
                select(Account.username, Player.slot_index, Player.coins)
                .join(Account, Player.account_id == Account.id)
                .where(Player.deleted_at.is_(None))
                .order_by(desc(Player.coins))
                .limit(limit)
            )
            results = [(f"{name} · 存档 {slot_index}", value) for name, slot_index, value in db.execute(stmt).all()]
        else:
            stmt = (
                select(LeaderboardEntry.player_id, LeaderboardEntry.value, Account.username, Player.slot_index)
                .join(Player, LeaderboardEntry.player_id == Player.id)
                .join(Account, Player.account_id == Account.id)
                .where(LeaderboardEntry.metric == metric, Player.deleted_at.is_(None))
                .order_by(desc(LeaderboardEntry.value))
                .limit(limit)
            )
            results = [
                (f"{name} · 存档 {slot_index}", value)
                for _pid, value, name, slot_index in db.execute(stmt).all()
            ]
    finally:
        db.close()

    return [LeaderboardRow(rank=i + 1, username=name, value=value) for i, (name, value) in enumerate(results)]


@router.get("", response_model=list[LeaderboardRow])
def leaderboard(
    metric: str = Query(default="coins"),
    limit: int = Query(default=20, ge=1, le=100),
):
    return _top_rows(metric, limit)


@router.get("/stream")
async def stream(
    metric: str = Query(default="coins"),
    limit: int = Query(default=20, ge=1, le=100),
):
    """SSE：每 5 秒推送一次当前榜单。Unity WebGL 端可用 JS EventSource 桥接。"""

    async def event_generator():
        while True:
            rows = _top_rows(metric, limit)
            payload = [r.model_dump() for r in rows]
            yield {"event": "update", "data": json.dumps(payload)}
            await asyncio.sleep(5)

    return EventSourceResponse(event_generator())
