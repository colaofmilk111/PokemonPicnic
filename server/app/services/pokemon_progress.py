"""P5 Pokemon progression: shiny visits, recruitment, Pokedex, and evolution."""

from __future__ import annotations

import random
from datetime import datetime
from functools import lru_cache
from uuid import uuid4

from fastapi import HTTPException, status
from sqlalchemy import func, select
from sqlalchemy.orm import Session

from app.models.customer_visit import PlayerCustomerVisit
from app.models.player import Player
from app.models.player_pokemon import PlayerPokedexSpecies, PlayerPokemon, PlayerSpeciesAffection
from app.schemas.game_p5 import (
    AbandonCustomerResult,
    CustomerVisitListOut,
    CustomerVisitOut,
    EvolveResult,
    PlayerP5State,
)
from app.schemas.game_p5 import (
    PokedexProgressOut,
    PlayerPokemonOut,
    PlayerSpeciesAffectionOut,
    RestaurantProgressOut,
    RecruitResult,
    RosterUpdateResult,
    SettleCustomerResult,
    WantedDishOut,
)
from app.schemas.player import SessionState
from app.services import (
    customer_difficulty,
    dish_catalog,
    dish_economy,
    game_rules,
    pokemon_bonds,
    pokemon_catalog,
    pokemon_species_stats,
    restaurant_progress,
)


STARTER_SPECIES_IDS = ("0001", "0004", "0007")
EEVEE_SPECIES_ID = "0133"
TOTAL_SPECIES = restaurant_progress.TOTAL_SPECIES

PREFERENCE_SCORES = (5, 3, 2)
STAGE_BERRY = {
    0: "橙橙果",
    1: "苹野果",
    2: "木子果",
    4: "文柚果",
}
STAMINA_BASE = 180
STAMINA_HP_BASELINE = 45
STAMINA_HP_MULTIPLIER = 1.2
STAMINA_MIN = 120
STAMINA_MAX = 320


def ensure_starters(db: Session, player: Player) -> None:
    """Give a brand-new player the three starter Pokemon and register them."""
    existing = db.scalar(select(func.count()).select_from(PlayerPokemon).where(PlayerPokemon.player_id == player.id))
    if existing:
        if _normalize_owned_pokemon(db, player.id):
            db.commit()
        return
    for species_id in STARTER_SPECIES_IDS:
        species = _species_or_404(species_id)
        max_stamina = pokemon_max_stamina(species)
        db.add(
            PlayerPokemon(
                player_id=player.id,
                species_id=species.id,
                is_shiny=False,
                evolution_affection_current=0,
                evolution_affection_cap=species.base_stat_total,
                is_active=True,
                staff_role=pokemon_bonds.recommended_staff_role(species),
                stamina=max_stamina,
                max_stamina=max_stamina,
            )
        )
        _register_pokedex(db, player.id, species.id)
    db.commit()


def pokemon_max_stamina(species_or_id) -> int:
    species = pokemon_catalog.get_species(species_or_id) if isinstance(species_or_id, (str, int)) else species_or_id
    return pokemon_species_stats.pokemon_max_stamina(species)


def pokemon_daily_stamina_recovery(max_stamina: int) -> int:
    return pokemon_species_stats.pokemon_daily_stamina_recovery(max_stamina)


def _stamina_float(value: object, default: float = 0.0) -> float:
    try:
        return float(value)
    except (TypeError, ValueError):
        return float(default)


def _round_stamina(value: float) -> float:
    return round(max(0.0, float(value or 0.0)), 2)


def _normalize_owned_pokemon(db: Session, player_id: int) -> bool:
    changed = False
    for row in _pokemon_rows(db, player_id):
        species = pokemon_catalog.get_species(row.species_id)
        staff_role = pokemon_bonds.normalize_staff_role(getattr(row, "staff_role", None), species)
        if getattr(row, "staff_role", None) != staff_role:
            row.staff_role = staff_role
            changed = True
        if _normalize_pokemon_stamina(row, species):
            changed = True
    return changed


def _normalize_pokemon_stamina(row: PlayerPokemon, species=None) -> bool:
    target_max = float(pokemon_max_stamina(species or row.species_id))
    previous_max = _stamina_float(getattr(row, "max_stamina", 0), 0.0)
    previous_stamina = _stamina_float(getattr(row, "stamina", previous_max or target_max), previous_max or target_max)
    changed = False
    if abs(previous_max - target_max) > 0.001:
        ratio = 1.0 if previous_max <= 0 else max(0.0, min(1.0, previous_stamina / previous_max))
        row.max_stamina = target_max
        row.stamina = _round_stamina(min(target_max, target_max * ratio))
        changed = True
    else:
        clamped = _round_stamina(min(target_max, previous_stamina))
        if abs(clamped - previous_stamina) > 0.001:
            row.stamina = clamped
            changed = True
        if previous_max <= 0:
            row.max_stamina = target_max
            changed = True
    return changed


