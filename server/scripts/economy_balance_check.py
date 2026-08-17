"""P5-5g-3 economy and cadence regression checks."""

from __future__ import annotations

import argparse
import heapq
import random
import statistics
import sys
from pathlib import Path
from types import SimpleNamespace

SERVER_DIR = Path(__file__).resolve().parents[1]
if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))

from app.services import (  # noqa: E402
    business_session,
    customer_difficulty,
    dish_catalog,
    dish_economy,
    game_rules,
    pokemon_catalog,
    pokemon_species_stats,
)


REPRESENTATIVE_STAGE_BERRY = {
    1: (0, "橙橙果"),
    2: (1, "苹野果"),
    3: (2, "木子果"),
    4: (2, "木子果"),
    5: (4, "文柚果"),
}
EXPECTED_MEDIAN_QTY = {
    1: (3, 5),
    2: (4, 7),
    3: (5, 8),
    4: (7, 10),
    5: (17, 39),
}


def _dish_checks() -> list[str]:
    errors: list[str] = []
    snapshot = dish_economy.dish_economy_snapshot(5, allow_secret=True)
    average_profits: list[float] = []
    print("dish economy (score=7, no optional bonuses)")
    for tier, dishes in dish_catalog.DISHES_BY_TIER.items():
        stage, berry = REPRESENTATIVE_STAGE_BERRY[tier]
        quantities: list[int] = []
        profits: list[int] = []
        for dish_id, _ in dishes:
            low = _settlement(snapshot, dish_id, berry, stage, 3)
            neutral = _settlement(snapshot, dish_id, berry, stage, 7)
            if low["paid_coin_value"] < low["recipe_cost_coins"]:
                errors.append(f"{dish_id}: lowest rating does not recover recipe cost")
            quantities.append(int(neutral["berry_qty"]))
            profits.append(int(neutral["estimated_profit_coins"]))
        median_qty = float(statistics.median(quantities))
        average_profit = statistics.mean(profits)
        average_profits.append(average_profit)
        low_qty, high_qty = EXPECTED_MEDIAN_QTY[tier]
        if not low_qty <= median_qty <= high_qty:
            errors.append(f"T{tier}: median berry quantity {median_qty:g} outside {low_qty}-{high_qty}")
        print(f"  T{tier}: median berries={median_qty:g}, average profit={average_profit:.1f} coins")
    if any(right <= left for left, right in zip(average_profits, average_profits[1:])):
        errors.append(f"tier average profits are not strictly increasing: {average_profits}")
    return errors


def _settlement(snapshot: dict, dish_id: str, berry: str, stage: int, score: int) -> dict:
    return dish_economy.cost_profit_breakdown(
        dish_id=dish_id,
        berry=berry,
        customer_stage=stage,
        natural_base_score=score,
        effective_base_score=score,
        chain_multiplier=1.0,
        berry_multiplier=1.0,
        daily_special_multiplier=1.0,
        diversity_multiplier=1.0,
        dragon_multiplier=1.0,
        moltres_multiplier=1.0,
        economy_snapshot=snapshot,
    )


def _arrival_checks(seed_count: int) -> list[str]:
    errors: list[str] = []
    rules = game_rules.get_game_rules()
    expected = {1: (55, 70), 6: (85, 105), 13: (145, 170)}
    print(f"arrival cadence ({seed_count} seeds)")
    for level_number, bounds in expected.items():
        level = rules.restaurant.levels[level_number - 1]
        counts = [
            business_session._expected_arrivals(
                8.0,
                20.0,
                level.model_dump(mode="json"),
                {},
                random.Random(seed),
            )
            for seed in range(seed_count)
        ]
        mean_count = statistics.mean(counts)
        if not bounds[0] <= mean_count <= bounds[1]:
            errors.append(f"Lv{level_number}: mean arrivals {mean_count:.1f} outside {bounds}")
        off_peak, rush = _estimated_occupancy(level, seed_count)
        if not 0.30 <= off_peak <= 0.60:
            errors.append(f"Lv{level_number}: estimated off-peak occupancy {off_peak:.1%} outside guardrail")
        if not 0.80 <= rush <= 1.0:
            errors.append(f"Lv{level_number}: estimated rush occupancy {rush:.1%} outside guardrail")
        print(f"  Lv{level_number}: arrivals={mean_count:.1f}, off-peak={off_peak:.0%}, rush={rush:.0%}")

    master = rules.restaurant.levels[-1].model_dump(mode="json")
    extreme_counts = [
        business_session._expected_arrivals(
            8.0,
            24.0,
            master,
            {"customer_interval_multiplier": 0.5},
            random.Random(seed),
        )
        for seed in range(seed_count)
    ]
    if max(extreme_counts) > 420:
        errors.append(f"Master insect/ghost extreme arrivals exceed 420: {max(extreme_counts)}")
    extreme_off_peak, extreme_rush = _estimated_occupancy(
        rules.restaurant.levels[-1],
        seed_count,
        end_hour=24.0,
        interval_multiplier=0.5,
        seat_capacity_bonus=5,
    )
    print(
        f"  extreme 08-24: mean={statistics.mean(extreme_counts):.1f}, max={max(extreme_counts)}, "
        f"ground-seat occupancy={extreme_off_peak:.0%}/{extreme_rush:.0%}"
    )
    return errors


