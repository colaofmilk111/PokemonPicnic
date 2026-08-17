"""Chunked business sessions with server-side time authority."""

from __future__ import annotations

import hashlib
import json
import math
import random
from datetime import datetime, timedelta
from uuid import uuid4

from fastapi import HTTPException, status
from sqlalchemy import select
from sqlalchemy.exc import IntegrityError, OperationalError
from sqlalchemy.orm import Session

from app.config import settings
from app.models.business_session import PlayerBusinessChunk, PlayerBusinessSession
from app.models.customer_visit import PlayerCustomerVisit
from app.models.player import Player
from app.models.player_pokemon import PlayerPokemon
from app.schemas.game_p5 import (
    BusinessCustomerEvent,
    BusinessCustomerExpiredResult,
    BusinessCustomerSettlementResult,
    BusinessChunkRequest,
    BusinessChunkResult,
    BusinessChunkSummary,
    BusinessCurrentResult,
    BusinessDebugChunkOut,
    BusinessDebugCurrentResult,
    BusinessDailySpecialOut,
    BusinessDeliveryOrderOut,
    BusinessFinishRequest,
    BusinessFinishResult,
    BusinessLogChunkOut,
    BusinessLogCurrentResult,
    BusinessLogSessionOut,
    BusinessScoringSnapshot,
    BusinessSessionOut,
    BusinessSnapshot,
    BusinessStartRequest,
    BusinessStartResult,
    WantedDishOut,
)
from app.schemas.player import SessionState
from app.services import (
    bond_effects,
    business_simulator,
    customer_difficulty,
    dish_catalog,
    dish_economy,
    economy,
    game_rules,
    pokemon_bonds,
    pokemon_catalog,
    pokemon_progress,
    pokemon_species_stats,
    restaurant_progress,
)
from app.services.ingredient_names import normalize_ingredient_counts, normalize_ingredient_fields


SESSION_ACTIVE_STATES = {"active", "closing"}
SESSION_RESTORABLE_STATES = {"active", "closing", "interrupted", "expired", "suspicious"}
BUSINESS_END_HOUR = 20.0
SECONDS_PER_GAME_HOUR = 30.0
BASE_COOK_SECONDS = 5.0
BASE_SERVE_SECONDS = 2.0
BASE_CLEAR_SECONDS = 2.0
BASE_MIN_EATING_SECONDS = 8.0
BASE_EATING_SECONDS = 11.0
BASE_SCORE = 10
BUSINESS_SYNC_BUSY_DETAIL = "营业同步繁忙，请重试"
CHUNK_REPLAY_TIME_TOLERANCE_HOURS = 0.02
CUSTOMER_SETTLEMENTS_SUMMARY_KEY = "_customer_settlements"
LOW_STAMINA_RATIO = 0.05
LOW_STAMINA_EFFICIENCY = 0.5


def start_business(db: Session, player: Player, payload: BusinessStartRequest) -> BusinessStartResult:
    if not settings.business_batch_mode_enabled:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="批量营业模式未启用")
    try:
        player = _lock_player_row(db, player.id)
        existing = _current_session_row(db, player.id, include_restorable=False, for_update=True)
        if existing is not None:
            if _is_timed_out(existing):
                _apply_business_stamina_settlement(db, player.id, existing)
                existing.status = "interrupted"
                existing.anomaly_reason = "session timed out before starting a new business session"
            else:
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="已有进行中的营业会话")

        seed = random.SystemRandom().randint(1, 2_147_483_647)
        pokemon_progress.ensure_starters(db, player)
        snapshot = _build_snapshot(db, player, payload.day, payload.start_game_hour, seed)
        player.ingredients = dict(snapshot.ingredients)
        craftable_count = _craftable_unlocked_dish_count(
            snapshot.ingredients,
            snapshot.restaurant_progress.max_dish_tier,
            allow_secret=snapshot.restaurant_progress.secret_spice_event_unlocked,
        )
        if craftable_count <= 0:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="当前库存无法制作任何已解锁菜品，不能开店")
        _ensure_required_business_staff(snapshot)
        warnings: list[str] = _business_stamina_warnings(snapshot)
        server_state = {
            "served_customers": 0,
            "dishes_cooked": 0,
            "berries_earned": {},
            "ingredients_spent": {},
            "recruit_affection_gain": 0,
            "evolution_affection_gain": 0,
            "game_hours": 0.0,
            "note": "",
        }
        session_id = str(uuid4())
        checksum = _checksum(session_id, -1, payload.start_game_hour, server_state, "start")
        row = PlayerBusinessSession(
            id=session_id,
            player_id=player.id,
            status="active",
            day=payload.day,
            rules_version=settings.business_rules_version,
            seed=seed,
            max_speed=settings.business_max_speed,
            chunk_seconds=settings.business_chunk_target_real_seconds,
            start_game_hour=payload.start_game_hour,
            last_confirmed_game_hour=payload.start_game_hour,
            last_confirmed_chunk=-1,
            checksum=checksum,
            snapshot=snapshot.model_dump(mode="json"),
            server_state=server_state,
        )
        db.add(row)
        player.session_state = SessionState(
            day=payload.day,
            phase="Business",
            hour=payload.start_game_hour,
            isClosing=False,
        ).model_dump()
        db.commit()
        db.refresh(row)
        return BusinessStartResult(session=_session_out(row), warnings=warnings)
    except OperationalError as exc:
        db.rollback()
        _raise_if_lock_conflict(exc)
        raise


def submit_chunk(db: Session, player: Player, payload: BusinessChunkRequest) -> BusinessChunkResult:
    player_id = player.id
    request_payload = _chunk_request_payload(payload)
    request_hash = _payload_hash(request_payload)
    try:
        player = _lock_player_row(db, player_id)
        row = _session_or_404(db, player_id, payload.session_id, for_update=True)
        existing_chunk = _chunk_row(db, row.id, player_id, payload.chunk_index)
        if existing_chunk is not None:
            return _handle_existing_chunk(db, player, row, existing_chunk, request_payload, request_hash)
        if row.status not in SESSION_ACTIVE_STATES:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业会话不可继续提交")
        _assert_not_timed_out(row)
        _validate_chunk_timeline(row, payload)

        summary, updated_pokemon, customer_settlements, audit = _settle_authoritative_chunk(db, player, row, payload)
        new_checksum = _checksum(row.id, payload.chunk_index, payload.to_game_hour, summary.model_dump(), row.checksum)
        stored_summary = summary.model_dump()
        stored_summary[CUSTOMER_SETTLEMENTS_SUMMARY_KEY] = [
            item.model_dump(mode="json") for item in customer_settlements
        ]
        stored_summary["_audit"] = audit
        chunk = PlayerBusinessChunk(
            session_id=row.id,
            player_id=player.id,
            chunk_index=payload.chunk_index,
            from_game_hour=payload.from_game_hour,
            to_game_hour=payload.to_game_hour,
            real_elapsed_seconds=payload.real_elapsed_seconds,
            speed_segments=[segment.model_dump() for segment in payload.speed_segments],
            client_summary=payload.client_summary.model_dump(),
            request_payload=request_payload,
            request_hash=request_hash,
            server_summary=stored_summary,
            previous_checksum=payload.previous_server_checksum,
            checksum=new_checksum,
            status="accepted",
        )
        db.add(chunk)
        row.last_confirmed_chunk = payload.chunk_index
        row.last_confirmed_game_hour = payload.to_game_hour
        row.checksum = new_checksum
        previous_server_state = dict(row.server_state or {})
        server_state = _merge_summary(previous_server_state, summary.model_dump())
        stamina_state = _merge_stamina_usage(dict(previous_server_state), audit.get("stamina_usage"))
        if "_stamina_usage" in stamina_state:
            server_state["_stamina_usage"] = stamina_state["_stamina_usage"]
        row.server_state = server_state
        business_end_hour = _business_end_hour(row.snapshot)
        if payload.to_game_hour >= business_end_hour:
            row.status = "closing"
        player.session_state = SessionState(
            day=row.day,
            phase="Business",
            hour=min(float(payload.to_game_hour), 24.0),
            isClosing=payload.to_game_hour >= business_end_hour,
        ).model_dump()
        db.commit()
        db.refresh(row)
        return BusinessChunkResult(
            session=_session_out(row),
            server_summary=summary,
            ingredients=normalize_ingredient_counts(player.ingredients),
            berries=dict(player.berries or {}),
            pokedex=pokemon_progress._pokedex_out(db, player.id),
            restaurant_progress=pokemon_progress._restaurant_progress_out(db, player.id),
            updated_pokemon=[pokemon_progress._pokemon_out(item) for item in updated_pokemon],
            customer_settlements=customer_settlements,
            suspicious=False,
            detail="chunk accepted",
        )
    except IntegrityError as exc:
        db.rollback()
        result = _chunk_result_after_integrity_error(db, player_id, payload, request_payload, request_hash)
        if result is not None:
            return result
        raise exc
    except HTTPException as exc:
        if exc.status_code == status.HTTP_400_BAD_REQUEST:
            db.rollback()
            _record_rejected_chunk_audit(db, player_id, payload, str(exc.detail))
        raise
    except OperationalError as exc:
        db.rollback()
        _raise_if_lock_conflict(exc)
        raise


def finish_business(db: Session, player: Player, payload: BusinessFinishRequest) -> BusinessFinishResult:
    try:
        player = _lock_player_row(db, player.id)
        row = _session_or_404(db, player.id, payload.session_id, for_update=True)
        if row.status == "finished":
            if row.checksum != payload.previous_server_checksum:
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业校验码不匹配")
            return _finish_result(db, player, row)
        if row.checksum != payload.previous_server_checksum:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业校验码不匹配")
        if row.status not in SESSION_RESTORABLE_STATES:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业会话已经结束")
        final_hour = _normalized_finish_hour(row, payload.final_game_hour)
        status_before = row.status
        expired_pending_count = _expire_pending_timeline(row, final_hour)
        delivery_finish_audit = _apply_finish_delivery_orders(player, row, final_hour)
        grass_bonus_audit = _apply_grass_finish_bonus(player, row)
        stamina_audit = _apply_business_stamina_settlement(db, player.id, row)
        row.status = "finished"
        finished_at = datetime.utcnow()
        row.finished_at = finished_at
        server_state = dict(row.server_state or {})
        server_state["_finish_audit"] = business_simulator.build_finish_audit(
            final_game_hour=final_hour,
            last_confirmed_game_hour=row.last_confirmed_game_hour,
            last_confirmed_chunk=row.last_confirmed_chunk,
            expired_pending_count=expired_pending_count,
            status_before=status_before,
            finished_at=finished_at,
        )
        if delivery_finish_audit is not None:
            server_state["_finish_audit"].setdefault("bond_effects", {})["flying_delivery"] = delivery_finish_audit
        if grass_bonus_audit is not None:
            server_state["_finish_audit"].setdefault("bond_effects", {})["grass_bonus"] = grass_bonus_audit
        if stamina_audit is not None:
            server_state["_stamina_audit"] = stamina_audit
        row.server_state = server_state
        business_end_hour = _business_end_hour(row.snapshot)
        player.session_state = SessionState(
            day=row.day,
            phase="Closed",
            hour=max(final_hour, business_end_hour),
            isClosing=False,
        ).model_dump()
        db.commit()
        db.refresh(row)
        return _finish_result(db, player, row)
    except OperationalError as exc:
        db.rollback()
        _raise_if_lock_conflict(exc)
        raise


def _normalized_finish_hour(row: PlayerBusinessSession, requested_hour: float | None) -> float:
    raw_hour = row.last_confirmed_game_hour if requested_hour is None else requested_hour
    return min(24.0, max(float(row.last_confirmed_game_hour), float(raw_hour)))


def _apply_business_stamina_settlement(
    db: Session,
    player_id: int,
    row: PlayerBusinessSession,
) -> dict | None:
    server_state = dict(row.server_state or {})
    if server_state.get("_stamina_settled"):
        return server_state.get("_stamina_audit")

    snapshot = dict(row.snapshot or {})
    roster = [dict(item) for item in snapshot.get("active_roster") or []]
    active_ids = sorted(
        {
            int(item.get("id"))
            for item in roster
            if item.get("id") is not None
        }
    )
    if not active_ids:
        server_state["_stamina_settled"] = True
        server_state["_stamina_audit"] = {
            "day": int(row.day),
            "active_ids": [],
            "charged": [],
            "recovered": [],
            "note": "no active roster in snapshot",
        }
        row.server_state = server_state
        return server_state["_stamina_audit"]

    chef_ids = sorted(
        {
            int(item.get("id"))
            for item in roster
            if item.get("id") is not None and item.get("staff_role") == "chef"
        }
    )
    waiter_ids = sorted(
        {
            int(item.get("id"))
            for item in roster
            if item.get("id") is not None and item.get("staff_role") == "waiter"
        }
    )
    bond_modifiers = dict(snapshot.get("bond_modifiers") or {})
    stamina_usage = _stamina_usage_from_server_state(server_state)
    stamina_costs = {
        pokemon_id: _stamina_action_cost(
            roster=roster,
            pokemon_id=pokemon_id,
            base_cost=8.0,
            bond_modifiers=bond_modifiers,
            action="active",
        )
        for pokemon_id in active_ids
    }
    active_id_set = set(active_ids)
    for pokemon_id, count in stamina_usage.get("cook_counts", {}).items():
        if pokemon_id in active_id_set:
            stamina_costs[pokemon_id] = float(stamina_costs.get(pokemon_id, 0.0)) + _stamina_action_cost(
                roster=roster,
                pokemon_id=pokemon_id,
                base_cost=float(count) * 2.0,
                bond_modifiers=bond_modifiers,
                action="cook",
            )
    for pokemon_id, count in stamina_usage.get("service_counts", {}).items():
        if pokemon_id in active_id_set:
            stamina_costs[pokemon_id] = float(stamina_costs.get(pokemon_id, 0.0)) + _stamina_action_cost(
                roster=roster,
                pokemon_id=pokemon_id,
                base_cost=float(count),
                bond_modifiers=bond_modifiers,
                action="service",
            )
    _distribute_stamina_action_cost(
        stamina_costs,
        roster,
        chef_ids,
        float(stamina_usage.get("unassigned_cooks", 0)),
        2.0,
        bond_modifiers,
        "cook",
    )
    _distribute_stamina_action_cost(
        stamina_costs,
        roster,
        waiter_ids,
        float(stamina_usage.get("unassigned_services", 0)),
        1.0,
        bond_modifiers,
        "service",
    )

    rows = list(
        db.scalars(
            select(PlayerPokemon)
            .where(PlayerPokemon.player_id == player_id)
            .with_for_update()
            .execution_options(populate_existing=True)
        )
    )
    charged: list[dict] = []
    recovered: list[dict] = []
    for pokemon in rows:
        species = pokemon_catalog.get_species(pokemon.species_id)
        pokemon_progress._normalize_pokemon_stamina(pokemon, species)
        before = pokemon_progress._round_stamina(pokemon_progress._stamina_float(pokemon.stamina))
        if pokemon.id in active_id_set:
            cost = pokemon_progress._round_stamina(float(stamina_costs.get(pokemon.id, 0.0)))
            pokemon.stamina = pokemon_progress._round_stamina(max(0.0, before - cost))
            pokemon.stamina_last_recovery_day = max(int(pokemon.stamina_last_recovery_day or 0), int(row.day))
            charged.append(
                {
                    "pokemon_id": int(pokemon.id),
                    "species_id": pokemon.species_id,
                    "staff_role": _roster_role_for_pokemon(roster, int(pokemon.id)),
                    "before": before,
                    "cost": cost,
                    "after": pokemon_progress._round_stamina(pokemon_progress._stamina_float(pokemon.stamina)),
                    "cook_count": int(stamina_usage.get("cook_counts", {}).get(pokemon.id, 0)),
                    "delivery_count": int(stamina_usage.get("delivery_counts", {}).get(pokemon.id, 0)),
                    "clear_count": int(stamina_usage.get("clear_counts", {}).get(pokemon.id, 0)),
                }
            )
        elif int(pokemon.stamina_last_recovery_day or 0) < int(row.day):
            max_stamina = pokemon_progress._stamina_float(pokemon.max_stamina, 1.0)
            recovery_amount = pokemon_progress.pokemon_daily_stamina_recovery(int(max_stamina))
            pokemon.stamina = pokemon_progress._round_stamina(min(max_stamina, before + recovery_amount))
            pokemon.stamina_last_recovery_day = int(row.day)
            after = pokemon_progress._round_stamina(pokemon_progress._stamina_float(pokemon.stamina))
            if abs(after - before) > 0.001:
                recovered.append(
                    {
                        "pokemon_id": int(pokemon.id),
                        "species_id": pokemon.species_id,
                        "before": before,
                        "recovery": pokemon_progress._round_stamina(after - before),
                        "recovery_rule": "ceil(max_stamina/3)",
                        "after": after,
                    }
                )

    audit = {
        "day": int(row.day),
        "active_ids": active_ids,
        "chef_ids": chef_ids,
        "waiter_ids": waiter_ids,
        "dishes_cooked": int(server_state.get("dishes_cooked", 0)),
        "served_customers": int(server_state.get("served_customers", 0)),
        "stamina_usage": _stamina_usage_audit(stamina_usage),
        "bond_modifiers": {
            "stamina_cost_multiplier": _round_multiplier(float(bond_modifiers.get("stamina_cost_multiplier", 1.0))),
            "psychic_stamina_multiplier": _round_multiplier(float(bond_modifiers.get("psychic_stamina_multiplier", 1.0))),
        },
        "charged": charged,
        "recovered": recovered,
    }
    server_state["_stamina_settled"] = True
    server_state["_stamina_audit"] = audit
    row.server_state = server_state
    return audit


