"""Internal audit helpers for chunked business settlement.

This module does not decide player assets. It mirrors the coarse capacity
inputs used by the authoritative chunk settlement so rejected/accepted chunks
leave enough context for debugging and later simulator work.
"""

from __future__ import annotations

from collections import Counter
from datetime import datetime
from typing import Any

from app.services import bond_effects
from app.services.ingredient_names import normalize_ingredient_counts


LOW_STAMINA_RATIO = 0.05
LOW_STAMINA_EFFICIENCY = 0.5
DEFAULT_BUSINESS_END_HOUR = 20.0


def fairy_retention_blocks_expiry(
    bond_modifiers: dict[str, Any],
    game_hour: float,
    tolerance_hours: float = 0.0,
    *,
    has_craftable_wanted_dish: bool = True,
) -> bool:
    if not bool(bond_modifiers.get("prevent_patience_expire", False)):
        return False
    if not has_craftable_wanted_dish:
        return False
    try:
        business_end = float(bond_modifiers.get("business_end_game_hour", DEFAULT_BUSINESS_END_HOUR))
    except (TypeError, ValueError):
        business_end = DEFAULT_BUSINESS_END_HOUR
    return float(game_hour) < business_end - max(0.0, float(tolerance_hours))


def simulate_chunk(
    *,
    snapshot: dict[str, Any],
    timeline: list[dict[str, Any]],
    payload: Any,
    ingredients: dict[str, int],
    recipes: dict[str, dict[str, int]],
    base_cook_seconds: float,
    base_serve_seconds: float,
    base_clear_seconds: float,
    min_eating_seconds: float,
    seconds_per_game_hour: float,
    tolerance_hours: float,
) -> dict[str, Any]:
    progress = dict(snapshot.get("restaurant_progress") or {})
    bond_modifiers = dict(snapshot.get("bond_modifiers") or {})
    roster = list(snapshot.get("active_roster") or [])
    chef_count = sum(1 for item in roster if item.get("staff_role") == "chef")
    waiter_count = sum(1 for item in roster if item.get("staff_role") == "waiter")
    chef_efficiency = _role_efficiency(roster, "chef")
    waiter_efficiency = _role_efficiency(roster, "waiter")
    chef_flow_efficiency = _role_best_efficiency(roster, "chef")
    waiter_flow_efficiency = _role_best_efficiency(roster, "waiter")
    seat_capacity = max(
        1,
        int(progress.get("seat_capacity", 5)) + int(bond_modifiers.get("seat_capacity_bonus", 0) or 0),
    )
    from_hour = float(_payload_value(payload, "from_game_hour") or 0.0)
    to_hour = float(_payload_value(payload, "to_game_hour") or 0.0)
    session_id = str(_payload_value(payload, "session_id") or "")
    cook_multiplier = (
        float(bond_modifiers.get("cook_time_multiplier", 1.0) or 1.0)
        * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
    )
    cook_seconds = max(0.05, base_cook_seconds * cook_multiplier)
    instant = max(0.0, min(1.0, float(bond_modifiers.get("instant_cook_chance", 0.0))))
    default_cook_seconds = cook_seconds / max(0.1, chef_flow_efficiency)
    auto_slots = max(0, int(bond_modifiers.get("auto_kitchen_slots", 0) or 0))
    auto_cook_seconds = max(
        0.05,
        float(bond_modifiers.get("auto_kitchen_base_cook_seconds", base_cook_seconds) or base_cook_seconds)
        * cook_multiplier,
    )
    default_serve_seconds = max(0.5, base_serve_seconds * float(bond_modifiers.get("serve_time_multiplier", 1.0))) / max(0.1, waiter_flow_efficiency)
    default_clear_seconds = max(0.5, base_clear_seconds * float(bond_modifiers.get("clear_time_multiplier", 1.0))) / max(0.1, waiter_flow_efficiency)
    default_cook_duration = default_cook_seconds / seconds_per_game_hour
    default_serve_duration = default_serve_seconds / seconds_per_game_hour
    default_clear_duration = default_clear_seconds / seconds_per_game_hour
    min_eat_duration = max(0.0, min_eating_seconds / seconds_per_game_hour)

    result = {
        "version": 1,
        "status": "accepted",
        "bond_modifiers": _bond_runtime_summary(snapshot),
        "time": {
            "from_game_hour": round(from_hour, 4),
            "to_game_hour": round(to_hour, 4),
        },
        "durations": {
            "cook_seconds": round(default_cook_seconds, 4),
            "instant_cook_chance": round(instant, 4),
            "auto_cook_seconds": round(auto_cook_seconds, 4),
            "serve_seconds": round(default_serve_seconds, 4),
            "clear_seconds": round(default_clear_seconds, 4),
            "min_eating_seconds": round(min_eating_seconds, 4),
        },
        "staff": {
            "chef_count": chef_count,
            "waiter_count": waiter_count,
            "chef_efficiency": round(chef_efficiency, 4),
            "waiter_efficiency": round(waiter_efficiency, 4),
            "chef_flow_efficiency": round(chef_flow_efficiency, 4),
            "waiter_flow_efficiency": round(waiter_flow_efficiency, 4),
            "seat_capacity": seat_capacity,
            "auto_kitchen_slots": auto_slots,
        },
        "accepted": {
            "cooked_customer_ids": [],
            "served_customer_ids": [],
            "expired_customer_ids": [],
            "implicit_cooked_customer_ids": [],
            "auto_cooked_customer_ids": [],
        },
        "skipped": {
            "repeated_cooked_customer_ids": [],
            "repeated_served_customer_ids": [],
        },
        "capacity": {},
        "resources": {
            "ingredients_required": {},
            "inventory_limited_customer_ids": [],
        },
        "warnings": [],
    }
    timeline_by_id = {str(item.get("customer_id") or ""): item for item in timeline}
    cooked_payload = sorted(
        _payload_list(payload, "cooked_dishes"),
        key=lambda item: (_time_or_zero(_item_value(item, "cooked_game_hour")), str(_item_value(item, "customer_id") or "")),
    )
    served_payload = sorted(
        _payload_list(payload, "served_customers"),
        key=lambda item: (_time_or_zero(_item_value(item, "served_game_hour")), str(_item_value(item, "customer_id") or "")),
    )
    expired_payload = sorted(
        _payload_list(payload, "expired_customers"),
        key=lambda item: (_time_or_zero(_item_value(item, "expired_game_hour")), str(_item_value(item, "customer_id") or "")),
    )

    cooked_ids = [
        str(_item_value(item, "customer_id") or "")
        for item in cooked_payload
        if _item_value(item, "customer_id")
    ]
    served_ids = [
        str(_item_value(item, "customer_id") or "")
        for item in served_payload
        if _item_value(item, "customer_id")
    ]
    expired_ids = [
        str(_item_value(item, "customer_id") or "")
        for item in expired_payload
        if _item_value(item, "customer_id")
    ]
    final_ids = served_ids + expired_ids
    duplicate_final = _duplicate_ids(final_ids)
    if duplicate_final:
        return _reject(result, f"同一顾客不能在同一营业段重复上报: {','.join(duplicate_final)}")
    duplicate_cooked = _duplicate_ids(cooked_ids)
    if duplicate_cooked:
        return _reject(result, f"同一顾客不能在同一营业段重复制作: {','.join(duplicate_cooked)}")

    inventory = normalize_ingredient_counts(ingredients)
    cook_intervals: list[dict[str, Any]] = []
    auto_cook_intervals: list[dict[str, Any]] = []
    auto_slot_intervals: dict[int, list[dict[str, Any]]] = {}
    service_intervals: list[dict[str, Any]] = []
    seat_intervals: list[dict[str, Any]] = []
    cook_start_by_customer: dict[str, float] = {}
    cooked_dish_by_customer: dict[str, str] = {}
    cook_duration_by_customer: dict[str, float] = {}
    runtime_mewtwo_effects = dict(snapshot.get("_runtime_mewtwo_effects") or {})
    final_customer_ids = set(final_ids)

    for event in timeline:
        customer_id = str(event.get("customer_id") or "")
        cooked_dish_id = event.get("cooked_dish_id")
        if event.get("status", "pending") == "pending" and cooked_dish_id:
            cook_start = float(event.get("cooked_game_hour") or event.get("arrival_game_hour") or from_hour)
            cook_start_by_customer[customer_id] = cook_start
            cooked_dish_by_customer[customer_id] = str(cooked_dish_id)
            cook_duration = _cook_duration_for_event(
                event=event,
                session_id=session_id,
                customer_id=customer_id,
                dish_id=str(cooked_dish_id),
                bond_modifiers=bond_modifiers,
                default_cook_duration=default_cook_duration,
                seconds_per_game_hour=seconds_per_game_hour,
            )
            cook_duration_by_customer[customer_id] = cook_duration
            target_intervals = auto_cook_intervals if str(event.get("cook_source") or "staff") == "auto" else cook_intervals
            _append_interval(target_intervals, cook_start, cook_start + cook_duration, customer_id, from_hour=from_hour, to_hour=to_hour)
            if str(event.get("cook_source") or "staff") == "auto" and event.get("auto_slot_index") is not None:
                try:
                    slot_index = int(event.get("auto_slot_index"))
                    _append_interval(
                        auto_slot_intervals.setdefault(slot_index, []),
                        cook_start,
                        cook_start + cook_duration,
                        customer_id,
                        from_hour=from_hour,
                        to_hour=to_hour,
                    )
                except (TypeError, ValueError):
                    pass
            if customer_id not in final_customer_ids:
                _append_interval(
                    seat_intervals,
                    float(event.get("arrival_game_hour") or from_hour),
                    to_hour,
                    customer_id,
                    from_hour=from_hour,
                    to_hour=to_hour,
                )

    for item in cooked_payload:
        customer_id = str(_item_value(item, "customer_id") or "")
        dish_id = str(_item_value(item, "dish_id") or "")
        cooked_at = float(_item_value(item, "cooked_game_hour") or 0.0)
        event = timeline_by_id.get(customer_id)
        if event is None:
            return _reject(result, f"包含未知顾客: {customer_id}")
        existing_cooked_dish_id = event.get("cooked_dish_id")
        if event.get("status", "pending") != "pending":
            if existing_cooked_dish_id == dish_id:
                result["skipped"]["repeated_cooked_customer_ids"].append(customer_id)
                continue
            return _reject(result, f"顾客已经处理过: {customer_id}")
        if existing_cooked_dish_id:
            if existing_cooked_dish_id != dish_id:
                return _reject(result, f"重复制作菜品与已制作菜品不一致: {customer_id}")
            result["skipped"]["repeated_cooked_customer_ids"].append(customer_id)
            continue
        reason = _validate_cook_event(
            event=event,
            customer_id=customer_id,
            dish_id=dish_id,
            cooked_at=cooked_at,
            payload_from=from_hour,
            payload_to=to_hour,
            recipes=recipes,
            inventory=inventory,
            tolerance_hours=tolerance_hours,
        )
        if reason:
            return _reject(result, reason)
        cook_source = str(_item_value(item, "cook_source") or "staff")
        auto_slot_index = _item_value(item, "auto_slot_index")
        if cook_source == "auto":
            try:
                auto_slot_index = int(auto_slot_index)
            except (TypeError, ValueError):
                return _reject(result, f"自动厨房订单缺少槽位编号: {customer_id}")
            if auto_slots <= 0 or auto_slot_index < 0 or auto_slot_index >= auto_slots:
                return _reject(result, f"自动厨房槽位编号无效: {customer_id}")
        else:
            cook_source = "staff"
        if _poison_refund_applies(session_id, customer_id, dish_id, bond_modifiers):
            _record_refunded_recipe(recipes[dish_id], result)
        else:
            _spend_recipe(inventory, recipes[dish_id], result)
        cook_start_by_customer[customer_id] = cooked_at
        cooked_dish_by_customer[customer_id] = dish_id
        result["accepted"]["cooked_customer_ids"].append(customer_id)
        if cook_source == "auto":
            result["accepted"]["auto_cooked_customer_ids"].append(customer_id)
        duration_event = dict(event)
        duration_event["cook_source"] = cook_source
        duration_event["auto_slot_index"] = auto_slot_index if cook_source == "auto" else None
        duration_event["mewtwo_cook_boost_applied"] = bool(
            runtime_mewtwo_effects.get(f"cook:{customer_id}", False)
        ) and cook_source == "staff"
        cook_duration = _cook_duration_for_event(
            event=duration_event,
            session_id=session_id,
            customer_id=customer_id,
            dish_id=dish_id,
            bond_modifiers=bond_modifiers,
            default_cook_duration=default_cook_duration,
            seconds_per_game_hour=seconds_per_game_hour,
        )
        cook_duration_by_customer[customer_id] = cook_duration
        target_intervals = auto_cook_intervals if cook_source == "auto" else cook_intervals
        _append_interval(target_intervals, cooked_at, cooked_at + cook_duration, customer_id, from_hour=from_hour, to_hour=to_hour)
        if cook_source == "auto":
            _append_interval(
                auto_slot_intervals.setdefault(int(auto_slot_index), []),
                cooked_at,
                cooked_at + cook_duration,
                customer_id,
                from_hour=from_hour,
                to_hour=to_hour,
            )
        if customer_id not in final_customer_ids:
            _append_interval(
                seat_intervals,
                float(event.get("arrival_game_hour") or from_hour),
                to_hour,
                customer_id,
                from_hour=from_hour,
                to_hour=to_hour,
            )

    for item in expired_payload:
        customer_id = str(_item_value(item, "customer_id") or "")
        expired_at = float(_item_value(item, "expired_game_hour") or 0.0)
        event = timeline_by_id.get(customer_id)
        if event is None:
            return _reject(result, f"包含未知顾客: {customer_id}")
        if event.get("status", "pending") != "pending":
            continue
        has_craftable_wanted_dish = customer_has_craftable_wanted_dish(event, inventory, recipes)
        if fairy_retention_blocks_expiry(
            bond_modifiers,
            expired_at,
            tolerance_hours,
            has_craftable_wanted_dish=has_craftable_wanted_dish,
        ):
            result["warnings"].append(f"妖精羁绊阻止顾客因耐心耗尽离开: {customer_id}")
            continue
        if bool(bond_modifiers.get("prevent_patience_expire", False)) and not has_craftable_wanted_dish:
            result["warnings"].append(f"食材不足，妖精羁绊不阻止顾客离开: {customer_id}")
        cook_start = cook_start_by_customer.get(customer_id)
        if cook_start is None and event.get("cooked_dish_id"):
            cook_start = float(event.get("cooked_game_hour") or event.get("arrival_game_hour") or from_hour)
        if cook_start is not None:
            dish_id = cooked_dish_by_customer.get(customer_id) or str(event.get("cooked_dish_id") or "")
            cook_duration = cook_duration_by_customer.get(customer_id)
            if cook_duration is None:
                cook_duration = _cook_duration_for_event(
                    event=event,
                    session_id=session_id,
                    customer_id=customer_id,
                    dish_id=dish_id,
                    bond_modifiers=bond_modifiers,
                    default_cook_duration=default_cook_duration,
                    seconds_per_game_hour=seconds_per_game_hour,
                )
            cook_finish = cook_start + cook_duration
            if expired_at > cook_finish + tolerance_hours:
                result["warnings"].append(f"忽略已完成制作顾客的离开上报: {customer_id}")
                continue
        arrival = float(event.get("arrival_game_hour", 0.0))
        if expired_at < from_hour - tolerance_hours or expired_at > to_hour + tolerance_hours:
            return _reject(result, f"离开时间不在当前营业段内: {customer_id}")
        if arrival > expired_at + tolerance_hours:
            return _reject(result, f"顾客尚未到达，不能标记离开: {customer_id}")
        result["accepted"]["expired_customer_ids"].append(customer_id)
        _append_interval(seat_intervals, arrival, expired_at, customer_id, from_hour=from_hour, to_hour=to_hour)

    for item in served_payload:
        customer_id = str(_item_value(item, "customer_id") or "")
        dish_id = str(_item_value(item, "dish_id") or "")
        served_at = float(_item_value(item, "served_game_hour") or 0.0)
        event = timeline_by_id.get(customer_id)
        if event is None:
            return _reject(result, f"包含未知顾客: {customer_id}")
        if event.get("status", "pending") != "pending":
            if event.get("status") == "served" and event.get("served_dish_id") == dish_id:
                result["skipped"]["repeated_served_customer_ids"].append(customer_id)
                continue
            return _reject(result, f"顾客已经处理过: {customer_id}")
        reason = _validate_served_event_static(
            event=event,
            customer_id=customer_id,
            dish_id=dish_id,
            served_at=served_at,
            payload_from=from_hour,
            payload_to=to_hour,
            tolerance_hours=tolerance_hours,
        )
        if reason:
            return _reject(result, reason)

        arrival = float(event.get("arrival_game_hour", 0.0))
        cooked_dish_id = event.get("cooked_dish_id")
        if cooked_dish_id and cooked_dish_id != dish_id:
            return _reject(result, f"上报服务菜品与已制作菜品不一致: {customer_id}")
        if customer_id in cooked_dish_by_customer and cooked_dish_by_customer[customer_id] != dish_id:
            return _reject(result, f"上报服务菜品与本段制作菜品不一致: {customer_id}")

        cook_start = cook_start_by_customer.get(customer_id)
        if cook_start is None:
            service_worker_id = _worker_id_from_item(item, "worker_id")
            clear_worker_id = _worker_id_from_item(item, "clear_worker_id")
            implicit_cook_duration = _cook_duration_for_event(
                event=event,
                session_id=session_id,
                customer_id=customer_id,
                dish_id=dish_id,
                bond_modifiers=bond_modifiers,
                default_cook_duration=default_cook_duration,
                seconds_per_game_hour=seconds_per_game_hour,
            )
            serve_duration = _service_duration_for_worker(
                roster=roster,
                worker_id=service_worker_id,
                bond_modifiers=bond_modifiers,
                base_seconds=base_serve_seconds,
                multiplier_key="serve_time_multiplier",
                psychic_seconds_key="psychic_serve_seconds",
                default_duration=default_serve_duration,
                seconds_per_game_hour=seconds_per_game_hour,
                mewtwo_boost_applied=bool(runtime_mewtwo_effects.get(f"serve:{customer_id}", False)),
            )
            clear_duration = _service_duration_for_worker(
                roster=roster,
                worker_id=clear_worker_id,
                bond_modifiers=bond_modifiers,
                base_seconds=base_clear_seconds,
                multiplier_key="clear_time_multiplier",
                psychic_seconds_key="psychic_clear_seconds",
                default_duration=default_clear_duration,
                seconds_per_game_hour=seconds_per_game_hour,
                mewtwo_boost_applied=bool(runtime_mewtwo_effects.get(f"clear:{customer_id}", False)),
            )
            implicit_start = served_at - (implicit_cook_duration + serve_duration + min_eat_duration + clear_duration)
            if implicit_start < from_hour - tolerance_hours:
                return _reject(result, f"顾客缺少已确认制作记录，不能服务: {customer_id}")
            reason = _validate_cook_event(
                event=event,
                customer_id=customer_id,
                dish_id=dish_id,
                cooked_at=implicit_start,
                payload_from=from_hour,
                payload_to=to_hour,
                recipes=recipes,
                inventory=inventory,
                tolerance_hours=tolerance_hours,
            )
            if reason:
                return _reject(result, reason)
            if _poison_refund_applies(session_id, customer_id, dish_id, bond_modifiers):
                _record_refunded_recipe(recipes[dish_id], result)
            else:
                _spend_recipe(inventory, recipes[dish_id], result)
            cook_start = implicit_start
            cook_start_by_customer[customer_id] = cook_start
            cooked_dish_by_customer[customer_id] = dish_id
            result["accepted"]["implicit_cooked_customer_ids"].append(customer_id)
            _append_interval(cook_intervals, cook_start, cook_start + implicit_cook_duration, customer_id, from_hour=from_hour, to_hour=to_hour)
        else:
            service_worker_id = _worker_id_from_item(item, "worker_id")
            clear_worker_id = _worker_id_from_item(item, "clear_worker_id")
            serve_duration = _service_duration_for_worker(
                roster=roster,
                worker_id=service_worker_id,
                bond_modifiers=bond_modifiers,
                base_seconds=base_serve_seconds,
                multiplier_key="serve_time_multiplier",
                psychic_seconds_key="psychic_serve_seconds",
                default_duration=default_serve_duration,
                seconds_per_game_hour=seconds_per_game_hour,
                mewtwo_boost_applied=bool(runtime_mewtwo_effects.get(f"serve:{customer_id}", False)),
            )
            clear_duration = _service_duration_for_worker(
                roster=roster,
                worker_id=clear_worker_id,
                bond_modifiers=bond_modifiers,
                base_seconds=base_clear_seconds,
                multiplier_key="clear_time_multiplier",
                psychic_seconds_key="psychic_clear_seconds",
                default_duration=default_clear_duration,
                seconds_per_game_hour=seconds_per_game_hour,
                mewtwo_boost_applied=bool(runtime_mewtwo_effects.get(f"clear:{customer_id}", False)),
            )

        patience_deadline = arrival + (float(event.get("patience_seconds", 24.0)) / seconds_per_game_hour)
        if (
            not bool(bond_modifiers.get("prevent_patience_expire", False))
            and cook_start > patience_deadline + tolerance_hours
        ):
            return _reject(result, f"顾客等待过久，不能开始制作: {customer_id}")

        cook_duration = cook_duration_by_customer.get(customer_id)
        if cook_duration is None:
            cook_duration = _cook_duration_for_event(
                event=event,
                session_id=session_id,
                customer_id=customer_id,
                dish_id=dish_id,
                bond_modifiers=bond_modifiers,
                default_cook_duration=default_cook_duration,
                seconds_per_game_hour=seconds_per_game_hour,
            )
        cook_finish = cook_start + cook_duration
        explicit_delivery_start = _item_value(item, "delivery_started_game_hour")
        explicit_clear_start = _item_value(item, "clear_started_game_hour")
        clear_start = float(explicit_clear_start) if explicit_clear_start is not None else served_at - clear_duration
        delivery_start = (
            float(explicit_delivery_start)
            if explicit_delivery_start is not None
            else served_at - clear_duration - min_eat_duration - serve_duration
        )
        delivery_end = delivery_start + serve_duration
        if delivery_start + tolerance_hours < cook_finish:
            result["warnings"].append(f"服务流程推断早于可完成时间: {customer_id}")
            delivery_start = cook_finish
            delivery_end = max(delivery_end, delivery_start)
        if delivery_start < arrival - tolerance_hours:
            result["warnings"].append(f"服务流程推断早于到店时间: {customer_id}")
            delivery_start = arrival
            delivery_end = max(delivery_end, delivery_start)
        result["accepted"]["served_customer_ids"].append(customer_id)
        _append_interval(service_intervals, delivery_start, delivery_end, customer_id, from_hour=from_hour, to_hour=to_hour)
        _append_interval(service_intervals, clear_start, served_at, customer_id, from_hour=from_hour, to_hour=to_hour)
        _append_interval(seat_intervals, arrival, served_at, customer_id, from_hour=from_hour, to_hour=to_hour)

    cook_peak, cook_peak_ids = _peak_concurrency(cook_intervals)
    auto_cook_peak, auto_cook_peak_ids = _peak_concurrency(auto_cook_intervals)
    service_peak, service_peak_ids = _peak_concurrency(service_intervals)
    seat_peak, seat_peak_ids = _peak_concurrency(seat_intervals)
    result["capacity"] = {
        "cook_peak": cook_peak,
        "auto_cook_peak": auto_cook_peak,
        "service_peak": service_peak,
        "seat_peak": seat_peak,
        "cook_peak_customer_ids": cook_peak_ids,
        "auto_cook_peak_customer_ids": auto_cook_peak_ids,
        "service_peak_customer_ids": service_peak_ids,
        "seat_peak_customer_ids": seat_peak_ids,
        "cook_intervals": _compact_intervals(cook_intervals),
        "auto_cook_intervals": _compact_intervals(auto_cook_intervals),
        "service_intervals": _compact_intervals(service_intervals),
        "seat_intervals": _compact_intervals(seat_intervals),
    }
    if cook_peak > chef_count:
        result["warnings"].append(f"制作并发推断超过厨师数: peak={cook_peak}, chefs={chef_count}")
    if auto_cook_peak > auto_slots:
        return _reject(result, f"自动厨房并发超过槽位: peak={auto_cook_peak}, slots={auto_slots}")
    for slot_index, intervals in sorted(auto_slot_intervals.items()):
        slot_peak, slot_peak_ids = _peak_concurrency(intervals)
        if slot_peak > 1:
            return _reject(
                result,
                f"自动厨房同一槽位并发冲突: slot={slot_index}, customers={','.join(slot_peak_ids)}",
            )
    if service_peak > waiter_count:
        result["warnings"].append(f"服务并发推断超过服务生数: peak={service_peak}, waiters={waiter_count}")
    if seat_peak > seat_capacity:
        result["warnings"].append(f"餐位占用推断超过容量: peak={seat_peak}, seats={seat_capacity}")
    return result


