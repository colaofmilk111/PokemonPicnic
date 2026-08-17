#!/usr/bin/env python3
"""Focused, database-free checks for P5-5h-4 bond runtime rules."""

from __future__ import annotations

import sys
from pathlib import Path
from types import SimpleNamespace

from fastapi import HTTPException

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from app.schemas.game_p5 import (  # noqa: E402
    BondModifiersOut,
    BusinessChunkRequest,
    BusinessCustomerServiceResult,
    BusinessDishCookResult,
    BusinessFinishRequest,
    BusinessSpeedSegment,
    BusinessSnapshot,
    RestaurantProgressOut,
)
from app.services import business_session, business_simulator, dish_catalog, pokemon_bonds, pokemon_catalog  # noqa: E402


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def progress() -> RestaurantProgressOut:
    return RestaurantProgressOut(
        level=1,
        level_name="Lv1",
        registered_species_count=1,
        total_species=151,
        max_dish_tier=1,
        unlocked_species_ids=["0010"],
        unlocked_species_count=1,
        unlocked_base_species_limit=151,
        unlocked_stage1_species_limit=151,
        unlocked_stage2_species_limit=151,
        area_name="测试区",
        seat_capacity=5,
        customer_interval_multiplier=1.0,
        active_roster_limit=3,
    )


def snapshot(modifiers: BondModifiersOut, roster: list[dict] | None = None) -> BusinessSnapshot:
    species = pokemon_catalog.get_species("0010")
    ingredients = {
        ingredient: 999
        for recipe in dish_catalog.RECIPES.values()
        for ingredient in recipe
    }
    return BusinessSnapshot(
        day=1,
        start_game_hour=8.0,
        active_roster=roster or [],
        restaurant_progress=progress(),
        unlocked_species=[species],
        bond_modifiers=modifiers,
        ingredients=ingredients,
        rules_version="h4-check",
    )


def check_modifier_values() -> None:
    modifiers = pokemon_bonds._default_modifiers()
    require(pokemon_bonds._apply_bond_effect(modifiers, "地面", 4) == "餐位 +5", "ground level 4")
    require(modifiers["seat_capacity_bonus"] == 5, "ground seat bonus")
    require(pokemon_bonds._apply_bond_effect(modifiers, "幽灵", 3) == "营业延长至 24:00", "ghost level 3")
    require(modifiers["business_end_game_hour"] == 24.0, "ghost closing hour")
    require(pokemon_bonds._apply_bond_effect(modifiers, "钢", 3) == "自动厨房槽 +5", "steel level 3")
    require(modifiers["auto_kitchen_slots"] == 5, "steel slots")
    virtual_speed = dict(modifiers)
    pokemon_bonds._configure_auto_kitchen_speed(virtual_speed, [SimpleNamespace(species_id="0132")])
    require(abs(virtual_speed["auto_kitchen_base_cook_seconds"] - 7.7778) < 0.0001, "virtual steel speed")
    magneton_speed = dict(modifiers)
    pokemon_bonds._configure_auto_kitchen_speed(magneton_speed, [SimpleNamespace(species_id="0082")])
    require(abs(magneton_speed["auto_kitchen_base_cook_seconds"] - 5.0) < 0.0001, "magneton auto speed")


