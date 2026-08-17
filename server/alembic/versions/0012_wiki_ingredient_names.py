"""canonicalize ingredient inventory keys to 52Poke Wiki names

Revision ID: 0012_wiki_ingredient_names
Revises: 0011_account_save_slots
Create Date: 2026-07-16
"""

from __future__ import annotations

from collections.abc import Mapping

from alembic import op
import sqlalchemy as sa


revision = "0012_wiki_ingredient_names"
down_revision = "0011_account_save_slots"
branch_labels = None
depends_on = None


LEGACY_TO_WIKI = {
    "水": "美味之水",
    "袋装蘑菇": "袋装蕈菇",
    "辣椒": "小辣椒",
    "酸味调料": "醋",
    "秘传：咸味": "秘传：咸味料",
    "秘传：甜味": "秘传：甜味料",
    "秘传：酸味": "秘传：酸味料",
    "秘传：辣味": "秘传：辣味料",
    "秘传：苦味": "秘传：苦味料",
}

INACTIVE_INGREDIENT_REFUND_PRICES = {
    "面包丁": 9,
    "葱": 9,
    "秘传：鲜味": 60,
    "秘传：全味": 60,
}


def _normalize_counts(values: object, aliases: Mapping[str, str]) -> object:
    if not isinstance(values, Mapping):
        return values
    result: dict[str, int] = {}
    for raw_name, raw_count in values.items():
        name = aliases.get(str(raw_name), str(raw_name))
        result[name] = int(result.get(name, 0)) + int(raw_count or 0)
    return result


def _remove_inactive_ingredients(values: object) -> tuple[object, int]:
    if not isinstance(values, Mapping):
        return values, 0
    result = dict(values)
    refund = 0
    for name, unit_price in INACTIVE_INGREDIENT_REFUND_PRICES.items():
        raw_count = result.pop(name, 0)
        refund += max(0, int(raw_count or 0)) * unit_price
    return result, refund


def _normalize_secret_state(
    value: object,
    aliases: Mapping[str, str],
    *,
    remove_inactive: bool,
) -> object:
    if not isinstance(value, Mapping):
        return value
    result = dict(value)
    if "purchases" in result:
        purchases = _normalize_counts(result.get("purchases"), aliases)
        if remove_inactive:
            purchases, _ = _remove_inactive_ingredients(purchases)
        result["purchases"] = purchases
    return result


def _normalize_snapshot(
    value: object,
    aliases: Mapping[str, str],
    *,
    remove_inactive: bool,
) -> object:
    if not isinstance(value, Mapping):
        return value
    result = dict(value)
    if "ingredients" in result:
        ingredients = _normalize_counts(result.get("ingredients"), aliases)
        if remove_inactive:
            ingredients, _ = _remove_inactive_ingredients(ingredients)
        result["ingredients"] = ingredients
    return result


def _migrate(aliases: Mapping[str, str], *, remove_inactive: bool) -> None:
    bind = op.get_bind()
    inspector = sa.inspect(bind)

    if inspector.has_table("players"):
        columns = {item["name"] for item in inspector.get_columns("players")}
        players = sa.table(
            "players",
            sa.column("id", sa.Integer()),
            sa.column("coins", sa.Integer()),
            sa.column("ingredients", sa.JSON()),
            sa.column("secret_spice_purchase_state", sa.JSON()),
        )
        selected = [players.c.id]
        if "coins" in columns:
            selected.append(players.c.coins)
        if "ingredients" in columns:
            selected.append(players.c.ingredients)
        if "secret_spice_purchase_state" in columns:
            selected.append(players.c.secret_spice_purchase_state)
        rows = bind.execute(sa.select(*selected)).mappings().all()
        for row in rows:
            updates = {}
            if "ingredients" in columns:
                normalized = _normalize_counts(row["ingredients"], aliases)
                refund = 0
                if remove_inactive:
                    normalized, refund = _remove_inactive_ingredients(normalized)
                if normalized != row["ingredients"]:
                    updates["ingredients"] = normalized
                if refund > 0 and "coins" in columns:
                    updates["coins"] = int(row["coins"] or 0) + refund
            if "secret_spice_purchase_state" in columns:
                normalized = _normalize_secret_state(
                    row["secret_spice_purchase_state"],
                    aliases,
                    remove_inactive=remove_inactive,
                )
                if normalized != row["secret_spice_purchase_state"]:
                    updates["secret_spice_purchase_state"] = normalized
            if updates:
                bind.execute(players.update().where(players.c.id == row["id"]).values(**updates))

    if inspector.has_table("player_business_sessions"):
        columns = {item["name"] for item in inspector.get_columns("player_business_sessions")}
        if "snapshot" not in columns:
            return
        sessions = sa.table(
            "player_business_sessions",
            sa.column("id", sa.String()),
            sa.column("snapshot", sa.JSON()),
        )
        rows = bind.execute(sa.select(sessions.c.id, sessions.c.snapshot)).mappings().all()
        for row in rows:
            normalized = _normalize_snapshot(
                row["snapshot"],
                aliases,
                remove_inactive=remove_inactive,
            )
            if normalized != row["snapshot"]:
                bind.execute(
                    sessions.update()
                    .where(sessions.c.id == row["id"])
                    .values(snapshot=normalized)
                )


def upgrade() -> None:
    _migrate(LEGACY_TO_WIKI, remove_inactive=True)


def downgrade() -> None:
    # Inventory cleanup and coin refunds are intentionally irreversible. A
    # downgrade only restores the legacy aliases; it never recreates removed
    # items or charges refunded coins back to players.
    _migrate(
        {wiki: legacy for legacy, wiki in LEGACY_TO_WIKI.items()},
        remove_inactive=False,
    )