def _apply_grass_finish_bonus(player: Player, row: PlayerBusinessSession) -> dict | None:
    server_state = dict(row.server_state or {})
    if server_state.get("_grass_bonus_settled"):
        return server_state.get("_grass_bonus_audit")
    snapshot = dict(row.snapshot or {})
    bond_modifiers = dict(snapshot.get("bond_modifiers") or {})
    try:
        rate = max(0.0, float(bond_modifiers.get("daily_berry_bonus_rate", 0.0) or 0.0))
    except (TypeError, ValueError):
        rate = 0.0
    if rate <= 0:
        return None

    economy_snapshot = dict(snapshot.get("dish_economy") or {})
    if dish_economy.is_cost_profit_economy(economy_snapshot):
        market = dict(server_state.get("market") or {})
        profit_by_berry = {
            str(key): max(0, int(value))
            for key, value in dict(market.get("customer_profit_coins_by_berry") or {}).items()
            if int(value or 0) > 0
        }
        total_profit_coins = sum(profit_by_berry.values())
        bonus_target_coins = int(math.ceil(total_profit_coins * rate)) if total_profit_coins > 0 else 0
        allocated_coins = _allocate_proportional_bonus(profit_by_berry, bonus_target_coins)
        berry_prices = dict(economy_snapshot.get("berry_sell_prices") or economy.BERRY_SELL_PRICE)
        bonus = {
            berry: int(math.ceil(coins / max(1, int(berry_prices.get(berry, 1) or 1))))
            for berry, coins in allocated_coins.items()
            if coins > 0
        }
        bonus_total = sum(bonus.values())
        base_audit = {
            "basis": "customer_profit_coins",
            "base_profit_coins_by_berry": profit_by_berry,
            "base_profit_coins": total_profit_coins,
            "bonus_target_coins": bonus_target_coins,
        }
    else:
        confirmed_berries = {
            str(key): max(0, int(value))
            for key, value in dict(server_state.get("berries_earned") or {}).items()
            if int(value or 0) > 0
        }
        total_confirmed = sum(confirmed_berries.values())
        bonus_total = int(math.ceil(total_confirmed * rate)) if total_confirmed > 0 else 0
        bonus = _allocate_proportional_bonus(confirmed_berries, bonus_total)
        base_audit = {
            "basis": "confirmed_berries_v1",
            "base_berries": confirmed_berries,
            "base_total": total_confirmed,
        }
    berries = dict(player.berries or {})
    if bonus:
        for berry, count in bonus.items():
            berries[berry] = int(berries.get(berry, 0)) + int(count)
        player.berries = berries
        earned = dict(server_state.get("berries_earned") or {})
        bond_bonus = dict(server_state.get("bond_bonus_berries") or {})
        for berry, count in bonus.items():
            earned[berry] = int(earned.get(berry, 0)) + int(count)
            bond_bonus[berry] = int(bond_bonus.get(berry, 0)) + int(count)
        server_state["berries_earned"] = earned
        server_state["bond_bonus_berries"] = bond_bonus
        _merge_bond_bonus_source(server_state, "grass", bonus)

    audit = {
        "rate": _round_multiplier(rate),
        "bonus_total": bonus_total,
        "bonus_berries": bonus,
        **base_audit,
    }
    server_state["_grass_bonus_settled"] = True
    server_state["_grass_bonus_audit"] = audit
    row.server_state = server_state
    return audit


def _apply_finish_delivery_orders(player: Player, row: PlayerBusinessSession, final_hour: float) -> dict | None:
    snapshot = dict(row.snapshot or {})
    bonus, completed_count, audit = _apply_due_delivery_orders(
        player,
        row,
        snapshot,
        row.last_confirmed_game_hour,
        final_hour,
    )
    if not bonus:
        return None
    berries = dict(player.berries or {})
    for berry, count in bonus.items():
        berries[berry] = int(berries.get(berry, 0)) + int(count)
    player.berries = berries
    server_state = dict(row.server_state or {})
    earned = dict(server_state.get("berries_earned") or {})
    bond_bonus = dict(server_state.get("bond_bonus_berries") or {})
    for berry, count in bonus.items():
        earned[berry] = int(earned.get(berry, 0)) + int(count)
        bond_bonus[berry] = int(bond_bonus.get(berry, 0)) + int(count)
    server_state["berries_earned"] = earned
    server_state["bond_bonus_berries"] = bond_bonus
    _merge_bond_bonus_source(server_state, "flying", bonus)
    server_state["delivery_orders_completed"] = int(server_state.get("delivery_orders_completed", 0) or 0) + completed_count
    row.server_state = server_state
    return audit


def _merge_bond_bonus_source(server_state: dict, source: str, bonus: dict[str, int]) -> None:
    if not source or not bonus:
        return
    by_source = dict(server_state.get("bond_bonus_berries_by_source") or {})
    source_bonus = dict(by_source.get(source) or {})
    for berry, count in bonus.items():
        if not berry or int(count or 0) <= 0:
            continue
        source_bonus[berry] = int(source_bonus.get(berry, 0)) + int(count)
    if source_bonus:
        by_source[source] = source_bonus
        server_state["bond_bonus_berries_by_source"] = by_source


def _allocate_proportional_bonus(base: dict[str, int], total_bonus: int) -> dict[str, int]:
    if total_bonus <= 0 or not base:
        return {}
    total_base = sum(max(0, int(value)) for value in base.values())
    if total_base <= 0:
        return {}
    allocations: dict[str, int] = {}
    remainders: list[tuple[float, str]] = []
    assigned = 0
    for berry, count in sorted(base.items()):
        exact = (float(total_bonus) * max(0, int(count))) / total_base
        floor = int(math.floor(exact))
        if floor > 0:
            allocations[berry] = floor
            assigned += floor
        remainders.append((exact - floor, berry))
    remaining = total_bonus - assigned
    for _, berry in sorted(remainders, key=lambda item: (-item[0], item[1])):
        if remaining <= 0:
            break
        allocations[berry] = int(allocations.get(berry, 0)) + 1
        remaining -= 1
    return {berry: count for berry, count in allocations.items() if count > 0}


def _stamina_action_cost(
    *,
    roster: list[dict],
    pokemon_id: int,
    base_cost: float,
    bond_modifiers: dict,
    action: str,
) -> float:
    try:
        multiplier = float(bond_modifiers.get("stamina_cost_multiplier", 1.0) or 1.0)
    except (TypeError, ValueError):
        multiplier = 1.0
    multiplier = max(0.0, multiplier)
    if _roster_worker_has_type(roster, pokemon_id, "超能力"):
        try:
            psychic_multiplier = float(bond_modifiers.get("psychic_stamina_multiplier", 1.0) or 1.0)
        except (TypeError, ValueError):
            psychic_multiplier = 1.0
        multiplier *= max(0.0, psychic_multiplier)
    return pokemon_progress._round_stamina(float(base_cost) * multiplier)


def _distribute_stamina_action_cost(
    costs: dict[int, float],
    roster: list[dict],
    pokemon_ids: list[int],
    action_count: float,
    base_action_cost: float,
    bond_modifiers: dict,
    action: str,
) -> None:
    if action_count <= 0 or not pokemon_ids:
        return
    share_count = float(action_count) / len(pokemon_ids)
    for pokemon_id in pokemon_ids:
        costs[pokemon_id] = float(costs.get(pokemon_id, 0.0)) + _stamina_action_cost(
            roster=roster,
            pokemon_id=pokemon_id,
            base_cost=share_count * float(base_action_cost),
            bond_modifiers=bond_modifiers,
            action=action,
        )


def _empty_stamina_usage() -> dict:
    return {
        "version": 1,
        "cook_counts": {},
        "service_counts": {},
        "delivery_counts": {},
        "clear_counts": {},
        "unassigned_cooks": 0,
        "unassigned_services": 0,
    }


def _stamina_usage_from_server_state(server_state: dict) -> dict:
    data = dict(server_state or {})
    usage = _normalize_stamina_usage(data.get("_stamina_usage"))
    if not isinstance(data.get("_stamina_usage"), dict):
        usage["unassigned_cooks"] = max(0, int(data.get("dishes_cooked", 0) or 0))
        usage["unassigned_services"] = max(0, int(data.get("served_customers", 0) or 0))
    return usage


def _normalize_stamina_usage(raw: object) -> dict:
    result = _empty_stamina_usage()
    if not isinstance(raw, dict):
        return result
    for key in ("cook_counts", "service_counts", "delivery_counts", "clear_counts"):
        values = raw.get(key)
        if not isinstance(values, dict):
            continue
        normalized: dict[int, int] = {}
        for pokemon_id, count in values.items():
            try:
                normalized_id = int(pokemon_id)
                normalized_count = int(count)
            except (TypeError, ValueError):
                continue
            if normalized_id > 0 and normalized_count > 0:
                normalized[normalized_id] = normalized.get(normalized_id, 0) + normalized_count
        result[key] = normalized
    for key in ("unassigned_cooks", "unassigned_services"):
        try:
            result[key] = max(0, int(raw.get(key, 0)))
        except (TypeError, ValueError):
            result[key] = 0
    return result


def _stamina_usage_audit(usage: dict) -> dict:
    normalized = _normalize_stamina_usage(usage)
    return {
        "version": 1,
        "cook_counts": {str(key): int(value) for key, value in sorted(normalized["cook_counts"].items())},
        "service_counts": {str(key): int(value) for key, value in sorted(normalized["service_counts"].items())},
        "delivery_counts": {str(key): int(value) for key, value in sorted(normalized["delivery_counts"].items())},
        "clear_counts": {str(key): int(value) for key, value in sorted(normalized["clear_counts"].items())},
        "unassigned_cooks": int(normalized["unassigned_cooks"]),
        "unassigned_services": int(normalized["unassigned_services"]),
    }


def _merge_stamina_usage(server_state: dict, delta: dict | None) -> dict:
    if not delta:
        return server_state
    current = _stamina_usage_from_server_state(server_state)
    incoming = _normalize_stamina_usage(delta)
    for key in ("cook_counts", "service_counts", "delivery_counts", "clear_counts"):
        for pokemon_id, count in incoming[key].items():
            current[key][pokemon_id] = int(current[key].get(pokemon_id, 0)) + int(count)
    current["unassigned_cooks"] = int(current["unassigned_cooks"]) + int(incoming["unassigned_cooks"])
    current["unassigned_services"] = int(current["unassigned_services"]) + int(incoming["unassigned_services"])
    server_state["_stamina_usage"] = _stamina_usage_audit(current)
    return server_state


def _add_stamina_usage(usage: dict, key: str, worker_id: int | None, count: int = 1) -> None:
    if count <= 0:
        return
    if worker_id is not None and worker_id > 0:
        values = usage.setdefault(key, {})
        values[worker_id] = int(values.get(worker_id, 0)) + int(count)
        if key in {"delivery_counts", "clear_counts"}:
            service_values = usage.setdefault("service_counts", {})
            service_values[worker_id] = int(service_values.get(worker_id, 0)) + int(count)
        return
    if key == "cook_counts":
        usage["unassigned_cooks"] = int(usage.get("unassigned_cooks", 0)) + int(count)
    elif key == "service_counts":
        usage["unassigned_services"] = int(usage.get("unassigned_services", 0)) + int(count)


def _mewtwo_task_effects_for_chunk(
    *,
    row: PlayerBusinessSession,
    roster: list[dict],
    bond_modifiers: dict,
    cooked_payload: list,
    served_payload: list,
) -> dict[str, bool]:
    threshold = float(bond_modifiers.get("mewtwo_stamina_threshold", 0.0) or 0.0)
    task_multiplier = float(bond_modifiers.get("mewtwo_task_time_multiplier", 1.0) or 1.0)
    if threshold <= 0.0 or task_multiplier >= 1.0 or not roster:
        return {}

    tasks: list[tuple[float, int, str, int, str]] = []
    for item in cooked_payload:
        if str(getattr(item, "cook_source", "staff") or "staff") == "auto":
            continue
        worker_id = _chunk_worker_id(getattr(item, "worker_id", None))
        if worker_id is None:
            continue
        tasks.append((float(item.cooked_game_hour), 0, f"cook:{item.customer_id}", worker_id, "cook"))
    for item in served_payload:
        service_worker_id = _chunk_worker_id(getattr(item, "worker_id", None))
        clear_worker_id = _chunk_worker_id(getattr(item, "clear_worker_id", None))
        clear_seconds = _clear_seconds_for_worker(bond_modifiers, roster, clear_worker_id)
        serve_seconds = _serve_seconds_for_worker(bond_modifiers, roster, service_worker_id)
        clear_started = getattr(item, "clear_started_game_hour", None)
        if clear_started is None:
            clear_started = float(item.served_game_hour) - clear_seconds / SECONDS_PER_GAME_HOUR
        delivery_started = getattr(item, "delivery_started_game_hour", None)
        if delivery_started is None:
            delivery_started = (
                float(item.served_game_hour)
                - (clear_seconds + BASE_MIN_EATING_SECONDS + serve_seconds) / SECONDS_PER_GAME_HOUR
            )
        if service_worker_id is not None:
            tasks.append((float(delivery_started), 1, f"serve:{item.customer_id}", service_worker_id, "service"))
        if clear_worker_id is not None:
            tasks.append((float(clear_started), 2, f"clear:{item.customer_id}", clear_worker_id, "service"))

    previous_usage = _stamina_usage_from_server_state(dict(row.server_state or {}))
    current_usage = _empty_stamina_usage()
    effects: dict[str, bool] = {}
    for _, _, key, worker_id, action in sorted(tasks):
        effects[key] = _all_roster_stamina_below_threshold(
            roster=roster,
            previous_usage=previous_usage,
            current_usage=current_usage,
            bond_modifiers=bond_modifiers,
            threshold=threshold,
        )
        usage_key = "cook_counts" if action == "cook" else "service_counts"
        _add_stamina_usage(current_usage, usage_key, worker_id)
    return effects


def _task_worker_efficiencies_for_chunk(
    *,
    row: PlayerBusinessSession,
    roster: list[dict],
    bond_modifiers: dict,
    cooked_payload: list,
    served_payload: list,
) -> dict[str, float]:
    tasks: list[tuple[float, int, str, int, str]] = []
    for item in cooked_payload:
        if str(getattr(item, "cook_source", "staff") or "staff") == "auto":
            continue
        worker_id = _chunk_worker_id(getattr(item, "worker_id", None))
        if worker_id is not None:
            tasks.append((float(item.cooked_game_hour), 0, f"cook:{item.customer_id}", worker_id, "cook"))
    for item in served_payload:
        service_worker_id = _chunk_worker_id(getattr(item, "worker_id", None))
        clear_worker_id = _chunk_worker_id(getattr(item, "clear_worker_id", None))
        clear_started = getattr(item, "clear_started_game_hour", None)
        if clear_started is None:
            clear_started = float(item.served_game_hour) - _clear_seconds_for_worker(
                bond_modifiers, roster, clear_worker_id
            ) / SECONDS_PER_GAME_HOUR
        delivery_started = getattr(item, "delivery_started_game_hour", None)
        if delivery_started is None:
            delivery_started = float(item.served_game_hour) - (
                _clear_seconds_for_worker(bond_modifiers, roster, clear_worker_id)
                + BASE_MIN_EATING_SECONDS
                + _serve_seconds_for_worker(bond_modifiers, roster, service_worker_id)
            ) / SECONDS_PER_GAME_HOUR
        if service_worker_id is not None:
            tasks.append((float(delivery_started), 1, f"serve:{item.customer_id}", service_worker_id, "service"))
        if clear_worker_id is not None:
            tasks.append((float(clear_started), 2, f"clear:{item.customer_id}", clear_worker_id, "service"))

    previous_usage = _stamina_usage_from_server_state(dict(row.server_state or {}))
    current_usage = _empty_stamina_usage()
    result: dict[str, float] = {}
    for _, _, key, worker_id, action in sorted(tasks):
        item = _roster_item_for_worker(roster, worker_id)
        if item is None:
            result[key] = 1.0
        else:
            stamina_efficiency = _projected_worker_stamina_efficiency(
                item=item,
                previous_usage=previous_usage,
                current_usage=current_usage,
                bond_modifiers=bond_modifiers,
                roster=roster,
            )
            role = "chef" if action == "cook" else "waiter"
            role_efficiency = max(0.1, float(item.get(f"{role}_efficiency", 1.0) or 1.0))
            result[key] = round(role_efficiency * stamina_efficiency, 4)
        usage_key = "cook_counts" if action == "cook" else "service_counts"
        _add_stamina_usage(current_usage, usage_key, worker_id)
    return result


