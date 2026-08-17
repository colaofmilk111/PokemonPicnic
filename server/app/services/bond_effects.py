"""Deterministic runtime rolls for bond effects."""

from __future__ import annotations

import hashlib


ELECTRIC_INSTANT_COOK = "electric_instant_cook"
POISON_INGREDIENT_REFUND = "poison_ingredient_refund"


def deterministic_roll_value(
    *,
    session_id: str,
    customer_id: str,
    dish_id: str,
    effect_key: str,
) -> float:
    raw = f"{session_id}:{customer_id}:{dish_id}:{effect_key}".encode("utf-8")
    digest = hashlib.sha256(raw).digest()
    value = int.from_bytes(digest[:8], byteorder="big", signed=False)
    return value / float(1 << 64)


def deterministic_chance_hit(
    *,
    session_id: str,
    customer_id: str,
    dish_id: str,
    effect_key: str,
    chance: float,
) -> tuple[bool, float]:
    clamped_chance = max(0.0, min(1.0, float(chance or 0.0)))
    value = deterministic_roll_value(
        session_id=session_id,
        customer_id=customer_id,
        dish_id=dish_id,
        effect_key=effect_key,
    )
    return value < clamped_chance, value