def build_chunk_audit(
    *,
    snapshot: dict[str, Any],
    timeline: list[dict[str, Any]],
    payload: Any,
    equivalent_seconds: float,
    base_cook_seconds: float,
    base_serve_seconds: float,
    base_clear_seconds: float,
    base_eating_seconds: float,
    tolerance_hours: float,
) -> dict[str, Any]:
    progress = dict(snapshot.get("restaurant_progress") or {})
    bond_modifiers = dict(snapshot.get("bond_modifiers") or {})
    roster = list(snapshot.get("active_roster") or [])
    cooked_payload = _payload_list(payload, "cooked_dishes")
    served_payload = _payload_list(payload, "served_customers")
    expired_payload = _payload_list(payload, "expired_customers")
    timeline_by_id = {str(item.get("customer_id") or ""): item for item in timeline}

    chefs = sum(1 for item in roster if item.get("staff_role") == "chef")
    waiters = sum(1 for item in roster if item.get("staff_role") == "waiter")
    chef_efficiency = _role_efficiency(roster, "chef")
    waiter_efficiency = _role_efficiency(roster, "waiter")
    cook_multiplier = (
        float(bond_modifiers.get("cook_time_multiplier", 1.0) or 1.0)
        * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
    )
    cook_seconds = max(0.05, base_cook_seconds * cook_multiplier)
    instant = max(0.0, min(0.5, float(bond_modifiers.get("instant_cook_chance", 0.0))))
    staff_cook_capacity = int((equivalent_seconds / cook_seconds) * max(0.0, chef_efficiency) * (1.0 + instant))
    auto_slots = max(0, int(bond_modifiers.get("auto_kitchen_slots", 0) or 0))
    auto_cook_seconds = max(
        0.05,
        float(bond_modifiers.get("auto_kitchen_base_cook_seconds", base_cook_seconds) or base_cook_seconds)
        * cook_multiplier,
    )
    auto_cook_capacity = int((equivalent_seconds / auto_cook_seconds) * auto_slots * (1.0 + instant))
    cook_capacity = staff_cook_capacity + auto_cook_capacity
    service_seconds = max(
        0.5,
        base_serve_seconds * float(bond_modifiers.get("serve_time_multiplier", 1.0))
        + base_clear_seconds * float(bond_modifiers.get("clear_time_multiplier", 1.0)),
    )
    service_capacity = int((equivalent_seconds / service_seconds) * max(0.0, waiter_efficiency))
    seat_capacity = max(
        1,
        int(progress.get("seat_capacity", 5)) + int(bond_modifiers.get("seat_capacity_bonus", 0) or 0),
    )
    seat_capacity_window = max(seat_capacity, int((equivalent_seconds / base_eating_seconds) * seat_capacity))
    eligible_arrivals = [
        item
        for item in timeline
        if item.get("status", "pending") == "pending"
        and float(item.get("arrival_game_hour", 0.0)) <= float(_payload_value(payload, "to_game_hour") or 0.0) + tolerance_hours
    ]
    max_services = max(0, min(len(eligible_arrivals), cook_capacity, service_capacity, seat_capacity_window))

    effective_cooked = 0
    repeated_cooked_same_dish = 0
    for item in cooked_payload:
        event = timeline_by_id.get(str(_item_value(item, "customer_id") or ""))
        if event is not None and event.get("cooked_dish_id") == _item_value(item, "dish_id"):
            repeated_cooked_same_dish += 1
            continue
        effective_cooked += 1

    effective_served = 0
    repeated_served_same_dish = 0
    for item in served_payload:
        event = timeline_by_id.get(str(_item_value(item, "customer_id") or ""))
        if (
            event is not None
            and event.get("status") == "served"
            and event.get("served_dish_id") == _item_value(item, "dish_id")
        ):
            repeated_served_same_dish += 1
            continue
        effective_served += 1

    cooked_ids = [str(_item_value(item, "customer_id") or "") for item in cooked_payload if _item_value(item, "customer_id")]
    final_ids = [
        str(_item_value(item, "customer_id") or "")
        for item in served_payload + expired_payload
        if _item_value(item, "customer_id")
    ]

    from_hour = float(_payload_value(payload, "from_game_hour") or 0.0)
    to_hour = float(_payload_value(payload, "to_game_hour") or 0.0)
    return {
        "version": 1,
        "status": "pending",
        "chunk_index": int(_payload_value(payload, "chunk_index") or 0),
        "bond_modifiers": _bond_runtime_summary(snapshot),
        "time": {
            "from_game_hour": round(from_hour, 4),
            "to_game_hour": round(to_hour, 4),
            "game_hours": round(max(0.0, to_hour - from_hour), 4),
            "equivalent_seconds": round(float(equivalent_seconds), 4),
            "real_elapsed_seconds": round(float(_payload_value(payload, "real_elapsed_seconds") or 0.0), 4),
            "speed_segments": _speed_segments(payload),
        },
        "staff": {
            "chef_count": chefs,
            "waiter_count": waiters,
            "chef_efficiency": round(chef_efficiency, 4),
            "waiter_efficiency": round(waiter_efficiency, 4),
        },
        "capacity": {
            "cook_seconds": round(cook_seconds, 4),
            "service_seconds": round(service_seconds, 4),
            "seat_capacity": seat_capacity,
            "cook_capacity": cook_capacity,
            "staff_cook_capacity": staff_cook_capacity,
            "auto_cook_capacity": auto_cook_capacity,
            "auto_kitchen_slots": auto_slots,
            "auto_cook_seconds": round(auto_cook_seconds, 4),
            "service_capacity": service_capacity,
            "seat_capacity_window": seat_capacity_window,
            "max_services": max_services,
        },
        "timeline_before": {
            "status_counts": dict(Counter(str(item.get("status", "pending")) for item in timeline)),
            "eligible_arrivals": len(eligible_arrivals),
            "eligible_customer_ids": [str(item.get("customer_id") or "") for item in eligible_arrivals],
        },
        "submitted": {
            "cooked_count": len(cooked_payload),
            "served_count": len(served_payload),
            "expired_count": len(expired_payload),
            "cooked_customer_ids": cooked_ids,
            "served_customer_ids": [str(_item_value(item, "customer_id") or "") for item in served_payload],
            "expired_customer_ids": [str(_item_value(item, "customer_id") or "") for item in expired_payload],
        },
        "effective": {
            "cooked_count": effective_cooked,
            "served_count": effective_served,
            "repeated_cooked_same_dish": repeated_cooked_same_dish,
            "repeated_served_same_dish": repeated_served_same_dish,
            "duplicate_cooked_customer_ids": _duplicate_ids(cooked_ids),
            "duplicate_final_customer_ids": _duplicate_ids(final_ids),
        },
    }