def _projected_worker_stamina_efficiency(
    *,
    item: dict,
    previous_usage: dict,
    current_usage: dict,
    bond_modifiers: dict,
    roster: list[dict],
) -> float:
    pokemon_id = int(item.get("id") or 0)
    stamina = pokemon_progress._stamina_float(item.get("stamina"), 0.0)
    max_stamina = max(1.0, pokemon_progress._stamina_float(item.get("max_stamina"), 1.0))
    cost = _stamina_action_cost(
        roster=roster,
        pokemon_id=pokemon_id,
        base_cost=8.0,
        bond_modifiers=bond_modifiers,
        action="active",
    )
    cook_count = int(previous_usage.get("cook_counts", {}).get(pokemon_id, 0)) + int(
        current_usage.get("cook_counts", {}).get(pokemon_id, 0)
    )
    service_count = int(previous_usage.get("service_counts", {}).get(pokemon_id, 0)) + int(
        current_usage.get("service_counts", {}).get(pokemon_id, 0)
    )
    if cook_count > 0:
        cost += _stamina_action_cost(
            roster=roster,
            pokemon_id=pokemon_id,
            base_cost=float(cook_count) * 2.0,
            bond_modifiers=bond_modifiers,
            action="cook",
        )
    if service_count > 0:
        cost += _stamina_action_cost(
            roster=roster,
            pokemon_id=pokemon_id,
            base_cost=float(service_count),
            bond_modifiers=bond_modifiers,
            action="service",
        )
    remaining_ratio = max(0.0, stamina - cost) / max_stamina
    return LOW_STAMINA_EFFICIENCY if remaining_ratio <= LOW_STAMINA_RATIO else 1.0


def _all_roster_stamina_below_threshold(
    *,
    roster: list[dict],
    previous_usage: dict,
    current_usage: dict,
    bond_modifiers: dict,
    threshold: float,
) -> bool:
    if not roster:
        return False
    for item in roster:
        try:
            pokemon_id = int(item.get("id"))
        except (TypeError, ValueError):
            return False
        stamina = pokemon_progress._stamina_float(item.get("stamina"), 0.0)
        max_stamina = max(1.0, pokemon_progress._stamina_float(item.get("max_stamina"), 1.0))
        cost = _stamina_action_cost(
            roster=roster,
            pokemon_id=pokemon_id,
            base_cost=8.0,
            bond_modifiers=bond_modifiers,
            action="active",
        )
        cook_count = int(previous_usage.get("cook_counts", {}).get(pokemon_id, 0)) + int(
            current_usage.get("cook_counts", {}).get(pokemon_id, 0)
        )
        service_count = int(previous_usage.get("service_counts", {}).get(pokemon_id, 0)) + int(
            current_usage.get("service_counts", {}).get(pokemon_id, 0)
        )
        if cook_count > 0:
            cost += _stamina_action_cost(
                roster=roster,
                pokemon_id=pokemon_id,
                base_cost=float(cook_count) * 2.0,
                bond_modifiers=bond_modifiers,
                action="cook",
            )
        if service_count > 0:
            cost += _stamina_action_cost(
                roster=roster,
                pokemon_id=pokemon_id,
                base_cost=float(service_count),
                bond_modifiers=bond_modifiers,
                action="service",
            )
        if max(0.0, stamina - cost) / max_stamina >= threshold:
            return False
    return True


def _roster_role_for_pokemon(roster: list[dict], pokemon_id: int) -> str:
    for item in roster:
        try:
            if int(item.get("id")) == pokemon_id:
                return str(item.get("staff_role") or "")
        except (TypeError, ValueError):
            continue
    return ""


def _finish_result(db: Session, player: Player, row: PlayerBusinessSession) -> BusinessFinishResult:
    return BusinessFinishResult(
        session=_session_out(row),
        final_summary=BusinessChunkSummary.model_validate(row.server_state or {}),
        ingredients=normalize_ingredient_counts(player.ingredients),
        berries=dict(player.berries or {}),
        pokedex=pokemon_progress._pokedex_out(db, player.id),
        restaurant_progress=pokemon_progress._restaurant_progress_out(db, player.id),
        p5=pokemon_progress.build_p5_state(db, player),
        stamina_audit=dict((row.server_state or {}).get("_stamina_audit") or {}),
    )


def current_business(db: Session, player: Player) -> BusinessCurrentResult:
    row = _current_session_row(db, player.id, include_restorable=True)
    if row is None:
        return BusinessCurrentResult()
    expired = False
    if row.status in SESSION_ACTIVE_STATES and _is_timed_out(row):
        try:
            _lock_player_row(db, player.id)
            row = _current_session_row(db, player.id, include_restorable=True, for_update=True)
            if row is not None and row.status in SESSION_ACTIVE_STATES and _is_timed_out(row):
                _apply_business_stamina_settlement(db, player.id, row)
                row.status = "interrupted"
                row.anomaly_reason = "session timed out; only confirmed chunks are kept"
                db.commit()
                db.refresh(row)
                expired = True
            if row is None:
                return BusinessCurrentResult()
        except OperationalError as exc:
            db.rollback()
            _raise_if_lock_conflict(exc)
            raise
    return BusinessCurrentResult(
        session=_session_out(row),
        expired=expired,
        detail="恢复到最后已确认营业段" if expired else "",
    )


def current_business_log(db: Session, player: Player) -> BusinessLogCurrentResult:
    session_id = _latest_session_id(db, player.id)
    if session_id is None:
        return BusinessLogCurrentResult(detail="暂无营业日志")
    row = _session_or_404(db, player.id, session_id)
    chunks = db.scalars(
        select(PlayerBusinessChunk)
        .where(
            PlayerBusinessChunk.player_id == player.id,
            PlayerBusinessChunk.session_id == row.id,
            PlayerBusinessChunk.status == "accepted",
        )
        .order_by(PlayerBusinessChunk.chunk_index.asc())
    ).all()
    confirmed_expired_ids = {
        str(item.get("customer_id") or "")
        for item in dict(row.snapshot or {}).get("customer_timeline") or []
        if isinstance(item, dict) and item.get("status") == "expired"
    }
    log_chunks: list[BusinessLogChunkOut] = []
    for chunk in chunks:
        stored_summary = dict(chunk.server_summary or {})
        expired_customers = []
        for item in dict(chunk.request_payload or {}).get("expired_customers") or []:
            try:
                expired = BusinessCustomerExpiredResult.model_validate(item)
                if expired.customer_id in confirmed_expired_ids:
                    expired_customers.append(expired)
            except (TypeError, ValueError):
                continue
        log_chunks.append(
            BusinessLogChunkOut(
                chunk_index=chunk.chunk_index,
                from_game_hour=chunk.from_game_hour,
                to_game_hour=chunk.to_game_hour,
                server_summary=BusinessChunkSummary.model_validate(stored_summary),
                customer_settlements=_customer_settlements_from_summary(stored_summary),
                expired_customers=expired_customers,
                created_at=chunk.created_at,
            )
        )
    return BusinessLogCurrentResult(
        session=BusinessLogSessionOut(
            session_id=row.id,
            status=row.status,
            day=row.day,
            start_game_hour=row.start_game_hour,
            last_confirmed_game_hour=row.last_confirmed_game_hour,
            last_confirmed_chunk=row.last_confirmed_chunk,
        ),
        chunks=log_chunks,
        final_summary=BusinessChunkSummary.model_validate(row.server_state or {}),
        detail="营业日志已从服务端恢复",
    )


def current_business_debug(db: Session, player: Player) -> BusinessDebugCurrentResult:
    row = _current_session_row(db, player.id, include_restorable=True)
    if row is None:
        session_id = _latest_session_id(db, player.id)
        row = _session_or_404(db, player.id, session_id) if session_id is not None else None
    if row is None:
        return BusinessDebugCurrentResult(detail="暂无营业会话")

    chunk = db.scalar(
        select(PlayerBusinessChunk)
        .where(PlayerBusinessChunk.player_id == player.id, PlayerBusinessChunk.session_id == row.id)
        .order_by(PlayerBusinessChunk.chunk_index.desc())
        .limit(1)
    )
    server_state = normalize_ingredient_fields(row.server_state or {})
    return BusinessDebugCurrentResult(
        session=_session_out(row),
        session_checksum_preview=_checksum_preview(row.checksum),
        latest_chunk=_debug_chunk_out(chunk),
        last_rejected_chunk_audit=server_state.get("_last_rejected_chunk_audit"),
        finish_audit=server_state.get("_finish_audit"),
        detail="ok",
    )


def ensure_no_active_business(db: Session, player_id: int, detail: str = "营业期间不能执行该操作") -> None:
    row = _current_session_row(db, player_id, include_restorable=False)
    if row is None:
        return
    if _is_timed_out(row):
        try:
            _lock_player_row(db, player_id)
            row = _current_session_row(db, player_id, include_restorable=False, for_update=True)
            if row is None:
                return
            if _is_timed_out(row):
                _apply_business_stamina_settlement(db, player_id, row)
                row.status = "interrupted"
                row.anomaly_reason = "session timed out while guarding non-business action"
                db.commit()
                return
        except OperationalError as exc:
            db.rollback()
            _raise_if_lock_conflict(exc)
            raise
    raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=detail)


def _debug_chunk_out(chunk: PlayerBusinessChunk | None) -> BusinessDebugChunkOut | None:
    if chunk is None:
        return None
    server_summary = normalize_ingredient_fields(dict(chunk.server_summary or {}))
    audit = server_summary.get("_audit")
    public_summary = {
        key: value
        for key, value in server_summary.items()
        if not str(key).startswith("_")
    }
    return BusinessDebugChunkOut(
        chunk_index=chunk.chunk_index,
        from_game_hour=chunk.from_game_hour,
        to_game_hour=chunk.to_game_hour,
        status=chunk.status,
        checksum_preview=_checksum_preview(chunk.checksum),
        previous_checksum_preview=_checksum_preview(chunk.previous_checksum),
        anomaly_reason=chunk.anomaly_reason,
        server_summary=public_summary,
        audit=audit,
        created_at=chunk.created_at,
    )


def _checksum_preview(value: str | None) -> str:
    if not value:
        return ""
    if len(value) <= 14:
        return value
    return f"{value[:8]}...{value[-6:]}"


def _build_snapshot(db: Session, player: Player, day: int, start_game_hour: float, seed: int) -> BusinessSnapshot:
    active_bonds, bond_modifiers = pokemon_bonds.build_bond_state(db, player.id)
    bond_choices = pokemon_bonds.bond_choices_for_player(player)
    progress = pokemon_progress._restaurant_progress_out(db, player.id)
    rules = game_rules.get_game_rules()
    active_roster = []
    for row in pokemon_progress._pokemon_rows(db, player.id):
        if not row.is_active:
            continue
        species = pokemon_catalog.get_species(row.species_id)
        pokemon_progress._normalize_pokemon_stamina(row, species)
        types = list(getattr(species, "types", []) or [])
        effective_types = _effective_roster_types(row.species_id, types, bond_choices)
        chef_score, waiter_score = pokemon_bonds.staff_role_scores(species)
        active_roster.append(
            {
                "id": row.id,
                "species_id": row.species_id,
                "species_name": getattr(species, "name_cn", row.species_id),
                "staff_role": pokemon_bonds.normalize_staff_role(row.staff_role, species),
                "types": types,
                "effective_types": effective_types,
                "stage": getattr(species, "stage", 0),
                "chef_efficiency": pokemon_species_stats.staff_role_efficiency(chef_score),
                "waiter_efficiency": pokemon_species_stats.staff_role_efficiency(waiter_score),
                "stamina": pokemon_progress._round_stamina(pokemon_progress._stamina_float(row.stamina)),
                "max_stamina": pokemon_progress._round_stamina(pokemon_progress._stamina_float(row.max_stamina)),
            }
        )
    snapshot = BusinessSnapshot(
        day=day,
        start_game_hour=start_game_hour,
        active_roster=active_roster,
        restaurant_progress=progress,
        unlocked_species=[
            species
            for species_id in progress.unlocked_species_ids
            if (species := pokemon_catalog.get_species(species_id)) is not None
        ],
        active_bonds=active_bonds,
        bond_modifiers=bond_modifiers,
        ingredients=normalize_ingredient_counts(player.ingredients),
        berries=dict(player.berries or {}),
        scoring=BusinessScoringSnapshot(
            berry_quantity_multiplier=rules.scoring.berry_quantity_multiplier,
            recruit_affection_gain_multiplier=rules.scoring.recruit_affection_gain_multiplier,
            evolution_affection_gain_multiplier=rules.scoring.evolution_affection_gain_multiplier,
            same_chain_bonus_multiplier=rules.scoring.same_chain_bonus_multiplier,
        ),
        dish_economy=dish_economy.dish_economy_snapshot(
            progress.max_dish_tier,
            allow_secret=progress.secret_spice_event_unlocked,
        ),
        rules_version=settings.business_rules_version,
    )
    snapshot.daily_specials = [
        BusinessDailySpecialOut.model_validate(item)
        for item in dish_economy.generate_daily_specials(
            max_tier=progress.max_dish_tier,
            ingredients=snapshot.ingredients,
            unlocked_species=list(snapshot.unlocked_species or []),
            rng=random.Random(f"{seed}:daily_specials"),
            allow_secret=progress.secret_spice_event_unlocked,
        )
    ]
    snapshot.delivery_orders = _generate_delivery_orders(seed, snapshot)
    snapshot.customer_timeline = _generate_customer_timeline(seed, snapshot)
    return snapshot


def _craftable_unlocked_dish_count(ingredients: dict | None, max_tier: int, *, allow_secret: bool = False) -> int:
    count = 0
    for tier in range(1, max(1, min(5, int(max_tier or 1))) + 1):
        count += len(dish_catalog.craftable_orderable_dishes_for_tier(
            tier,
            ingredients or {},
            allow_secret=allow_secret,
        ))
    return count


def _ensure_required_business_staff(snapshot: BusinessSnapshot) -> None:
    roster = list(snapshot.active_roster or [])
    has_chef = any(item.get("staff_role") == "chef" for item in roster)
    has_waiter = any(item.get("staff_role") == "waiter" for item in roster)
    has_auto_kitchen = int(snapshot.bond_modifiers.auto_kitchen_slots or 0) > 0
    if not has_chef and not has_auto_kitchen and not has_waiter:
        detail = "当前阵容缺少厨师和服务生，不能开店"
    elif not has_chef and not has_auto_kitchen:
        detail = "当前阵容至少需要 1 名厨师宝可梦才能开店"
    elif not has_waiter:
        detail = "当前阵容至少需要 1 名服务生宝可梦才能开店"
    else:
        return
    raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=detail)


def _business_stamina_warnings(snapshot: BusinessSnapshot) -> list[str]:
    warnings: list[str] = []
    for item in snapshot.active_roster or []:
        stamina = pokemon_progress._stamina_float(item.get("stamina"), 0.0)
        max_stamina = max(1.0, pokemon_progress._stamina_float(item.get("max_stamina"), 1.0))
        if stamina <= 0:
            name = item.get("species_name") or item.get("species_id")
            warnings.append(f"{name}#{item.get('id')} 体力为 0，营业效率降低为 1/2，建议替换或休息")
        elif stamina / max_stamina <= LOW_STAMINA_RATIO:
            name = item.get("species_name") or item.get("species_id")
            warnings.append(f"{name}#{item.get('id')} 体力低于 5%，营业效率降低为 1/2，建议替换或休息")
    return warnings


def _role_count(roster: list[dict], role: str) -> int:
    return sum(1 for item in roster if item.get("staff_role") == role)


def _role_efficiency(roster: list[dict], role: str) -> float:
    return sum(_worker_efficiency(item, role) for item in roster if item.get("staff_role") == role)


def _worker_efficiency(item: dict, role: str | None = None) -> float:
    resolved_role = role or str(item.get("staff_role") or "")
    try:
        role_efficiency = max(0.1, float(item.get(f"{resolved_role}_efficiency", 1.0) or 1.0))
    except (TypeError, ValueError):
        role_efficiency = 1.0
    return role_efficiency * _stamina_efficiency(item)


def _stamina_efficiency(item: dict) -> float:
    stamina = pokemon_progress._stamina_float(item.get("stamina"), 0.0)
    max_stamina = max(1.0, pokemon_progress._stamina_float(item.get("max_stamina"), 1.0))
    if stamina <= 0 or stamina / max_stamina <= LOW_STAMINA_RATIO:
        return LOW_STAMINA_EFFICIENCY
    return 1.0


def _chunk_worker_id(value: object) -> int | None:
    try:
        worker_id = int(value or 0)
    except (TypeError, ValueError):
        return None
    return worker_id if worker_id > 0 else None


def _validate_chunk_worker(roster: list[dict], worker_id: int | None, role: str, action_name: str) -> int | None:
    if worker_id is None:
        return None
    for item in roster:
        try:
            roster_id = int(item.get("id"))
        except (TypeError, ValueError):
            continue
        if roster_id == worker_id:
            if item.get("staff_role") != role:
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"{action_name}员工职责不匹配")
            return worker_id
    raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"{action_name}员工不在开店阵容中")


def _validate_auto_kitchen_slot(bond_modifiers: dict, raw_slot_index: object) -> int:
    slots = max(0, int(bond_modifiers.get("auto_kitchen_slots", 0) or 0))
    try:
        slot_index = int(raw_slot_index)
    except (TypeError, ValueError):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="自动厨房订单缺少槽位编号")
    if slots <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="当前营业快照没有自动厨房槽")
    if slot_index < 0 or slot_index >= slots:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="自动厨房槽位编号无效")
    return slot_index


