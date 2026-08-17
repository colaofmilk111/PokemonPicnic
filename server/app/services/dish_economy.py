"""Dish economy, species affinity, and daily market helpers for P5-5g."""

from __future__ import annotations

import math
import random
from typing import Any

from app.services import dish_catalog, economy


LEGACY_VERSION = "p5-5g-v1"
VERSION = "p5-5g-v2"
SETTLEMENT_MODEL = "cost_profit_v2"
DAILY_SPECIAL_BONUS_MULTIPLIER = 1.12
NEW_DISH_BONUS_MULTIPLIER = 1.03
DIVERSITY_BONUS_STEPS: dict[int, float] = {
    3: 1.04,
    5: 1.08,
    8: 1.12,
}
TIER_PROFIT_RATES: dict[int, float] = {1: 0.30, 2: 0.40, 3: 0.55, 4: 0.70, 5: 0.90}
TIER_SERVICE_FEES: dict[int, int] = {1: 1, 2: 3, 3: 6, 4: 12, 5: 30}
CUSTOMER_STAGE_PROFIT_BONUS: dict[int, float] = {0: 0.0, 1: 0.05, 2: 0.10, 4: 0.25}
QUALITY_SCORE_MIN = 2
QUALITY_SCORE_MAX = 10
QUALITY_FACTOR_MIN = 0.125
MAX_PROFIT_MULTIPLIER = 3.5


