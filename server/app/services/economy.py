"""经济业务（P4 服务端权威）：贩卖树果 / 购买与回收食材。

价格表与 docs/food-recipes.md(食材)、docs/berry-data.md(树果) 对齐：
- 食材买入价：按 档次(首次出现阶段) + 使用次数 加成。P5-5l 后 5 种秘传调味料 Master 后可买。
- 树果卖价：以 docs/树果.xlsx 为品种基础，按当前经营平衡重新定价。
所有交易由服务端扣加并校验（非负/余额），客户端只发动作。
"""

from __future__ import annotations

from fastapi import HTTPException, status
from sqlalchemy.orm import Session

from app.models.player import Player
from app.services import dish_catalog, restaurant_progress
from app.services.ingredient_names import canonical_ingredient_name, normalize_ingredient_counts

RECIPES = dish_catalog.RECIPES

SETTLEMENT_BERRIES = {"橙橙果", "苹野果"}
BUYABLE_SECRET_SPICES = {
    "秘传：咸味料",
    "秘传：甜味料",
    "秘传：酸味料",
    "秘传：辣味料",
    "秘传：苦味料",
}
SECRET_SPICE_DAILY_LIMIT = restaurant_progress.SECRET_SPICE_DAILY_LIMIT

INGREDIENT_BUY_PRICE = dish_catalog.INGREDIENT_BUY_PRICE

# 树果卖价（经营平衡版）
BERRY_SELL_PRICE: dict[str, int] = {
    "橙橙果": 2, "苹野果": 4,
    "樱子果": 5, "零余果": 5, "桃桃果": 5, "莓莓果": 5, "利木果": 5, "柿仔果": 5,
    "木子果": 6, "文柚果": 8,
}


def buy_ingredient(db: Session, player: Player, ingredient: str, qty: int) -> tuple[int, dict]:
    """购买食材：按单价真实扣币、加料。返回 (新币数, 新食材dict)。"""
    return buy_ingredients(db, player, {ingredient: qty})


def buy_ingredients(db: Session, player: Player, ingredients: dict[str, int]) -> tuple[int, dict]:
    """原子购买任意食材组合：整单校验通过后一次性扣币、加料。"""
    if not ingredients:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="预购单不能为空")

    progress = restaurant_progress.build_restaurant_progress(db, player.id)
    total = 0
    additions: dict[str, int] = {}
    for raw_ingredient, raw_qty in ingredients.items():
        ingredient = canonical_ingredient_name(raw_ingredient)
        qty = int(raw_qty or 0)
        if qty <= 0:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"{ingredient}数量必须大于 0")
        _ensure_ingredient_unlocked(db, player, ingredient, progress)
        price = INGREDIENT_BUY_PRICE.get(ingredient)
        if price is None:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"不可购买的食材: {ingredient}")
        additions[ingredient] = int(additions.get(ingredient, 0)) + qty
        total += price * qty

    secret_counts = _secret_spice_counts(additions)
    _ensure_secret_spice_purchase_allowed(db, player, secret_counts, progress)
    if player.coins < total:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"币不足，还差 {total - player.coins} 币")

    new_ingredients = normalize_ingredient_counts(player.ingredients)
    for ingredient, qty in additions.items():
        new_ingredients[ingredient] = int(new_ingredients.get(ingredient, 0)) + qty
    player.coins -= total
    _apply_secret_spice_purchase(player, secret_counts)
    player.ingredients = new_ingredients
    db.commit()
    return player.coins, dict(player.ingredients)


def buy_dish(db: Session, player: Player, dish_id: str, qty: int) -> tuple[int, dict]:
    """按菜品原子补货：一次性购买该菜所需的全部食材。"""
    if qty <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="数量必须大于 0")
    need = RECIPES.get(dish_id)
    if need is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"未知菜品: {dish_id}")
    _ensure_dish_unlocked(db, player, dish_id)
    additions: dict[str, int] = {}
    for ingredient, count in need.items():
        additions[ingredient] = count * qty
    return buy_ingredients(db, player, additions)


def cook_dish(db: Session, player: Player, dish_id: str) -> dict:
    """做菜扣料：由服务端校验库存并一次性扣除，返回权威食材库存。"""
    need = RECIPES.get(dish_id)
    if need is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"未知菜品: {dish_id}")
    _ensure_dish_unlocked(db, player, dish_id)
    current = normalize_ingredient_counts(player.ingredients)
    for ingredient, count in need.items():
        if int(current.get(ingredient, 0)) < count:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="食材不足")
    for ingredient, count in need.items():
        current[ingredient] = int(current.get(ingredient, 0)) - count
    player.ingredients = current
    db.commit()
    return dict(player.ingredients)


def _unlocked_dish_tier(db: Session, player: Player) -> int:
    return restaurant_progress.build_restaurant_progress(db, player.id).max_dish_tier


def _ensure_dish_unlocked(db: Session, player: Player, dish_id: str) -> None:
    tier = dish_catalog.dish_tier(dish_id)
    if tier is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"未知菜品: {dish_id}")
    max_tier = _unlocked_dish_tier(db, player)
    if tier > max_tier:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"餐厅等级不足，尚未解锁 T{tier} 菜品")