def check_fairy_retention_closing_boundary() -> None:
    modifiers = BondModifiersOut(
        prevent_patience_expire=True,
        business_end_game_hour=20.0,
    )
    modifier_data = modifiers.model_dump(mode="json")
    require(
        business_simulator.fairy_retention_blocks_expiry(modifier_data, 19.5),
        "fairy retention must block patience expiry during business",
    )
    require(
        not business_simulator.fairy_retention_blocks_expiry(modifier_data, 20.0),
        "fairy retention must release pending customers at closing",
    )
    require(
        not business_simulator.fairy_retention_blocks_expiry(
            modifier_data,
            19.5,
            has_craftable_wanted_dish=False,
        ),
        "fairy retention must release customers when every wanted dish lacks ingredients",
    )

    snap = snapshot(modifiers)
    timeline = [
        {
            "customer_id": "fairy-closing",
            "arrival_game_hour": 19.0,
            "patience_seconds": 1.0,
            "wants": [{"dish_id": "jam_toast"}],
            "status": "pending",
        }
    ]
    payload = {
        "session_id": "fairy-closing-check",
        "from_game_hour": 19.5,
        "to_game_hour": 20.0,
        "cooked_dishes": [],
        "served_customers": [],
        "expired_customers": [
            {"customer_id": "fairy-closing", "expired_game_hour": 20.0}
        ],
    }
    simulation = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=timeline,
        payload=payload,
        ingredients=snap.ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(simulation["status"] == "accepted", "fairy closing expiry must be accepted")
    require(
        simulation["accepted"]["expired_customer_ids"] == ["fairy-closing"],
        "fairy closing expiry must be recorded",
    )

    shortage_timeline = [
        {
            "customer_id": "fairy-shortage",
            "arrival_game_hour": 8.0,
            "patience_seconds": 1.0,
            "wants": [{"dish_id": "jam_toast"}],
            "status": "pending",
        }
    ]
    shortage_payload = {
        "session_id": "fairy-shortage-check",
        "from_game_hour": 8.0,
        "to_game_hour": 8.5,
        "cooked_dishes": [],
        "served_customers": [],
        "expired_customers": [
            {"customer_id": "fairy-shortage", "expired_game_hour": 8.5}
        ],
    }
    retained = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=shortage_timeline,
        payload=shortage_payload,
        ingredients=snap.ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(
        retained["accepted"]["expired_customer_ids"] == [],
        "fairy retention must still block expiry when a wanted dish is craftable",
    )
    released = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=shortage_timeline,
        payload=shortage_payload,
        ingredients={},
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(released["status"] == "accepted", "fairy shortage expiry must be accepted")
    require(
        released["accepted"]["expired_customer_ids"] == ["fairy-shortage"],
        "fairy shortage expiry must be recorded",
    )


def check_ghost_timeline_and_delivery() -> None:
    modifiers = BondModifiersOut(
        business_end_game_hour=21.0,
        delivery_interval_game_hours=1.0,
    )
    snap = snapshot(modifiers)
    timeline = business_session._generate_customer_timeline(12345, snap)
    require(timeline, "ghost timeline should not be empty")
    require(any(item.arrival_game_hour > 20.0 for item in timeline), "ghost should generate post-20 customers")
    require(all(item.arrival_game_hour < 21.0 for item in timeline), "ghost timeline must stop at snapshot end")
    orders = business_session._generate_delivery_orders(12345, snap)
    require(any(item.trigger_game_hour >= 20.0 for item in orders), "delivery timeline should extend past 20")
    require(all(item.trigger_game_hour < 21.0 for item in orders), "delivery timeline must stop at snapshot end")


