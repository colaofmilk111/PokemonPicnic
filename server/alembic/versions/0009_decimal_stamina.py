"""store player pokemon stamina with decimals

Revision ID: 0009_decimal_stamina
Revises: 0008_player_bond_choice_state
Create Date: 2026-07-09
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0009_decimal_stamina"
down_revision = "0008_player_bond_choice_state"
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
    with op.batch_alter_table("player_pokemon") as batch_op:
        if _has_column("player_pokemon", "stamina"):
            batch_op.alter_column(
                "stamina",
                existing_type=sa.Integer(),
                type_=sa.Numeric(8, 2),
                existing_nullable=False,
            )
        if _has_column("player_pokemon", "max_stamina"):
            batch_op.alter_column(
                "max_stamina",
                existing_type=sa.Integer(),
                type_=sa.Numeric(8, 2),
                existing_nullable=False,
            )


def downgrade() -> None:
    if not _has_table("player_pokemon"):
        return
    with op.batch_alter_table("player_pokemon") as batch_op:
        if _has_column("player_pokemon", "stamina"):
            batch_op.alter_column(
                "stamina",
                existing_type=sa.Numeric(8, 2),
                type_=sa.Integer(),
                existing_nullable=False,
            )
        if _has_column("player_pokemon", "max_stamina"):
            batch_op.alter_column(
                "max_stamina",
                existing_type=sa.Numeric(8, 2),
                type_=sa.Integer(),
                existing_nullable=False,
            )