def build_p5_state(db: Session, player: Player) -> PlayerP5State:
    active_bonds, bond_modifiers = pokemon_bonds.build_bond_state(db, player.id)
    return PlayerP5State(
        species_affection=[_affection_out(row) for row in _affection_rows(db, player.id)],
        pokemon=[_pokemon_out(row) for row in _pokemon_rows(db, player.id)],
        pokedex=_pokedex_out(db, player.id),
        restaurant_progress=_restaurant_progress_out(db, player.id),
        active_bonds=active_bonds,
        bond_choices=pokemon_bonds.bond_choices_for_player(player),
        bond_modifiers=bond_modifiers,
    )


def update_bond_choices(
    db: Session,
    player: Player,
    *,
    ditto_type: str | None,
    mew_bonus_type: str | None,
) -> PlayerP5State:
    normalized_ditto = _normalize_bond_choice_or_400(ditto_type, "百变怪")
    normalized_mew = _normalize_bond_choice_or_400(mew_bonus_type, "梦幻")
    player.bond_choice_state = {
        "ditto_type": normalized_ditto,
        "mew_bonus_type": normalized_mew,
    }
    db.commit()
    db.refresh(player)
    return build_p5_state(db, player)


def _normalize_bond_choice_or_400(type_: str | None, source_name: str) -> str | None:
    if type_ is None or type_ == "":
        return None
    normalized = pokemon_bonds.normalize_bond_choice(type_)
    if normalized is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"{source_name}不能选择该羁绊属性")
    return normalized


def spawn_customer(
    db: Session,
    player: Player,
    *,
    want_count: int = 1,
    dish_tier: int | None = None,
    species_stage: int | None = None,
) -> CustomerVisitOut:
    rules = game_rules.get_game_rules()
    species = _pick_species(
        db,
        player.id,
        species_stage,
        _unlocked_customer_species_ids(db, player.id, rules) if species_stage is None else None,
        rules.customers,
    )
    progress = _restaurant_progress_out(db, player.id, rules)
    max_order_tier = min(progress.max_dish_tier, rules.customers.max_dish_tier)
    requested_tier = min(dish_tier if dish_tier is not None else max_order_tier, max_order_tier)
    allow_secret = progress.secret_spice_event_unlocked
    tier = _best_craftable_order_tier(requested_tier, max_order_tier, player.ingredients, allow_secret=allow_secret)
    wants = _pick_wants(want_count, tier, player.ingredients, species=species, allow_secret=allow_secret)
    visit = PlayerCustomerVisit(
        id=str(uuid4()),
        player_id=player.id,
        species_id=species.id,
        is_shiny=_roll_shiny(db, player.id),
        wants=[w.model_dump() for w in wants],
        status="waiting",
    )
    db.add(visit)
    db.commit()
    db.refresh(visit)
    _, bond_modifiers = pokemon_bonds.build_bond_state(db, player.id)
    difficulty = customer_difficulty.build_customer_difficulty(
        species,
        patience_multiplier=float(bond_modifiers.get("patience_multiplier", 1.0)),
        patience_bonus_seconds=float(bond_modifiers.get("patience_freeze_seconds", 0.0)),
    )
    return _visit_out(visit, difficulty=difficulty)


def list_recruitable_visits(db: Session, player: Player) -> CustomerVisitListOut:
    visits = list(
        db.scalars(
            select(PlayerCustomerVisit)
            .where(PlayerCustomerVisit.player_id == player.id, PlayerCustomerVisit.status == "settled")
            .order_by(PlayerCustomerVisit.settled_at.desc(), PlayerCustomerVisit.created_at.desc())
        )
    )
    by_species: dict[tuple[str, bool], PlayerCustomerVisit] = {}
    for visit in visits:
        if not _can_recruit_visit(db, player.id, visit):
            continue
        key = (visit.species_id, bool(visit.is_shiny))
        if key not in by_species:
            by_species[key] = visit
    recruitable = list(by_species.values())
    return CustomerVisitListOut(visits=[_visit_out(visit) for visit in recruitable])


def abandon_customer(db: Session, player: Player, visit_id: str, reason: str) -> AbandonCustomerResult:
    visit = _visit_or_404(db, player.id, visit_id)
    if visit.status != "waiting":
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="只有等待中的顾客可以离开")
    visit.status = "expired" if reason == "expired" else "abandoned"
    db.commit()
    db.refresh(visit)
    return AbandonCustomerResult(visit=_visit_out(visit))


