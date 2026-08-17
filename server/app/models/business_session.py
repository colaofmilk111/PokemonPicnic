"""Batch business sessions used for chunked settlement and anti-cheat checks."""

from __future__ import annotations

from datetime import datetime

from sqlalchemy import DateTime, Float, ForeignKey, Integer, JSON, String, Text, func
from sqlalchemy.orm import Mapped, mapped_column

from app.database import Base


class PlayerBusinessSession(Base):
    __tablename__ = "player_business_sessions"

    id: Mapped[str] = mapped_column(String(36), primary_key=True)
    player_id: Mapped[int] = mapped_column(ForeignKey("players.id"), index=True, nullable=False)
    status: Mapped[str] = mapped_column(String(16), default="active", index=True, nullable=False)
    day: Mapped[int] = mapped_column(Integer, default=1, nullable=False)
    rules_version: Mapped[str] = mapped_column(String(32), nullable=False)
    seed: Mapped[int] = mapped_column(Integer, nullable=False)
    max_speed: Mapped[int] = mapped_column(Integer, default=3, nullable=False)
    chunk_seconds: Mapped[int] = mapped_column(Integer, default=10, nullable=False)
    start_game_hour: Mapped[float] = mapped_column(Float, default=8.0, nullable=False)
    last_confirmed_game_hour: Mapped[float] = mapped_column(Float, default=8.0, nullable=False)
    last_confirmed_chunk: Mapped[int] = mapped_column(Integer, default=-1, nullable=False)
    checksum: Mapped[str] = mapped_column(String(64), nullable=False)
    snapshot: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)
    server_state: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)
    anomaly_reason: Mapped[str | None] = mapped_column(Text, nullable=True)
    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)
    updated_at: Mapped[datetime] = mapped_column(
        DateTime, server_default=func.now(), onupdate=func.now(), nullable=False
    )
    finished_at: Mapped[datetime | None] = mapped_column(DateTime, nullable=True)


class PlayerBusinessChunk(Base):
    __tablename__ = "player_business_chunks"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    session_id: Mapped[str] = mapped_column(ForeignKey("player_business_sessions.id"), index=True, nullable=False)
    player_id: Mapped[int] = mapped_column(ForeignKey("players.id"), index=True, nullable=False)
    chunk_index: Mapped[int] = mapped_column(Integer, nullable=False)
    from_game_hour: Mapped[float] = mapped_column(Float, nullable=False)
    to_game_hour: Mapped[float] = mapped_column(Float, nullable=False)
    real_elapsed_seconds: Mapped[float] = mapped_column(Float, nullable=False)
    speed_segments: Mapped[list] = mapped_column(JSON, default=list, nullable=False)
    client_summary: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)
    request_payload: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)
    request_hash: Mapped[str] = mapped_column(String(64), default="", nullable=False)
    server_summary: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)
    previous_checksum: Mapped[str] = mapped_column(String(64), nullable=False)
    checksum: Mapped[str] = mapped_column(String(64), nullable=False)
    status: Mapped[str] = mapped_column(String(16), default="accepted", nullable=False)
    anomaly_reason: Mapped[str | None] = mapped_column(Text, nullable=True)
    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)
