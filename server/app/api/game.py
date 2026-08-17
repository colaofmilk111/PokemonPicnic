"""玩家状态与经济：查看进度、同步进度、购买/回收食材、贩卖树果。

P4：买/卖为服务端权威（扣加+校验），/sync 保留作会话存档（经济不再由 sync 覆盖，由买卖维护）。
"""

from __future__ import annotations

from fastapi import APIRouter, Depends, HTTPException, status
from sqlalchemy.orm import Session

from app.api.auth import _to_out
from app.core.deps import get_current_player
from app.database import get_db
from app.models.player import Player
from app.schemas.economy import (
    BuyDishRequest,
    BuyIngredientRequest,
    BuyIngredientsRequest,
    BuyResult,
    CookDishRequest,
    CookDishResult,
    EarnBerriesRequest,
    EarnBerriesResult,
    SellBerriesRequest,
    SellIngredientRequest,
    SellIngredientResult,
    SellResult,
)
from app.schemas.game_p5 import (
    AbandonCustomerRequest,
    AbandonCustomerResult,
    BondChoicesUpdateRequest,
    BusinessChunkRequest,
    BusinessChunkResult,
    BusinessCurrentResult,
    BusinessDebugCurrentResult,
    BusinessFinishRequest,
    BusinessFinishResult,
    BusinessLogCurrentResult,
    BusinessStartRequest,
    BusinessStartResult,
    CustomerVisitListOut,
    CustomerVisitOut,
    EvolveRequest,
    EvolveResult,
    RecruitRequest,
    RecruitResult,
    RosterUpdateRequest,
    RosterUpdateResult,
    SettleCustomerRequest,
    SettleCustomerResult,
    SpawnCustomerRequest,
    PlayerP5State,
)
from app.schemas.player import PlayerOut, ProgressSync, SyncResult
from app.services import business_session
from app.services import economy
from app.services import pokemon_progress
from app.services import session as session_service
from app.services.ingredient_names import canonical_ingredient_name

router = APIRouter()


@router.get("/me", response_model=PlayerOut)
def me(current: Player = Depends(get_current_player), db: Session = Depends(get_db)):
    return _to_out(current, db)


