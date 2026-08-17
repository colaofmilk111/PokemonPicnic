"""玩家模型。币、树果库存、食材库存均存于此（弱联机下服务端为权威副本）。"""

from __future__ import annotations

from datetime import datetime
from typing import TYPE_CHECKING

from sqlalchemy import JSON, Boolean, DateTime, ForeignKey, Integer, String, UniqueConstraint, func
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.database import Base

if TYPE_CHECKING:
    from app.models.account import Account


class Player(Base):
    __tablename__ = "players"
    __table_args__ = (
        UniqueConstraint("account_id", "slot_index", name="uq_players_account_slot"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    username: Mapped[str] = mapped_column(String(32), unique=True, index=True, nullable=False)
    email: Mapped[str] = mapped_column(String(128), unique=True, index=True, nullable=False)
    password_hash: Mapped[str] = mapped_column(String(255), nullable=False)
    login_session_id: Mapped[str | None] = mapped_column(String(36), nullable=True)

    # Legacy identity columns stay populated so old schemas can still be inspected safely.
    # Public identity and authentication are owned by Account after migration 0011.
    account_id: Mapped[int] = mapped_column(ForeignKey("accounts.id"), index=True, nullable=False)
    slot_index: Mapped[int] = mapped_column(Integer, nullable=False)
    slot_name: Mapped[str] = mapped_column(String(32), nullable=False)
    is_main: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    deleted_at: Mapped[datetime | None] = mapped_column(DateTime, nullable=True)
    updated_at: Mapped[datetime] = mapped_column(
        DateTime, server_default=func.now(), onupdate=func.now(), nullable=False
    )

    account: Mapped["Account"] = relationship(back_populates="players", foreign_keys=[account_id])

    # 经济
    coins: Mapped[int] = mapped_column(Integer, default=300, nullable=False)  # 初始币

    # 树果/食材：{"<key>": <count>} 形式（具体键由后续阶段定义）
    berries: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)
    ingredients: Mapped[dict] = mapped_column(JSON, default=dict, nullable=False)

    # 会话/进度存档：{day, phase, hour, isClosing} 等，退出时保存、重进读取
    session_state: Mapped[dict | None] = mapped_column(JSON, nullable=True)
    permissions: Mapped[dict | None] = mapped_column(JSON, nullable=True)
    secret_spice_purchase_state: Mapped[dict | None] = mapped_column(JSON, nullable=True)
    bond_choice_state: Mapped[dict | None] = mapped_column(JSON, nullable=True)

    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)

    def __repr__(self) -> str:
        return f"<Player account={self.account_id} slot={self.slot_index} coins={self.coins}>"