def _bond_runtime_summary(snapshot: dict[str, Any]) -> dict[str, Any]:
    modifiers = dict(snapshot.get("bond_modifiers") or {})
    active_bonds = []
    for item in snapshot.get("active_bonds") or []:
        if not isinstance(item, dict) or item.get("effect_status") != "active":
            continue
        active_bonds.append(
            {
                "type": item.get("type"),
                "name": item.get("name"),
                "level": item.get("level"),
                "effect_summary": item.get("effect_summary"),
                "virtual_sources": list(item.get("virtual_sources") or []),
            }
        )
    return {
        "active_bonds": active_bonds,
        "patience_multiplier": _round_float(modifiers.get("patience_multiplier"), 1.0),
        "cook_time_multiplier": _round_float(modifiers.get("cook_time_multiplier"), 1.0),
        "serve_time_multiplier": _round_float(modifiers.get("serve_time_multiplier"), 1.0),
        "clear_time_multiplier": _round_float(modifiers.get("clear_time_multiplier"), 1.0),
        "instant_cook_chance": _round_float(modifiers.get("instant_cook_chance"), 0.0),
        "ingredient_refund_chance": _round_float(modifiers.get("ingredient_refund_chance"), 0.0),
        "stamina_cost_multiplier": _round_float(modifiers.get("stamina_cost_multiplier"), 1.0),
        "psychic_serve_seconds": _round_float(modifiers.get("psychic_serve_seconds"), 0.0),
        "psychic_clear_seconds": _round_float(modifiers.get("psychic_clear_seconds"), 0.0),
        "psychic_stamina_multiplier": _round_float(modifiers.get("psychic_stamina_multiplier"), 1.0),
        "patience_freeze_seconds": _round_float(modifiers.get("patience_freeze_seconds"), 0.0),
        "customer_interval_multiplier": _round_float(modifiers.get("customer_interval_multiplier"), 1.0),
        "advanced_customer_weight_bonus": _round_float(modifiers.get("advanced_customer_weight_bonus"), 0.0),
        "daily_berry_bonus_rate": _round_float(modifiers.get("daily_berry_bonus_rate"), 0.0),
        "delivery_interval_game_hours": _round_float(modifiers.get("delivery_interval_game_hours"), 0.0),
        "prevent_patience_expire": bool(modifiers.get("prevent_patience_expire", False)),
        "flat_berry_tip": int(modifiers.get("flat_berry_tip", 0) or 0),
        "evening_berry_multiplier": _round_float(modifiers.get("evening_berry_multiplier"), 1.0),
        "seat_capacity_bonus": int(modifiers.get("seat_capacity_bonus", 0) or 0),
        "business_end_game_hour": _round_float(modifiers.get("business_end_game_hour"), 20.0),
        "auto_kitchen_slots": int(modifiers.get("auto_kitchen_slots", 0) or 0),
        "auto_kitchen_base_cook_seconds": _round_float(modifiers.get("auto_kitchen_base_cook_seconds"), 0.0),
        "articuno_best_rating": bool(modifiers.get("articuno_best_rating", False)),
        "zapdos_cook_time_multiplier": _round_float(modifiers.get("zapdos_cook_time_multiplier"), 1.0),
        "moltres_berry_multiplier": _round_float(modifiers.get("moltres_berry_multiplier"), 1.0),
        "mewtwo_stamina_threshold": _round_float(modifiers.get("mewtwo_stamina_threshold"), 0.0),
        "mewtwo_task_time_multiplier": _round_float(modifiers.get("mewtwo_task_time_multiplier"), 1.0),
    }