@router.post("/sync", response_model=SyncResult)
def sync(
    payload: ProgressSync,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    # P4：经济由买卖/做菜/得果动作维护，sync 只存强类型会话存档，且禁止时间倒退。
    session_service.sync_session(db, current, payload.session_state)
    return SyncResult(ok=True)



@router.post("/buy-ingredient", response_model=BuyResult)
def buy_ingredient(
    payload: BuyIngredientRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能购买食材")
    coins, ingredients = economy.buy_ingredient(db, current, payload.ingredient, payload.qty)
    return BuyResult(coins=coins, ingredients=ingredients)


@router.post("/buy-ingredients", response_model=BuyResult)
def buy_ingredients(
    payload: BuyIngredientsRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能购买食材")
    coins, ingredients = economy.buy_ingredients(db, current, payload.ingredients)
    return BuyResult(coins=coins, ingredients=ingredients)


@router.post("/buy-dish", response_model=BuyResult)
def buy_dish(
    payload: BuyDishRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能按菜补货")
    coins, ingredients = economy.buy_dish(db, current, payload.dish_id, payload.qty)
    return BuyResult(coins=coins, ingredients=ingredients)


@router.post("/cook-dish", response_model=CookDishResult)
def cook_dish(
    payload: CookDishRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "批量营业期间不能调用旧做菜接口")
    ingredients = economy.cook_dish(db, current, payload.dish_id)
    return CookDishResult(ingredients=ingredients)


@router.post("/sell-berries", response_model=SellResult)
def sell_berries(
    payload: SellBerriesRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能卖树果")
    coins, berries, unit_price, earned_coins = economy.sell_berries(db, current, payload.berry, payload.qty)
    return SellResult(
        coins=coins,
        berries=berries,
        berry=payload.berry,
        qty=payload.qty,
        unit_price=unit_price,
        earned_coins=earned_coins,
    )


@router.post("/sell-ingredient", response_model=SellIngredientResult)
def sell_ingredient(
    payload: SellIngredientRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能回收食材")
    coins, ingredients, unit_price, earned_coins = economy.sell_ingredient(
        db,
        current,
        payload.ingredient,
        payload.qty,
    )
    return SellIngredientResult(
        coins=coins,
        ingredients=ingredients,
        ingredient=canonical_ingredient_name(payload.ingredient),
        qty=payload.qty,
        unit_price=unit_price,
        earned_coins=earned_coins,
    )


@router.post("/earn-berries", response_model=EarnBerriesResult)
def earn_berries(
    payload: EarnBerriesRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    """顾客付树果（服务端只增，防作弊覆盖）。"""
    business_session.ensure_no_active_business(db, current.id, "批量营业期间不能调用旧得果接口")
    berries = economy.earn_berries(db, current, payload.berry, payload.qty)
    return EarnBerriesResult(berries=berries)


@router.post("/customers/spawn", response_model=CustomerVisitOut)
def spawn_customer(
    payload: SpawnCustomerRequest | None = None,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "批量营业期间不能调用旧顾客生成接口")
    payload = payload or SpawnCustomerRequest()
    return pokemon_progress.spawn_customer(
        db,
        current,
        want_count=payload.want_count,
        dish_tier=payload.dish_tier,
        species_stage=payload.species_stage,
    )


@router.post("/business/start", response_model=BusinessStartResult)
def start_business(
    payload: BusinessStartRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    return business_session.start_business(db, current, payload)


@router.post("/business/chunk", response_model=BusinessChunkResult)
def submit_business_chunk(
    payload: BusinessChunkRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    return business_session.submit_chunk(db, current, payload)


@router.post("/business/finish", response_model=BusinessFinishResult)
def finish_business(
    payload: BusinessFinishRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    return business_session.finish_business(db, current, payload)


@router.get("/business/current", response_model=BusinessCurrentResult)
def current_business(
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    return business_session.current_business(db, current)


@router.get("/business/log/current", response_model=BusinessLogCurrentResult)
def current_business_log(
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    return business_session.current_business_log(db, current)


@router.get("/business/debug/current", response_model=BusinessDebugCurrentResult)
def current_business_debug(
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    permissions = current.account.permissions if isinstance(current.account.permissions, dict) else {}
    if not bool(permissions.get("business_debug")):
        raise HTTPException(status.HTTP_403_FORBIDDEN, detail="没有营业调试权限")
    return business_session.current_business_debug(db, current)


@router.post("/bonds/choices", response_model=PlayerP5State)
def update_bond_choices(
    payload: BondChoicesUpdateRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能调整羁绊选择")
    return pokemon_progress.update_bond_choices(
        db,
        current,
        ditto_type=payload.ditto_type,
        mew_bonus_type=payload.mew_bonus_type,
    )


@router.get("/customers/recruitable", response_model=CustomerVisitListOut)
def recruitable_customers(
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    return pokemon_progress.list_recruitable_visits(db, current)


@router.post("/customers/abandon", response_model=AbandonCustomerResult)
def abandon_customer(
    payload: AbandonCustomerRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "批量营业期间不能调用旧顾客离开接口")
    return pokemon_progress.abandon_customer(db, current, payload.visit_id, payload.reason)


@router.post("/customers/settle", response_model=SettleCustomerResult)
def settle_customer(
    payload: SettleCustomerRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "批量营业期间不能调用旧顾客结算接口")
    return pokemon_progress.settle_customer(
        db,
        current,
        visit_id=payload.visit_id,
        dish_id=payload.dish_id,
        speed_score=payload.speed_score,
    )


@router.post("/roster", response_model=RosterUpdateResult)
def update_roster(
    payload: RosterUpdateRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能调整登场伙伴")
    return pokemon_progress.update_roster(db, current, payload.active_pokemon_ids, payload.staff_roles)


@router.post("/recruit", response_model=RecruitResult)
def recruit(
    payload: RecruitRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能招募伙伴")
    return pokemon_progress.recruit_from_visit(db, current, payload.visit_id)


@router.post("/evolve", response_model=EvolveResult)
def evolve(
    payload: EvolveRequest,
    current: Player = Depends(get_current_player),
    db: Session = Depends(get_db),
):
    business_session.ensure_no_active_business(db, current.id, "营业期间不能进化伙伴")
    return pokemon_progress.evolve_pokemon(db, current, payload.pokemon_id, payload.target_species_id)
