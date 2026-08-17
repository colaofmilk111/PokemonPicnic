"""Account identity shared by one or more player save slots."""

from __future__ import annotations

from datetime import datetime
from typing import TYPE_CHECKING

from sqlalchemy import DateTime, Integer, JSON, String, func
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.database import Base

if TYPE_CHECKING:
    from app.models.player import Player


class Account(Base):
    __tablename__ = "accounts"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    username: Mapped[str] = mapped_column(String(32), unique=True, index=True, nullable=False)
    email: Mapped[str] = mapped_column(String(128), unique=True, index=True, nullable=False)
    password_hash: Mapped[str] = mapped_column(String(255), nullable=False)
    permissions: Mapped[dict | None] = mapped_column(JSON, nullable=True)
    login_session_id: Mapped[str | None] = mapped_column(String(36), nullable=True)
    selected_player_id: Mapped[int | None] = mapped_column(Integer, nullable=True)
    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)

    players: Mapped[list["Player"]] = relationship(
        back_populates="account",
        foreign_keys="Player.account_id",
    )

    def __repr__(self) -> str:
        return f"<Account {self.username}>"