def _round_float(value: Any, default: float) -> float:
    try:
        return round(float(value), 4)
    except (TypeError, ValueError):
        return round(float(default), 4)


def accept_chunk_audit(
    audit: dict[str, Any],
    *,
    summary: Any,
    customer_settlements: list[Any],
) -> dict[str, Any]:
    data = dict(audit)
    data["status"] = "accepted"
    data["accepted"] = {
        "dishes_cooked": int(_item_value(summary, "dishes_cooked") or 0),
        "served_customers": int(_item_value(summary, "served_customers") or 0),
        "ingredients_spent": dict(_item_value(summary, "ingredients_spent") or {}),
        "berries_earned": dict(_item_value(summary, "berries_earned") or {}),
        "bond_bonus_berries": dict(_item_value(summary, "bond_bonus_berries") or {}),
        "bond_bonus_berries_by_source": dict(_item_value(summary, "bond_bonus_berries_by_source") or {}),
        "delivery_orders_completed": int(_item_value(summary, "delivery_orders_completed") or 0),
        "recruit_affection_gain": int(_item_value(summary, "recruit_affection_gain") or 0),
        "evolution_affection_gain": int(_item_value(summary, "evolution_affection_gain") or 0),
        "customer_settlement_count": len(customer_settlements),
        "settled_customer_ids": [
            str(_item_value(item, "customer_id") or "")
            for item in customer_settlements
            if _item_value(item, "customer_id")
        ],
    }
    return data