def settle_customer(
    db: Session,
    player: Player,
    *,
    visit_id: str,
    dish_id: str,
    speed_score: int,
) -> SettleCustomerResult:
    visit = _visit_or_404(db, player.id, visit_id)
    if visit.status != "waiting":
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客已经结算过")
    wants = _wanted_out(visit.wants)
    wanted = next((w for w in wants if w.dish_id == dish_id), None)
    if wanted is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="出餐不在顾客想吃列表中")

    rules = game_rules.get_game_rules()
    _, bond_modifiers = pokemon_bonds.build_bond_state(db, player.id)
    species = _species_or_404(visit.species_id)
    base_gain = int(speed_score) + wanted.preference_score
    same_chain_bonus_applied = _has_active_same_chain(db, player.id, species.id)
    chain_multiplier = rules.scoring.same_chain_bonus_multiplier if same_chain_bonus_applied else 1.0
    affection_gain = _scaled_score(base_gain, rules.scoring.recruit_affection_gain_multiplier * chain_multiplier)
    evolution_affection_gain = _scaled_score(
        base_gain,
        rules.scoring.evolution_affection_gain_multiplier * chain_multiplier,
        minimum=0,
    )
    berry = STAGE_BERRY.get(species.stage, "橙橙果")
    berry_multiplier = float(bond_modifiers.get("berry_multiplier", 1.0))
    economy_snapshot = dish_economy.dish_economy_snapshot(5, allow_secret=True)
    payout = dish_economy.cost_profit_breakdown(
        dish_id=dish_id,
        berry=berry,
        customer_stage=int(species.stage),
        natural_base_score=base_gain,
        effective_base_score=base_gain,
        chain_multiplier=chain_multiplier,
        berry_multiplier=berry_multiplier,
        daily_special_multiplier=1.0,
        diversity_multiplier=1.0,
        dragon_multiplier=1.0,
        moltres_multiplier=max(1.0, float(bond_modifiers.get("moltres_berry_multiplier", 1.0) or 1.0)),
        economy_snapshot=economy_snapshot,
    )
    berry_qty = int(payout["berry_qty"]) + max(0, int(bond_modifiers.get("flat_berry_tip", 0) or 0))
    rating = max(0, min(100, int(base_gain / rules.scoring.rating_denominator * 100 + 0.5)))

    player.berries = {**dict(player.berries or {}), berry: int((player.berries or {}).get(berry, 0)) + berry_qty}
    recruit_affection = _add_recruit_affection(db, player.id, species.id, affection_gain)
    updated_pokemon = _add_owned_pokemon_affection(
        db,
        player.id,
        species.id,
        evolution_affection_gain,
        rules.scoring,
    )

    visit.status = "settled"
    visit.served_dish_id = dish_id
    visit.settled_at = datetime.utcnow()
    can_recruit_visit = _can_recruit_visit(db, player.id, visit)
    db.commit()

    return SettleCustomerResult(
        berries=dict(player.berries or {}),
        berry=berry,
        berry_qty=berry_qty,
        base_affection_gain=base_gain,
        affection_gain=affection_gain,
        evolution_affection_gain=evolution_affection_gain,
        rating=rating,
        same_chain_bonus_applied=same_chain_bonus_applied,
        same_chain_bonus_multiplier=chain_multiplier,
        can_recruit_visit=can_recruit_visit,
        recruit_affection=_affection_out(recruit_affection),
        updated_pokemon=[_pokemon_out(row) for row in updated_pokemon],
        pokedex=_pokedex_out(db, player.id),
        restaurant_progress=_restaurant_progress_out(db, player.id),
    )


def recruit_from_visit(db: Session, player: Player, visit_id: str) -> RecruitResult:
    visit = db.scalar(
        select(PlayerCustomerVisit)
        .where(PlayerCustomerVisit.id == visit_id, PlayerCustomerVisit.player_id == player.id)
        .with_for_update()
    )
    if visit is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="顾客票据不存在")
    if visit.status == "recruited":
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="该顾客已经被招募")
    if visit.status != "settled":
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客结算后才能招募")

    species = _species_or_404(visit.species_id)
    affection = db.scalar(
        select(PlayerSpeciesAffection)
        .where(PlayerSpeciesAffection.player_id == player.id, PlayerSpeciesAffection.species_id == species.id)
        .with_for_update()
    )
    if affection is None:
        affection = _get_or_create_affection(db, player.id, species.id)
    if affection.current_affection < species.base_stat_total:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="喜爱度不足，暂不能招募")

    max_stamina = pokemon_max_stamina(species)
    pokemon = PlayerPokemon(
        player_id=player.id,
        species_id=species.id,
        is_shiny=visit.is_shiny,
        evolution_affection_current=0,
        evolution_affection_cap=species.base_stat_total,
        is_active=False,
        staff_role=pokemon_bonds.recommended_staff_role(species),
        stamina=max_stamina,
        max_stamina=max_stamina,
    )
    db.add(pokemon)
    affection.current_affection = 0
    visit.status = "recruited"
    _register_pokedex(db, player.id, species.id)
    db.commit()
    db.refresh(pokemon)
    db.refresh(affection)
    return RecruitResult(
        pokemon=_pokemon_out(pokemon),
        recruit_affection=_affection_out(affection),
        pokedex=_pokedex_out(db, player.id),
        restaurant_progress=_restaurant_progress_out(db, player.id),
    )