def _roster_item_for_worker(roster: list[dict], worker_id: int | None) -> dict | None:
    if worker_id is None or worker_id <= 0:
        return None
    for item in roster:
        try:
            if int(item.get("id")) == int(worker_id):
                return item
        except (TypeError, ValueError):
            continue
    return None


def _roster_worker_has_type(roster: list[dict], worker_id: int | None, type_name: str) -> bool:
    item = _roster_item_for_worker(roster, worker_id)
    if not item:
        return False
    return str(type_name) in _roster_type_set(item)


def _roster_type_set(item: dict) -> set[str]:
    values: set[str] = set()
    for key in ("types", "effective_types"):
        for value in item.get(key) or []:
            if value:
                values.add(str(value))
    return values


def _effective_roster_types(species_id: str, types: list[str], bond_choices: dict[str, str | None]) -> list[str]:
    values = [str(value) for value in types if value]
    ditto_type = bond_choices.get("ditto_type")
    if species_id == pokemon_bonds.DITTO_SPECIES_ID and ditto_type:
        values.append(str(ditto_type))
    return list(dict.fromkeys(values))


def _expire_pending_timeline(row: PlayerBusinessSession, final_hour: float) -> int:
    snapshot = _snapshot_for_out(row)
    timeline = snapshot.get("customer_timeline")
    if not isinstance(timeline, list):
        return 0
    changed = 0
    cutoff = max(0.0, min(24.0, float(final_hour)))
    normalized: list[dict] = []
    for item in timeline:
        event = BusinessCustomerEvent.model_validate(item).model_dump(mode="json")
        if (
            event.get("status", "pending") == "pending"
            and float(event.get("arrival_game_hour", 0.0)) <= cutoff + 0.02
        ):
            event["status"] = "expired"
            changed += 1
        normalized.append(event)
    if changed:
        snapshot["customer_timeline"] = normalized
        row.snapshot = snapshot
    return changed


