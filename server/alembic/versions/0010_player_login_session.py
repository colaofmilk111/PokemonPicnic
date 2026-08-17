"""add current login session to players

Revision ID: 0010_player_login_session
Revises: 0009_decimal_stamina
Create Date: 2026-07-15
"""

from alembic import op
import sqlalchemy as sa


revision = "0010_player_login_session"
down_revision = "0009_decimal_stamina"
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return name in sa.inspect(op.get_bind()).get_table_names()


def _has_column(table: str, column: str) -> bool:
    if not _has_table(table):
        return False
    return any(item["name"] == column for item in sa.inspect(op.get_bind()).get_columns(table))


def upgrade() -> None:
    if _has_table("players") and not _has_column("players", "login_session_id"):
        op.add_column("players", sa.Column("login_session_id", sa.String(length=36), nullable=True))


def downgrade() -> None:
    if _has_column("players", "login_session_id"):
        op.drop_column("players", "login_session_id")