def evolve_pokemon(db: Session, player: Player, pokemon_id: int, target_species_id: str) -> EvolveResult:
    _ensure_roster_can_be_edited(player)
    pokemon = db.scalar(
        select(PlayerPokemon).where(PlayerPokemon.id == pokemon_id, PlayerPokemon.player_id == player.id)
    )
    if pokemon is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="宝可梦个体不存在")
    current_species = _species_or_404(pokemon.species_id)
    target_species = _species_or_404(pokemon_catalog.normalize_species_id(target_species_id))
    if target_species.id not in current_species.n_stage_ids:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="目标不是该宝可梦的下一阶段")
    if pokemon.evolution_affection_current < pokemon.evolution_affection_cap:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="个体喜爱度不足，暂不能进化")
    _ensure_eevee_evolution_rule(db, player.id, pokemon, target_species)

    previous_max_stamina = max(1.0, _stamina_float(getattr(pokemon, "max_stamina", 0), pokemon_max_stamina(current_species)))
    stamina_ratio = max(0.0, min(1.0, _stamina_float(getattr(pokemon, "stamina", 0), 0.0) / previous_max_stamina))
    next_max_stamina = float(pokemon_max_stamina(target_species))
    pokemon.species_id = target_species.id
    pokemon.evolution_affection_cap += target_species.base_stat_total
    pokemon.max_stamina = next_max_stamina
    pokemon.stamina = _round_stamina(min(next_max_stamina, next_max_stamina * stamina_ratio))
    _register_pokedex(db, player.id, target_species.id)
    db.commit()
    db.refresh(pokemon)
    return EvolveResult(
        pokemon=_pokemon_out(pokemon),
        pokedex=_pokedex_out(db, player.id),
        restaurant_progress=_restaurant_progress_out(db, player.id),
    )


def _ensure_eevee_evolution_rule(
    db: Session,
    player_id: int,
    pokemon: PlayerPokemon,
    target_species,
) -> None:
    if pokemon.species_id != EEVEE_SPECIES_ID:
        return
    target_type = getattr(target_species, "type1", None)
    if not target_type:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="伊布目标进化形态缺少对应属性")
    if not pokemon.is_active:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="伊布只有登场时才能进化")

    active_rows = list(
        db.scalars(
            select(PlayerPokemon).where(PlayerPokemon.player_id == player_id, PlayerPokemon.is_active.is_(True))
        )
    )
    total_active = len(active_rows)
    matching_type_count = 0
    for row in active_rows:
        species = pokemon_catalog.get_species(row.species_id)
        if species is not None and target_type in (species.types or []):
            matching_type_count += 1
    if matching_type_count * 2 <= total_active:
        target_name = getattr(target_species, "name_cn", target_species.id)
        raise HTTPException(
            status.HTTP_400_BAD_REQUEST,
            detail=(
                f"伊布进化为{target_name}需要登场{target_type}属性伙伴超过当前登场总数一半"
                f"（当前 {matching_type_count}/{total_active}）"
            ),
        )


def update_roster(
    db: Session,
    player: Player,
    active_pokemon_ids: list[int],
    staff_roles: dict[int, str] | None = None,
) -> RosterUpdateResult:
    _ensure_roster_can_be_edited(player)
    ids = list(dict.fromkeys(active_pokemon_ids))
    role_updates = dict(staff_roles or {})
    rules = game_rules.get_game_rules().roster
    progress = _restaurant_progress_out(db, player.id)
    max_active_pokemon = min(rules.max_active_pokemon, progress.active_roster_limit)
    if len(ids) < rules.min_active_pokemon:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"至少需要 {rules.min_active_pokemon} 只登场伙伴")
    if len(ids) > max_active_pokemon:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"当前餐厅等级最多只能登场 {max_active_pokemon} 只伙伴")

    rows = _pokemon_rows(db, player.id)
    owned_ids = {row.id for row in rows}
    requested_ids = set(ids) | set(role_updates.keys())
    missing = [pokemon_id for pokemon_id in requested_ids if pokemon_id not in owned_ids]
    if missing:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="包含不属于当前玩家的宝可梦")

    active_ids = set(ids)
    for row in rows:
        row.is_active = row.id in active_ids
        if row.id in role_updates:
            role = role_updates[row.id]
            if role not in pokemon_bonds.STAFF_ROLES:
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="员工职责只能是厨师或服务生")
            row.staff_role = role
    db.commit()
    rows = _pokemon_rows(db, player.id)
    return RosterUpdateResult(pokemon=[_pokemon_out(row) for row in rows])