def reject_chunk_audit(audit: dict[str, Any], reason: str) -> dict[str, Any]:
    data = dict(audit)
    data["status"] = "rejected"
    data["rejection_reason"] = reason
    return data


def build_finish_audit(
    *,
    final_game_hour: float,
    last_confirmed_game_hour: float,
    last_confirmed_chunk: int,
    expired_pending_count: int,
    status_before: str,
    finished_at: datetime,
) -> dict[str, Any]:
    return {
        "version": 1,
        "status_before": status_before,
        "final_game_hour": round(float(final_game_hour), 4),
        "last_confirmed_game_hour": round(float(last_confirmed_game_hour), 4),
        "last_confirmed_chunk": int(last_confirmed_chunk),
        "expired_pending_count": int(expired_pending_count),
        "finished_at": finished_at.isoformat(timespec="seconds"),
        "simulation": {
            "status": "accepted",
            "expired_pending_count": int(expired_pending_count),
        },
    }


def settlement_difference(
    stored: dict[str, list[dict[str, Any]]],
    incoming: dict[str, list[dict[str, Any]]],
    *,
    tolerance_hours: float,
) -> str | None:
    for key, time_field in (
        ("cooked_dishes", "cooked_game_hour"),
        ("served_customers", "served_game_hour"),
        ("expired_customers", "expired_game_hour"),
    ):
        left_items = list(stored.get(key) or [])
        right_items = list(incoming.get(key) or [])
        if len(left_items) != len(right_items):
            return f"{key} count changed stored={len(left_items)} incoming={len(right_items)}"
        for left, right in zip(left_items, right_items, strict=False):
            reason = _settlement_item_difference(left, right, time_field, tolerance_hours)
            if reason:
                return f"{key} changed: {reason}; stored={_compact_item(left)} incoming={_compact_item(right)}"
    return None