DISH_ECONOMY: dict[str, dict[str, Any]] = {
    "boiled_egg": {"tags": ["simple", "protein"], "value_multiplier": 1.00, "risk": "stable", "description": "低成本稳定菜"},
    "lettuce_salad": {"tags": ["simple", "vegetable", "fresh"], "value_multiplier": 1.02, "risk": "stable", "description": "清爽蔬菜菜"},
    "butter_potato": {"tags": ["simple", "vegetable", "hearty"], "value_multiplier": 1.04, "risk": "stable", "description": "饱腹基础菜"},
    "jam_toast": {"tags": ["simple", "grain", "fruit", "sweet"], "value_multiplier": 1.03, "risk": "stable", "description": "甜口主食"},
    "salt_noodle": {"tags": ["simple", "grain", "hearty"], "value_multiplier": 1.04, "risk": "stable", "description": "便宜饱腹菜"},
    "pan_fried_bacon": {"tags": ["simple", "meat", "hearty"], "value_multiplier": 1.06, "risk": "stable", "description": "肉类基础菜"},
    "apple_slice": {"tags": ["simple", "fruit", "fresh", "dairy"], "value_multiplier": 1.05, "risk": "stable", "description": "清甜水果菜"},
    "yogurt_cup": {"tags": ["simple", "fruit", "dairy", "fresh"], "value_multiplier": 1.05, "risk": "stable", "description": "酸甜乳制品"},
    "butter_corn": {"tags": ["simple", "vegetable", "hearty"], "value_multiplier": 1.03, "risk": "stable", "description": "温和饱腹菜"},
    "salt_grilled_meat": {"tags": ["simple", "meat", "hearty"], "value_multiplier": 1.07, "risk": "stable", "description": "早期高收益肉菜"},
    "classic_sandwich": {"tags": ["grain", "vegetable", "meat"], "value_multiplier": 1.10, "risk": "balanced", "description": "均衡主食"},
    "tomato_egg": {"tags": ["vegetable", "protein", "fresh"], "value_multiplier": 1.09, "risk": "balanced", "description": "鲜味蛋菜"},
    "bacon_mash": {"tags": ["meat", "vegetable", "hearty"], "value_multiplier": 1.12, "risk": "balanced", "description": "饱腹肉菜"},
    "veggie_macaroni": {"tags": ["grain", "vegetable", "fresh"], "value_multiplier": 1.11, "risk": "balanced", "description": "蔬菜主食"},
    "egg_sandwich": {"tags": ["grain", "protein", "dairy"], "value_multiplier": 1.10, "risk": "balanced", "description": "温和蛋奶主食"},
    "avocado_toast": {"tags": ["grain", "vegetable", "fresh"], "value_multiplier": 1.12, "risk": "balanced", "description": "清爽高级吐司"},
    "mushroom_soup": {"tags": ["vegetable", "dairy", "fresh"], "value_multiplier": 1.11, "risk": "balanced", "description": "奶香汤品"},
    "spicy_sausage_noodle": {"tags": ["grain", "meat", "spicy", "hearty"], "value_multiplier": 1.15, "risk": "focused", "description": "辣味高需求菜"},
    "fruit_yogurt_bowl": {"tags": ["fruit", "dairy", "fresh", "sweet"], "value_multiplier": 1.13, "risk": "balanced", "description": "水果乳制品"},
    "cheese_baked_potato": {"tags": ["vegetable", "dairy", "hearty"], "value_multiplier": 1.12, "risk": "balanced", "description": "芝士饱腹菜"},
    "caesar_salad": {"tags": ["vegetable", "meat", "fresh"], "value_multiplier": 1.17, "risk": "balanced", "description": "进阶沙拉"},
    "meat_sauce_pasta": {"tags": ["grain", "meat", "hearty"], "value_multiplier": 1.20, "risk": "balanced", "description": "肉酱主食"},
    "smoked_salmon_toast": {"tags": ["grain", "seafood", "fresh", "premium"], "value_multiplier": 1.23, "risk": "focused", "description": "海鲜高价值菜"},
    "curry_cutlet_rice": {"tags": ["grain", "meat", "spicy", "hearty"], "value_multiplier": 1.22, "risk": "focused", "description": "辛香饱腹菜"},
    "hamburg_steak_set": {"tags": ["grain", "meat", "hearty"], "value_multiplier": 1.21, "risk": "balanced", "description": "肉类定食"},
    "spanish_potato_omelet": {"tags": ["vegetable", "protein", "hearty"], "value_multiplier": 1.18, "risk": "balanced", "description": "土豆蛋菜"},
    "crab_fried_rice": {"tags": ["grain", "seafood", "protein"], "value_multiplier": 1.23, "risk": "focused", "description": "海鲜炒饭"},
    "thai_cucumber_salad": {"tags": ["vegetable", "spicy", "fresh"], "value_multiplier": 1.21, "risk": "focused", "description": "辛香清爽菜"},
    "cream_bacon_pasta": {"tags": ["grain", "meat", "dairy", "hearty"], "value_multiplier": 1.20, "risk": "balanced", "description": "奶香肉类主食"},
    "double_cheese_burger": {"tags": ["grain", "meat", "dairy", "hearty"], "value_multiplier": 1.24, "risk": "focused", "description": "高热量肉菜"},
    "simple_wellington": {"tags": ["grain", "meat", "premium", "hearty"], "value_multiplier": 1.30, "risk": "premium", "description": "高成本肉菜"},
    "seafood_chowder": {"tags": ["seafood", "dairy", "fresh", "premium"], "value_multiplier": 1.32, "risk": "premium", "description": "海鲜浓汤"},
    "beef_curry_udon": {"tags": ["grain", "meat", "spicy", "hearty"], "value_multiplier": 1.31, "risk": "premium", "description": "辛香高阶主食"},
    "onion_soup": {"tags": ["vegetable", "dairy", "fresh"], "value_multiplier": 1.27, "risk": "balanced", "description": "高级汤品"},
    "bacon_leek_roll": {"tags": ["meat", "vegetable", "fresh"], "value_multiplier": 1.29, "risk": "balanced", "description": "烟熏蔬肉菜"},
    "mexican_taco_toast": {"tags": ["grain", "meat", "spicy"], "value_multiplier": 1.32, "risk": "focused", "description": "辣味市场菜"},
    "oyakodon": {"tags": ["grain", "meat", "protein", "hearty"], "value_multiplier": 1.30, "risk": "balanced", "description": "温和定食"},
    "toast_lasagna": {"tags": ["grain", "meat", "dairy", "hearty"], "value_multiplier": 1.31, "risk": "premium", "description": "高阶奶香主食"},
    "smoked_platter": {"tags": ["seafood", "meat", "premium"], "value_multiplier": 1.36, "risk": "premium", "description": "窄偏好高收益菜"},
    "luxury_instant_noodle": {"tags": ["grain", "meat", "spicy", "hearty", "premium"], "value_multiplier": 1.35, "risk": "premium", "description": "高热量高收益菜"},
    "five_flavor_steak": {"tags": ["meat", "premium", "hearty"], "value_multiplier": 1.52, "risk": "legendary", "description": "秘传高价值肉菜"},
    "hell_spicy_hotpot": {"tags": ["meat", "spicy", "vegetable", "premium"], "value_multiplier": 1.55, "risk": "legendary", "description": "秘传辣味菜"},
    "bittersweet_stew": {"tags": ["vegetable", "sweet", "premium", "hearty"], "value_multiplier": 1.50, "risk": "legendary", "description": "秘传炖菜"},
    "ultimate_curry_rice": {"tags": ["grain", "meat", "spicy", "premium"], "value_multiplier": 1.56, "risk": "legendary", "description": "秘传咖喱"},
    "savory_cream_cake": {"tags": ["grain", "dairy", "sweet", "premium"], "value_multiplier": 1.49, "risk": "legendary", "description": "秘传蛋糕"},
    "life_salad": {"tags": ["vegetable", "fruit", "fresh", "premium"], "value_multiplier": 1.51, "risk": "legendary", "description": "秘传人生沙拉"},
    "pink_pasta": {"tags": ["grain", "dairy", "sweet", "premium"], "value_multiplier": 1.53, "risk": "legendary", "description": "秘传粉红意面"},
    "five_element_soup": {"tags": ["vegetable", "fresh", "premium"], "value_multiplier": 1.50, "risk": "legendary", "description": "秘传蔬菜汤"},
    "dark_fried_rice": {"tags": ["grain", "fruit", "spicy", "premium"], "value_multiplier": 1.54, "risk": "legendary", "description": "秘传黑暗料理"},
    "ultimate_feast": {"tags": ["meat", "spicy", "premium", "hearty"], "value_multiplier": 1.60, "risk": "legendary", "description": "终极高收益菜"},
}


