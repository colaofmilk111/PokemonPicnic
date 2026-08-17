"""add player pokemon stamina

Revision ID: 0006_player_pokemon_stamina
Revises: 0005_player_permissions
Create Date: 2026-07-05
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0006_player_pokemon_stamina"
down_revision = "0005_player_permissions"
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return sa.inspect(op.get_bind()).has_table(name)


def _has_column(table: str, column: str) -> bool:
    if not _has_table(table):
        return False
    return any(item["name"] == column for item in sa.inspect(op.get_bind()).get_columns(table))


def upgrade() -> None:
    if not _has_table("player_pokemon"):
        return
    if not _has_column("player_pokemon", "stamina"):
        op.add_column("player_pokemon", sa.Column("stamina", sa.Integer(), nullable=False, server_default="70"))
    if not _has_column("player_pokemon", "max_stamina"):
        op.add_column("player_pokemon", sa.Column("max_stamina", sa.Integer(), nullable=False, server_default="70"))
    if not _has_column("player_pokemon", "stamina_last_recovery_day"):
        op.add_column(
            "player_pokemon",
            sa.Column("stamina_last_recovery_day", sa.Integer(), nullable=False, server_default="0"),
        )


def downgrade() -> None:
    if not _has_table("player_pokemon"):
        return
    if _has_column("player_pokemon", "stamina_last_recovery_day"):
        op.drop_column("player_pokemon", "stamina_last_recovery_day")
    if _has_column("player_pokemon", "max_stamina"):
        op.drop_column("player_pokemon", "max_stamina")
    if _has_column("player_pokemon", "stamina"):
        op.drop_column("player_pokemon", "stamina")