def _species_or_404(species_id: str | int):
    species = pokemon_catalog.get_species(species_id)
    if species is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="宝可梦图鉴条目不存在")
    return species


def _pick_species(
    db: Session,
    player_id: int,
    stage: int | None,
    initial_species_ids: list[str] | None = None,
    customer_rules=None,
):
    pool = pokemon_catalog.SPECIES_DATA
    allowed = {pokemon_catalog.normalize_species_id(item) for item in (initial_species_ids or [])}
    if allowed:
        pool = tuple(item for item in pool if item["id"] in allowed)
    if stage is not None:
        pool = tuple(item for item in pool if item["stage"] == stage)
    if not pool:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="没有符合条件的宝可梦顾客")
    bonus_context = _active_spawn_bonus_context(db, player_id)
    _, bond_modifiers = pokemon_bonds.build_bond_state(db, player_id)
    pool, weights = build_spawn_picker(pool, customer_rules, bonus_context, bond_modifiers)
    if sum(weights) <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="宝可梦刷新权重配置无效")
    return _species_or_404(random.choices(pool, weights=weights, k=1)[0]["id"])


def _restaurant_progress_out(db: Session, player_id: int, rules=None) -> RestaurantProgressOut:
    return restaurant_progress.build_restaurant_progress(db, player_id, rules)


def _unlocked_customer_species_ids(db: Session, player_id: int, rules=None) -> list[str]:
    return restaurant_progress.unlocked_customer_species_ids(db, player_id, rules)


def build_spawn_picker(
    pool,
    customer_rules,
    bonus_context: tuple[dict, ...],
    bond_modifiers: dict | None = None,
    *,
    minimum_weight: float | None = None,
) -> tuple[tuple[dict, ...], list[float]]:
    pool_tuple = tuple(item for item in pool if item)
    active_context = _prepare_active_spawn_bonus_context(tuple(bonus_context or ()))
    weights = [
        _spawn_weight_from_context(item, customer_rules, active_context, bond_modifiers)
        for item in pool_tuple
    ]
    if minimum_weight is not None:
        floor = float(minimum_weight)
        weights = [max(floor, weight) for weight in weights]
    return pool_tuple, weights


def _spawn_weight(item: dict, customer_rules, bonus_context: tuple[dict, ...], bond_modifiers: dict | None = None) -> float:
    active_context = _prepare_active_spawn_bonus_context(tuple(bonus_context or ()))
    return _spawn_weight_from_context(item, customer_rules, active_context, bond_modifiers)


def _spawn_weight_from_context(
    item: dict,
    customer_rules,
    active_context: tuple[tuple[frozenset[str], tuple[dict, ...], frozenset[str]], ...],
    bond_modifiers: dict | None = None,
) -> float:
    stage_weights = customer_rules.stage_weights if customer_rules else None
    if customer_rules is None:
        return _stage_weight(item["stage"], stage_weights)
    weight = _stage_weight(item["stage"], stage_weights) + _active_spawn_bonus_from_context(item, customer_rules, active_context)
    stage = int(item.get("stage", 0))
    modifiers = bond_modifiers or {}
    if stage in {2, 4}:
        weight += float(modifiers.get("advanced_customer_weight_bonus", 0.0) or 0.0)
        weight *= float(modifiers.get("advanced_customer_weight_multiplier", 1.0) or 1.0)
    return weight


def _stage_weight(stage: int, stage_weights: dict[int, float] | None) -> float:
    if not stage_weights:
        return 1.0
    return max(0.0, float(stage_weights.get(stage, stage_weights.get(str(stage), 1.0))))


def _active_spawn_bonus(item: dict, customer_rules, active_species_items: tuple[dict, ...]) -> float:
    active_context = _prepare_active_spawn_bonus_context(tuple(active_species_items or ()))
    return _active_spawn_bonus_from_context(item, customer_rules, active_context)


def _prepare_active_spawn_bonus_context(
    active_species_items: tuple[dict, ...],
) -> tuple[tuple[frozenset[str], tuple[dict, ...], frozenset[str]], ...]:
    active_by_chain: dict[frozenset[str], list[dict]] = {}
    for active_item in active_species_items:
        active_chain_ids = frozenset(_species_chain_ids(active_item["id"]))
        active_by_chain.setdefault(active_chain_ids, []).append(active_item)
    result: list[tuple[frozenset[str], tuple[dict, ...], frozenset[str]]] = []
    for active_chain_ids, chain_items in active_by_chain.items():
        chain_types: set[str] = set()
        for active_item in chain_items:
            chain_types.update(_species_item_types(active_item))
        result.append((active_chain_ids, tuple(chain_items), frozenset(chain_types)))
    return tuple(result)