TYPE_TAG_PREFERENCES: dict[str, tuple[str, ...]] = {
    "草": ("vegetable", "fresh", "fruit"),
    "火": ("spicy", "hearty", "meat"),
    "水": ("seafood", "fresh", "dairy"),
    "电": ("fruit", "fresh", "simple"),
    "冰": ("dairy", "fresh", "sweet"),
    "格斗": ("meat", "hearty", "protein"),
    "毒": ("spicy", "vegetable", "premium"),
    "地面": ("hearty", "vegetable", "grain"),
    "飞行": ("grain", "fresh", "fruit"),
    "超能力": ("premium", "fresh", "dairy"),
    "虫": ("fruit", "vegetable", "fresh"),
    "岩石": ("hearty", "grain", "meat"),
    "幽灵": ("spicy", "premium", "sweet"),
    "钢": ("meat", "hearty", "premium"),
    "普通": ("simple", "grain", "dairy"),
    "恶": ("meat", "spicy", "premium"),
    "龙": ("premium", "meat", "spicy"),
    "妖精": ("sweet", "fruit", "dairy"),
}


SPECIES_TAG_OVERRIDES: dict[str, tuple[str, ...]] = {
    "0001": ("vegetable", "fresh"),
    "0004": ("spicy", "hearty"),
    "0007": ("seafood", "fresh"),
    "0010": ("vegetable", "fresh"),
    "0013": ("fruit", "fresh"),
    "0016": ("grain", "simple"),
    "0019": ("grain", "hearty"),
    "0021": ("meat", "hearty"),
    "0025": ("fruit", "fresh", "simple"),
    "0035": ("dairy", "sweet"),
    "0039": ("dairy", "sweet"),
    "0052": ("seafood", "meat"),
    "0054": ("seafood", "fresh"),
}


