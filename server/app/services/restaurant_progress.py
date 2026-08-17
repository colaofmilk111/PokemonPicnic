"""Collection-driven restaurant progress derived from registered Pokemon species."""

from __future__ import annotations

from sqlalchemy import func, select
from sqlalchemy.orm import Session

from app.models.player import Player
from app.models.player_pokemon import PlayerPokedexSpecies
from app.schemas.game_p5 import RestaurantProgressOut
from app.services import game_rules, pokemon_catalog
from app.services.ingredient_names import normalize_ingredient_counts

TOTAL_SPECIES = len(pokemon_catalog.SPECIES_DATA)
SECRET_SPICE_DAILY_LIMIT = 3


def build_restaurant_progress(db: Session, player_id: int, rules=None) -> RestaurantProgressOut:
    rules = rules or game_rules.get_game_rules()
    registered_count = pokedex_count(db, player_id)
    registered_ids = set(registered_species_ids(db, player_id))
    level_rule = restaurant_level_rule(registered_count, rules.restaurant.levels)
    next_rule = next_restaurant_level_rule(registered_count, rules.restaurant.levels)
    master_unlocked = registered_count >= TOTAL_SPECIES or level_rule.name == "Master"
    legendary_unlocked_types = completed_non_special_types(registered_ids)
    legendary_unlocked_species_ids = (
        unlocked_legendary_species_ids(legendary_unlocked_types) if master_unlocked else []
    )
    unlocked_ids = unlocked_customer_species_ids_for_rule(level_rule, rules.customers.initial_species_ids)
    if master_unlocked:
        unlocked_ids = list(dict.fromkeys([*unlocked_ids, *legendary_unlocked_species_ids]))
    secret_purchases = secret_spice_purchases_today(db, player_id)
    return RestaurantProgressOut(
        level=level_rule.level,
        level_name=level_rule.name,
        registered_species_count=registered_count,
        total_species=TOTAL_SPECIES,
        next_level_species_required=next_rule.species_required if next_rule is not None else None,
        max_dish_tier=level_rule.max_dish_tier,
        unlocked_species_ids=unlocked_ids,
        unlocked_species_count=len(unlocked_ids),
        unlocked_base_species_limit=level_rule.base_species_limit,
        unlocked_stage1_species_limit=level_rule.stage1_species_limit,
        unlocked_stage2_species_limit=level_rule.stage2_species_limit,
        legendary_event_unlocked=master_unlocked,
        secret_spice_event_unlocked=master_unlocked,
        legendary_dish_unlocked=master_unlocked,
        legendary_unlocked_types=legendary_unlocked_types,
        legendary_unlocked_species_ids=legendary_unlocked_species_ids,
        secret_spice_daily_limit=SECRET_SPICE_DAILY_LIMIT,
        secret_spice_purchases_today=secret_purchases,
        area_name=level_rule.area_name,
        seat_capacity=level_rule.seat_capacity,
        customer_interval_multiplier=level_rule.customer_interval_multiplier,
        active_roster_limit=level_rule.active_roster_limit,
        note=level_rule.note,
    )


def unlocked_customer_species_ids(db: Session, player_id: int, rules=None) -> list[str]:
    rules = rules or game_rules.get_game_rules()
    return build_restaurant_progress(db, player_id, rules).unlocked_species_ids


def pokedex_count(db: Session, player_id: int) -> int:
    return int(
        db.scalar(
            select(func.count()).select_from(PlayerPokedexSpecies).where(PlayerPokedexSpecies.player_id == player_id)
        )
        or 0
    )


def registered_species_ids(db: Session, player_id: int) -> list[str]:
    return [
        pokemon_catalog.normalize_species_id(value)
        for value in db.scalars(
            select(PlayerPokedexSpecies.species_id).where(PlayerPokedexSpecies.player_id == player_id)
        )
    ]


def completed_non_special_types(registered_ids: set[str]) -> list[str]:
    completed: list[str] = []
    for type_name in _all_non_special_types():
        required = {
            item["id"]
            for item in pokemon_catalog.SPECIES_DATA
            if int(item.get("stage", 0)) != 4 and type_name in _species_types(item)
        }
        if required and required.issubset(registered_ids):
            completed.append(type_name)
    return completed


def unlocked_legendary_species_ids(completed_types: list[str] | set[str]) -> list[str]:
    completed = set(completed_types or [])
    result: list[str] = []
    for item in pokemon_catalog.SPECIES_DATA:
        if int(item.get("stage", 0)) != 4:
            continue
        types = _species_types(item)
        if types and all(type_name in completed for type_name in types):
            result.append(item["id"])
    return result


def secret_spice_purchases_today(db: Session, player_id: int) -> dict[str, int]:
    player = db.get(Player, player_id)
    if player is None:
        return {}
    current_day = _session_day(player.session_state)
    state = player.secret_spice_purchase_state if isinstance(player.secret_spice_purchase_state, dict) else {}
    if int(state.get("day") or 0) != current_day:
        return {}
    purchases = state.get("purchases")
    if not isinstance(purchases, dict):
        return {}
    return {
        key: max(0, value)
        for key, value in normalize_ingredient_counts(purchases).items()
    }


def restaurant_level_rule(registered_count: int, level_rules: list) -> object:
    ordered = sorted(level_rules, key=lambda item: (item.species_required, item.level))
    current = ordered[0]
    for item in ordered:
        if registered_count >= item.species_required:
            current = item
        else:
            break
    return current


def next_restaurant_level_rule(registered_count: int, level_rules: list) -> object | None:
    for item in sorted(level_rules, key=lambda item: (item.species_required, item.level)):
        if registered_count < item.species_required:
            return item
    return None


def unlocked_customer_species_ids_for_rule(level_rule, initial_species_ids: list[str]) -> list[str]:
    result: list[str] = []
    result.extend(pokemon_catalog.normalize_species_id(item) for item in initial_species_ids)
    if len(result) < level_rule.base_species_limit:
        remaining = level_rule.base_species_limit - len(result)
        result.extend(_species_ids_by_stage(0, remaining, exclude=set(result)))
    else:
        result = result[: level_rule.base_species_limit]
    result.extend(_species_ids_by_stage(1, level_rule.stage1_species_limit))
    result.extend(_species_ids_by_stage(2, level_rule.stage2_species_limit))
    # Legendary and mythical Pokemon stay out of normal business spawns.
    return list(dict.fromkeys(result))


def _species_ids_by_stage(stage: int, limit: int, exclude: set[str] | None = None) -> list[str]:
    if limit <= 0:
        return []
    exclude = exclude or set()
    ids = [item["id"] for item in pokemon_catalog.SPECIES_DATA if item["stage"] == stage and item["id"] not in exclude]
    return ids[: min(limit, len(ids))]


def _all_non_special_types() -> list[str]:
    seen: list[str] = []
    for item in pokemon_catalog.SPECIES_DATA:
        if int(item.get("stage", 0)) == 4:
            continue
        for type_name in _species_types(item):
            if type_name not in seen:
                seen.append(type_name)
    return seen


def _species_types(item: dict) -> list[str]:
    return [value for value in (item.get("type1"), item.get("type2")) if value]


def _session_day(session_state: dict | None) -> int:
    if not isinstance(session_state, dict):
        return 1
    try:
        return max(1, int(session_state.get("day") or 1))
    except (TypeError, ValueError):
        return 1
