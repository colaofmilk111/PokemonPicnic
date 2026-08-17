"""split account identity from player save slots

Revision ID: 0011_account_save_slots
Revises: 0010_player_login_session
Create Date: 2026-07-15
"""

from __future__ import annotations

from alembic import op
import sqlalchemy as sa


revision = "0011_account_save_slots"
down_revision = "0010_player_login_session"
branch_labels = None
depends_on = None


def _has_table(name: str) -> bool:
    return sa.inspect(op.get_bind()).has_table(name)


def _columns(table: str) -> set[str]:
    if not _has_table(table):
        return set()
    return {item["name"] for item in sa.inspect(op.get_bind()).get_columns(table)}


def _index_names(table: str) -> set[str]:
    return {item["name"] for item in sa.inspect(op.get_bind()).get_indexes(table)}


def _constraint_names(table: str) -> set[str]:
    inspector = sa.inspect(op.get_bind())
    names = {item.get("name") for item in inspector.get_unique_constraints(table)}
    names.update(item.get("name") for item in inspector.get_foreign_keys(table))
    return {name for name in names if name}


def upgrade() -> None:
    bind = op.get_bind()
    if not _has_table("accounts"):
        op.create_table(
            "accounts",
            sa.Column("id", sa.Integer(), primary_key=True, autoincrement=True),
            sa.Column("username", sa.String(length=32), nullable=False),
            sa.Column("email", sa.String(length=128), nullable=False),
            sa.Column("password_hash", sa.String(length=255), nullable=False),
            sa.Column("permissions", sa.JSON(), nullable=True),
            sa.Column("login_session_id", sa.String(length=36), nullable=True),
            sa.Column("selected_player_id", sa.Integer(), nullable=True),
            sa.Column("created_at", sa.DateTime(), server_default=sa.func.now(), nullable=False),
        )
        op.create_index("ix_accounts_username", "accounts", ["username"], unique=True)
        op.create_index("ix_accounts_email", "accounts", ["email"], unique=True)

    player_columns = _columns("players")
    additions = (
        ("account_id", sa.Column("account_id", sa.Integer(), nullable=True)),
        ("slot_index", sa.Column("slot_index", sa.Integer(), nullable=True)),
        ("slot_name", sa.Column("slot_name", sa.String(length=32), nullable=True)),
        ("is_main", sa.Column("is_main", sa.Boolean(), nullable=True)),
        ("deleted_at", sa.Column("deleted_at", sa.DateTime(), nullable=True)),
        ("updated_at", sa.Column("updated_at", sa.DateTime(), nullable=True)),
    )
    for name, column in additions:
        if name not in player_columns:
            op.add_column("players", column)

    players = sa.table(
        "players",
        sa.column("id", sa.Integer()),
        sa.column("username", sa.String()),
        sa.column("email", sa.String()),
        sa.column("password_hash", sa.String()),
        sa.column("permissions", sa.JSON()),
        sa.column("login_session_id", sa.String()),
        sa.column("created_at", sa.DateTime()),
        sa.column("account_id", sa.Integer()),
        sa.column("slot_index", sa.Integer()),
        sa.column("slot_name", sa.String()),
        sa.column("is_main", sa.Boolean()),
        sa.column("updated_at", sa.DateTime()),
    )
    accounts = sa.table(
        "accounts",
        sa.column("id", sa.Integer()),
        sa.column("username", sa.String()),
        sa.column("email", sa.String()),
        sa.column("password_hash", sa.String()),
        sa.column("permissions", sa.JSON()),
        sa.column("login_session_id", sa.String()),
        sa.column("selected_player_id", sa.Integer()),
        sa.column("created_at", sa.DateTime()),
    )

    existing_account_ids = set(bind.execute(sa.select(accounts.c.id)).scalars())
    rows = bind.execute(
        sa.select(
            players.c.id,
            players.c.username,
            players.c.email,
            players.c.password_hash,
            players.c.permissions,
            players.c.login_session_id,
            players.c.created_at,
            players.c.account_id,
        )
    ).mappings()
    for row in rows:
        account_id = row["account_id"] or row["id"]
        if account_id not in existing_account_ids:
            bind.execute(
                accounts.insert().values(
                    id=account_id,
                    username=row["username"],
                    email=row["email"],
                    password_hash=row["password_hash"],
                    permissions=row["permissions"],
                    login_session_id=row["login_session_id"],
                    selected_player_id=row["id"],
                    created_at=row["created_at"],
                )
            )
            existing_account_ids.add(account_id)
        bind.execute(
            players.update()
            .where(players.c.id == row["id"])
            .values(
                account_id=account_id,
                slot_index=1,
                slot_name="存档 1",
                is_main=True,
                updated_at=row["created_at"],
            )
        )

    constraints = _constraint_names("players")
    with op.batch_alter_table("players") as batch_op:
        batch_op.alter_column("account_id", existing_type=sa.Integer(), nullable=False)
        batch_op.alter_column("slot_index", existing_type=sa.Integer(), nullable=False)
        batch_op.alter_column("slot_name", existing_type=sa.String(length=32), nullable=False)
        batch_op.alter_column("is_main", existing_type=sa.Boolean(), nullable=False)
        batch_op.alter_column(
            "updated_at",
            existing_type=sa.DateTime(),
            nullable=False,
            server_default=sa.func.now(),
        )
        if "fk_players_account_id_accounts" not in constraints:
            batch_op.create_foreign_key("fk_players_account_id_accounts", "accounts", ["account_id"], ["id"])
        if "uq_players_account_slot" not in constraints:
            batch_op.create_unique_constraint("uq_players_account_slot", ["account_id", "slot_index"])
    if "ix_players_account_id" not in _index_names("players"):
        op.create_index("ix_players_account_id", "players", ["account_id"])