def dish_modifier(dish_id: str) -> dict[str, Any]:
    dish = _dish_tuple(dish_id)
    meta = dict(DISH_ECONOMY.get(dish_id) or {})
    tags = list(meta.get("tags") or ["simple"])
    tier = max(1, min(5, int(dish_catalog.dish_tier(dish_id) or 1)))
    return {
        "dish_id": dish_id,
        "display_name": dish[1] if dish else dish_id,
        "tags": tags,
        "value_multiplier": float(meta.get("value_multiplier", 1.0)),
        "risk": str(meta.get("risk") or "stable"),
        "description": str(meta.get("description") or ""),
        "tier": tier,
        "recipe_cost_coins": dish_recipe_cost(dish_id),
        "base_profit_rate": TIER_PROFIT_RATES[tier],
        "tier_service_fee_coins": TIER_SERVICE_FEES[tier],
    }


def dish_economy_snapshot(max_tier: int, *, allow_secret: bool = False) -> dict[str, Any]:
    modifiers: dict[str, dict[str, Any]] = {}
    for tier in range(1, max(1, min(5, int(max_tier or 1))) + 1):
        for dish_id, _ in dish_catalog.orderable_dishes_for_tier(tier, allow_secret=allow_secret):
            modifiers[dish_id] = dish_modifier(dish_id)
    return {
        "version": VERSION,
        "settlement_model": SETTLEMENT_MODEL,
        "berry_sell_prices": dict(economy.BERRY_SELL_PRICE),
        "quality_score_min": QUALITY_SCORE_MIN,
        "quality_score_max": QUALITY_SCORE_MAX,
        "quality_factor_min": QUALITY_FACTOR_MIN,
        "max_profit_multiplier": MAX_PROFIT_MULTIPLIER,
        "customer_stage_profit_bonus": {
            str(stage): value for stage, value in CUSTOMER_STAGE_PROFIT_BONUS.items()
        },
        "daily_special_bonus_multiplier": DAILY_SPECIAL_BONUS_MULTIPLIER,
        "new_dish_bonus_multiplier": NEW_DISH_BONUS_MULTIPLIER,
        "diversity_bonus_steps": {str(key): value for key, value in DIVERSITY_BONUS_STEPS.items()},
        "dish_modifiers": modifiers,
    }


def is_cost_profit_economy(snapshot: dict | None) -> bool:
    data = dict(snapshot or {})
    return data.get("settlement_model") == SETTLEMENT_MODEL or data.get("version") == VERSION


def dish_recipe_cost(dish_id: str) -> int:
    recipe = dish_catalog.RECIPES.get(dish_id) or {}
    return sum(int(dish_catalog.INGREDIENT_BUY_PRICE.get(name) or 0) * int(count) for name, count in recipe.items())


def role_neutral_target_coins(dish_id: str, base_score: int = 7) -> int:
    modifier = dish_modifier(dish_id)
    base_profit = _base_profit_coins(modifier, quality_factor(base_score))
    return int(modifier["recipe_cost_coins"]) + base_profit


def quality_factor(base_score: int, economy_snapshot: dict | None = None) -> float:
    snapshot = dict(economy_snapshot or {})
    score_min = int(snapshot.get("quality_score_min", QUALITY_SCORE_MIN) or QUALITY_SCORE_MIN)
    score_max = max(score_min + 1, int(snapshot.get("quality_score_max", QUALITY_SCORE_MAX) or QUALITY_SCORE_MAX))
    factor_min = max(0.0, float(snapshot.get("quality_factor_min", QUALITY_FACTOR_MIN) or QUALITY_FACTOR_MIN))
    value = (float(base_score) - score_min) / (score_max - score_min)
    return round(max(factor_min, min(1.0, value)), 4)


