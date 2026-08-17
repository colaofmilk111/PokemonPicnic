"""store business chunk request snapshots

Revision ID: 0004_chunk_request_snapshot
Revises: 0003_business_sessions
Create Date: 2026-07-04
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0004_chunk_request_snapshot"
down_revision = "0003_business_sessions"
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return sa.inspect(op.get_bind()).has_table(name)


def _has_column(table: str, column: str) -> bool:
    if not _has_table(table):
        return False
    return any(item["name"] == column for item in sa.inspect(op.get_bind()).get_columns(table))


def upgrade() -> None:
    if not _has_table("player_business_chunks"):
        return
    if not _has_column("player_business_chunks", "request_payload"):
        op.add_column(
            "player_business_chunks",
            sa.Column("request_payload", sa.JSON(), nullable=True),
        )
    if not _has_column("player_business_chunks", "request_hash"):
        op.add_column(
            "player_business_chunks",
            sa.Column("request_hash", sa.String(length=64), nullable=True),
        )


def downgrade() -> None:
    if not _has_table("player_business_chunks"):
        return
    if _has_column("player_business_chunks", "request_hash"):
        op.drop_column("player_business_chunks", "request_hash")
    if _has_column("player_business_chunks", "request_payload"):
        op.drop_column("player_business_chunks", "request_payload")