def _settle_authoritative_chunk(
    db: Session,
    player: Player,
    row: PlayerBusinessSession,
    payload: BusinessChunkRequest,
) -> tuple[BusinessChunkSummary, list[PlayerPokemon], list[BusinessCustomerSettlementResult], dict]:
    rng = random.Random(f"{row.seed}:{payload.chunk_index}:settle")
    snapshot = normalize_ingredient_fields(dict(row.snapshot or {}))
    progress = snapshot.get("restaurant_progress", {})
    bond_modifiers = snapshot.get("bond_modifiers", {}) or {}
    roster = list(snapshot.get("active_roster") or [])
    rules = game_rules.get_game_rules()

    equivalent_seconds = _game_equivalent_seconds(payload)
    timeline = _timeline_for_mutation(row)
    audit = business_simulator.build_chunk_audit(
        snapshot=snapshot,
        timeline=[dict(item) for item in timeline],
        payload=payload,
        equivalent_seconds=equivalent_seconds,
        base_cook_seconds=BASE_COOK_SECONDS,
        base_serve_seconds=BASE_SERVE_SECONDS,
        base_clear_seconds=BASE_CLEAR_SECONDS,
        base_eating_seconds=BASE_EATING_SECONDS,
        tolerance_hours=CHUNK_REPLAY_TIME_TOLERANCE_HOURS,
    )
    arrivals = sum(
        1
        for item in timeline
        if item.get("status", "pending") == "pending"
        and float(item.get("arrival_game_hour", 0.0)) <= payload.to_game_hour + 0.02
    )
    chefs = _role_count(roster, "chef")
    waiters = _role_count(roster, "waiter")
    chef_efficiency = _role_efficiency(roster, "chef")
    waiter_efficiency = _role_efficiency(roster, "waiter")
    cook_multiplier = (
        float(bond_modifiers.get("cook_time_multiplier", 1.0) or 1.0)
        * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
    )
    cook_seconds = max(0.05, BASE_COOK_SECONDS * cook_multiplier)
    instant = max(0.0, min(0.5, float(bond_modifiers.get("instant_cook_chance", 0.0))))
    staff_cook_capacity = int((equivalent_seconds / cook_seconds) * max(0.0, chef_efficiency) * (1.0 + instant))
    auto_slots = max(0, int(bond_modifiers.get("auto_kitchen_slots", 0) or 0))
    auto_cook_seconds = max(
        0.05,
        float(bond_modifiers.get("auto_kitchen_base_cook_seconds", BASE_COOK_SECONDS) or BASE_COOK_SECONDS)
        * cook_multiplier,
    )
    auto_cook_capacity = int((equivalent_seconds / auto_cook_seconds) * auto_slots * (1.0 + instant))
    cook_capacity = staff_cook_capacity + auto_cook_capacity
    service_seconds = max(
        0.5,
        BASE_SERVE_SECONDS * float(bond_modifiers.get("serve_time_multiplier", 1.0))
        + BASE_CLEAR_SECONDS * float(bond_modifiers.get("clear_time_multiplier", 1.0)),
    )
    service_capacity = int((equivalent_seconds / service_seconds) * max(0.0, waiter_efficiency))
    seat_capacity = max(
        1,
        int(progress.get("seat_capacity", 5)) + int(bond_modifiers.get("seat_capacity_bonus", 0) or 0),
    )
    seat_capacity_window = max(seat_capacity, int((equivalent_seconds / BASE_EATING_SECONDS) * seat_capacity))
    max_services = max(0, min(arrivals, cook_capacity, service_capacity, seat_capacity_window))

    ingredients = normalize_ingredient_counts(player.ingredients)
    berries = dict(player.berries or {})
    cooked = 0
    served = 0
    spent: dict[str, int] = {}
    earned: dict[str, int] = {}
    recruit_gain_total = 0
    evolution_gain_total = 0
    updated_rows: dict[int, PlayerPokemon] = {}
    customer_settlements: list[BusinessCustomerSettlementResult] = []
    delivery_bonus: dict[str, int] = {}
    completed_delivery_count = 0
    active_chain_ids = [_chain_ids(item.get("species_id", "")) for item in roster]
    timeline_by_id = {item.get("customer_id"): item for item in timeline}
    cooked_payload = list(payload.cooked_dishes or [])
    served_payload = list(payload.served_customers or [])
    daily_special_ids = _daily_special_ids(snapshot)
    market_state = _market_state(row)
    stamina_usage = _empty_stamina_usage()
    mewtwo_task_effects = _mewtwo_task_effects_for_chunk(
        row=row,
        roster=roster,
        bond_modifiers=bond_modifiers,
        cooked_payload=cooked_payload,
        served_payload=served_payload,
    )
    task_worker_efficiencies = _task_worker_efficiencies_for_chunk(
        row=row,
        roster=roster,
        bond_modifiers=bond_modifiers,
        cooked_payload=cooked_payload,
        served_payload=served_payload,
    )
    bond_effect_audit = _empty_bond_effect_audit(bond_modifiers)
    bond_effect_audit.setdefault("mewtwo", {})["task_effects"] = [
        key for key, applied in sorted(mewtwo_task_effects.items()) if applied
    ]
    bond_effect_audit.setdefault("stamina", {})["task_worker_efficiencies"] = task_worker_efficiencies
    simulation_snapshot = dict(snapshot)
    simulation_snapshot["_runtime_mewtwo_effects"] = mewtwo_task_effects
    simulation = business_simulator.simulate_chunk(
        snapshot=simulation_snapshot,
        timeline=[dict(item) for item in timeline],
        payload=payload,
        ingredients=ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=BASE_COOK_SECONDS,
        base_serve_seconds=BASE_SERVE_SECONDS,
        base_clear_seconds=BASE_CLEAR_SECONDS,
        min_eating_seconds=BASE_MIN_EATING_SECONDS,
        seconds_per_game_hour=SECONDS_PER_GAME_HOUR,
        tolerance_hours=CHUNK_REPLAY_TIME_TOLERANCE_HOURS,
    )
    audit["simulation"] = simulation
    if simulation.get("status") == "rejected":
        raise HTTPException(
            status.HTTP_400_BAD_REQUEST,
            detail=simulation.get("rejection_reason") or "本段营业流程不符合服务端模拟",
        )

    duplicate_ids = [
        customer_id
        for customer_id in [item.customer_id for item in served_payload] + [item.customer_id for item in payload.expired_customers or []]
        if customer_id
    ]
    if len(duplicate_ids) != len(set(duplicate_ids)):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="同一顾客不能在同一营业段重复上报")

    cooked_ids = [item.customer_id for item in cooked_payload if item.customer_id]
    if len(cooked_ids) != len(set(cooked_ids)):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="同一顾客不能在同一营业段重复制作")

    for cooked_item in cooked_payload:
        event = timeline_by_id.get(cooked_item.customer_id)
        if event is None:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="包含未知顾客")
        existing_cooked_dish_id = event.get("cooked_dish_id")
        if event.get("status", "pending") != "pending":
            if existing_cooked_dish_id == cooked_item.dish_id:
                continue
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客已经处理过")
        if existing_cooked_dish_id:
            if existing_cooked_dish_id != cooked_item.dish_id:
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="重复制作菜品与已制作菜品不一致")
            continue
        arrival = float(event.get("arrival_game_hour", 0.0))
        if arrival > cooked_item.cooked_game_hour + 0.02:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客尚未到达，不能制作")
        if cooked_item.cooked_game_hour < payload.from_game_hour - 0.02 or cooked_item.cooked_game_hour > payload.to_game_hour + 0.02:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="制作时间不在当前营业段内")
        cook_source = str(cooked_item.cook_source or "staff")
        auto_slot_index = None
        cook_worker_id = None
        if cook_source == "auto":
            auto_slot_index = _validate_auto_kitchen_slot(bond_modifiers, cooked_item.auto_slot_index)
        else:
            cook_source = "staff"
            cook_worker_id = _validate_chunk_worker(
                roster,
                _chunk_worker_id(cooked_item.worker_id),
                "chef",
                "制作",
            )
        event_out = BusinessCustomerEvent.model_validate(event)
        if not any(item.dish_id == cooked_item.dish_id for item in event_out.wants):
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="制作菜品不在顾客想吃列表中")
        cook_effects = _apply_cook_recipe_with_bond_effects(
            session_id=row.id,
            customer_id=cooked_item.customer_id,
            dish_id=cooked_item.dish_id,
            ingredients=ingredients,
            spent=spent,
            bond_modifiers=bond_modifiers,
            bond_effect_audit=bond_effect_audit,
            insufficient_detail="本段食材不足，无法开始制作",
        )
        event["cooked_dish_id"] = cooked_item.dish_id
        event["cooked_chunk_index"] = payload.chunk_index
        event["cooked_game_hour"] = cooked_item.cooked_game_hour
        event["cook_source"] = cook_source
        event["auto_slot_index"] = auto_slot_index
        event["zapdos_cook_multiplier"] = _round_multiplier(
            float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
        )
        event["mewtwo_cook_boost_applied"] = bool(
            mewtwo_task_effects.get(f"cook:{cooked_item.customer_id}", False)
        ) and cook_source == "staff"
        event["instant_cook_applied"] = bool(cook_effects.get("instant_cook_applied", False))
        event["ingredient_refund_applied"] = bool(cook_effects.get("ingredient_refund_applied", False))
        if cook_worker_id is not None:
            event["cooked_worker_id"] = cook_worker_id
            event["cook_worker_efficiency"] = task_worker_efficiencies.get(
                f"cook:{cooked_item.customer_id}", 1.0
            )
        if cook_source == "staff":
            _add_stamina_usage(stamina_usage, "cook_counts", cook_worker_id)
        else:
            bond_effect_audit.setdefault("steel", {}).setdefault("auto_cooks", []).append(
                {
                    "customer_id": cooked_item.customer_id,
                    "dish_id": cooked_item.dish_id,
                    "auto_slot_index": auto_slot_index,
                }
            )
        cooked += 1

    for expired in payload.expired_customers or []:
        event = timeline_by_id.get(expired.customer_id)
        if event is None:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="包含未知顾客")
        if event.get("status", "pending") != "pending":
            continue
        has_craftable_wanted_dish = business_simulator.customer_has_craftable_wanted_dish(
            event,
            ingredients,
            dish_catalog.RECIPES,
        )
        if business_simulator.fairy_retention_blocks_expiry(
            bond_modifiers,
            expired.expired_game_hour,
            CHUNK_REPLAY_TIME_TOLERANCE_HOURS,
            has_craftable_wanted_dish=has_craftable_wanted_dish,
        ):
            audit.setdefault("warnings", []).append(f"妖精羁绊阻止顾客因耐心耗尽离开: {expired.customer_id}")
            continue
        if bool(bond_modifiers.get("prevent_patience_expire", False)) and not has_craftable_wanted_dish:
            audit.setdefault("warnings", []).append(f"食材不足，妖精羁绊不阻止顾客离开: {expired.customer_id}")
        if event.get("cooked_dish_id"):
            cook_start = float(event.get("cooked_game_hour") or event.get("arrival_game_hour") or payload.from_game_hour)
            cook_finish = cook_start + _event_cook_seconds(event, bond_modifiers) / SECONDS_PER_GAME_HOUR
            if expired.expired_game_hour > cook_finish + 0.02:
                continue
        if expired.expired_game_hour < payload.from_game_hour - 0.02 or expired.expired_game_hour > payload.to_game_hour + 0.02:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="离开时间不在当前营业段内")
        if float(event.get("arrival_game_hour", 0.0)) > payload.to_game_hour + 0.02:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客尚未到达，不能标记离开")
        event["status"] = "expired"

    for served_item in served_payload:
        event = timeline_by_id.get(served_item.customer_id)
        if event is None:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="包含未知顾客")
        if event.get("status", "pending") != "pending":
            if event.get("status") == "served" and event.get("served_dish_id") == served_item.dish_id:
                continue
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客已经处理过")
        arrival = float(event.get("arrival_game_hour", 0.0))
        if arrival > served_item.served_game_hour + 0.02:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客尚未到达，不能服务")
        if served_item.served_game_hour < payload.from_game_hour - 0.02 or served_item.served_game_hour > payload.to_game_hour + 0.02:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="服务时间不在当前营业段内")
        service_worker_id = _validate_chunk_worker(
            roster,
            _chunk_worker_id(served_item.worker_id),
            "waiter",
            "送餐",
        )
        clear_worker_id = _validate_chunk_worker(
            roster,
            _chunk_worker_id(served_item.clear_worker_id),
            "waiter",
            "清理",
        )
        event_out = BusinessCustomerEvent.model_validate(event)
        wants = event_out.wants
        wanted = next((item for item in wants if item.dish_id == served_item.dish_id), None)
        if wanted is None:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="出餐不在顾客想吃列表中")
        cooked_dish_id = event.get("cooked_dish_id")
        if cooked_dish_id:
            if cooked_dish_id != served_item.dish_id:
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="上报服务菜品与已制作菜品不一致")
        else:
            patience_deadline = arrival + (
                float(event.get("patience_seconds", 24.0))
                + BASE_COOK_SECONDS
                + BASE_SERVE_SECONDS
                + BASE_EATING_SECONDS
                + BASE_CLEAR_SECONDS
                + 6.0
            ) / SECONDS_PER_GAME_HOUR
            if (
                not bool(bond_modifiers.get("prevent_patience_expire", False))
                and served_item.served_game_hour > patience_deadline + 0.02
            ):
                raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客等待过久，不能再服务")
            cook_effects = _apply_cook_recipe_with_bond_effects(
                session_id=row.id,
                customer_id=served_item.customer_id,
                dish_id=served_item.dish_id,
                ingredients=ingredients,
                spent=spent,
                bond_modifiers=bond_modifiers,
                bond_effect_audit=bond_effect_audit,
                insufficient_detail="本段食材不足，无法完成上报服务",
            )
            implicit_cook_start = _implicit_cook_start_hour(
                served_item.served_game_hour,
                bond_modifiers,
                roster=roster,
                service_worker_id=service_worker_id,
                clear_worker_id=clear_worker_id,
                instant_cook_applied=bool(cook_effects.get("instant_cook_applied", False)),
            )
            event["cooked_dish_id"] = served_item.dish_id
            event["cooked_chunk_index"] = payload.chunk_index
            event["cooked_game_hour"] = max(arrival, implicit_cook_start)
            event["instant_cook_applied"] = bool(cook_effects.get("instant_cook_applied", False))
            event["ingredient_refund_applied"] = bool(cook_effects.get("ingredient_refund_applied", False))
            _add_stamina_usage(stamina_usage, "cook_counts", None)
            cooked += 1

        species = pokemon_catalog.get_species(event.get("species_id"))
        if species is None:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="顾客 species 无效")
        same_chain = any(species.id in chain for chain in active_chain_ids)
        chain_multiplier = rules.scoring.same_chain_bonus_multiplier if same_chain else 1.0
        berry_multiplier = float(bond_modifiers.get("berry_multiplier", 1.0))
        cook_start_hour = _cook_start_hour_for_score(
            event=event,
            served_game_hour=served_item.served_game_hour,
            bond_modifiers=bond_modifiers,
        )
        score_reference_hour = cook_start_hour + _event_cook_seconds(event, bond_modifiers) / SECONDS_PER_GAME_HOUR
        remaining_ratio = customer_difficulty.remaining_ratio_at(
            arrival_game_hour=arrival,
            reference_game_hour=score_reference_hour,
            patience_seconds=float(event.get("patience_seconds", 24.0)),
            seconds_per_game_hour=SECONDS_PER_GAME_HOUR,
            rating_patience_seconds=_event_rating_patience_seconds(event, bond_modifiers),
            patience_freeze_seconds=_event_patience_freeze_seconds(event, bond_modifiers),
        )
        green_threshold = _event_rating_threshold(
            event,
            "rating_green_threshold",
            customer_difficulty.DEFAULT_GREEN_THRESHOLD,
        )
        yellow_threshold = _event_rating_threshold(
            event,
            "rating_yellow_threshold",
            customer_difficulty.DEFAULT_YELLOW_THRESHOLD,
        )
        natural_speed_score = customer_difficulty.speed_score_from_ratio(
            remaining_ratio,
            green_threshold=green_threshold,
            yellow_threshold=yellow_threshold,
        )
        articuno_best_rating_applied = bool(bond_modifiers.get("articuno_best_rating", False))
        authoritative_speed_score = 5 if articuno_best_rating_applied else natural_speed_score
        base_score = int(authoritative_speed_score) + int(wanted.preference_score)
        natural_base_score = int(natural_speed_score) + int(wanted.preference_score)
        recruit_gain = pokemon_progress._scaled_score(
            base_score,
            rules.scoring.recruit_affection_gain_multiplier * chain_multiplier,
        )
        natural_recruit_gain = pokemon_progress._scaled_score(
            natural_base_score,
            rules.scoring.recruit_affection_gain_multiplier * chain_multiplier,
        )
        evolution_gain = pokemon_progress._scaled_score(
            base_score,
            rules.scoring.evolution_affection_gain_multiplier * chain_multiplier,
            minimum=0,
        )
        natural_evolution_gain = pokemon_progress._scaled_score(
            natural_base_score,
            rules.scoring.evolution_affection_gain_multiplier * chain_multiplier,
            minimum=0,
        )
        articuno_recruit_affection_bonus = max(0, recruit_gain - natural_recruit_gain)
        articuno_evolution_affection_bonus = max(0, evolution_gain - natural_evolution_gain)
        berry = pokemon_progress.STAGE_BERRY.get(species.stage, "橙橙果")
        economy_snapshot = dict(snapshot.get("dish_economy") or {})
        dish_value_multiplier = dish_economy.dish_value_multiplier(served_item.dish_id)
        daily_special_bonus_multiplier = dish_economy.daily_special_bonus_multiplier(
            served_item.dish_id,
            daily_special_ids,
        )
        dish_sales = dict(market_state.get("dish_sales") or {})
        previous_dish_sales = int(dish_sales.get(served_item.dish_id, 0))
        new_dish_today = previous_dish_sales <= 0
        unique_dish_count = len(dish_sales) + (1 if new_dish_today else 0)
        diversity_bonus_multiplier = dish_economy.diversity_bonus_multiplier(
            unique_dish_count,
            is_new_dish=new_dish_today,
        )
        dragon_evening_multiplier = 1.0
        dragon_evening_bonus_applied = False
        if served_item.served_game_hour >= 18.0:
            dragon_evening_multiplier = max(
                1.0,
                float(bond_modifiers.get("evening_berry_multiplier", 1.0) or 1.0),
            )
            dragon_evening_bonus_applied = dragon_evening_multiplier > 1.0001
        moltres_berry_multiplier = max(
            1.0,
            float(bond_modifiers.get("moltres_berry_multiplier", 1.0) or 1.0),
        )
        recipe_cost_coins = 0
        quality_factor = 1.0
        base_profit_coins = 0
        profit_bonus_rate = 0.0
        target_gross_coins = 0
        paid_coin_value = 0
        estimated_profit_coins = 0
        if dish_economy.is_cost_profit_economy(economy_snapshot):
            berry_breakdown = dish_economy.cost_profit_breakdown(
                dish_id=served_item.dish_id,
                berry=berry,
                customer_stage=int(species.stage),
                natural_base_score=natural_base_score,
                effective_base_score=base_score,
                chain_multiplier=chain_multiplier,
                berry_multiplier=berry_multiplier,
                daily_special_multiplier=daily_special_bonus_multiplier,
                diversity_multiplier=diversity_bonus_multiplier,
                dragon_multiplier=dragon_evening_multiplier,
                moltres_multiplier=moltres_berry_multiplier,
                economy_snapshot=economy_snapshot,
            )
            final_berry_multiplier = float(berry_breakdown["final_profit_multiplier"])
            berry_qty_pre_tip = int(berry_breakdown["berry_qty"])
            articuno_bonus_berries = int(berry_breakdown["articuno_bonus_berries"])
            dragon_evening_bonus_berries = int(berry_breakdown["dragon_bonus_berries"])
            moltres_bonus_berries = int(berry_breakdown["moltres_bonus_berries"])
            recipe_cost_coins = int(berry_breakdown["recipe_cost_coins"])
            quality_factor = float(berry_breakdown["quality_factor"])
            base_profit_coins = int(berry_breakdown["base_profit_coins"])
            profit_bonus_rate = float(berry_breakdown["profit_bonus_rate"])
            target_gross_coins = int(berry_breakdown["target_gross_coins"])
            paid_coin_value = int(berry_breakdown["paid_coin_value"])
            estimated_profit_coins = int(berry_breakdown["estimated_profit_coins"])
            dish_value_multiplier = 1.0
        else:
            final_berry_multiplier = (
                chain_multiplier
                * berry_multiplier
                * dish_value_multiplier
                * daily_special_bonus_multiplier
                * diversity_bonus_multiplier
            )
            base_berry_multiplier = rules.scoring.berry_quantity_multiplier * final_berry_multiplier
            berry_breakdown = _legendary_berry_breakdown(
                natural_base_score=natural_base_score,
                effective_base_score=base_score,
                base_multiplier=base_berry_multiplier,
                dragon_multiplier=dragon_evening_multiplier,
                moltres_multiplier=moltres_berry_multiplier,
            )
            final_berry_multiplier *= dragon_evening_multiplier * moltres_berry_multiplier
            berry_qty_pre_tip = berry_breakdown["final"]
            articuno_bonus_berries = berry_breakdown["articuno_bonus"]
            dragon_evening_bonus_berries = berry_breakdown["dragon_bonus"]
            moltres_bonus_berries = berry_breakdown["moltres_bonus"]
        fairy_tip_berries = max(0, int(bond_modifiers.get("flat_berry_tip", 0) or 0))
        berry_qty = berry_qty_pre_tip + fairy_tip_berries
        if dish_economy.is_cost_profit_economy(economy_snapshot):
            berry_price = max(1, int(dict(economy_snapshot.get("berry_sell_prices") or economy.BERRY_SELL_PRICE).get(berry, 1)))
            paid_coin_value += fairy_tip_berries * berry_price
            estimated_profit_coins = paid_coin_value - recipe_cost_coins
        berries[berry] = int(berries.get(berry, 0)) + berry_qty
        earned[berry] = int(earned.get(berry, 0)) + berry_qty
        if fairy_tip_berries > 0:
            bond_effect_audit.setdefault("fairy", {}).setdefault("tip_customers", []).append(
                {
                    "customer_id": served_item.customer_id,
                    "berry": berry,
                    "tip": fairy_tip_berries,
                }
            )
        if dragon_evening_bonus_applied:
            bond_effect_audit.setdefault("dragon", {}).setdefault("bonus_customers", []).append(
                {
                    "customer_id": served_item.customer_id,
                    "served_game_hour": round(float(served_item.served_game_hour), 4),
                    "multiplier": _round_multiplier(dragon_evening_multiplier),
                    "bonus_berries": dragon_evening_bonus_berries,
                }
            )
        if moltres_bonus_berries > 0:
            bond_effect_audit.setdefault("moltres", {}).setdefault("bonus_customers", []).append(
                {
                    "customer_id": served_item.customer_id,
                    "multiplier": _round_multiplier(moltres_berry_multiplier),
                    "bonus_berries": moltres_bonus_berries,
                }
            )
        if articuno_best_rating_applied:
            bond_effect_audit.setdefault("articuno", {}).setdefault("best_rating_customers", []).append(
                {
                    "customer_id": served_item.customer_id,
                    "natural_speed_score": int(natural_speed_score),
                    "authoritative_speed_score": int(authoritative_speed_score),
                    "bonus_berries": articuno_bonus_berries,
                    "recruit_affection_bonus": articuno_recruit_affection_bonus,
                    "evolution_affection_bonus": articuno_evolution_affection_bonus,
                }
            )
        affection = pokemon_progress._add_recruit_affection(db, player.id, species.id, recruit_gain)
        customer_updated_rows = pokemon_progress._add_owned_pokemon_affection(
            db,
            player.id,
            species.id,
            evolution_gain,
            rules.scoring,
        )
        for updated in customer_updated_rows:
            updated_rows[updated.id] = updated
        recruitable_visit_id, recruitable_visit_created = _maybe_create_recruitable_visit(
            db,
            player.id,
            species.id,
            affection.current_affection,
            rng,
            is_shiny=bool(event.get("is_shiny", False)),
            wants=event.get("wants") or [],
            served_dish_id=served_item.dish_id,
        )
        recruit_cap = int(species.base_stat_total)
        can_recruit = bool(recruitable_visit_id)
        customer_settlements.append(
            BusinessCustomerSettlementResult(
                customer_id=served_item.customer_id,
                species_id=species.id,
                species_name=species.name_cn,
                is_shiny=bool(event.get("is_shiny", False)),
                dish_id=served_item.dish_id,
                berry=berry,
                berry_qty=berry_qty,
                speed_score=int(authoritative_speed_score),
                remaining_patience_ratio=round(remaining_ratio, 4),
                rating_patience_seconds=round(_event_rating_patience_seconds(event, bond_modifiers), 2),
                patience_freeze_seconds=round(_event_patience_freeze_seconds(event, bond_modifiers), 2),
                rating_green_threshold=green_threshold,
                rating_yellow_threshold=yellow_threshold,
                preference_score=int(wanted.preference_score),
                base_score=base_score,
                same_chain_bonus_applied=same_chain,
                same_chain_bonus_multiplier=_round_multiplier(chain_multiplier),
                berry_multiplier=_round_multiplier(berry_multiplier),
                dish_value_multiplier=_round_multiplier(dish_value_multiplier),
                daily_special_bonus_multiplier=_round_multiplier(daily_special_bonus_multiplier),
                diversity_bonus_multiplier=_round_multiplier(diversity_bonus_multiplier),
                final_berry_multiplier=_round_multiplier(final_berry_multiplier),
                daily_special_hit=served_item.dish_id in daily_special_ids,
                new_dish_today=new_dish_today,
                instant_cook_applied=bool(event.get("instant_cook_applied", False)),
                ingredient_refund_applied=bool(event.get("ingredient_refund_applied", False)),
                cook_source=str(event.get("cook_source") or "staff"),
                auto_slot_index=event.get("auto_slot_index"),
                articuno_best_rating_applied=articuno_best_rating_applied,
                articuno_bonus_berries=articuno_bonus_berries,
                articuno_recruit_affection_bonus=articuno_recruit_affection_bonus,
                articuno_evolution_affection_bonus=articuno_evolution_affection_bonus,
                zapdos_cook_multiplier=_round_multiplier(
                    float(event.get("zapdos_cook_multiplier", bond_modifiers.get("zapdos_cook_time_multiplier", 1.0)) or 1.0)
                ),
                moltres_berry_multiplier=_round_multiplier(moltres_berry_multiplier),
                moltres_bonus_berries=moltres_bonus_berries,
                mewtwo_cook_boost_applied=bool(event.get("mewtwo_cook_boost_applied", False)),
                mewtwo_serve_boost_applied=bool(
                    mewtwo_task_effects.get(f"serve:{served_item.customer_id}", False)
                ),
                mewtwo_clear_boost_applied=bool(
                    mewtwo_task_effects.get(f"clear:{served_item.customer_id}", False)
                ),
                fairy_tip_berries=fairy_tip_berries,
                dragon_evening_multiplier=_round_multiplier(dragon_evening_multiplier),
                dragon_evening_bonus_applied=dragon_evening_bonus_applied,
                dragon_evening_bonus_berries=dragon_evening_bonus_berries,
                recipe_cost_coins=recipe_cost_coins,
                quality_factor=round(quality_factor, 4),
                base_profit_coins=base_profit_coins,
                profit_bonus_rate=round(profit_bonus_rate, 4),
                target_gross_coins=target_gross_coins,
                paid_coin_value=paid_coin_value,
                estimated_profit_coins=estimated_profit_coins,
                recruit_affection_gain=recruit_gain,
                recruit_affection_current=int(affection.current_affection),
                recruit_affection_cap=recruit_cap,
                can_recruit=can_recruit,
                recruitable_visit_id=recruitable_visit_id,
                recruitable_visit_created=recruitable_visit_created,
                evolution_affection_gain=evolution_gain,
                evolution_updated_pokemon_ids=[int(item.id) for item in customer_updated_rows],
            )
        )
        event["status"] = "served"
        event["served_dish_id"] = served_item.dish_id
        event["served_chunk_index"] = payload.chunk_index
        if service_worker_id is not None:
            event["served_worker_id"] = service_worker_id
            event["serve_worker_efficiency"] = task_worker_efficiencies.get(
                f"serve:{served_item.customer_id}", 1.0
            )
        if clear_worker_id is not None:
            event["clear_worker_id"] = clear_worker_id
            event["clear_worker_efficiency"] = task_worker_efficiencies.get(
                f"clear:{served_item.customer_id}", 1.0
            )
        event["delivery_started_game_hour"] = served_item.delivery_started_game_hour
        event["clear_started_game_hour"] = served_item.clear_started_game_hour
        event["mewtwo_serve_boost_applied"] = bool(
            mewtwo_task_effects.get(f"serve:{served_item.customer_id}", False)
        )
        event["mewtwo_clear_boost_applied"] = bool(
            mewtwo_task_effects.get(f"clear:{served_item.customer_id}", False)
        )
        event["speed_score"] = int(authoritative_speed_score)
        _add_stamina_usage(stamina_usage, "delivery_counts", service_worker_id)
        _add_stamina_usage(stamina_usage, "clear_counts", clear_worker_id)
        _record_market_sale(
            row,
            market_state,
            dish_id=served_item.dish_id,
            berry_qty=berry_qty,
            daily_special_hit=served_item.dish_id in daily_special_ids,
            new_dish_today=new_dish_today,
            diversity_bonus_multiplier=diversity_bonus_multiplier,
            profit_coin_value=max(0, estimated_profit_coins),
            profit_berry=berry,
        )
        recruit_gain_total += recruit_gain
        evolution_gain_total += evolution_gain
        served += 1

    delivery_bonus, completed_delivery_count, delivery_audit = _apply_due_delivery_orders(
        player,
        row,
        snapshot,
        payload.from_game_hour,
        payload.to_game_hour,
    )
    if delivery_bonus:
        for berry, count in delivery_bonus.items():
            berries[berry] = int(berries.get(berry, 0)) + int(count)
            earned[berry] = int(earned.get(berry, 0)) + int(count)
    if delivery_audit:
        bond_effect_audit["flying"] = delivery_audit

    player.ingredients = ingredients
    player.berries = berries
    snapshot["customer_timeline"] = timeline
    row.snapshot = snapshot
    summary = BusinessChunkSummary(
        served_customers=served,
        dishes_cooked=cooked,
        berries_earned=earned,
        ingredients_spent=spent,
        recruit_affection_gain=recruit_gain_total,
        evolution_affection_gain=evolution_gain_total,
        game_hours=round(payload.to_game_hour - payload.from_game_hour, 4),
        delivery_orders_completed=completed_delivery_count,
        bond_bonus_berries=delivery_bonus,
        bond_bonus_berries_by_source={"flying": delivery_bonus} if delivery_bonus else {},
        note=f"eligible_arrivals={arrivals}, cooked={len(cooked_payload)}, served={len(served_payload)}, cap={max_services}, cook={cook_capacity}, service={service_capacity}, seat={seat_capacity_window}",
    )
    audit["stamina_usage"] = _stamina_usage_audit(stamina_usage)
    audit["bond_effects"] = bond_effect_audit
    audit = business_simulator.accept_chunk_audit(audit, summary=summary, customer_settlements=customer_settlements)
    return summary, list(updated_rows.values()), customer_settlements, audit