def _active_spawn_bonus_from_context(
    item: dict,
    customer_rules,
    active_context: tuple[tuple[frozenset[str], tuple[dict, ...], frozenset[str]], ...],
) -> float:
    bonus = 0.0
    item_types = _species_item_types(item)
    item_chain_ids = frozenset(_species_chain_ids(item["id"]))
    for active_chain_ids, chain_items, chain_types in active_context:
        if item_chain_ids == active_chain_ids:
            bonus += max(
                _chain_stage_bonus(
                    int(item["stage"]) - int(active_item["stage"]),
                    customer_rules.active_chain_stage_weight_bonus,
                )
                for active_item in chain_items
            )
        if item_types & chain_types:
            bonus += float(customer_rules.active_type_weight_bonus)
    return max(0.0, bonus)


def _chain_stage_bonus(stage_delta: int, stage_bonus: dict[int, float]) -> float:
    if not stage_bonus:
        return 0.0
    return max(0.0, float(stage_bonus.get(stage_delta, stage_bonus.get(str(stage_delta), 0.0))))


def _species_item_types(item: dict) -> set[str]:
    species_id = item.get("id")
    if species_id:
        return set(_species_item_type_tuple(str(species_id)))
    return {value for value in (item.get("type1"), item.get("type2")) if value}


@lru_cache(maxsize=None)
def _species_item_type_tuple(species_id: str) -> tuple[str, ...]:
    item = pokemon_catalog.SPECIES_BY_ID.get(pokemon_catalog.normalize_species_id(species_id))
    if item is None:
        return ()
    return tuple(value for value in (item.get("type1"), item.get("type2")) if value)


def _active_spawn_bonus_context(db: Session, player_id: int) -> tuple[dict, ...]:
    active_rows = list(
        db.scalars(
            select(PlayerPokemon).where(
                PlayerPokemon.player_id == player_id,
                PlayerPokemon.is_active == True,  # noqa: E712
            )
        )
    )
    items: list[dict] = []
    for row in active_rows:
        item = pokemon_catalog.SPECIES_BY_ID.get(pokemon_catalog.normalize_species_id(row.species_id))
        if item is not None:
            items.append(item)
    return tuple(items)


def _ensure_roster_can_be_edited(player: Player) -> None:
    raw_session = player.session_state
    if not raw_session:
        return
    try:
        session = SessionState.model_validate(raw_session)
    except Exception:
        return
    if session.phase not in {"Ready", "Closed"}:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="只有非营业期间可以调整登场伙伴")


def _best_craftable_order_tier(
    requested_tier: int,
    max_tier: int,
    ingredients: dict | None,
    *,
    allow_secret: bool = False,
) -> int:
    upper = max(1, min(5, int(requested_tier or 1), int(max_tier or 1)))
    lower_first = list(range(upper, 0, -1))
    higher_fallback = list(range(upper + 1, max(1, min(5, int(max_tier or 1))) + 1))
    for tier in lower_first + higher_fallback:
        if dish_catalog.craftable_orderable_dishes_for_tier(tier, ingredients, allow_secret=allow_secret):
            return tier
    raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="当前库存没有可制作的点单菜品")


def _pick_wants(
    count: int,
    tier: int,
    ingredients: dict | None = None,
    *,
    species=None,
    allow_secret: bool = False,
) -> list[WantedDishOut]:
    pool = dish_catalog.orderable_dishes_for_tier(tier, allow_secret=allow_secret)
    if not pool:
        pool = dish_catalog.orderable_dishes_for_tier(1)
    craftable_pool = [item for item in pool if dish_catalog.can_craft_dish(item[0], ingredients)]
    if not craftable_pool:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="当前库存没有可制作的点单菜品")
    selected_count = min(count, len(pool))
    result_pool = dish_economy.select_preferred_dishes(
        pool,
        count=selected_count,
        rng=random,
        species=species,
        ingredients=ingredients,
        max_tier=tier,
    )
    result: list[WantedDishOut] = []
    for rank, (dish_id, display_name) in enumerate(result_pool):
        result.append(
            WantedDishOut(
                dish_id=dish_id,
                display_name=display_name,
                preference_rank=rank,
                preference_score=PREFERENCE_SCORES[min(rank, len(PREFERENCE_SCORES) - 1)],
            )
        )
    return result


