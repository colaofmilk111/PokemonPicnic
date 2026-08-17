"""排行榜 DTO。"""

from __future__ import annotations

from pydantic import BaseModel


class LeaderboardRow(BaseModel):
    rank: int
    username: str
    value: int
