"""create base and p5 player pokemon tables

Revision ID: 0001_p5_player_pokemon
Revises:
Create Date: 2026-06-30
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0001_p5_player_pokemon"
down_revision = None
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return sa.inspect(op.get_bind()).has_table(name)


def _create_index(name: str, table: str, columns: list[str], unique: bool = False) -> None:
    existing = {idx["name"] for idx in sa.inspect(op.get_bind()).get_indexes(table)}
    if name not in existing:
        op.create_index(name, table, columns, unique=unique)


def upgrade() -> None:
    if not _has_table("players"):
        op.create_table(
            "players",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("username", sa.String(length=32), nullable=False),
            sa.Column("email", sa.String(length=128), nullable=False),
            sa.Column("password_hash", sa.String(length=255), nullable=False),
            sa.Column("coins", sa.Integer(), nullable=False, server_default="300"),
            sa.Column("berries", sa.JSON(), nullable=False),
            sa.Column("ingredients", sa.JSON(), nullable=False),
            sa.Column("session_state", sa.JSON(), nullable=True),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
        )
        _create_index("ix_players_username", "players", ["username"], unique=True)
        _create_index("ix_players_email", "players", ["email"], unique=True)

    if not _has_table("email_codes"):
        op.create_table(
            "email_codes",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("email", sa.String(length=128), nullable=False),
            sa.Column("purpose", sa.String(length=16), nullable=False),
            sa.Column("code_hash", sa.String(length=128), nullable=False),
            sa.Column("expires_at", sa.DateTime(), nullable=False),
            sa.Column("consumed", sa.Boolean(), nullable=False, server_default=sa.false()),
            sa.Column("attempts", sa.Integer(), nullable=False, server_default="0"),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
        )
        _create_index("ix_email_codes_email", "email_codes", ["email"])

    if not _has_table("leaderboard_entries"):
        op.create_table(
            "leaderboard_entries",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("metric", sa.String(length=32), nullable=False),
            sa.Column("value", sa.Integer(), nullable=False, server_default="0"),
            sa.Column("updated_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
        )
        _create_index("ix_leaderboard_entries_player_id", "leaderboard_entries", ["player_id"])
        _create_index("ix_leaderboard_entries_metric", "leaderboard_entries", ["metric"])

    if not _has_table("player_species_affection"):
        op.create_table(
            "player_species_affection",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("species_id", sa.String(length=4), nullable=False),
            sa.Column("current_affection", sa.Integer(), nullable=False, server_default="0"),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.Column("updated_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.UniqueConstraint("player_id", "species_id", name="uq_player_species_affection"),
        )
        _create_index("ix_player_species_affection_player_id", "player_species_affection", ["player_id"])
        _create_index("ix_player_species_affection_species_id", "player_species_affection", ["species_id"])

    if not _has_table("player_pokemon"):
        op.create_table(
            "player_pokemon",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("species_id", sa.String(length=4), nullable=False),
            sa.Column("is_shiny", sa.Boolean(), nullable=False, server_default=sa.false()),
            sa.Column("evolution_affection_current", sa.Integer(), nullable=False, server_default="0"),
            sa.Column("evolution_affection_cap", sa.Integer(), nullable=False, server_default="1"),
            sa.Column("is_active", sa.Boolean(), nullable=False, server_default=sa.false()),
            sa.Column("staff_role", sa.String(length=16), nullable=False, server_default="waiter"),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.Column("updated_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
        )
        _create_index("ix_player_pokemon_player_id", "player_pokemon", ["player_id"])
        _create_index("ix_player_pokemon_species_id", "player_pokemon", ["species_id"])

    if not _has_table("player_pokedex_species"):
        op.create_table(
            "player_pokedex_species",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("species_id", sa.String(length=4), nullable=False),
            sa.Column("first_registered_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.UniqueConstraint("player_id", "species_id", name="uq_player_pokedex_species"),
        )
        _create_index("ix_player_pokedex_species_player_id", "player_pokedex_species", ["player_id"])

    if not _has_table("player_customer_visits"):
        op.create_table(
            "player_customer_visits",
            sa.Column("id", sa.String(length=36), primary_key=True),
            sa.Column("player_id", sa.Integer(), sa.ForeignKey("players.id"), nullable=False),
            sa.Column("species_id", sa.String(length=4), nullable=False),
            sa.Column("is_shiny", sa.Boolean(), nullable=False, server_default=sa.false()),
            sa.Column("wants", sa.JSON(), nullable=False),
            sa.Column("status", sa.String(length=16), nullable=False, server_default="waiting"),
            sa.Column("served_dish_id", sa.String(length=64), nullable=True),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
            sa.Column("settled_at", sa.DateTime(), nullable=True),
        )
        _create_index("ix_player_customer_visits_player_id", "player_customer_visits", ["player_id"])
        _create_index("ix_player_customer_visits_species_id", "player_customer_visits", ["species_id"])
        _create_index("ix_player_customer_visits_status", "player_customer_visits", ["status"])


def downgrade() -> None:
    for table in (
        "player_customer_visits",
        "player_pokedex_species",
        "player_pokemon",
        "player_species_affection",
        "leaderboard_entries",
        "email_codes",
        "players",
    ):
        if _has_table(table):
            op.drop_table(table)