def _empty_bond_effect_audit(bond_modifiers: dict) -> dict:
    return {
        "version": 1,
        "grass": {
            "daily_berry_bonus_rate": _round_multiplier(float(bond_modifiers.get("daily_berry_bonus_rate", 0.0) or 0.0)),
        },
        "flying": {
            "delivery_interval_game_hours": _round_multiplier(float(bond_modifiers.get("delivery_interval_game_hours", 0.0) or 0.0)),
            "completed_orders": [],
        },
        "fairy": {
            "prevent_patience_expire": bool(bond_modifiers.get("prevent_patience_expire", False)),
            "flat_berry_tip": int(bond_modifiers.get("flat_berry_tip", 0) or 0),
            "tip_customers": [],
        },
        "dragon": {
            "evening_berry_multiplier": _round_multiplier(float(bond_modifiers.get("evening_berry_multiplier", 1.0) or 1.0)),
            "bonus_customers": [],
        },
        "electric": {
            "instant_cook_chance": _round_multiplier(_clamped_chance(bond_modifiers.get("instant_cook_chance", 0.0))),
            "instant_cooks": [],
        },
        "poison": {
            "ingredient_refund_chance": _round_multiplier(_clamped_chance(bond_modifiers.get("ingredient_refund_chance", 0.0))),
            "ingredient_refunds": [],
            "ingredients_saved": {},
        },
        "stamina": {
            "stamina_cost_multiplier": _round_multiplier(float(bond_modifiers.get("stamina_cost_multiplier", 1.0) or 1.0)),
            "psychic_stamina_multiplier": _round_multiplier(float(bond_modifiers.get("psychic_stamina_multiplier", 1.0) or 1.0)),
        },
        "psychic": {
            "psychic_serve_seconds": _round_multiplier(float(bond_modifiers.get("psychic_serve_seconds", 0.0) or 0.0)),
            "psychic_clear_seconds": _round_multiplier(float(bond_modifiers.get("psychic_clear_seconds", 0.0) or 0.0)),
        },
        "ground": {
            "seat_capacity_bonus": int(bond_modifiers.get("seat_capacity_bonus", 0) or 0),
        },
        "ghost": {
            "business_end_game_hour": _round_multiplier(
                float(bond_modifiers.get("business_end_game_hour", BUSINESS_END_HOUR) or BUSINESS_END_HOUR)
            ),
        },
        "steel": {
            "auto_kitchen_slots": int(bond_modifiers.get("auto_kitchen_slots", 0) or 0),
            "auto_kitchen_base_cook_seconds": _round_multiplier(
                float(bond_modifiers.get("auto_kitchen_base_cook_seconds", 0.0) or 0.0)
            ),
            "auto_cooks": [],
        },
        "articuno": {
            "best_rating": bool(bond_modifiers.get("articuno_best_rating", False)),
            "best_rating_customers": [],
        },
        "zapdos": {
            "cook_time_multiplier": _round_multiplier(
                float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
            ),
        },
        "moltres": {
            "berry_multiplier": _round_multiplier(
                float(bond_modifiers.get("moltres_berry_multiplier", 1.0) or 1.0)
            ),
            "bonus_customers": [],
        },
        "mewtwo": {
            "stamina_threshold": _round_multiplier(
                float(bond_modifiers.get("mewtwo_stamina_threshold", 0.0) or 0.0)
            ),
            "task_time_multiplier": _round_multiplier(
                float(bond_modifiers.get("mewtwo_task_time_multiplier", 1.0) or 1.0)
            ),
            "task_effects": [],
        },
    }


def _apply_due_delivery_orders(
    player: Player,
    row: PlayerBusinessSession,
    snapshot: dict,
    from_hour: float,
    to_hour: float,
) -> tuple[dict[str, int], int, dict]:
    orders = [
        dict(item)
        for item in snapshot.get("delivery_orders") or []
        if isinstance(item, dict)
    ]
    if not orders:
        return {}, 0, {}
    server_state = dict(row.server_state or {})
    completed_ids = set(str(item) for item in server_state.get("_completed_delivery_order_ids") or [])
    bonus: dict[str, int] = {}
    completed_orders: list[dict] = []
    for order in orders:
        order_id = str(order.get("order_id") or "")
        if not order_id or order_id in completed_ids:
            continue
        try:
            trigger = float(order.get("trigger_game_hour", 0.0) or 0.0)
        except (TypeError, ValueError):
            continue
        if trigger <= from_hour + CHUNK_REPLAY_TIME_TOLERANCE_HOURS:
            continue
        if trigger > to_hour + CHUNK_REPLAY_TIME_TOLERANCE_HOURS:
            continue
        berry = str(order.get("berry") or "橙橙果")
        try:
            qty = max(1, int(order.get("berry_qty", 1) or 1))
        except (TypeError, ValueError):
            qty = 1
        bonus[berry] = int(bonus.get(berry, 0)) + qty
        completed_ids.add(order_id)
        completed_orders.append(
            {
                "order_id": order_id,
                "trigger_game_hour": round(trigger, 4),
                "berry": berry,
                "berry_qty": qty,
            }
        )
    if not completed_orders:
        return {}, 0, {}
    server_state["_completed_delivery_order_ids"] = sorted(completed_ids)
    row.server_state = server_state
    return bonus, len(completed_orders), {
        "delivery_interval_game_hours": _round_multiplier(
            float((snapshot.get("bond_modifiers") or {}).get("delivery_interval_game_hours", 0.0) or 0.0)
        ),
        "completed_orders": completed_orders,
        "bonus_berries": bonus,
    }


def _apply_cook_recipe_with_bond_effects(
    *,
    session_id: str,
    customer_id: str,
    dish_id: str,
    ingredients: dict[str, int],
    spent: dict[str, int],
    bond_modifiers: dict,
    bond_effect_audit: dict,
    insufficient_detail: str,
) -> dict:
    recipe = dish_catalog.RECIPES.get(dish_id)
    if recipe is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="未知菜品")
    if not dish_catalog.can_craft_dish(dish_id, ingredients):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=insufficient_detail)
    effects = _cook_bond_rolls(
        session_id=session_id,
        customer_id=customer_id,
        dish_id=dish_id,
        bond_modifiers=bond_modifiers,
    )
    _record_cook_bond_effects(
        audit=bond_effect_audit,
        customer_id=customer_id,
        dish_id=dish_id,
        recipe=recipe,
        effects=effects,
    )
    if not effects["ingredient_refund_applied"]:
        for ingredient, count in recipe.items():
            ingredients[ingredient] = int(ingredients.get(ingredient, 0)) - count
            spent[ingredient] = int(spent.get(ingredient, 0)) + count
    return effects


def _cook_bond_rolls(*, session_id: str, customer_id: str, dish_id: str, bond_modifiers: dict) -> dict:
    instant_chance = _clamped_chance(bond_modifiers.get("instant_cook_chance", 0.0))
    instant_hit, instant_roll = bond_effects.deterministic_chance_hit(
        session_id=session_id,
        customer_id=customer_id,
        dish_id=dish_id,
        effect_key=bond_effects.ELECTRIC_INSTANT_COOK,
        chance=instant_chance,
    )
    refund_chance = _clamped_chance(bond_modifiers.get("ingredient_refund_chance", 0.0))
    refund_hit, refund_roll = bond_effects.deterministic_chance_hit(
        session_id=session_id,
        customer_id=customer_id,
        dish_id=dish_id,
        effect_key=bond_effects.POISON_INGREDIENT_REFUND,
        chance=refund_chance,
    )
    return {
        "instant_cook_applied": bool(instant_hit),
        "instant_cook_chance": _round_multiplier(instant_chance),
        "instant_cook_roll": round(float(instant_roll), 6),
        "ingredient_refund_applied": bool(refund_hit),
        "ingredient_refund_chance": _round_multiplier(refund_chance),
        "ingredient_refund_roll": round(float(refund_roll), 6),
    }


def _record_cook_bond_effects(
    *,
    audit: dict,
    customer_id: str,
    dish_id: str,
    recipe: dict[str, int],
    effects: dict,
) -> None:
    if effects.get("instant_cook_applied"):
        audit.setdefault("electric", {}).setdefault("instant_cooks", []).append(
            {
                "customer_id": customer_id,
                "dish_id": dish_id,
                "chance": effects.get("instant_cook_chance", 0.0),
                "roll": effects.get("instant_cook_roll", 0.0),
            }
        )
    if effects.get("ingredient_refund_applied"):
        audit.setdefault("poison", {}).setdefault("ingredient_refunds", []).append(
            {
                "customer_id": customer_id,
                "dish_id": dish_id,
                "chance": effects.get("ingredient_refund_chance", 0.0),
                "roll": effects.get("ingredient_refund_roll", 0.0),
            }
        )
        saved = audit.setdefault("poison", {}).setdefault("ingredients_saved", {})
        for ingredient, count in recipe.items():
            saved[ingredient] = int(saved.get(ingredient, 0)) + int(count)


def _record_rejected_chunk_audit(
    db: Session,
    player_id: int,
    payload: BusinessChunkRequest,
    reason: str,
) -> None:
    try:
        player = _lock_player_row(db, player_id)
        row = _session_or_404(db, player_id, payload.session_id, for_update=True)
        snapshot = _snapshot_for_out(row)
        raw_timeline = snapshot.get("customer_timeline")
        timeline = []
        if isinstance(raw_timeline, list):
            timeline = [BusinessCustomerEvent.model_validate(item).model_dump(mode="json") for item in raw_timeline]
        audit = business_simulator.build_chunk_audit(
            snapshot=snapshot,
            timeline=timeline,
            payload=payload,
            equivalent_seconds=_game_equivalent_seconds(payload),
            base_cook_seconds=BASE_COOK_SECONDS,
            base_serve_seconds=BASE_SERVE_SECONDS,
            base_clear_seconds=BASE_CLEAR_SECONDS,
            base_eating_seconds=BASE_EATING_SECONDS,
            tolerance_hours=CHUNK_REPLAY_TIME_TOLERANCE_HOURS,
        )
        try:
            audit["simulation"] = business_simulator.simulate_chunk(
                snapshot=snapshot,
                timeline=timeline,
                payload=payload,
                ingredients=normalize_ingredient_counts(player.ingredients),
                recipes=dish_catalog.RECIPES,
                base_cook_seconds=BASE_COOK_SECONDS,
                base_serve_seconds=BASE_SERVE_SECONDS,
                base_clear_seconds=BASE_CLEAR_SECONDS,
                min_eating_seconds=BASE_MIN_EATING_SECONDS,
                seconds_per_game_hour=SECONDS_PER_GAME_HOUR,
                tolerance_hours=CHUNK_REPLAY_TIME_TOLERANCE_HOURS,
            )
        except Exception as exc:
            audit["simulation"] = {
                "status": "rejected",
                "rejection_reason": f"simulation audit failed: {exc}",
            }
        server_state = dict(row.server_state or {})
        server_state["_last_rejected_chunk_audit"] = business_simulator.reject_chunk_audit(audit, reason)
        row.server_state = server_state
        db.commit()
    except Exception:
        db.rollback()


def _validate_chunk_timeline(row: PlayerBusinessSession, payload: BusinessChunkRequest) -> None:
    if payload.previous_server_checksum != row.checksum:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业校验码不匹配")
    if payload.chunk_index != row.last_confirmed_chunk + 1:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业段序号不连续")
    if abs(payload.from_game_hour - row.last_confirmed_game_hour) > 0.02:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业时间不连续")
    terminal_settlement_chunk = (
        abs(payload.to_game_hour - payload.from_game_hour) <= 0.0001
        and payload.to_game_hour >= 24.0 - 0.0001
        and _business_end_hour(row.snapshot) >= 24.0 - 0.0001
        and _chunk_payload_has_results(payload)
    )
    if payload.to_game_hour < payload.from_game_hour or (
        payload.to_game_hour <= payload.from_game_hour and not terminal_settlement_chunk
    ):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业时间不能倒退")
    if payload.to_game_hour > 24.0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业时间超出一天")
    if any(segment.speed > row.max_speed for segment in payload.speed_segments):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="倍速超过服务端允许上限")
    real_sum = sum(float(segment.real_seconds) for segment in payload.speed_segments)
    if abs(real_sum - float(payload.real_elapsed_seconds)) > 1.0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="倍速分段与现实耗时不一致")
    equivalent_seconds = _game_equivalent_seconds(payload)
    expected_hours = equivalent_seconds / SECONDS_PER_GAME_HOUR
    actual_hours = payload.to_game_hour - payload.from_game_hour
    if abs(expected_hours - actual_hours) > 0.08:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="倍速分段与游戏时间推进不一致")


def _chunk_payload_has_results(payload: BusinessChunkRequest) -> bool:
    return bool(payload.cooked_dishes or payload.served_customers or payload.expired_customers)


def _game_equivalent_seconds(payload: BusinessChunkRequest) -> float:
    return sum(float(segment.real_seconds) * int(segment.speed) for segment in payload.speed_segments)


def _clamped_chance(value: object, maximum: float = 1.0) -> float:
    try:
        raw = float(value)
    except (TypeError, ValueError):
        raw = 0.0
    return max(0.0, min(float(maximum), raw))


def _effective_cook_seconds(bond_modifiers: dict) -> float:
    cook_seconds = max(
        0.05,
        BASE_COOK_SECONDS
        * float(bond_modifiers.get("cook_time_multiplier", 1.0))
        * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0),
    )
    instant = _clamped_chance(bond_modifiers.get("instant_cook_chance", 0.0), 0.5)
    return cook_seconds / (1.0 + instant)


def _event_cook_seconds(event: dict, bond_modifiers: dict) -> float:
    if bool(event.get("instant_cook_applied", False)):
        return 0.0
    base_seconds = BASE_COOK_SECONDS
    if str(event.get("cook_source") or "staff") == "auto":
        base_seconds = max(
            0.05,
            float(bond_modifiers.get("auto_kitchen_base_cook_seconds", BASE_COOK_SECONDS) or BASE_COOK_SECONDS),
        )
    multiplier = (
        float(bond_modifiers.get("cook_time_multiplier", 1.0) or 1.0)
        * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
    )
    if bool(event.get("mewtwo_cook_boost_applied", False)) and str(event.get("cook_source") or "staff") == "staff":
        multiplier *= float(bond_modifiers.get("mewtwo_task_time_multiplier", 1.0) or 1.0)
    efficiency = 1.0
    if str(event.get("cook_source") or "staff") == "staff":
        try:
            efficiency = max(0.1, float(event.get("cook_worker_efficiency", 1.0) or 1.0))
        except (TypeError, ValueError):
            efficiency = 1.0
    return max(0.05, base_seconds * multiplier / efficiency)


def _effective_serve_seconds(bond_modifiers: dict) -> float:
    return max(0.5, BASE_SERVE_SECONDS * float(bond_modifiers.get("serve_time_multiplier", 1.0)))


def _legendary_berry_breakdown(
    *,
    natural_base_score: int,
    effective_base_score: int,
    base_multiplier: float,
    dragon_multiplier: float,
    moltres_multiplier: float,
) -> dict[str, int]:
    natural = max(1, math.ceil(int(natural_base_score) * max(0.0, float(base_multiplier))))
    after_articuno = max(1, math.ceil(int(effective_base_score) * max(0.0, float(base_multiplier))))
    after_dragon = max(
        1,
        math.ceil(
            int(effective_base_score)
            * max(0.0, float(base_multiplier))
            * max(1.0, float(dragon_multiplier))
        ),
    )
    final = max(
        1,
        math.ceil(
            int(effective_base_score)
            * max(0.0, float(base_multiplier))
            * max(1.0, float(dragon_multiplier))
            * max(1.0, float(moltres_multiplier))
        ),
    )
    return {
        "natural": natural,
        "after_articuno": after_articuno,
        "after_dragon": after_dragon,
        "final": final,
        "articuno_bonus": max(0, after_articuno - natural),
        "dragon_bonus": max(0, after_dragon - after_articuno),
        "moltres_bonus": max(0, final - after_dragon),
    }


def _action_seconds_for_worker(
    *,
    base_seconds: float,
    multiplier_key: str,
    psychic_seconds_key: str,
    bond_modifiers: dict,
    roster: list[dict] | None,
    worker_id: int | None,
    mewtwo_boost_applied: bool = False,
) -> float:
    base = float(base_seconds)
    if _roster_worker_has_type(roster or [], worker_id, "超能力"):
        try:
            psychic_seconds = float(bond_modifiers.get(psychic_seconds_key, 0.0) or 0.0)
        except (TypeError, ValueError):
            psychic_seconds = 0.0
        if psychic_seconds > 0:
            base = min(base, psychic_seconds)
    try:
        multiplier = float(bond_modifiers.get(multiplier_key, 1.0) or 1.0)
    except (TypeError, ValueError):
        multiplier = 1.0
    if mewtwo_boost_applied:
        multiplier *= max(0.0, float(bond_modifiers.get("mewtwo_task_time_multiplier", 1.0) or 1.0))
    item = _roster_item_for_worker(roster or [], worker_id)
    efficiency = _worker_efficiency(item) if item else 1.0
    return max(0.05, base * max(0.0, multiplier) / max(0.1, efficiency))


def _serve_seconds_for_worker(
    bond_modifiers: dict,
    roster: list[dict] | None,
    worker_id: int | None,
    mewtwo_boost_applied: bool = False,
) -> float:
    return _action_seconds_for_worker(
        base_seconds=BASE_SERVE_SECONDS,
        multiplier_key="serve_time_multiplier",
        psychic_seconds_key="psychic_serve_seconds",
        bond_modifiers=bond_modifiers,
        roster=roster,
        worker_id=worker_id,
        mewtwo_boost_applied=mewtwo_boost_applied,
    )


def _clear_seconds_for_worker(
    bond_modifiers: dict,
    roster: list[dict] | None,
    worker_id: int | None,
    mewtwo_boost_applied: bool = False,
) -> float:
    return _action_seconds_for_worker(
        base_seconds=BASE_CLEAR_SECONDS,
        multiplier_key="clear_time_multiplier",
        psychic_seconds_key="psychic_clear_seconds",
        bond_modifiers=bond_modifiers,
        roster=roster,
        worker_id=worker_id,
        mewtwo_boost_applied=mewtwo_boost_applied,
    )


