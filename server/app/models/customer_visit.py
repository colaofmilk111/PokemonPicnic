"""Server-generated customer visits used for P5 settlement/recruitment."""

from __future__ import annotations

from datetime import datetime

from sqlalchemy import Boolean, DateTime, ForeignKey, JSON, String, func
from sqlalchemy.orm import Mapped, mapped_column

from app.database import Base


class PlayerCustomerVisit(Base):
    __tablename__ = "player_customer_visits"

    id: Mapped[str] = mapped_column(String(36), primary_key=True)
    player_id: Mapped[int] = mapped_column(ForeignKey("players.id"), index=True, nullable=False)
    species_id: Mapped[str] = mapped_column(String(4), index=True, nullable=False)
    is_shiny: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    wants: Mapped[list] = mapped_column(JSON, default=list, nullable=False)
    status: Mapped[str] = mapped_column(String(16), default="waiting", index=True, nullable=False)
    served_dish_id: Mapped[str | None] = mapped_column(String(64), nullable=True)
    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)
    settled_at: Mapped[datetime | None] = mapped_column(DateTime, nullable=True)