def downgrade() -> None:
    bind = op.get_bind()
    if not _has_table("accounts") or "account_id" not in _columns("players"):
        return

    unsafe = bind.scalar(
        sa.text(
            "SELECT COUNT(*) FROM players "
            "WHERE slot_index <> 1 OR deleted_at IS NOT NULL OR is_main = 0"
        )
    )
    duplicate_accounts = bind.scalar(
        sa.text(
            "SELECT COUNT(*) FROM (SELECT account_id FROM players GROUP BY account_id HAVING COUNT(*) > 1) slots"
        )
    )
    if int(unsafe or 0) > 0 or int(duplicate_accounts or 0) > 0:
        raise RuntimeError("cannot downgrade account save slots while multi-slot or deleted-slot data exists")

    bind.execute(
        sa.text(
            "UPDATE players SET "
            "username = (SELECT username FROM accounts WHERE accounts.id = players.account_id), "
            "email = (SELECT email FROM accounts WHERE accounts.id = players.account_id), "
            "password_hash = (SELECT password_hash FROM accounts WHERE accounts.id = players.account_id), "
            "permissions = (SELECT permissions FROM accounts WHERE accounts.id = players.account_id), "
            "login_session_id = (SELECT login_session_id FROM accounts WHERE accounts.id = players.account_id)"
        )
    )

    if "ix_players_account_id" in _index_names("players"):
        op.drop_index("ix_players_account_id", table_name="players")
    constraints = _constraint_names("players")
    with op.batch_alter_table("players") as batch_op:
        if "uq_players_account_slot" in constraints:
            batch_op.drop_constraint("uq_players_account_slot", type_="unique")
        if "fk_players_account_id_accounts" in constraints:
            batch_op.drop_constraint("fk_players_account_id_accounts", type_="foreignkey")
        for name in ("updated_at", "deleted_at", "is_main", "slot_name", "slot_index", "account_id"):
            if name in _columns("players"):
                batch_op.drop_column(name)
    op.drop_table("accounts")