def _settlement_item_difference(
    left: dict[str, Any],
    right: dict[str, Any],
    time_field: str,
    tolerance_hours: float,
) -> str | None:
    for key, value in left.items():
        if key == time_field:
            continue
        if right.get(key) != value:
            return f"{key} {value!r}->{right.get(key)!r}"
    left_time = left.get(time_field)
    right_time = right.get(time_field)
    if left_time is None or right_time is None:
        if left_time is right_time:
            return None
        return f"{time_field} {left_time!r}->{right_time!r}"
    if abs(float(left_time) - float(right_time)) > tolerance_hours:
        return f"{time_field} {left_time}->{right_time}"
    return None


def _payload_list(payload: Any, key: str) -> list[Any]:
    value = _payload_value(payload, key)
    return list(value or [])


def _payload_value(payload: Any, key: str) -> Any:
    if isinstance(payload, dict):
        return payload.get(key)
    return getattr(payload, key, None)


def _item_value(item: Any, key: str) -> Any:
    if isinstance(item, dict):
        return item.get(key)
    return getattr(item, key, None)


def _speed_segments(payload: Any) -> list[dict[str, Any]]:
    result: list[dict[str, Any]] = []
    for item in _payload_list(payload, "speed_segments"):
        result.append(
            {
                "real_seconds": round(float(_item_value(item, "real_seconds") or 0.0), 4),
                "speed": int(_item_value(item, "speed") or 0),
            }
        )
    return result


