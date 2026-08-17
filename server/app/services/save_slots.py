"""Account save-slot rules and transactional mutations."""

from __future__ import annotations

from datetime import datetime, timezone
from uuid import uuid4

from fastapi import HTTPException, status
from sqlalchemy import func, select, update
from sqlalchemy.exc import IntegrityError, OperationalError
from sqlalchemy.orm import Session

from app.models.account import Account
from app.models.player import Player
from app.models.player_pokemon import PlayerPokedexSpecies
from app.schemas.player import SaveSlotSummary
from app.services import business_session, pokemon_progress, restaurant_progress

MAX_ACTIVE_SLOTS = 2
SECOND_SLOT_POKEDEX_REQUIREMENT = 146


def active_slots(db: Session, account_id: int, *, for_update: bool = False) -> list[Player]:
    stmt = (
        select(Player)
        .where(Player.account_id == account_id, Player.deleted_at.is_(None))
        .order_by(Player.slot_index)
    )
    if for_update:
        stmt = stmt.with_for_update().execution_options(populate_existing=True)
    return list(db.scalars(stmt))


def list_slot_summaries(db: Session, account_id: int) -> list[SaveSlotSummary]:
    return [_slot_summary(db, player) for player in active_slots(db, account_id)]


def select_slot(db: Session, account: Account, slot_id: int) -> Player:
    ensure_account_idle(db, account.id)
    locked_account = _lock_account(db, account.id)
    ensure_account_idle(db, account.id, lock_players=True)
    player = _active_slot_or_404(db, locked_account.id, slot_id, for_update=True)
    locked_account.selected_player_id = player.id
    db.commit()
    db.refresh(player)
    return player


def create_slot(db: Session, account: Account) -> Player:
    ensure_account_idle(db, account.id)
    _lock_account(db, account.id)
    ensure_account_idle(db, account.id, lock_players=True)
    slots = active_slots(db, account.id, for_update=True)
    if len(slots) >= MAX_ACTIVE_SLOTS:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="最多只能拥有两个未删除存档")
    if not any(_pokedex_count(db, player.id) >= SECOND_SLOT_POKEDEX_REQUIREMENT for player in slots):
        raise HTTPException(
            status.HTTP_400_BAD_REQUEST,
            detail=f"任一存档图鉴达到 {SECOND_SLOT_POKEDEX_REQUIREMENT} 才能创建新存档",
        )

    max_slot_index = int(
        db.scalar(select(func.max(Player.slot_index)).where(Player.account_id == account.id)) or 0
    )
    slot_index = max_slot_index + 1
    placeholder = uuid4().hex[:12]
    player = Player(
        account_id=account.id,
        slot_index=slot_index,
        slot_name=f"存档 {slot_index}",
        is_main=False,
        username=f"save_{account.id}_{placeholder}"[:32],
        email=f"save-{account.id}-{placeholder}@internal.invalid",
        password_hash="!save-slot-no-login!",
        login_session_id=None,
        permissions=None,
        coins=300,
        berries={},
        ingredients={},
    )
    db.add(player)
    try:
        db.flush()
        pokemon_progress.ensure_starters(db, player)
    except IntegrityError:
        db.rollback()
        raise HTTPException(status.HTTP_409_CONFLICT, detail="存档创建发生冲突，请重试")
    db.refresh(player)
    return player


def set_main_slot(db: Session, account: Account, slot_id: int) -> Player:
    ensure_account_idle(db, account.id)
    _lock_account(db, account.id)
    ensure_account_idle(db, account.id, lock_players=True)
    target = _active_slot_or_404(db, account.id, slot_id, for_update=True)
    if _pokedex_count(db, target.id) < SECOND_SLOT_POKEDEX_REQUIREMENT:
        raise HTTPException(
            status.HTTP_400_BAD_REQUEST,
            detail=f"目标存档图鉴达到 {SECOND_SLOT_POKEDEX_REQUIREMENT} 才能设为主档",
        )
    db.execute(
        update(Player)
        .where(Player.account_id == account.id, Player.deleted_at.is_(None))
        .values(is_main=False)
    )
    target.is_main = True
    db.commit()
    db.refresh(target)
    return target


def delete_slot(db: Session, account: Account, slot_id: int) -> None:
    ensure_account_idle(db, account.id)
    locked_account = _lock_account(db, account.id)
    ensure_account_idle(db, account.id, lock_players=True)
    target = _active_slot_or_404(db, account.id, slot_id, for_update=True)
    if target.is_main:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="主档不可删除")
    if locked_account.selected_player_id == target.id:
        raise HTTPException(status.HTTP_400_BAD_REQUEST, detail="当前正在使用的存档不可删除，请先切换存档")
    target.deleted_at = datetime.now(timezone.utc).replace(tzinfo=None)
    db.commit()


def ensure_account_idle(db: Session, account_id: int, *, lock_players: bool = False) -> None:
    for player in active_slots(db, account_id, for_update=lock_players):
        business_session.ensure_no_active_business(db, player.id, "任一存档营业期间不能管理存档")


def _slot_summary(db: Session, player: Player) -> SaveSlotSummary:
    progress = restaurant_progress.build_restaurant_progress(db, player.id)
    session_state = player.session_state if isinstance(player.session_state, dict) else {}
    try:
        game_day = max(1, int(session_state.get("day") or 1))
    except (TypeError, ValueError):
        game_day = 1
    return SaveSlotSummary(
        id=player.id,
        slot_index=player.slot_index,
        slot_name=player.slot_name,
        is_main=player.is_main,
        pokedex_count=progress.registered_species_count,
        restaurant_level=progress.level,
        coins=player.coins,
        game_day=game_day,
        updated_at=player.updated_at,
    )


def _pokedex_count(db: Session, player_id: int) -> int:
    return int(
        db.scalar(
            select(func.count())
            .select_from(PlayerPokedexSpecies)
            .where(PlayerPokedexSpecies.player_id == player_id)
        )
        or 0
    )


def _lock_account(db: Session, account_id: int) -> Account:
    try:
        account = db.scalar(
            select(Account)
            .where(Account.id == account_id)
            .with_for_update()
            .execution_options(populate_existing=True)
        )
    except OperationalError:
        db.rollback()
        raise HTTPException(status.HTTP_409_CONFLICT, detail="账号档位正在变更，请重试")
    if account is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="账号不存在")
    return account


def _active_slot_or_404(
    db: Session,
    account_id: int,
    slot_id: int,
    *,
    for_update: bool,
) -> Player:
    stmt = select(Player).where(
        Player.id == slot_id,
        Player.account_id == account_id,
        Player.deleted_at.is_(None),
    )
    if for_update:
        stmt = stmt.with_for_update().execution_options(populate_existing=True)
    player = db.scalar(stmt)
    if player is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="存档不存在")
    return player