def cost_profit_breakdown(
    *,
    dish_id: str,
    berry: str,
    customer_stage: int,
    natural_base_score: int,
    effective_base_score: int,
    chain_multiplier: float,
    berry_multiplier: float,
    daily_special_multiplier: float,
    diversity_multiplier: float,
    dragon_multiplier: float,
    moltres_multiplier: float,
    economy_snapshot: dict | None,
) -> dict[str, Any]:
    snapshot = dict(economy_snapshot or {})
    modifiers = dict(snapshot.get("dish_modifiers") or {})
    modifier = dict(modifiers.get(dish_id) or dish_modifier(dish_id))
    recipe_cost = max(0, int(modifier.get("recipe_cost_coins", dish_recipe_cost(dish_id)) or 0))
    berry_price = max(1, int(dict(snapshot.get("berry_sell_prices") or economy.BERRY_SELL_PRICE).get(berry, 1) or 1))
    max_profit_multiplier = max(
        1.0,
        float(snapshot.get("max_profit_multiplier", MAX_PROFIT_MULTIPLIER) or MAX_PROFIT_MULTIPLIER),
    )
    stage_bonus_config = dict(snapshot.get("customer_stage_profit_bonus") or {})
    stage_bonus = float(
        stage_bonus_config.get(str(customer_stage), CUSTOMER_STAGE_PROFIT_BONUS.get(int(customer_stage), 0.0)) or 0.0
    )
    common_bonus_rate = sum(
        max(0.0, float(value) - 1.0)
        for value in (chain_multiplier, berry_multiplier, daily_special_multiplier, diversity_multiplier)
    ) + max(0.0, stage_bonus)
    dragon_bonus_rate = max(0.0, float(dragon_multiplier) - 1.0)
    moltres_bonus_rate = max(0.0, float(moltres_multiplier) - 1.0)

    natural_profit = _base_profit_coins(modifier, quality_factor(natural_base_score, snapshot))
    effective_quality = quality_factor(effective_base_score, snapshot)
    effective_profit = _base_profit_coins(modifier, effective_quality)

    natural_qty, _, _ = _profit_stage_value(
        recipe_cost, natural_profit, common_bonus_rate, max_profit_multiplier, berry_price
    )
    articuno_qty, _, _ = _profit_stage_value(
        recipe_cost, effective_profit, common_bonus_rate, max_profit_multiplier, berry_price
    )
    dragon_qty, _, _ = _profit_stage_value(
        recipe_cost, effective_profit, common_bonus_rate + dragon_bonus_rate, max_profit_multiplier, berry_price
    )
    final_qty, target_gross, final_profit_multiplier = _profit_stage_value(
        recipe_cost,
        effective_profit,
        common_bonus_rate + dragon_bonus_rate + moltres_bonus_rate,
        max_profit_multiplier,
        berry_price,
    )
    paid_coin_value = final_qty * berry_price
    return {
        "berry_qty": final_qty,
        "berry_price": berry_price,
        "recipe_cost_coins": recipe_cost,
        "quality_factor": effective_quality,
        "base_profit_coins": effective_profit,
        "profit_bonus_rate": round(max(0.0, final_profit_multiplier - 1.0), 4),
        "target_gross_coins": target_gross,
        "paid_coin_value": paid_coin_value,
        "estimated_profit_coins": paid_coin_value - recipe_cost,
        "final_profit_multiplier": round(final_profit_multiplier, 4),
        "articuno_bonus_berries": max(0, articuno_qty - natural_qty),
        "dragon_bonus_berries": max(0, dragon_qty - articuno_qty),
        "moltres_bonus_berries": max(0, final_qty - dragon_qty),
    }