def _duplicate_ids(ids: list[str]) -> list[str]:
    counts = Counter(ids)
    return [item for item, count in counts.items() if item and count > 1]


def _compact_item(item: dict[str, Any]) -> dict[str, Any]:
    return {key: item.get(key) for key in sorted(item.keys()) if item.get(key) not in (None, "")}


def _validate_cook_event(
    *,
    event: dict[str, Any],
    customer_id: str,
    dish_id: str,
    cooked_at: float,
    payload_from: float,
    payload_to: float,
    recipes: dict[str, dict[str, int]],
    inventory: dict[str, int],
    tolerance_hours: float,
) -> str | None:
    arrival = float(event.get("arrival_game_hour", 0.0))
    if arrival > cooked_at + tolerance_hours:
        return f"顾客尚未到达，不能制作: {customer_id}"
    if cooked_at < payload_from - tolerance_hours or cooked_at > payload_to + tolerance_hours:
        return f"制作时间不在当前营业段内: {customer_id}"
    if not _event_wants_dish(event, dish_id):
        return f"制作菜品不在顾客想吃列表中: {customer_id}"
    recipe = recipes.get(dish_id)
    if recipe is None:
        return f"未知菜品: {dish_id}"
    missing = _missing_ingredients(inventory, recipe)
    if missing:
        return f"本段食材不足，无法开始制作: {customer_id} 缺 {','.join(missing)}"
    return None


def _validate_served_event_static(
    *,
    event: dict[str, Any],
    customer_id: str,
    dish_id: str,
    served_at: float,
    payload_from: float,
    payload_to: float,
    tolerance_hours: float,
) -> str | None:
    arrival = float(event.get("arrival_game_hour", 0.0))
    if arrival > served_at + tolerance_hours:
        return f"顾客尚未到达，不能服务: {customer_id}"
    if served_at < payload_from - tolerance_hours or served_at > payload_to + tolerance_hours:
        return f"服务时间不在当前营业段内: {customer_id}"
    if not _event_wants_dish(event, dish_id):
        return f"出餐不在顾客想吃列表中: {customer_id}"
    return None


def _event_wants_dish(event: dict[str, Any], dish_id: str) -> bool:
    for item in event.get("wants") or []:
        if _item_value(item, "dish_id") == dish_id:
            return True
    return False


def customer_has_craftable_wanted_dish(
    event: dict[str, Any],
    inventory: dict[str, int],
    recipes: dict[str, dict[str, int]],
) -> bool:
    for item in event.get("wants") or []:
        dish_id = str(_item_value(item, "dish_id") or "")
        recipe = recipes.get(dish_id)
        if recipe is not None and not _missing_ingredients(inventory, recipe):
            return True
    return False


def _missing_ingredients(inventory: dict[str, int], recipe: dict[str, int]) -> list[str]:
    result: list[str] = []
    for ingredient, count in recipe.items():
        if int(inventory.get(ingredient, 0)) < int(count):
            result.append(f"{ingredient}×{int(count) - int(inventory.get(ingredient, 0))}")
    return result


def _cook_duration_for_event(
    *,
    event: dict[str, Any],
    session_id: str,
    customer_id: str,
    dish_id: str,
    bond_modifiers: dict[str, Any],
    default_cook_duration: float,
    seconds_per_game_hour: float,
) -> float:
    duration = default_cook_duration
    if str(event.get("cook_source") or "staff") == "auto":
        try:
            auto_seconds = float(bond_modifiers.get("auto_kitchen_base_cook_seconds", 0.0) or 0.0)
        except (TypeError, ValueError):
            auto_seconds = 0.0
        if auto_seconds > 0:
            duration = (
                auto_seconds
                * float(bond_modifiers.get("cook_time_multiplier", 1.0) or 1.0)
                * float(bond_modifiers.get("zapdos_cook_time_multiplier", 1.0) or 1.0)
            ) / max(0.01, seconds_per_game_hour)
    elif bool(event.get("mewtwo_cook_boost_applied", False)):
        duration *= float(bond_modifiers.get("mewtwo_task_time_multiplier", 1.0) or 1.0)
    if event.get("cooked_dish_id"):
        return 0.0 if bool(event.get("instant_cook_applied", False)) else duration
    chance = _chance_value(bond_modifiers.get("instant_cook_chance", 0.0))
    hit, _ = bond_effects.deterministic_chance_hit(
        session_id=session_id,
        customer_id=customer_id,
        dish_id=dish_id,
        effect_key=bond_effects.ELECTRIC_INSTANT_COOK,
        chance=chance,
    )
    return 0.0 if hit else duration


