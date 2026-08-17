"""Derived stats for Pokemon species that are safe to show to players."""

from __future__ import annotations

from typing import Any, Literal

from app.services import customer_difficulty


STAFF_ROLES = {"chef", "waiter"}
STARTER_ROLE_OVERRIDES: dict[str, Literal["chef", "waiter"]] = {
    "0001": "chef",
    "0004": "chef",
    "0007": "waiter",
}

CHEF_TYPE_BONUS = {"火": 35.0, "电": 15.0, "毒": 10.0, "草": 10.0}
WAITER_TYPE_BONUS = {"水": 25.0, "飞行": 20.0, "超能力": 15.0, "格斗": 10.0}

STAMINA_BASE = 180
STAMINA_HP_BASELINE = 45
STAMINA_HP_MULTIPLIER = 1.2
STAMINA_MIN = 120
STAMINA_MAX = 320
ROLE_EFFICIENCY_BASE_SCORE = 180.0
ROLE_EFFICIENCY_SCORE_RANGE = 600.0
ROLE_EFFICIENCY_MIN = 0.8
ROLE_EFFICIENCY_MAX = 1.2


def pokemon_max_stamina(species: Any) -> int:
    hp = int(_stat(species, "hp", STAMINA_HP_BASELINE) or STAMINA_HP_BASELINE)
    value = STAMINA_BASE + (hp - STAMINA_HP_BASELINE) * STAMINA_HP_MULTIPLIER
    return max(STAMINA_MIN, min(STAMINA_MAX, int(value + 0.5)))


def pokemon_daily_stamina_recovery(max_stamina: int) -> int:
    return max(1, (max(1, int(max_stamina)) + 2) // 3)


def staff_role_scores(species: Any) -> tuple[float, float]:
    if species is None:
        return 0.0, 0.0
    types = _species_types(species)
    chef_bonus = sum(CHEF_TYPE_BONUS.get(type_, 0.0) for type_ in types)
    waiter_bonus = sum(WAITER_TYPE_BONUS.get(type_, 0.0) for type_ in types)
    chef_score = (
        _stat(species, "attack", 0)
        + _stat(species, "special_attack", 0) * 1.2
        + _stat(species, "hp", 0) * 0.2
        + _stat(species, "defense", 0) * 0.2
        + chef_bonus
    )
    waiter_score = (
        _stat(species, "speed", 0) * 1.4
        + _stat(species, "hp", 0) * 0.2
        + _stat(species, "defense", 0) * 0.4
        + _stat(species, "special_defense", 0) * 0.4
        + waiter_bonus
    )
    return round(chef_score, 1), round(waiter_score, 1)


def staff_role_efficiency(score: float) -> float:
    value = 1.0 + (float(score) - ROLE_EFFICIENCY_BASE_SCORE) / ROLE_EFFICIENCY_SCORE_RANGE
    return round(max(ROLE_EFFICIENCY_MIN, min(ROLE_EFFICIENCY_MAX, value)), 4)


def recommended_staff_role(species: Any) -> Literal["chef", "waiter"]:
    species_id = str(_value(species, "id", "") or "")
    if species_id in STARTER_ROLE_OVERRIDES:
        return STARTER_ROLE_OVERRIDES[species_id]
    chef_score, waiter_score = staff_role_scores(species)
    return "chef" if chef_score > waiter_score else "waiter"


def display_fields(species: Any) -> dict:
    max_stamina = pokemon_max_stamina(species)
    difficulty = customer_difficulty.build_customer_difficulty(species)
    chef_score, waiter_score = staff_role_scores(species)
    return {
        "max_stamina": max_stamina,
        "daily_stamina_recovery": pokemon_daily_stamina_recovery(max_stamina),
        "rating_green_threshold": difficulty.rating_green_threshold,
        "rating_yellow_threshold": difficulty.rating_yellow_threshold,
        "patience_seconds": difficulty.patience_seconds,
        "chef_score": chef_score,
        "waiter_score": waiter_score,
        "chef_efficiency": staff_role_efficiency(chef_score),
        "waiter_efficiency": staff_role_efficiency(waiter_score),
        "recommended_staff_role": recommended_staff_role(species),
    }


def _species_types(species: Any) -> tuple[str, ...]:
    types = _value(species, "types", None)
    if types:
        return tuple(type_ for type_ in types if type_)
    result = [_value(species, "type1", None), _value(species, "type2", None)]
    return tuple(type_ for type_ in result if type_)


def _stat(species: Any, name: str, default: float) -> float:
    value = _value(species, name, default)
    try:
        return float(value)
    except (TypeError, ValueError):
        return float(default)


def _value(species: Any, name: str, default: Any) -> Any:
    if species is None:
        return default
    if isinstance(species, dict):
        return species.get(name, default)
    return getattr(species, name, default)
