"""add secret spice purchase state

Revision ID: 0007_secret_spice_purchase_state
Revises: 0006_player_pokemon_stamina
Create Date: 2026-07-06
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0007_secret_spice_purchase_state"
down_revision = "0006_player_pokemon_stamina"
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return sa.inspect(op.get_bind()).has_table(name)


def _has_column(table: str, column: str) -> bool:
    if not _has_table(table):
        return False
    return any(item["name"] == column for item in sa.inspect(op.get_bind()).get_columns(table))


def upgrade() -> None:
    if not _has_table("players"):
        return
    if not _has_column("players", "secret_spice_purchase_state"):
        op.add_column("players", sa.Column("secret_spice_purchase_state", sa.JSON(), nullable=True))


def downgrade() -> None:
    if not _has_table("players"):
        return
    if _has_column("players", "secret_spice_purchase_state"):
        op.drop_column("players", "secret_spice_purchase_state")