def _ensure_ingredient_unlocked(db: Session, player: Player, ingredient: str, progress=None) -> None:
    ingredient = canonical_ingredient_name(ingredient)
    tier = dish_catalog.ingredient_tier(ingredient)
    if tier is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"未知食材: {ingredient}")
    if dish_catalog.is_secret_ingredient(ingredient):
        if ingredient not in BUYABLE_SECRET_SPICES:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"不可购买的食材: {ingredient}")
        progress = progress or restaurant_progress.build_restaurant_progress(db, player.id)
        if not progress.secret_spice_event_unlocked:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="秘传调味料仅 Master 后开放")
        return
    max_tier = progress.max_dish_tier if progress is not None else _unlocked_dish_tier(db, player)
    if tier > max_tier:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"餐厅等级不足，尚未解锁 T{tier} 食材")


def _secret_spice_counts(ingredients: dict[str, int]) -> dict[str, int]:
    result: dict[str, int] = {}
    for ingredient, qty in ingredients.items():
        if not dish_catalog.is_secret_ingredient(ingredient):
            continue
        result[ingredient] = result.get(ingredient, 0) + max(0, int(qty or 0))
    return result


def _ensure_secret_spice_purchase_allowed(
    db: Session,
    player: Player,
    secret_counts: dict[str, int],
    progress=None,
) -> None:
    if not secret_counts:
        return
    progress = progress or restaurant_progress.build_restaurant_progress(db, player.id)
    if not progress.secret_spice_event_unlocked:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="秘传调味料仅 Master 后开放")
    today = _secret_spice_state_for_today(player)
    purchases = dict(today.get("purchases") or {})
    for ingredient, qty in secret_counts.items():
        if ingredient not in BUYABLE_SECRET_SPICES:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"不可购买的食材: {ingredient}")
        current = int(purchases.get(ingredient, 0) or 0)
        if current + qty > SECRET_SPICE_DAILY_LIMIT:
            raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"今日{ingredient}已达限购")


def _apply_secret_spice_purchase(player: Player, secret_counts: dict[str, int]) -> None:
    if not secret_counts:
        return
    today = _secret_spice_state_for_today(player)
    purchases = dict(today.get("purchases") or {})
    for ingredient, qty in secret_counts.items():
        purchases[ingredient] = int(purchases.get(ingredient, 0) or 0) + max(0, int(qty or 0))
    player.secret_spice_purchase_state = {"day": today["day"], "purchases": purchases}


def _secret_spice_state_for_today(player: Player) -> dict:
    day = _current_game_day(player)
    state = player.secret_spice_purchase_state if isinstance(player.secret_spice_purchase_state, dict) else {}
    if int(state.get("day") or 0) != day:
        return {"day": day, "purchases": {}}
    purchases = normalize_ingredient_counts(
        state.get("purchases") if isinstance(state.get("purchases"), dict) else {}
    )
    return {"day": day, "purchases": purchases}


def _current_game_day(player: Player) -> int:
    state = player.session_state if isinstance(player.session_state, dict) else {}
    try:
        return max(1, int(state.get("day") or 1))
    except (TypeError, ValueError):
        return 1


def sell_berries(db: Session, player: Player, berry: str, qty: int) -> tuple[int, dict, int, int]:
    """贩卖树果：按树果种类卖价计。返回新币数、库存、单价和本次收入。"""
    if qty <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="数量必须大于 0")
    price = BERRY_SELL_PRICE.get(berry)
    if price is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"未知树果: {berry}")
    stock = int(player.berries.get(berry, 0))
    if stock < qty:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="树果不足")
    player.berries = {**player.berries, berry: stock - qty}
    earned_coins = price * qty
    player.coins += earned_coins
    db.commit()
    return player.coins, dict(player.berries), price, earned_coins


def sell_ingredient(db: Session, player: Player, ingredient: str, qty: int) -> tuple[int, dict, int, int]:
    """按商店原价回收食材。返回新币数、库存、单价和本次收入。"""
    if qty <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="数量必须大于 0")
    ingredient = canonical_ingredient_name(ingredient)
    if dish_catalog.ingredient_tier(ingredient) is None:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"未知食材: {ingredient}")
    price = INGREDIENT_BUY_PRICE.get(ingredient)
    if price is None or price <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail=f"不可回收的食材: {ingredient}")

    ingredients = normalize_ingredient_counts(player.ingredients)
    stock = int(ingredients.get(ingredient, 0) or 0)
    if stock < qty:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="食材不足")

    ingredients[ingredient] = stock - qty
    earned_coins = price * qty
    player.ingredients = ingredients
    player.coins += earned_coins
    db.commit()
    return player.coins, dict(player.ingredients), price, earned_coins


def earn_berries(db: Session, player: Player, berry: str, qty: int) -> dict:
    """顾客付树果：服务端只增树果（不可减，防作弊覆盖）。返回新树果dict。"""
    if qty <= 0:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="数量必须大于 0")
    if berry not in SETTLEMENT_BERRIES or qty != 1:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="得果只能由单次顾客结算产生")
    cur = int(player.berries.get(berry, 0))
    player.berries = {**player.berries, berry: cur + 1}
    db.commit()
    return dict(player.berries)