def _roll_shiny(db: Session, player_id: int) -> bool:
    denominator = _shiny_denominator(db, player_id)
    return random.randrange(denominator) == 0


def _shiny_denominator(db: Session, player_id: int) -> int:
    rules = game_rules.get_game_rules().shiny
    return rules.completed_pokedex_denominator if _pokedex_count(db, player_id) >= TOTAL_SPECIES else rules.base_denominator


def _pokedex_count(db: Session, player_id: int) -> int:
    return int(
        db.scalar(
            select(func.count()).select_from(PlayerPokedexSpecies).where(PlayerPokedexSpecies.player_id == player_id)
        )
        or 0
    )


def _register_pokedex(db: Session, player_id: int, species_id: str) -> None:
    exists = db.scalar(
        select(PlayerPokedexSpecies).where(
            PlayerPokedexSpecies.player_id == player_id,
            PlayerPokedexSpecies.species_id == species_id,
        )
    )
    if exists is None:
        db.add(PlayerPokedexSpecies(player_id=player_id, species_id=species_id))


def _get_or_create_affection(db: Session, player_id: int, species_id: str) -> PlayerSpeciesAffection:
    row = db.scalar(
        select(PlayerSpeciesAffection).where(
            PlayerSpeciesAffection.player_id == player_id,
            PlayerSpeciesAffection.species_id == species_id,
        )
    )
    if row is not None:
        return row
    row = PlayerSpeciesAffection(player_id=player_id, species_id=species_id, current_affection=0)
    db.add(row)
    db.flush()
    return row


def _add_recruit_affection(db: Session, player_id: int, species_id: str, gain: int) -> PlayerSpeciesAffection:
    row = _get_or_create_affection(db, player_id, species_id)
    cap = _species_or_404(species_id).base_stat_total
    row.current_affection = min(cap, int(row.current_affection) + gain)
    return row


def _add_owned_pokemon_affection(
    db: Session, player_id: int, species_id: str, base_gain: int, scoring_rules
) -> list[PlayerPokemon]:
    rows = list(
        db.scalars(
            select(PlayerPokemon).where(
                PlayerPokemon.player_id == player_id,
                ((PlayerPokemon.species_id == species_id) | (PlayerPokemon.is_active == True)),  # noqa: E712
            )
        )
    )
    for row in rows:
        if row.is_active and row.species_id == species_id:
            multiplier = scoring_rules.active_same_species_multiplier
        elif row.is_active:
            multiplier = scoring_rules.active_other_species_multiplier
        else:
            multiplier = scoring_rules.bench_same_species_multiplier
        row.evolution_affection_current = int(row.evolution_affection_current) + _scaled_score(base_gain, multiplier, minimum=0)
    return rows


def _scaled_score(score: int, multiplier: float, minimum: int = 1) -> int:
    return max(minimum, int(score * multiplier + 0.5))


def _can_recruit_visit(db: Session, player_id: int, visit: PlayerCustomerVisit) -> bool:
    if visit.status != "settled":
        return False
    species = _species_or_404(visit.species_id)
    affection = db.scalar(
        select(PlayerSpeciesAffection).where(
            PlayerSpeciesAffection.player_id == player_id,
            PlayerSpeciesAffection.species_id == species.id,
        )
    )
    return affection is not None and int(affection.current_affection) >= species.base_stat_total


def _has_owned_regular_species(db: Session, player_id: int, species_id: str) -> bool:
    return (
        db.scalar(
            select(PlayerPokemon.id).where(
                PlayerPokemon.player_id == player_id,
                PlayerPokemon.species_id == species_id,
                PlayerPokemon.is_shiny == False,  # noqa: E712
            )
        )
        is not None
    )


def _has_active_same_chain(db: Session, player_id: int, species_id: str) -> bool:
    chain_ids = _species_chain_ids(species_id)
    if not chain_ids:
        return False
    return (
        db.scalar(
            select(PlayerPokemon.id).where(
                PlayerPokemon.player_id == player_id,
                PlayerPokemon.is_active == True,  # noqa: E712
                PlayerPokemon.species_id.in_(chain_ids),
            )
        )
        is not None
    )


def _species_chain_ids(species_id: str) -> set[str]:
    return set(_species_chain_id_tuple(pokemon_catalog.normalize_species_id(species_id)))


@lru_cache(maxsize=None)
def _species_chain_id_tuple(species_id: str) -> tuple[str, ...]:
    species = _species_or_404(species_id)
    root_id = species.id
    while True:
        current = _species_or_404(root_id)
        if not current.p_stage_id:
            break
        root_id = current.p_stage_id
    result: set[str] = set()
    stack = [root_id]
    while stack:
        item_id = stack.pop()
        if item_id in result:
            continue
        result.add(item_id)
        item = _species_or_404(item_id)
        stack.extend(item.n_stage_ids)
    return tuple(sorted(result))