def _implicit_cook_start_hour(
    served_game_hour: float,
    bond_modifiers: dict,
    *,
    roster: list[dict] | None = None,
    service_worker_id: int | None = None,
    clear_worker_id: int | None = None,
    instant_cook_applied: bool = False,
) -> float:
    total_seconds = (
        (
            0.0
            if instant_cook_applied
            else max(
                0.05,
                BASE_COOK_SECONDS
                * float(bond_modifiers.get("cook_time_multiplier", 1.0) or 1.0)
                * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0),
            )
        )
        + _serve_seconds_for_worker(bond_modifiers, roster, service_worker_id)
        + BASE_MIN_EATING_SECONDS
        + _clear_seconds_for_worker(bond_modifiers, roster, clear_worker_id)
    )
    return float(served_game_hour) - total_seconds / SECONDS_PER_GAME_HOUR


def _cook_start_hour_for_score(*, event: dict, served_game_hour: float, bond_modifiers: dict) -> float:
    value = event.get("cooked_game_hour")
    if value is not None:
        try:
            return float(value)
        except (TypeError, ValueError):
            pass
    return _implicit_cook_start_hour(served_game_hour, bond_modifiers)


def _event_rating_threshold(event: dict, key: str, default: float) -> float:
    try:
        value = float(event.get(key, default))
    except (TypeError, ValueError):
        return default
    if value <= 0.0 or value > 1.0:
        return default
    return value


def _event_patience_freeze_seconds(event: dict, bond_modifiers: dict) -> float:
    raw = event.get("patience_freeze_seconds")
    if raw is None:
        raw = bond_modifiers.get("patience_freeze_seconds", 0.0)
    try:
        value = float(raw)
    except (TypeError, ValueError):
        return 0.0
    return max(0.0, value)


def _event_rating_patience_seconds(event: dict, bond_modifiers: dict) -> float:
    raw = event.get("rating_patience_seconds")
    if raw is not None:
        try:
            value = float(raw)
        except (TypeError, ValueError):
            value = 0.0
        if value > 0.0:
            return value
    try:
        total_patience = float(event.get("patience_seconds", 24.0))
    except (TypeError, ValueError):
        total_patience = 24.0
    return max(0.01, total_patience - _event_patience_freeze_seconds(event, bond_modifiers))


def _expected_arrivals(from_hour: float, to_hour: float, progress: dict, bond_modifiers: dict, rng: random.Random) -> int:
    multiplier = float(progress.get("customer_interval_multiplier", 1.0))
    multiplier *= float(bond_modifiers.get("customer_interval_multiplier", 1.0))
    multiplier = max(0.2, multiplier)
    raw = 0.0
    cursor = from_hour
    while cursor < to_hour - 0.0001:
        end, avg_interval = _arrival_window(cursor)
        segment_end = min(to_hour, end)
        game_hours = max(0.0, segment_end - cursor)
        raw += (game_hours * SECONDS_PER_GAME_HOUR) / max(0.5, avg_interval * multiplier)
        cursor = segment_end
    count = int(raw)
    if rng.random() < raw - count:
        count += 1
    return max(0, count)


def _arrival_window(hour: float) -> tuple[float, float]:
    if 8.0 <= hour < 10.0:
        return 10.0, (5.5 + 8.0) / 2.0
    if 10.0 <= hour < 11.5:
        return 11.5, (7.0 + 10.0) / 2.0
    if 11.5 <= hour < 13.5:
        return 13.5, (2.8 + 4.4) / 2.0
    if 13.5 <= hour < 17.0:
        return 17.0, (8.0 + 12.0) / 2.0
    if 17.0 <= hour < 19.5:
        return 19.5, (3.0 + 5.0) / 2.0
    if 19.5 <= hour < 20.0:
        return 20.0, (5.0 + 8.0) / 2.0
    if 20.0 <= hour < 24.0:
        return 24.0, (5.5 + 8.0) / 2.0
    return min(24.0, max(hour + 0.25, BUSINESS_END_HOUR)), 9999.0


def _arrival_interval_window(hour: float, business_end_hour: float = BUSINESS_END_HOUR) -> tuple[float, float, float]:
    if 8.0 <= hour < 10.0:
        return 10.0, 5.5, 8.0
    if 10.0 <= hour < 11.5:
        return 11.5, 7.0, 10.0
    if 11.5 <= hour < 13.5:
        return 13.5, 2.8, 4.4
    if 13.5 <= hour < 17.0:
        return 17.0, 8.0, 12.0
    if 17.0 <= hour < 19.5:
        return 19.5, 3.0, 5.0
    if 19.5 <= hour < 20.0:
        return min(20.0, business_end_hour), 5.0, 8.0
    if 20.0 <= hour < business_end_hour:
        return business_end_hour, 5.5, 8.0
    return min(24.0, max(hour + 0.25, BUSINESS_END_HOUR)), 9999.0, 9999.0


def _generate_delivery_orders(seed: int, snapshot: BusinessSnapshot) -> list[BusinessDeliveryOrderOut]:
    modifiers = snapshot.bond_modifiers.model_dump(mode="json")
    try:
        interval = float(modifiers.get("delivery_interval_game_hours", 0.0) or 0.0)
    except (TypeError, ValueError):
        interval = 0.0
    if interval <= 0:
        return []
    level = _active_bond_level(snapshot.active_bonds, "飞行")
    rng = random.Random(f"{seed}:delivery_orders")
    cursor = max(8.0, float(snapshot.start_game_hour)) + interval
    orders: list[BusinessDeliveryOrderOut] = []
    index = 0
    business_end_hour = _business_end_hour(snapshot)
    while cursor < business_end_hour - 0.0001:
        index += 1
        berry, qty = _delivery_order_reward(snapshot.restaurant_progress.model_dump(mode="json"), level, rng)
        orders.append(
            BusinessDeliveryOrderOut(
                order_id=f"d{index:04d}",
                trigger_game_hour=round(cursor, 4),
                berry=berry,
                berry_qty=qty,
                source_bond="飞行",
            )
        )
        cursor += interval
    return orders


def _active_bond_level(active_bonds: list | None, type_name: str) -> int:
    for item in active_bonds or []:
        if isinstance(item, dict):
            if item.get("type") == type_name:
                return max(0, int(item.get("level", 0) or 0))
            continue
        if getattr(item, "type", None) == type_name:
            return max(0, int(getattr(item, "level", 0) or 0))
    return 0


def _business_end_hour(snapshot: BusinessSnapshot | dict | None) -> float:
    if isinstance(snapshot, BusinessSnapshot):
        raw = snapshot.bond_modifiers.business_end_game_hour
    else:
        data = dict(snapshot or {})
        raw = dict(data.get("bond_modifiers") or {}).get("business_end_game_hour", BUSINESS_END_HOUR)
    try:
        return max(BUSINESS_END_HOUR, min(24.0, float(raw or BUSINESS_END_HOUR)))
    except (TypeError, ValueError):
        return BUSINESS_END_HOUR


def _delivery_order_reward(progress: dict, flying_level: int, rng: random.Random) -> tuple[str, int]:
    max_tier = max(1, int(progress.get("max_dish_tier", 1) or 1))
    level = max(1, int(flying_level or 1))
    if level >= 4 and max_tier >= 4:
        return "木子果", 2 + rng.randrange(0, 2)
    if level >= 3 and max_tier >= 3:
        return "苹野果", 2
    if level >= 2 and max_tier >= 2:
        return "苹野果", 1
    return "橙橙果", max(1, level)


def _generate_customer_timeline(seed: int, snapshot: BusinessSnapshot) -> list[BusinessCustomerEvent]:
    rng = random.Random(f"{seed}:customer_timeline")
    progress = snapshot.restaurant_progress.model_dump(mode="json")
    bond_modifiers = snapshot.bond_modifiers.model_dump(mode="json")
    roster = list(snapshot.active_roster or [])
    rules = game_rules.get_game_rules()
    max_tier = min(int(progress.get("max_dish_tier", 1)), int(rules.customers.max_dish_tier))
    allow_secret = bool(progress.get("secret_spice_event_unlocked"))
    ingredients = normalize_ingredient_counts(snapshot.ingredients)
    interval_multiplier = max(
        0.2,
        float(progress.get("customer_interval_multiplier", 1.0))
        * float(bond_modifiers.get("customer_interval_multiplier", 1.0)),
    )
    shiny_denominator = _shiny_denominator_for_snapshot(progress, rules)
    species_picker = _build_species_picker_for_session(progress, bond_modifiers, roster)
    cursor = max(8.0, float(snapshot.start_game_hour))
    business_end_hour = _business_end_hour(snapshot)
    timeline: list[BusinessCustomerEvent] = []
    index = 0
    while cursor < business_end_hour - 0.0001:
        window_end, min_interval, max_interval = _arrival_interval_window(cursor, business_end_hour)
        interval_seconds = rng.uniform(min_interval, max_interval) * interval_multiplier
        cursor += interval_seconds / SECONDS_PER_GAME_HOUR
        if cursor >= window_end:
            continue
        if cursor > business_end_hour:
            break
        species = _pick_species_from_session_picker(species_picker, rng)
        if species is None:
            break
        wants = _pick_wants_for_timeline(
            rng.randint(1, 3),
            max_tier,
            ingredients,
            rng,
            species=species,
            daily_specials=list(snapshot.daily_specials or []),
            allow_secret=allow_secret,
        )
        if not wants:
            break
        difficulty = customer_difficulty.build_customer_difficulty(
            species,
            patience_multiplier=float(bond_modifiers.get("patience_multiplier", 1.0)),
            patience_bonus_seconds=float(bond_modifiers.get("patience_freeze_seconds", 0.0)),
        )
        index += 1
        timeline.append(
            BusinessCustomerEvent(
                customer_id=f"c{index:04d}",
                arrival_game_hour=round(cursor, 4),
                patience_seconds=difficulty.patience_seconds,
                rating_patience_seconds=difficulty.rating_patience_seconds,
                patience_freeze_seconds=difficulty.patience_freeze_seconds,
                rating_green_threshold=difficulty.rating_green_threshold,
                rating_yellow_threshold=difficulty.rating_yellow_threshold,
                species_id=species.id,
                species=species,
                is_shiny=(rng.randrange(shiny_denominator) == 0),
                wants=wants,
            )
        )
    return timeline


def _pick_wants_for_timeline(
    count: int,
    max_tier: int,
    ingredients: dict,
    rng: random.Random,
    *,
    species=None,
    daily_specials: list | None = None,
    allow_secret: bool = False,
) -> list[WantedDishOut]:
    pool: list[tuple[str, str]] = []
    for tier in range(1, max(1, min(5, max_tier)) + 1):
        pool.extend(dish_catalog.orderable_dishes_for_tier(tier, allow_secret=allow_secret))
    if not pool:
        return []
    craftable_pool = [item for item in pool if dish_catalog.can_craft_dish(item[0], ingredients)]
    if not craftable_pool:
        return []
    selected_count = min(max(1, count), len(pool), 3)
    daily_ids = {
        str(dish_id)
        for item in daily_specials or []
        if (dish_id := (item.get("dish_id") if isinstance(item, dict) else getattr(item, "dish_id", None)))
    }
    deduped = dish_economy.select_preferred_dishes(
        pool,
        count=selected_count,
        rng=rng,
        species=species,
        ingredients=ingredients,
        daily_special_ids=daily_ids,
        max_tier=max_tier,
    )
    return [
        WantedDishOut(
            dish_id=dish_id,
            display_name=display_name,
            preference_rank=rank,
            preference_score=pokemon_progress.PREFERENCE_SCORES[
                min(rank, len(pokemon_progress.PREFERENCE_SCORES) - 1)
            ],
        )
        for rank, (dish_id, display_name) in enumerate(deduped)
    ]


def _shiny_denominator_for_snapshot(progress: dict, rules) -> int:
    registered = int(progress.get("registered_species_count", 0))
    return rules.shiny.completed_pokedex_denominator if registered >= pokemon_progress.TOTAL_SPECIES else rules.shiny.base_denominator


def _pick_craftable_dish(ingredients: dict, max_tier: int, rng: random.Random, *, allow_secret: bool = False) -> str | None:
    candidates: list[str] = []
    for tier in range(max_tier, 0, -1):
        for dish_id, _ in dish_catalog.orderable_dishes_for_tier(tier, allow_secret=allow_secret):
            if dish_catalog.can_craft_dish(dish_id, ingredients):
                candidates.append(dish_id)
        if candidates:
            break
    if not candidates:
        return None
    return rng.choice(candidates)


def _daily_special_ids(snapshot: dict) -> set[str]:
    specials = snapshot.get("daily_specials") or []
    if not isinstance(specials, list):
        return set()
    return {str(item.get("dish_id")) for item in specials if isinstance(item, dict) and item.get("dish_id")}


def _market_state(row: PlayerBusinessSession) -> dict:
    state = dict(row.server_state or {})
    market = dict(state.get("market") or {})
    market.setdefault("dish_sales", {})
    market.setdefault("unique_dish_count", 0)
    market.setdefault("daily_special_hits", 0)
    market.setdefault("new_dish_bonus_hits", 0)
    market.setdefault("diversity_bonus_hits", 0)
    market.setdefault("diversity_bonus_multiplier", 1.0)
    market.setdefault("customer_profit_coin_value", 0)
    market.setdefault("customer_profit_coins_by_berry", {})
    state["market"] = market
    row.server_state = state
    return market


def _record_market_sale(
    row: PlayerBusinessSession,
    market: dict,
    *,
    dish_id: str,
    berry_qty: int,
    daily_special_hit: bool,
    new_dish_today: bool,
    diversity_bonus_multiplier: float,
    profit_coin_value: int = 0,
    profit_berry: str = "",
) -> None:
    dish_sales = dict(market.get("dish_sales") or {})
    dish_sales[dish_id] = int(dish_sales.get(dish_id, 0)) + 1
    market["dish_sales"] = dish_sales
    market["unique_dish_count"] = len(dish_sales)
    market["berries_from_market_adjusted_orders"] = int(market.get("berries_from_market_adjusted_orders", 0)) + int(berry_qty)
    if daily_special_hit:
        market["daily_special_hits"] = int(market.get("daily_special_hits", 0)) + 1
    if new_dish_today:
        market["new_dish_bonus_hits"] = int(market.get("new_dish_bonus_hits", 0)) + 1
    if diversity_bonus_multiplier > 1.0001:
        market["diversity_bonus_hits"] = int(market.get("diversity_bonus_hits", 0)) + 1
    market["diversity_bonus_multiplier"] = max(
        float(market.get("diversity_bonus_multiplier", 1.0)),
        float(diversity_bonus_multiplier),
    )
    if profit_coin_value > 0:
        market["customer_profit_coin_value"] = int(market.get("customer_profit_coin_value", 0)) + int(profit_coin_value)
        by_berry = dict(market.get("customer_profit_coins_by_berry") or {})
        if profit_berry:
            by_berry[profit_berry] = int(by_berry.get(profit_berry, 0)) + int(profit_coin_value)
        market["customer_profit_coins_by_berry"] = by_berry
    state = dict(row.server_state or {})
    state["market"] = market
    row.server_state = state


def _build_species_picker_for_session(
    progress: dict,
    bond_modifiers: dict,
    roster: list[dict],
) -> tuple[tuple[dict, ...], list[float]]:
    ids = progress.get("unlocked_species_ids") or []
    if not ids:
        ids = restaurant_progress.unlocked_customer_species_ids_for_rule(
            restaurant_progress.restaurant_level_rule(3, game_rules.get_game_rules().restaurant.levels),
            game_rules.get_game_rules().customers.initial_species_ids,
        )
    pool = [pokemon_catalog.SPECIES_BY_ID[item] for item in ids if item in pokemon_catalog.SPECIES_BY_ID]
    customer_rules = game_rules.get_game_rules().customers
    active_items = tuple(
        pokemon_catalog.SPECIES_BY_ID[item["species_id"]]
        for item in roster
        if item.get("species_id") in pokemon_catalog.SPECIES_BY_ID
    )
    return pokemon_progress.build_spawn_picker(
        pool,
        customer_rules,
        active_items,
        bond_modifiers,
        minimum_weight=0.01,
    )


def _pick_species_from_session_picker(
    species_picker: tuple[tuple[dict, ...], list[float]],
    rng: random.Random,
):
    pool, weights = species_picker
    if not pool:
        return pokemon_catalog.get_species("0010")
    selected = rng.choices(pool, weights=weights, k=1)[0]
    return pokemon_catalog.get_species(selected["id"])


def _pick_species_for_session(
    progress: dict,
    bond_modifiers: dict,
    roster: list[dict],
    rng: random.Random,
):
    return _pick_species_from_session_picker(
        _build_species_picker_for_session(progress, bond_modifiers, roster),
        rng,
    )


def _timeline_for_mutation(row: PlayerBusinessSession) -> list[dict]:
    snapshot = _snapshot_for_out(row)
    timeline = snapshot.get("customer_timeline")
    if not isinstance(timeline, list):
        timeline = []
    normalized = [BusinessCustomerEvent.model_validate(item).model_dump(mode="json") for item in timeline]
    snapshot["customer_timeline"] = normalized
    row.snapshot = snapshot
    return [dict(item) for item in normalized]


