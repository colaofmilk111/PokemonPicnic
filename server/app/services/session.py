"""会话存档服务：校验并持久化只前进的 day/hour。"""

from __future__ import annotations

from sqlalchemy import select
from sqlalchemy.orm import Session

from app.models.player import Player
from app.models.player_pokemon import PlayerPokemon
from app.schemas.player import SessionState
from app.services import pokemon_catalog, pokemon_progress


_PHASE_ORDER = {
    "Ready": 0,
    "Business": 1,
    "Closed": 2,
    "Sleeping": 3,
}


def sync_session(db: Session, player: Player, session_state: SessionState | None) -> None:
    """保存会话存档；None 表示本次不写。倒退存档会被忽略。"""
    if session_state is None:
        return
    new_state = session_state.model_dump()
    if _session_forward_or_equal(session_state, player.session_state):
        _recover_inactive_pokemon_for_elapsed_days(db, player.id, session_state, player.session_state)
        player.session_state = new_state
        db.commit()


def _session_forward_or_equal(new: SessionState, old: dict | None) -> bool:
    """会话只能前进：day 增大，或同 day 下阶段/时钟不倒退。old 为空视为可接受。"""
    if not old:
        return True
    try:
        old_state = SessionState.model_validate(old)
    except Exception:
        # 旧存档若已损坏，允许用新的强类型合法存档修复。
        return True

    if new.day > old_state.day:
        return True
    if new.day < old_state.day:
        return False
    if _PHASE_ORDER[new.phase] > _PHASE_ORDER[old_state.phase]:
        return True
    if _PHASE_ORDER[new.phase] < _PHASE_ORDER[old_state.phase]:
        return False
    return new.hour >= old_state.hour - 0.5


def _recover_inactive_pokemon_for_elapsed_days(
    db: Session,
    player_id: int,
    new: SessionState,
    old: dict | None,
) -> None:
    if not old:
        return
    try:
        old_state = SessionState.model_validate(old)
    except Exception:
        return
    if new.day <= old_state.day:
        return
    days = max(1, new.day - old_state.day)
    recovery_day = new.day - 1
    rows = list(db.scalars(select(PlayerPokemon).where(PlayerPokemon.player_id == player_id)))
    for row in rows:
        species = pokemon_catalog.get_species(row.species_id)
        pokemon_progress._normalize_pokemon_stamina(row, species)
        if row.is_active or int(row.stamina_last_recovery_day or 0) >= recovery_day:
            continue
        max_stamina = pokemon_progress._stamina_float(row.max_stamina, 1.0)
        current_stamina = pokemon_progress._stamina_float(row.stamina, max_stamina)
        recovery_amount = pokemon_progress.pokemon_daily_stamina_recovery(int(max_stamina)) * days
        row.stamina = pokemon_progress._round_stamina(min(max_stamina, current_stamina + recovery_amount))
        row.stamina_last_recovery_day = recovery_day