def _affection_rows(db: Session, player_id: int) -> list[PlayerSpeciesAffection]:
    return list(
        db.scalars(
            select(PlayerSpeciesAffection)
            .where(PlayerSpeciesAffection.player_id == player_id)
            .order_by(PlayerSpeciesAffection.species_id)
        )
    )


def _pokemon_rows(db: Session, player_id: int) -> list[PlayerPokemon]:
    return list(
        db.scalars(
            select(PlayerPokemon)
            .where(PlayerPokemon.player_id == player_id)
            .order_by(PlayerPokemon.created_at, PlayerPokemon.id)
        )
    )


def _affection_out(row: PlayerSpeciesAffection) -> PlayerSpeciesAffectionOut:
    species = _species_or_404(row.species_id)
    cap = species.base_stat_total
    return PlayerSpeciesAffectionOut(
        species_id=species.id,
        current_affection=int(row.current_affection),
        affection_cap=cap,
        can_recruit=int(row.current_affection) >= cap,
    )


def _pokemon_out(row: PlayerPokemon) -> PlayerPokemonOut:
    species = pokemon_catalog.get_species(row.species_id)
    _normalize_pokemon_stamina(row, species)
    available_evolutions = [item for item in (pokemon_catalog.get_species(item_id) for item_id in (species.n_stage_ids if species else [])) if item is not None]
    chef_score, waiter_score = pokemon_bonds.staff_role_scores(species)
    chef_efficiency = pokemon_species_stats.staff_role_efficiency(chef_score)
    waiter_efficiency = pokemon_species_stats.staff_role_efficiency(waiter_score)
    recommended_role = pokemon_bonds.recommended_staff_role(species)
    staff_role = pokemon_bonds.normalize_staff_role(getattr(row, "staff_role", None), species)
    if getattr(row, "staff_role", None) != staff_role:
        row.staff_role = staff_role
    return PlayerPokemonOut(
        id=row.id,
        species_id=row.species_id,
        is_shiny=row.is_shiny,
        evolution_affection_current=int(row.evolution_affection_current),
        evolution_affection_cap=int(row.evolution_affection_cap),
        is_active=row.is_active,
        staff_role=staff_role,
        stamina=_round_stamina(_stamina_float(row.stamina)),
        max_stamina=_round_stamina(_stamina_float(row.max_stamina)),
        recommended_staff_role=recommended_role,
        chef_score=chef_score,
        waiter_score=waiter_score,
        chef_efficiency=chef_efficiency,
        waiter_efficiency=waiter_efficiency,
        created_at=row.created_at,
        updated_at=row.updated_at,
        species=species,
        available_evolutions=available_evolutions,
    )


def _pokedex_out(db: Session, player_id: int) -> PokedexProgressOut:
    ids = list(
        db.scalars(
            select(PlayerPokedexSpecies.species_id)
            .where(PlayerPokedexSpecies.player_id == player_id)
            .order_by(PlayerPokedexSpecies.species_id)
        )
    )
    return PokedexProgressOut(
        registered_count=len(ids),
        total_species=TOTAL_SPECIES,
        is_complete=len(ids) >= TOTAL_SPECIES,
        shiny_denominator=_shiny_denominator(db, player_id),
        registered_species_ids=ids,
    )


def _visit_or_404(db: Session, player_id: int, visit_id: str) -> PlayerCustomerVisit:
    visit = db.scalar(
        select(PlayerCustomerVisit).where(PlayerCustomerVisit.id == visit_id, PlayerCustomerVisit.player_id == player_id)
    )
    if visit is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="顾客记录不存在")
    return visit


def _wanted_out(raw: list) -> list[WantedDishOut]:
    return [WantedDishOut.model_validate(item) for item in raw or []]


def _visit_out(
    visit: PlayerCustomerVisit,
    *,
    difficulty: customer_difficulty.CustomerDifficulty | None = None,
) -> CustomerVisitOut:
    species = _species_or_404(visit.species_id)
    difficulty = difficulty or customer_difficulty.build_customer_difficulty(species)
    return CustomerVisitOut(
        id=visit.id,
        species_id=species.id,
        species=species,
        is_shiny=visit.is_shiny,
        wants=_wanted_out(visit.wants),
        status=visit.status,
        patience_seconds=difficulty.patience_seconds,
        rating_patience_seconds=difficulty.rating_patience_seconds,
        patience_freeze_seconds=difficulty.patience_freeze_seconds,
        rating_green_threshold=difficulty.rating_green_threshold,
        rating_yellow_threshold=difficulty.rating_yellow_threshold,
        created_at=visit.created_at,
    )