def _estimated_occupancy(
    level,
    seed_count: int,
    *,
    end_hour: float = 20.0,
    interval_multiplier: float = 1.0,
    seat_capacity_bonus: int = 0,
) -> tuple[float, float]:
    off_peak: list[float] = []
    rush: list[float] = []
    effective_interval_multiplier = max(
        0.20,
        float(level.customer_interval_multiplier) * max(0.0, float(interval_multiplier)),
    )
    seat_capacity = max(1, int(level.seat_capacity) + max(0, int(seat_capacity_bonus)))
    for seed in range(seed_count):
        rng = random.Random(
            f"occupancy:{level.level}:{end_hour}:{interval_multiplier}:{seat_capacity_bonus}:{seed}"
        )
        cursor = 8.0
        occupied_until: list[float] = []
        while cursor < end_hour:
            window_end, low, high = business_session._arrival_interval_window(cursor, end_hour)
            cursor += rng.uniform(low, high) * effective_interval_multiplier / business_session.SECONDS_PER_GAME_HOUR
            if cursor >= window_end:
                continue
            while occupied_until and occupied_until[0] <= cursor:
                heapq.heappop(occupied_until)
            is_rush = 11.5 <= cursor < 13.5 or 17.0 <= cursor < 19.5
            # Rush periods include more queue/hand-off delay than off-peak service.
            residence_seconds = 24.0 if is_rush else 21.5
            if len(occupied_until) < seat_capacity:
                heapq.heappush(
                    occupied_until,
                    cursor + residence_seconds / business_session.SECONDS_PER_GAME_HOUR,
                )
            ratio = len(occupied_until) / seat_capacity
            if is_rush:
                rush.append(ratio)
            else:
                off_peak.append(ratio)
    return statistics.mean(off_peak), statistics.mean(rush)


def _patience_checks() -> list[str]:
    errors: list[str] = []
    species = list(pokemon_catalog.SPECIES_BY_ID.values())
    distributions: dict[int, dict[int, int]] = {}
    for queue_seconds in (0, 4, 10):
        scores: list[int] = []
        for item in species:
            difficulty = customer_difficulty.build_customer_difficulty(item)
            spent = 5.0 + queue_seconds
            remaining = max(0.0, (difficulty.rating_patience_seconds - spent) / difficulty.rating_patience_seconds)
            scores.append(
                customer_difficulty.speed_score_from_ratio(
                    remaining,
                    green_threshold=difficulty.rating_green_threshold,
                    yellow_threshold=difficulty.rating_yellow_threshold,
                )
            )
        distributions[queue_seconds] = {score: scores.count(score) for score in (5, 3, 1)}
    if distributions[0][5] != len(species):
        errors.append("immediate five-second cooking should remain a good rating")
    four_second_good_rate = distributions[4][5] / len(species)
    if not 0.20 <= four_second_good_rate <= 0.50:
        errors.append(f"four-second queue good-rating rate outside guardrail: {four_second_good_rate:.1%}")
    if distributions[10][1] <= 0:
        errors.append("ten-second queue should produce bad ratings")
    print(f"patience proxy: {distributions}")
    return errors


def _staff_checks() -> list[str]:
    errors: list[str] = []
    efficiencies: list[float] = []
    for species in pokemon_catalog.SPECIES_BY_ID.values():
        chef_score, waiter_score = pokemon_species_stats.staff_role_scores(species)
        for score in (chef_score, waiter_score):
            efficiency = pokemon_species_stats.staff_role_efficiency(score)
            efficiencies.append(efficiency)
            if not 0.8 <= efficiency <= 1.2:
                errors.append(f"role efficiency outside 0.8-1.2: score={score}, efficiency={efficiency}")
    if pokemon_species_stats.staff_role_efficiency(300) <= pokemon_species_stats.staff_role_efficiency(120):
        errors.append("role efficiency should increase with role score")

    roster = [
        {
            "id": 1,
            "staff_role": "chef",
            "stamina": 100.0,
            "max_stamina": 100.0,
            "chef_efficiency": 1.2,
            "waiter_efficiency": 1.0,
            "types": [],
            "effective_types": [],
        }
    ]
    cooked = [
        SimpleNamespace(
            customer_id=f"c{i:04d}",
            cooked_game_hour=8.0 + i * 0.001,
            cook_source="staff",
            worker_id=1,
        )
        for i in range(45)
    ]
    task_efficiencies = business_session._task_worker_efficiencies_for_chunk(
        row=SimpleNamespace(server_state={}),
        roster=roster,
        bond_modifiers={},
        cooked_payload=cooked,
        served_payload=[],
    )
    if task_efficiencies.get("cook:c0043") != 1.2:
        errors.append("worker should remain at full speed while starting above 5% projected stamina")
    if task_efficiencies.get("cook:c0044") != 0.6:
        errors.append("worker should enter half speed when starting at or below 5% projected stamina")
    print(
        "staff efficiency: "
        f"range={min(efficiencies):.3f}-{max(efficiencies):.3f}, "
        f"threshold={task_efficiencies.get('cook:c0043'):.2f}->{task_efficiencies.get('cook:c0044'):.2f}"
    )
    return errors


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="return non-zero when a guardrail fails")
    parser.add_argument("--seeds", type=int, default=200)
    args = parser.parse_args()
    errors = _dish_checks() + _arrival_checks(max(200, args.seeds)) + _patience_checks() + _staff_checks()
    if errors:
        print("economy balance warnings:")
        for error in errors:
            print(f"  - {error}")
        return 1 if args.check else 0
    print("economy balance checks passed")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
