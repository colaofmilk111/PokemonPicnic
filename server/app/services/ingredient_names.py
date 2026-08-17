"""Canonical ingredient names and compatibility helpers for legacy saves."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any


# These names were used by existing saves and clients before the ingredient art
# was aligned with the 52Poke Wiki terminology. Keep accepting them indefinitely
# at input boundaries, but never emit them as authoritative inventory keys.
LEGACY_INGREDIENT_ALIASES: dict[str, str] = {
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


def canonical_ingredient_name(name: object) -> str:
    """Return the public Wiki-aligned name for an ingredient key."""
    value = str(name)
    return LEGACY_INGREDIENT_ALIASES.get(value, value)


def normalize_ingredient_counts(values: Mapping | None) -> dict[str, int]:
    """Canonicalize and merge an ingredient count map without dropping aliases."""
    result: dict[str, int] = {}
    for raw_name, raw_count in dict(values or {}).items():
        name = canonical_ingredient_name(raw_name)
        count = int(raw_count or 0)
        result[name] = int(result.get(name, 0)) + count
    return result


_INGREDIENT_COUNT_FIELDS = {
    "ingredients",
    "ingredients_required",
    "ingredients_refunded",
    "ingredients_saved",
    "ingredients_spent",
}


def normalize_ingredient_fields(value: Any) -> Any:
    """Normalize known ingredient maps inside snapshots and audit payloads."""
    if isinstance(value, list):
        return [normalize_ingredient_fields(item) for item in value]
    if not isinstance(value, dict):
        return value

    result: dict = {}
    for key, item in value.items():
        if key in _INGREDIENT_COUNT_FIELDS and isinstance(item, Mapping):
            result[key] = normalize_ingredient_counts(item)
        else:
            result[key] = normalize_ingredient_fields(item)
    return result