def check_ground_and_auto_kitchen() -> None:
    modifiers = BondModifiersOut(
        seat_capacity_bonus=5,
        auto_kitchen_slots=2,
        auto_kitchen_base_cook_seconds=7.7778,
        zapdos_cook_time_multiplier=0.5,
    )
    roster = [{"id": 1, "staff_role": "waiter", "efficiency_multiplier": 1.0}]
    snap = snapshot(modifiers, roster)
    business_session._ensure_required_business_staff(snap)
    payload = {
        "session_id": "h4-check",
        "from_game_hour": 8.0,
        "to_game_hour": 8.5,
        "cooked_dishes": [],
        "served_customers": [],
        "expired_customers": [],
    }
    audit = business_simulator.build_chunk_audit(
        snapshot=snap.model_dump(mode="json"),
        timeline=[],
        payload=payload,
        equivalent_seconds=15.0,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        base_eating_seconds=11.0,
        tolerance_hours=0.02,
    )
    require(audit["capacity"]["seat_capacity"] == 10, "ground effective seats")
    require(audit["capacity"]["auto_kitchen_slots"] == 2, "auto kitchen audit slots")
    duration = business_simulator._cook_duration_for_event(
        event={"cook_source": "auto"},
        session_id="h4-check",
        customer_id="c1",
        dish_id="jam_toast",
        bond_modifiers=modifiers.model_dump(mode="json"),
        default_cook_duration=5.0 / 30.0,
        seconds_per_game_hour=30.0,
    )
    require(abs(duration - (7.7778 * 0.5 / 30.0)) < 0.00001, "auto kitchen zapdos duration")

    timeline = [
        {
            "customer_id": customer_id,
            "arrival_game_hour": 8.0,
            "patience_seconds": 24.0,
            "wants": [{"dish_id": "jam_toast"}],
            "status": "pending",
        }
        for customer_id in ("c1", "c2")
    ]
    conflicting_payload = {
        **payload,
        "to_game_hour": 8.25,
        "cooked_dishes": [
            {
                "customer_id": customer_id,
                "dish_id": "jam_toast",
                "cooked_game_hour": 8.01,
                "cook_source": "auto",
                "auto_slot_index": 0,
            }
            for customer_id in ("c1", "c2")
        ],
    }
    conflict = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=timeline,
        payload=conflicting_payload,
        ingredients=snap.ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(conflict["status"] == "rejected", "same auto slot overlap must be rejected")

    parallel_payload = dict(conflicting_payload)
    parallel_payload["cooked_dishes"] = [dict(item) for item in conflicting_payload["cooked_dishes"]]
    parallel_payload["cooked_dishes"][1]["auto_slot_index"] = 1
    parallel = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=timeline,
        payload=parallel_payload,
        ingredients=snap.ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(parallel["status"] == "accepted", "different auto slots should run in parallel")
    require(parallel["capacity"]["auto_cook_peak"] == 2, "auto slot concurrency audit")

    adjacent_payload = dict(conflicting_payload)
    adjacent_payload["cooked_dishes"] = [dict(item) for item in conflicting_payload["cooked_dishes"]]
    adjacent_start = float(adjacent_payload["cooked_dishes"][0]["cooked_game_hour"]) + duration
    adjacent_payload["cooked_dishes"][1]["cooked_game_hour"] = adjacent_start
    adjacent = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=timeline,
        payload=adjacent_payload,
        ingredients=snap.ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(adjacent["status"] == "accepted", "same auto slot must allow strictly adjacent jobs")
    require(adjacent["capacity"]["auto_cook_peak"] == 1, "adjacent auto slot jobs must not overlap")

    slight_overlap_payload = dict(adjacent_payload)
    slight_overlap_payload["cooked_dishes"] = [dict(item) for item in adjacent_payload["cooked_dishes"]]
    slight_overlap_payload["cooked_dishes"][1]["cooked_game_hour"] = adjacent_start - 0.0002
    slight_overlap = business_simulator.simulate_chunk(
        snapshot=snap.model_dump(mode="json"),
        timeline=timeline,
        payload=slight_overlap_payload,
        ingredients=snap.ingredients,
        recipes=dish_catalog.RECIPES,
        base_cook_seconds=5.0,
        base_serve_seconds=2.0,
        base_clear_seconds=2.0,
        min_eating_seconds=8.0,
        seconds_per_game_hour=30.0,
        tolerance_hours=0.02,
    )
    require(slight_overlap["status"] == "rejected", "same auto slot must reject a small real overlap")
    require(
        "自动厨房同一槽位并发冲突" in slight_overlap.get("rejection_reason", ""),
        "small auto slot overlap must use the slot conflict rejection",
    )


def check_legendary_effects_and_rounding() -> None:
    modifiers = pokemon_bonds._default_modifiers()
    rows = [
        SimpleNamespace(species_id="0144"),
        SimpleNamespace(species_id="0145"),
        SimpleNamespace(species_id="0146"),
        SimpleNamespace(species_id="0150"),
    ]
    pokemon_bonds._apply_special_species_effects(modifiers, rows)
    require(modifiers["articuno_best_rating"], "articuno rating")
    require(not modifiers["prevent_patience_expire"], "articuno must not prevent leaving")
    require(modifiers["zapdos_cook_time_multiplier"] == 0.5, "zapdos multiplier")
    require(modifiers["moltres_berry_multiplier"] == 1.4, "moltres multiplier")
    require(modifiers["mewtwo_stamina_threshold"] == 0.7, "mewtwo threshold")
    breakdown = business_session._legendary_berry_breakdown(
        natural_base_score=5,
        effective_base_score=7,
        base_multiplier=1.0,
        dragon_multiplier=1.5,
        moltres_multiplier=1.4,
    )
    require(breakdown["final"] == 15, "combined legendary rounding")
    require(
        breakdown["articuno_bonus"] + breakdown["dragon_bonus"] + breakdown["moltres_bonus"]
        == breakdown["final"] - breakdown["natural"],
        "legendary bonus attribution must not overlap",
    )


