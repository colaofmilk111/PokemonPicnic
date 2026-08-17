"""add player permissions

Revision ID: 0005_player_permissions
Revises: 0004_chunk_request_snapshot
Create Date: 2026-07-04
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0005_player_permissions"
down_revision = "0004_chunk_request_snapshot"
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
    if not _has_column("players", "permissions"):
        op.add_column("players", sa.Column("permissions", sa.JSON(), nullable=True))


def downgrade() -> None:
    if not _has_table("players"):
        return
    if _has_column("players", "permissions"):
        op.drop_column("players", "permissions")