def _base_profit_coins(modifier: dict[str, Any], factor: float) -> int:
    cost = max(0, int(modifier.get("recipe_cost_coins", 0) or 0))
    rate = max(0.0, float(modifier.get("base_profit_rate", 0.0) or 0.0))
    service_fee = max(0, int(modifier.get("tier_service_fee_coins", 0) or 0))
    return max(1, int(math.ceil((cost * rate + service_fee) * max(0.0, float(factor)))))


def _profit_stage_value(
    recipe_cost: int,
    base_profit: int,
    bonus_rate: float,
    max_profit_multiplier: float,
    berry_price: int,
) -> tuple[int, int, float]:
    profit_multiplier = min(max_profit_multiplier, max(1.0, 1.0 + max(0.0, bonus_rate)))
    target_gross = int(recipe_cost) + int(math.ceil(int(base_profit) * profit_multiplier))
    berry_qty = max(1, int(math.ceil(target_gross / max(1, int(berry_price)))))
    return berry_qty, target_gross, profit_multiplier


def dish_value_multiplier(dish_id: str) -> float:
    return float(dish_modifier(dish_id).get("value_multiplier") or 1.0)


def dish_tags(dish_id: str) -> set[str]:
    return set(dish_modifier(dish_id).get("tags") or [])


def daily_special_bonus_multiplier(dish_id: str, daily_special_ids: set[str]) -> float:
    return DAILY_SPECIAL_BONUS_MULTIPLIER if dish_id in daily_special_ids else 1.0


def diversity_bonus_multiplier(unique_dish_count: int, *, is_new_dish: bool) -> float:
    multiplier = 1.0
    for threshold, value in sorted(DIVERSITY_BONUS_STEPS.items()):
        if unique_dish_count >= threshold:
            multiplier = value
    if is_new_dish:
        multiplier *= NEW_DISH_BONUS_MULTIPLIER
    return round(multiplier, 4)


def preferred_tags_for_species(species: Any) -> set[str]:
    species_id = str(_species_value(species, "id") or "")
    tags: set[str] = set(SPECIES_TAG_OVERRIDES.get(species_id) or ())
    for type_name in _species_types(species):
        tags.update(TYPE_TAG_PREFERENCES.get(type_name) or ())
    stage = int(_species_value(species, "stage") or 0)
    if stage <= 0:
        tags.add("simple")
    if stage >= 1:
        tags.add("hearty")
    if stage >= 2:
        tags.add("premium")
    return tags or {"simple"}


def species_dish_affinity(species: Any, dish_id: str, *, max_tier: int | None = None) -> float:
    tags = dish_tags(dish_id)
    preferred = preferred_tags_for_species(species)
    overlap = len(tags & preferred)
    score = overlap * 1.5
    dish_tier = dish_catalog.dish_tier(dish_id) or 1
    stage = int(_species_value(species, "stage") or 0)
    target_tier = max(1, min(5, stage + 1))
    if max_tier is not None:
        target_tier = min(target_tier, max(1, int(max_tier)))
    if dish_tier <= target_tier:
        score += 0.6
    elif dish_tier == target_tier + 1:
        score += 0.2
    else:
        score -= 0.5
    if str(_species_value(species, "id") or "") in SPECIES_TAG_OVERRIDES:
        score += 0.4
    return max(0.0, score)


def select_preferred_dishes(
    pool: list[tuple[str, str]],
    *,
    count: int,
    rng: random.Random,
    species: Any | None = None,
    ingredients: dict | None = None,
    daily_special_ids: set[str] | None = None,
    max_tier: int | None = None,
) -> list[tuple[str, str]]:
    unique_pool = _dedupe_pool(pool)
    if not unique_pool:
        return []
    target_count = min(max(1, int(count or 1)), len(unique_pool), 3)
    craftable_pool = [item for item in unique_pool if dish_catalog.can_craft_dish(item[0], ingredients)]
    selected: list[tuple[str, str]] = []
    seen: set[str] = set()
    if craftable_pool:
        first = _weighted_choice(craftable_pool, rng, species, daily_special_ids or set(), max_tier)
        selected.append(first)
        seen.add(first[0])
    while len(selected) < target_count:
        remaining = [item for item in unique_pool if item[0] not in seen]
        if not remaining:
            break
        candidate = _weighted_choice(remaining, rng, species, daily_special_ids or set(), max_tier)
        selected.append(candidate)
        seen.add(candidate[0])
    return selected


