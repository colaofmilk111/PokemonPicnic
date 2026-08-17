"""add player bond choice state

Revision ID: 0008_player_bond_choice_state
Revises: 0007_secret_spice_purchase_state
Create Date: 2026-07-08
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0008_player_bond_choice_state"
down_revision = "0007_secret_spice_purchase_state"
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
    if not _has_column("players", "bond_choice_state"):
        op.add_column("players", sa.Column("bond_choice_state", sa.JSON(), nullable=True))


def downgrade() -> None:
    if not _has_table("players"):
        return
    if _has_column("players", "bond_choice_state"):
        op.drop_column("players", "bond_choice_state")