def _maybe_create_recruitable_visit(
    db: Session,
    player_id: int,
    species_id: str,
    current_affection: int,
    rng: random.Random,
    *,
    is_shiny: bool = False,
    wants: list[dict] | None = None,
    served_dish_id: str | None = None,
) -> tuple[str | None, bool]:
    species = pokemon_catalog.get_species(species_id)
    if species is None or current_affection < species.base_stat_total:
        return None, False
    exists = db.scalar(
        select(PlayerCustomerVisit.id).where(
            PlayerCustomerVisit.player_id == player_id,
            PlayerCustomerVisit.species_id == species.id,
            PlayerCustomerVisit.is_shiny == is_shiny,
            PlayerCustomerVisit.status == "settled",
        )
    )
    if exists is not None:
        return str(exists), False
    visit_wants = wants or [
        {
            "dish_id": "jam_toast",
            "display_name": "果酱吐司",
            "preference_rank": 0,
            "preference_score": 5,
        }
    ]
    visit_id = str(uuid4())
    db.add(
        PlayerCustomerVisit(
            id=visit_id,
            player_id=player_id,
            species_id=species.id,
            is_shiny=is_shiny,
            wants=visit_wants,
            status="settled",
            served_dish_id=served_dish_id or visit_wants[0].get("dish_id", "jam_toast"),
            settled_at=datetime.utcnow(),
        )
    )
    return visit_id, True


def _chain_ids(species_id: str) -> set[str]:
    if not species_id:
        return set()
    return pokemon_progress._species_chain_ids(species_id)


def _merge_summary(current: dict, delta: dict) -> dict:
    result = dict(current or {})
    for key in ("served_customers", "dishes_cooked", "recruit_affection_gain", "evolution_affection_gain", "delivery_orders_completed"):
        result[key] = int(result.get(key, 0)) + int(delta.get(key, 0))
    result["game_hours"] = float(result.get("game_hours", 0.0)) + float(delta.get("game_hours", 0.0))
    for key in ("berries_earned", "ingredients_spent", "bond_bonus_berries"):
        if key == "ingredients_spent":
            merged = normalize_ingredient_counts(result.get(key))
            delta_values = normalize_ingredient_counts(delta.get(key))
        else:
            merged = dict(result.get(key) or {})
            delta_values = dict(delta.get(key) or {})
        for item, count in delta_values.items():
            merged[item] = int(merged.get(item, 0)) + int(count)
        result[key] = merged
    by_source = dict(result.get("bond_bonus_berries_by_source") or {})
    for source, source_delta in dict(delta.get("bond_bonus_berries_by_source") or {}).items():
        if not isinstance(source_delta, dict):
            continue
        merged_source = dict(by_source.get(source) or {})
        for item, count in source_delta.items():
            merged_source[item] = int(merged_source.get(item, 0)) + int(count)
        if merged_source:
            by_source[source] = merged_source
    if by_source:
        result["bond_bonus_berries_by_source"] = by_source
    result["note"] = delta.get("note", result.get("note", ""))
    return result


def _chunk_request_payload(payload: BusinessChunkRequest) -> dict:
    return _normalize_chunk_payload(payload.model_dump(mode="json"))


def _payload_hash(payload: dict) -> str:
    raw = json.dumps(_normalize_chunk_payload(payload), ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(raw.encode("utf-8")).hexdigest()


def _normalize_chunk_payload(payload: dict | None) -> dict:
    data = dict(payload or {})
    data.setdefault("client_summary", {})
    data["client_summary"] = normalize_ingredient_fields(data["client_summary"])
    data.setdefault("cooked_dishes", [])
    data.setdefault("served_customers", [])
    data.setdefault("expired_customers", [])
    return data


def _chunk_row(db: Session, session_id: str, player_id: int, chunk_index: int) -> PlayerBusinessChunk | None:
    return db.scalar(
        select(PlayerBusinessChunk)
        .where(
            PlayerBusinessChunk.session_id == session_id,
            PlayerBusinessChunk.player_id == player_id,
            PlayerBusinessChunk.chunk_index == chunk_index,
        )
        .with_for_update()
        .execution_options(populate_existing=True)
    )


def _handle_existing_chunk(
    db: Session,
    player: Player,
    row: PlayerBusinessSession,
    chunk: PlayerBusinessChunk,
    request_payload: dict,
    request_hash: str,
) -> BusinessChunkResult:
    if _chunk_request_matches(chunk, request_payload, request_hash):
        db.commit()
        return _chunk_result_from_existing(db, player, row, chunk)
    equivalent, difference = _chunk_settlement_equivalent(chunk, request_payload)
    if equivalent:
        chunk.anomaly_reason = difference or "settlement-equivalent replay accepted"
        db.commit()
        return _chunk_result_from_existing(db, player, row, chunk)
    if _chunk_empty_replay_conflict(chunk, request_payload):
        chunk.anomaly_reason = f"empty/non-empty replay rejected without suspicious: {difference}"
        db.commit()
        raise HTTPException(status.HTTP_409_CONFLICT, detail="营业段已确认，当前上报内容与已确认段不一致，请恢复到最后确认点")
    row.status = "suspicious"
    row.anomaly_reason = f"chunk {chunk.chunk_index} replayed with different settlement: {difference}"
    chunk.status = "suspicious"
    chunk.anomaly_reason = f"same chunk_index replayed with different settlement: {difference}"
    db.commit()
    raise HTTPException(status.HTTP_409_CONFLICT, detail="营业段重复提交内容不一致")


def _chunk_result_after_integrity_error(
    db: Session,
    player_id: int,
    payload: BusinessChunkRequest,
    request_payload: dict,
    request_hash: str,
) -> BusinessChunkResult | None:
    try:
        player = _lock_player_row(db, player_id)
        row = _session_or_404(db, player_id, payload.session_id, for_update=True)
        chunk = _chunk_row(db, row.id, player_id, payload.chunk_index)
        if chunk is None:
            db.rollback()
            return None
        return _handle_existing_chunk(db, player, row, chunk, request_payload, request_hash)
    except OperationalError as exc:
        db.rollback()
        _raise_if_lock_conflict(exc)
        raise


def _chunk_request_matches(chunk: PlayerBusinessChunk, request_payload: dict, request_hash: str) -> bool:
    if getattr(chunk, "request_hash", None) == request_hash:
        return True
    stored_payload = getattr(chunk, "request_payload", None)
    if stored_payload:
        return _payload_hash(dict(stored_payload)) == request_hash
    fallback_payload = {
        "session_id": chunk.session_id,
        "chunk_index": chunk.chunk_index,
        "from_game_hour": chunk.from_game_hour,
        "to_game_hour": chunk.to_game_hour,
        "real_elapsed_seconds": chunk.real_elapsed_seconds,
        "speed_segments": chunk.speed_segments or [],
        "previous_server_checksum": chunk.previous_checksum,
        "client_summary": chunk.client_summary or {},
        "cooked_dishes": [],
        "served_customers": [],
        "expired_customers": [],
    }
    return _payload_hash(fallback_payload) == request_hash


def _chunk_settlement_equivalent(chunk: PlayerBusinessChunk, request_payload: dict) -> tuple[bool, str]:
    stored_payload = getattr(chunk, "request_payload", None)
    if not stored_payload:
        return False, "stored request payload missing"
    stored = _settlement_fingerprint(dict(stored_payload))
    incoming = _settlement_fingerprint(request_payload)
    difference = business_simulator.settlement_difference(
        stored,
        incoming,
        tolerance_hours=CHUNK_REPLAY_TIME_TOLERANCE_HOURS,
    )
    if difference:
        return False, difference
    return True, "timing-only replay accepted"


def _chunk_empty_replay_conflict(chunk: PlayerBusinessChunk, request_payload: dict) -> bool:
    stored_payload = getattr(chunk, "request_payload", None)
    if not stored_payload:
        return False
    stored = _settlement_fingerprint(dict(stored_payload))
    incoming = _settlement_fingerprint(request_payload)
    return _fingerprint_event_count(stored) == 0 or _fingerprint_event_count(incoming) == 0


def _fingerprint_event_count(fingerprint: dict[str, list[dict]]) -> int:
    return sum(len(items or []) for items in fingerprint.values())


def _settlement_fingerprint(payload: dict | None) -> dict[str, list[dict]]:
    payload = _normalize_chunk_payload(payload)
    def cooked_item_fingerprint(item: dict) -> dict:
        result = {
            "customer_id": str(item.get("customer_id") or ""),
            "dish_id": str(item.get("dish_id") or ""),
            "cooked_game_hour": _time_value(item.get("cooked_game_hour")),
        }
        worker_id = _fingerprint_worker_id(item.get("worker_id"))
        if worker_id is not None:
            result["worker_id"] = worker_id
        return result

    def served_item_fingerprint(item: dict) -> dict:
        result = {
            "customer_id": str(item.get("customer_id") or ""),
            "dish_id": str(item.get("dish_id") or ""),
            "served_game_hour": _time_value(item.get("served_game_hour")),
        }
        worker_id = _fingerprint_worker_id(item.get("worker_id"))
        if worker_id is not None:
            result["worker_id"] = worker_id
        clear_worker_id = _fingerprint_worker_id(item.get("clear_worker_id"))
        if clear_worker_id is not None:
            result["clear_worker_id"] = clear_worker_id
        return result

    return {
        "cooked_dishes": sorted(
            (
                cooked_item_fingerprint(item)
                for item in payload.get("cooked_dishes") or []
                if item
            ),
            key=lambda item: (item["customer_id"], item["dish_id"]),
        ),
        "served_customers": sorted(
            (
                served_item_fingerprint(item)
                for item in payload.get("served_customers") or []
                if item
            ),
            key=lambda item: (item["customer_id"], item["dish_id"]),
        ),
        "expired_customers": sorted(
            (
                {
                    "customer_id": str(item.get("customer_id") or ""),
                    "expired_game_hour": _time_value(item.get("expired_game_hour")),
                }
                for item in payload.get("expired_customers") or []
                if item
            ),
            key=lambda item: item["customer_id"],
        ),
    }


def _fingerprint_worker_id(value: object) -> int | None:
    try:
        worker_id = int(value or 0)
    except (TypeError, ValueError):
        return None
    return worker_id if worker_id > 0 else None


def _time_value(value: object) -> float | None:
    if value is None:
        return None
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def _round_multiplier(value: float) -> float:
    return round(float(value or 0.0), 4)


def _chunk_result_from_existing(
    db: Session,
    player: Player,
    row: PlayerBusinessSession,
    chunk: PlayerBusinessChunk,
) -> BusinessChunkResult:
    stored_summary = dict(chunk.server_summary or {})
    return BusinessChunkResult(
        session=_session_out(row),
        server_summary=BusinessChunkSummary.model_validate(stored_summary),
        ingredients=normalize_ingredient_counts(player.ingredients),
        berries=dict(player.berries or {}),
        pokedex=pokemon_progress._pokedex_out(db, player.id),
        restaurant_progress=pokemon_progress._restaurant_progress_out(db, player.id),
        updated_pokemon=[pokemon_progress._pokemon_out(item) for item in pokemon_progress._pokemon_rows(db, player.id)],
        customer_settlements=_customer_settlements_from_summary(stored_summary),
        suspicious=row.status == "suspicious",
        detail="chunk already accepted",
    )


def _customer_settlements_from_summary(summary: dict) -> list[BusinessCustomerSettlementResult]:
    raw_items = summary.get(CUSTOMER_SETTLEMENTS_SUMMARY_KEY) if isinstance(summary, dict) else None
    if not isinstance(raw_items, list):
        return []
    results: list[BusinessCustomerSettlementResult] = []
    for item in raw_items:
        try:
            results.append(BusinessCustomerSettlementResult.model_validate(item))
        except Exception:
            continue
    return results


def _lock_player_row(db: Session, player_id: int) -> Player:
    row = db.scalar(
        select(Player)
        .where(Player.id == player_id)
        .with_for_update()
        .execution_options(populate_existing=True)
    )
    if row is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="玩家不存在")
    return row


def _session_or_404(
    db: Session,
    player_id: int,
    session_id: str,
    *,
    for_update: bool = False,
) -> PlayerBusinessSession:
    stmt = select(PlayerBusinessSession).where(
        PlayerBusinessSession.id == session_id,
        PlayerBusinessSession.player_id == player_id,
    )
    if for_update:
        stmt = stmt.with_for_update().execution_options(populate_existing=True)
    row = db.scalar(stmt)
    if row is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="营业会话不存在")
    return row


def _latest_session_id(
    db: Session,
    player_id: int,
    *,
    statuses: set[str] | None = None,
) -> str | None:
    stmt = select(PlayerBusinessSession.id).where(PlayerBusinessSession.player_id == player_id)
    if statuses:
        stmt = stmt.where(PlayerBusinessSession.status.in_(statuses))
    return db.scalar(stmt.order_by(PlayerBusinessSession.created_at.desc()).limit(1))


def _current_session_row(
    db: Session,
    player_id: int,
    *,
    include_restorable: bool,
    for_update: bool = False,
) -> PlayerBusinessSession | None:
    if include_restorable:
        session_id = _latest_session_id(db, player_id)
        if session_id is None:
            return None
        row = _session_or_404(db, player_id, session_id, for_update=for_update)
        if row is None or row.status not in SESSION_RESTORABLE_STATES:
            return None
        return row

    session_id = _latest_session_id(db, player_id, statuses=SESSION_ACTIVE_STATES)
    if session_id is None:
        return None
    return _session_or_404(db, player_id, session_id, for_update=for_update)


def _raise_if_lock_conflict(exc: OperationalError) -> None:
    if not _is_lock_conflict(exc):
        return
    raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, detail=BUSINESS_SYNC_BUSY_DETAIL) from exc


def _is_lock_conflict(exc: OperationalError) -> bool:
    orig = getattr(exc, "orig", None)
    args = getattr(orig, "args", ()) or ()
    code = args[0] if args else None
    try:
        if int(code) in {1205, 1213, 3572}:
            return True
    except (TypeError, ValueError):
        pass
    message = " ".join(str(item).lower() for item in args) or str(exc).lower()
    return "deadlock" in message or "lock wait timeout" in message or "could not acquire lock" in message


def _assert_not_timed_out(row: PlayerBusinessSession) -> None:
    if not _is_timed_out(row):
        return
    raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="营业会话已超时，请恢复或收尾")


def _is_timed_out(row: PlayerBusinessSession) -> bool:
    updated = row.updated_at or row.created_at
    if updated is None:
        return False
    return datetime.utcnow() - updated > timedelta(seconds=settings.business_session_timeout_seconds)


def _session_out(row: PlayerBusinessSession) -> BusinessSessionOut:
    return BusinessSessionOut(
        session_id=row.id,
        status=row.status,
        day=row.day,
        rules_version=row.rules_version,
        seed=row.seed,
        chunk_seconds=row.chunk_seconds,
        max_speed=row.max_speed,
        start_game_hour=row.start_game_hour,
        last_confirmed_game_hour=row.last_confirmed_game_hour,
        last_confirmed_chunk=row.last_confirmed_chunk,
        checksum=row.checksum,
        snapshot=BusinessSnapshot.model_validate(_snapshot_for_out(row)),
        last_summary=BusinessChunkSummary.model_validate(row.server_state or {}),
        anomaly_reason=row.anomaly_reason,
    )


def _snapshot_for_out(row: PlayerBusinessSession) -> dict:
    snapshot = normalize_ingredient_fields(dict(row.snapshot or {}))
    if "scoring" not in snapshot:
        rules = game_rules.get_game_rules()
        snapshot["scoring"] = BusinessScoringSnapshot(
            berry_quantity_multiplier=rules.scoring.berry_quantity_multiplier,
            recruit_affection_gain_multiplier=rules.scoring.recruit_affection_gain_multiplier,
            evolution_affection_gain_multiplier=rules.scoring.evolution_affection_gain_multiplier,
            same_chain_bonus_multiplier=rules.scoring.same_chain_bonus_multiplier,
        ).model_dump(mode="json")
    if "unlocked_species" not in snapshot:
        progress = dict(snapshot.get("restaurant_progress") or {})
        ids = progress.get("unlocked_species_ids") or []
        snapshot["unlocked_species"] = [
            species.model_dump(mode="json")
            for species_id in ids
            if (species := pokemon_catalog.get_species(species_id)) is not None
        ]
    if "dish_economy" not in snapshot:
        progress = dict(snapshot.get("restaurant_progress") or {})
        snapshot["dish_economy"] = dish_economy.dish_economy_snapshot(
            int(progress.get("max_dish_tier", 1) or 1),
            allow_secret=bool(progress.get("secret_spice_event_unlocked")),
        )
    if "daily_specials" not in snapshot:
        snapshot["daily_specials"] = []
    if "delivery_orders" not in snapshot:
        snapshot["delivery_orders"] = []
    if "customer_timeline" not in snapshot:
        try:
            base = BusinessSnapshot.model_validate({**snapshot, "customer_timeline": []})
            snapshot["customer_timeline"] = [
                event.model_dump(mode="json") for event in _generate_customer_timeline(row.seed, base)
            ]
        except Exception:
            snapshot["customer_timeline"] = []
    return snapshot


def _checksum(session_id: str, chunk_index: int, game_hour: float, summary: dict, previous: str) -> str:
    payload = {
        "session_id": session_id,
        "chunk_index": chunk_index,
        "game_hour": round(float(game_hour), 4),
        "summary": summary,
        "previous": previous,
    }
    raw = json.dumps(payload, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(raw.encode("utf-8")).hexdigest()