def generate_daily_specials(
    *,
    max_tier: int,
    ingredients: dict | None,
    unlocked_species: list[Any],
    rng: random.Random,
    allow_secret: bool = False,
) -> list[dict[str, Any]]:
    pool: list[tuple[str, str]] = []
    for tier in range(1, max(1, min(5, int(max_tier or 1))) + 1):
        pool.extend(dish_catalog.orderable_dishes_for_tier(tier, allow_secret=allow_secret))
    pool = _dedupe_pool(pool)
    if not pool:
        return []
    craftable = [item for item in pool if dish_catalog.can_craft_dish(item[0], ingredients)]
    candidate_pool = craftable or pool
    count = 1 if max_tier <= 1 else 2 if max_tier <= 3 else 3
    species_pool = list(unlocked_species or [])
    selected: list[tuple[str, str]] = []
    seen: set[str] = set()
    while len(selected) < min(count, len(candidate_pool)):
        weighted: list[float] = []
        remaining = [item for item in candidate_pool if item[0] not in seen]
        if not remaining:
            break
        for dish_id, _ in remaining:
            weight = 1.0 + (dish_catalog.dish_tier(dish_id) or 1) * 0.15
            if species_pool:
                total_affinity = sum(species_dish_affinity(species, dish_id, max_tier=max_tier) for species in species_pool)
                weight += min(6.0, total_affinity / max(1, len(species_pool)) * 1.4)
            if dish_catalog.can_craft_dish(dish_id, ingredients):
                weight += 1.0
            weighted.append(max(0.05, weight))
        chosen = rng.choices(remaining, weights=weighted, k=1)[0]
        selected.append(chosen)
        seen.add(chosen[0])
    return [
        {
            "dish_id": dish_id,
            "display_name": display_name,
            "bonus_multiplier": DAILY_SPECIAL_BONUS_MULTIPLIER,
            "reason": "今日顾客偏好",
        }
        for dish_id, display_name in selected
    ]


def _weighted_choice(
    pool: list[tuple[str, str]],
    rng: random.Random,
    species: Any | None,
    daily_special_ids: set[str],
    max_tier: int | None,
) -> tuple[str, str]:
    weights = []
    for dish_id, _ in pool:
        weight = 1.0 + species_dish_affinity(species, dish_id, max_tier=max_tier)
        if dish_id in daily_special_ids:
            weight *= 1.7
        weights.append(max(0.05, weight))
    return rng.choices(pool, weights=weights, k=1)[0]


def _dedupe_pool(pool: list[tuple[str, str]]) -> list[tuple[str, str]]:
    result: list[tuple[str, str]] = []
    seen: set[str] = set()
    for dish_id, display_name in pool:
        if dish_id in seen:
            continue
        seen.add(dish_id)
        result.append((dish_id, display_name))
    return result


def _dish_tuple(dish_id: str) -> tuple[str, str] | None:
    for dishes in dish_catalog.DISHES_BY_TIER.values():
        for item in dishes:
            if item[0] == dish_id:
                return item
    return None


def _species_types(species: Any) -> list[str]:
    types = _species_value(species, "types")
    if isinstance(types, list):
        return [str(item) for item in types if item]
    result = []
    for key in ("type1", "type2"):
        value = _species_value(species, key)
        if value:
            result.append(str(value))
    return result


def _species_value(species: Any, key: str) -> Any:
    if species is None:
        return None
    if isinstance(species, dict):
        return species.get(key)
    return getattr(species, key, None)
