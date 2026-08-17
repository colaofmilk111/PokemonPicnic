"""add staff role to player pokemon

Revision ID: 0002_player_pokemon_staff_role
Revises: 0001_p5_player_pokemon
Create Date: 2026-07-02
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0002_player_pokemon_staff_role"
down_revision = "0001_p5_player_pokemon"
branch_labels = None
depends_on = None


def _has_column(table: str, column: str) -> bool:
    return column in {item["name"] for item in sa.inspect(op.get_bind()).get_columns(table)}


def upgrade() -> None:
    if not _has_column("player_pokemon", "staff_role"):
        op.add_column(
            "player_pokemon",
            sa.Column("staff_role", sa.String(length=16), nullable=True),
        )


def downgrade() -> None:
    if _has_column("player_pokemon", "staff_role"):
        op.drop_column("player_pokemon", "staff_role")