def _poison_refund_applies(
    session_id: str,
    customer_id: str,
    dish_id: str,
    bond_modifiers: dict[str, Any],
) -> bool:
    chance = _chance_value(bond_modifiers.get("ingredient_refund_chance", 0.0))
    hit, _ = bond_effects.deterministic_chance_hit(
        session_id=session_id,
        customer_id=customer_id,
        dish_id=dish_id,
        effect_key=bond_effects.POISON_INGREDIENT_REFUND,
        chance=chance,
    )
    return hit


def _chance_value(value: Any) -> float:
    try:
        return max(0.0, min(1.0, float(value or 0.0)))
    except (TypeError, ValueError):
        return 0.0


def _worker_id_from_item(item: Any, key: str) -> int | None:
    try:
        worker_id = int(_item_value(item, key) or 0)
    except (TypeError, ValueError):
        return None
    return worker_id if worker_id > 0 else None


def _service_duration_for_worker(
    *,
    roster: list[dict[str, Any]],
    worker_id: int | None,
    bond_modifiers: dict[str, Any],
    base_seconds: float,
    multiplier_key: str,
    psychic_seconds_key: str,
    default_duration: float,
    seconds_per_game_hour: float,
    mewtwo_boost_applied: bool = False,
) -> float:
    if worker_id is None:
        return default_duration
    base = float(base_seconds)
    if _roster_worker_has_type(roster, worker_id, "超能力"):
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
        multiplier *= float(bond_modifiers.get("mewtwo_task_time_multiplier", 1.0) or 1.0)
    efficiency = _worker_efficiency(roster, worker_id)
    return (max(0.05, base * max(0.0, multiplier)) / max(0.1, efficiency)) / seconds_per_game_hour


def _roster_worker_has_type(roster: list[dict[str, Any]], worker_id: int | None, type_name: str) -> bool:
    if worker_id is None:
        return False
    for item in roster:
        try:
            if int(item.get("id")) != int(worker_id):
                continue
        except (TypeError, ValueError):
            continue
        return str(type_name) in _roster_type_set(item)
    return False


def _roster_type_set(item: dict[str, Any]) -> set[str]:
    values: set[str] = set()
    for key in ("types", "effective_types"):
        for value in item.get(key) or []:
            if value:
                values.add(str(value))
    return values


def _worker_efficiency(roster: list[dict[str, Any]], worker_id: int | None) -> float:
    if worker_id is None:
        return 1.0
    for item in roster:
        try:
            if int(item.get("id")) == int(worker_id):
                return _item_worker_efficiency(item)
        except (TypeError, ValueError):
            continue
    return 1.0


def _spend_recipe(inventory: dict[str, int], recipe: dict[str, int], result: dict[str, Any]) -> None:
    required = result.setdefault("resources", {}).setdefault("ingredients_required", {})
    for ingredient, count in recipe.items():
        inventory[ingredient] = int(inventory.get(ingredient, 0)) - int(count)
        required[ingredient] = int(required.get(ingredient, 0)) + int(count)


def _record_refunded_recipe(recipe: dict[str, int], result: dict[str, Any]) -> None:
    refunded = result.setdefault("resources", {}).setdefault("ingredients_refunded", {})
    for ingredient, count in recipe.items():
        refunded[ingredient] = int(refunded.get(ingredient, 0)) + int(count)


def _append_interval(
    intervals: list[dict[str, Any]],
    start: float,
    end: float,
    customer_id: str,
    *,
    from_hour: float,
    to_hour: float,
) -> None:
    if end <= from_hour or start >= to_hour:
        return
    clipped_start = max(float(start), from_hour)
    clipped_end = min(float(end), to_hour)
    if clipped_end <= clipped_start:
        return
    intervals.append(
        {
            "customer_id": customer_id,
            "start": round(clipped_start, 4),
            "end": round(clipped_end, 4),
        }
    )


def _peak_concurrency(intervals: list[dict[str, Any]]) -> tuple[int, list[str]]:
    events: list[tuple[float, int, str]] = []
    for interval in intervals:
        start = float(interval.get("start", 0.0))
        end = float(interval.get("end", 0.0))
        customer_id = str(interval.get("customer_id") or "")
        events.append((start, 1, customer_id))
        events.append((end, -1, customer_id))
    # End events first at the same timestamp, so a worker/seat freed at t can be
    # reused by a job starting at t.
    events.sort(key=lambda item: (item[0], item[1]))
    active: set[str] = set()
    peak = 0
    peak_ids: list[str] = []
    for _, delta, customer_id in events:
        if delta < 0:
            active.discard(customer_id)
        else:
            active.add(customer_id)
            if len(active) > peak:
                peak = len(active)
                peak_ids = sorted(active)
    return peak, peak_ids


def _compact_intervals(intervals: list[dict[str, Any]]) -> list[dict[str, Any]]:
    return [
        {
            "customer_id": str(item.get("customer_id") or ""),
            "start": round(float(item.get("start", 0.0)), 4),
            "end": round(float(item.get("end", 0.0)), 4),
        }
        for item in intervals
    ]


def _role_efficiency(roster: list[dict[str, Any]], role: str) -> float:
    return sum(_item_worker_efficiency(item, role) for item in roster if item.get("staff_role") == role)


def _role_best_efficiency(roster: list[dict[str, Any]], role: str) -> float:
    values = [_item_worker_efficiency(item, role) for item in roster if item.get("staff_role") == role]
    return max(values) if values else 1.0


def _item_worker_efficiency(item: dict[str, Any], role: str | None = None) -> float:
    resolved_role = role or str(item.get("staff_role") or "")
    try:
        role_efficiency = max(0.1, float(item.get(f"{resolved_role}_efficiency", 1.0) or 1.0))
    except (TypeError, ValueError):
        role_efficiency = 1.0
    return role_efficiency * _stamina_efficiency(item)


def _stamina_efficiency(item: dict[str, Any]) -> float:
    try:
        stamina = float(item.get("stamina") or 0.0)
    except (TypeError, ValueError):
        stamina = 0.0
    try:
        max_stamina = max(1.0, float(item.get("max_stamina") or 1.0))
    except (TypeError, ValueError):
        max_stamina = 1.0
    if stamina <= 0 or stamina / max_stamina <= LOW_STAMINA_RATIO:
        return LOW_STAMINA_EFFICIENCY
    return 1.0


def _reject(result: dict[str, Any], reason: str) -> dict[str, Any]:
    data = dict(result)
    data["status"] = "rejected"
    data["rejection_reason"] = reason
    return data


def _time_or_zero(value: Any) -> float:
    try:
        return float(value)
    except (TypeError, ValueError):
        return 0.0
