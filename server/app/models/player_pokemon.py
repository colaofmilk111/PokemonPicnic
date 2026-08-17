"""Player-owned Pokemon, recruitment affection, and Pokedex registration."""

from __future__ import annotations

from datetime import datetime

from sqlalchemy import Boolean, DateTime, ForeignKey, Integer, Numeric, String, UniqueConstraint, func
from sqlalchemy.orm import Mapped, mapped_column

from app.database import Base


class PlayerSpeciesAffection(Base):
    __tablename__ = "player_species_affection"
    __table_args__ = (
        UniqueConstraint("player_id", "species_id", name="uq_player_species_affection"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    player_id: Mapped[int] = mapped_column(ForeignKey("players.id"), index=True, nullable=False)
    species_id: Mapped[str] = mapped_column(String(4), index=True, nullable=False)
    current_affection: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)
    updated_at: Mapped[datetime] = mapped_column(
        DateTime, server_default=func.now(), onupdate=func.now(), nullable=False
    )


class PlayerPokemon(Base):
    __tablename__ = "player_pokemon"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    player_id: Mapped[int] = mapped_column(ForeignKey("players.id"), index=True, nullable=False)
    species_id: Mapped[str] = mapped_column(String(4), index=True, nullable=False)
    is_shiny: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    evolution_affection_current: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    evolution_affection_cap: Mapped[int] = mapped_column(Integer, default=1, nullable=False)
    is_active: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    staff_role: Mapped[str] = mapped_column(String(16), default="waiter", nullable=False)
    stamina: Mapped[float] = mapped_column(Numeric(8, 2), default=70, nullable=False)
    max_stamina: Mapped[float] = mapped_column(Numeric(8, 2), default=70, nullable=False)
    stamina_last_recovery_day: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    created_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)
    updated_at: Mapped[datetime] = mapped_column(
        DateTime, server_default=func.now(), onupdate=func.now(), nullable=False
    )


class PlayerPokedexSpecies(Base):
    __tablename__ = "player_pokedex_species"
    __table_args__ = (
        UniqueConstraint("player_id", "species_id", name="uq_player_pokedex_species"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    player_id: Mapped[int] = mapped_column(ForeignKey("players.id"), index=True, nullable=False)
    species_id: Mapped[str] = mapped_column(String(4), index=True, nullable=False)
    first_registered_at: Mapped[datetime] = mapped_column(DateTime, server_default=func.now(), nullable=False)
