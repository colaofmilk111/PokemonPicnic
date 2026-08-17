"""add batch business sessions

Revision ID: 0003_business_sessions
Revises: 0002_player_pokemon_staff_role
Create Date: 2026-07-04
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0003_business_sessions"
down_revision = "0002_player_pokemon_staff_role"
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return sa.inspect(op.get_bind()).has_table(name)


def _create_index(name: str, table: str, columns: list[str], unique: bool = False) -> None:
    existing = {idx["name"] for idx in sa.inspect(op.get_bind()).get_indexes(table)}
    if name not in existing:
        op.create_index(name, table, columns, unique=unique)


def upgrade() -> None:
    if not _has_table("player_business_sessions"):
        op.create_table(
            "player_business_sessions",
            sa.Column("id", sa.String(length=36), primary_key=True),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("status", sa.String(length=16), nullable=False, server_default="active"),
            sa.Column("day", sa.Integer(), nullable=False, server_default="1"),
            sa.Column("rules_version", sa.String(length=32), nullable=False),
            sa.Column("seed", sa.Integer(), nullable=False),
            sa.Column("max_speed", sa.Integer(), nullable=False, server_default="3"),
            sa.Column("chunk_seconds", sa.Integer(), nullable=False, server_default="30"),
            sa.Column("start_game_hour", sa.Float(), nullable=False, server_default="8.0"),
            sa.Column("last_confirmed_game_hour", sa.Float(), nullable=False, server_default="8.0"),
            sa.Column("last_confirmed_chunk", sa.Integer(), nullable=False, server_default="-1"),
            sa.Column("checksum", sa.String(length=64), nullable=False),
            sa.Column("snapshot", sa.JSON(), nullable=False),
            sa.Column("server_state", sa.JSON(), nullable=False),
            sa.Column("anomaly_reason", sa.Text(), nullable=True),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.Column("updated_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.Column("finished_at", sa.DateTime(), nullable=True),
        )
        _create_index("ix_player_business_sessions_player_id", "player_business_sessions", ["player_id"])
        _create_index("ix_player_business_sessions_status", "player_business_sessions", ["status"])
        _create_index(
            "ix_player_business_sessions_player_status",
            "player_business_sessions",
            ["player_id", "status"],
        )

    if not _has_table("player_business_chunks"):
        op.create_table(
            "player_business_chunks",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("session_id", sa.String(length=36), sa.ForeignKey("player_business_sessions.id"), nullable=False),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("chunk_index", sa.Integer(), nullable=False),
            sa.Column("from_game_hour", sa.Float(), nullable=False),
            sa.Column("to_game_hour", sa.Float(), nullable=False),
            sa.Column("real_elapsed_seconds", sa.Float(), nullable=False),
            sa.Column("speed_segments", sa.JSON(), nullable=False),
            sa.Column("client_summary", sa.JSON(), nullable=False),
            sa.Column("server_summary", sa.JSON(), nullable=False),
            sa.Column("previous_checksum", sa.String(length=64), nullable=False),
            sa.Column("checksum", sa.String(length=64), nullable=False),
            sa.Column("status", sa.String(length=16), nullable=False, server_default="accepted"),
            sa.Column("anomaly_reason", sa.Text(), nullable=True),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
        )
        _create_index("ix_player_business_chunks_session_id", "player_business_chunks", ["session_id"])
        _create_index("ix_player_business_chunks_player_id", "player_business_chunks", ["player_id"])
        _create_index(
            "ix_player_business_chunks_session_chunk",
            "player_business_chunks",
            ["session_id", "chunk_index"],
            unique=True,
        )

    if _has_table("player_customer_visits"):
        _create_index(
            "ix_player_customer_visits_player_status_settled",
            "player_customer_visits",
            ["player_id", "status", "settled_at"],
        )

    if _has_table("player_pokemon"):
        _create_index("ix_player_pokemon_player_active", "player_pokemon", ["player_id", "is_active"])
        _create_index(
            "ix_player_pokemon_player_species_shiny",
            "player_pokemon",
            ["player_id", "species_id", "is_shiny"],
        )


def downgrade() -> None:
    if _has_table("player_business_chunks"):
        op.drop_table("player_business_chunks")
    if _has_table("player_business_sessions"):
        op.drop_table("player_business_sessions")