def check_mewtwo_threshold_order() -> None:
    roster = [
        {"id": 1, "species_id": "0001", "stamina": 80.0, "max_stamina": 100.0, "types": ["草"]},
        {"id": 2, "species_id": "0004", "stamina": 80.0, "max_stamina": 100.0, "types": ["火"]},
    ]
    cooked = [
        SimpleNamespace(cook_source="staff", worker_id=worker, cooked_game_hour=8.0 + index * 0.01, customer_id=f"c{index}")
        for index, worker in enumerate((1, 2, 1, 2, 1), start=1)
    ]
    effects = business_session._mewtwo_task_effects_for_chunk(
        row=SimpleNamespace(server_state={}),
        roster=roster,
        bond_modifiers={
            "mewtwo_stamina_threshold": 0.7,
            "mewtwo_task_time_multiplier": 0.5,
            "stamina_cost_multiplier": 1.0,
            "psychic_stamina_multiplier": 1.0,
        },
        cooked_payload=cooked,
        served_payload=[],
    )
    require(not effects["cook:c1"] and not effects["cook:c4"], "mewtwo must require strictly below 70 percent")
    require(effects["cook:c5"], "mewtwo should apply from the next task after all roster crosses threshold")


def check_old_snapshot_compatibility() -> None:
    data = snapshot(BondModifiersOut()).model_dump(mode="json")
    for key in (
        "seat_capacity_bonus",
        "business_end_game_hour",
        "auto_kitchen_slots",
        "auto_kitchen_base_cook_seconds",
        "articuno_best_rating",
        "zapdos_cook_time_multiplier",
        "moltres_berry_multiplier",
        "mewtwo_stamina_threshold",
        "mewtwo_task_time_multiplier",
    ):
        data["bond_modifiers"].pop(key, None)
    restored = BusinessSnapshot.model_validate(data)
    require(restored.bond_modifiers.business_end_game_hour == 20.0, "old snapshot closing default")
    require(restored.bond_modifiers.auto_kitchen_slots == 0, "old snapshot auto kitchen default")
    require(not restored.bond_modifiers.articuno_best_rating, "old snapshot legendary default")
    old_cook = BusinessDishCookResult.model_validate(
        {"customer_id": "c1", "dish_id": "jam_toast", "cooked_game_hour": 8.1, "worker_id": 1}
    )
    require(old_cook.cook_source == "staff" and old_cook.auto_slot_index is None, "old cook payload defaults")
    old_service = BusinessCustomerServiceResult.model_validate(
        {
            "customer_id": "c1",
            "dish_id": "jam_toast",
            "served_game_hour": 8.5,
            "speed_score": 5,
            "worker_id": 2,
            "clear_worker_id": 2,
        }
    )
    require(old_service.delivery_started_game_hour is None, "old service delivery timestamp default")
    require(old_service.clear_started_game_hour is None, "old service clear timestamp default")


def check_midnight_terminal_chunk() -> None:
    payload = BusinessChunkRequest(
        session_id="h4-midnight",
        chunk_index=7,
        from_game_hour=24.0,
        to_game_hour=24.0,
        real_elapsed_seconds=0.001,
        speed_segments=[BusinessSpeedSegment(real_seconds=0.001, speed=1)],
        previous_server_checksum="checksum",
        expired_customers=[{"customer_id": "c9", "expired_game_hour": 24.0}],
    )
    row = SimpleNamespace(
        checksum="checksum",
        last_confirmed_chunk=6,
        last_confirmed_game_hour=24.0,
        max_speed=3,
        snapshot={"bond_modifiers": {"business_end_game_hour": 24.0}},
    )
    business_session._validate_chunk_timeline(row, payload)
    row.snapshot = {"bond_modifiers": {"business_end_game_hour": 22.0}}
    try:
        business_session._validate_chunk_timeline(row, payload)
    except HTTPException:
        pass
    else:
        raise RuntimeError("zero-duration chunks must remain invalid before the 24:00 terminal boundary")


def check_finish_after_midnight_normalization() -> None:
    payload = BusinessFinishRequest(
        session_id="h4-midnight",
        final_game_hour=24.3871059,
        previous_server_checksum="checksum",
    )
    row = SimpleNamespace(last_confirmed_game_hour=24.0)
    require(
        business_session._normalized_finish_hour(row, payload.final_game_hour) == 24.0,
        "finish after midnight must normalize to the authoritative day boundary",
    )
    row.last_confirmed_game_hour = 20.5
    require(
        business_session._normalized_finish_hour(row, 20.0) == 20.5,
        "finish must not move before the last confirmed chunk",
    )


def main() -> int:
    check_modifier_values()
    check_fairy_retention_closing_boundary()
    check_ghost_timeline_and_delivery()
    check_ground_and_auto_kitchen()
    check_legendary_effects_and_rounding()
    check_mewtwo_threshold_order()
    check_old_snapshot_compatibility()
    check_midnight_terminal_chunk()
    check_finish_after_midnight_normalization()
    print("[PASS] P5-5h-4 focused bond checks completed")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
