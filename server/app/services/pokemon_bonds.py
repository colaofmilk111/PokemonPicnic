"""Staff role recommendations and active roster bond modifiers."""

from __future__ import annotations

from dataclasses import dataclass

from sqlalchemy import select
from sqlalchemy.orm import Session

from app.models.player import Player
from app.models.player_pokemon import PlayerPokemon
from app.services import pokemon_catalog, pokemon_species_stats


STAFF_ROLES = pokemon_species_stats.STAFF_ROLES
STARTER_ROLE_OVERRIDES = pokemon_species_stats.STARTER_ROLE_OVERRIDES
CHEF_TYPE_BONUS = pokemon_species_stats.CHEF_TYPE_BONUS
WAITER_TYPE_BONUS = pokemon_species_stats.WAITER_TYPE_BONUS

TYPE_ORDER = (
    "一般",
    "火",
    "水",
    "电",
    "草",
    "冰",
    "格斗",
    "毒",
    "地面",
    "飞行",
    "超能力",
    "虫",
    "岩石",
    "幽灵",
    "龙",
    "恶",
    "钢",
    "妖精",
)

DITTO_SPECIES_ID = "0132"
MEW_SPECIES_ID = "0151"
ARTICUNO_SPECIES_ID = "0144"
ZAPDOS_SPECIES_ID = "0145"
MOLTRES_SPECIES_ID = "0146"
MEWTWO_SPECIES_ID = "0150"
MAGNEMITE_CHAIN_IDS = {"0081", "0082"}


@dataclass(frozen=True)
class BondConfig:
    name: str
    thresholds: tuple[int, ...]
    v2_effect_summary: str
    has_runtime_effect: bool = False


BOND_CONFIGS: dict[str, BondConfig] = {
    "一般": BondConfig("泰山压顶", (2, 3, 5, 8), "顾客耐心 x1.2 / x1.4 / x1.6 / x2.0", True),
    "水": BondConfig("快速折返", (2, 3, 5, 8), "员工移动/送餐时长 x0.9 / x0.8 / x0.7 / x0.5", True),
    "火": BondConfig("熊熊火爆", (2, 3, 5, 8), "菜品制作时长 x0.9 / x0.8 / x0.7 / x0.5", True),
    "草": BondConfig("青草场地", (2, 3, 5, 7), "每日按顾客订单利润额外结算树果 5% / 10% / 15% / 25%", True),
    "电": BondConfig("电光一闪", (2, 3, 5, 7), "做菜 5% / 10% / 15% / 30% 概率瞬间完成", True),
    "冰": BondConfig("冰冻之风", (2, 4, 6), "顾客入座后耐心冻结 2 / 4 / 8 秒", True),
    "格斗": BondConfig("健美", (2, 4, 6), "体力消耗 x0.9 / x0.7 / x0.5", True),
    "毒": BondConfig("回收利用", (2, 3, 5, 8), "制作后 5% / 10% / 20% / 30% 概率不消耗食材", True),
    "地面": BondConfig("大地之力", (2, 3, 5, 8), "餐位 +1 / +2 / +3 / +5", True),
    "飞行": BondConfig("喋喋不休", (2, 3, 5, 8), "定期生成外送订单", True),
    "超能力": BondConfig("瞬间移动", (2, 3, 5, 8), "超能力员工送餐/清理加速与全体力消耗减免", True),
    "虫": BondConfig("极速折返", (2, 3, 5, 7), "顾客到店间隔 x0.9 / x0.8 / x0.7 / x0.5", True),
    "岩石": BondConfig("岩石打磨", (2, 3, 4, 7), "阶段2/传说顾客权重 +1 / +2 / +3 / +4", True),
    "幽灵": BondConfig("万圣夜", (1, 2, 3), "营业延长至 21:00 / 22:00 / 24:00", True),
    "龙": BondConfig("龙之怒", (1, 2, 3), "18:00 后顾客订单利润 x1.5 / x1.8 / x2.0", True),
    "钢": BondConfig("辅助齿轮", (1, 2, 3), "自动厨房槽 +2 / +3 / +5", True),
    "妖精": BondConfig("妖精之锁", (2, 3, 4), "有菜可做时顾客不会因等待超时离开，Lv2 起支付小费", True),
}

CHOOSABLE_BOND_TYPES = tuple(type_ for type_ in TYPE_ORDER if BOND_CONFIGS.get(type_) is not None)


def staff_role_scores(species) -> tuple[float, float]:
    return pokemon_species_stats.staff_role_scores(species)


def recommended_staff_role(species) -> str:
    return pokemon_species_stats.recommended_staff_role(species)


def normalize_staff_role(role: str | None, species) -> str:
    return role if role in STAFF_ROLES else recommended_staff_role(species)


def build_bond_state(db: Session, player_id: int) -> tuple[list[dict], dict]:
    player = db.get(Player, player_id)
    choices = bond_choices_for_player(player)
    rows = list(
        db.scalars(
            select(PlayerPokemon).where(
                PlayerPokemon.player_id == player_id,
                PlayerPokemon.is_active == True,  # noqa: E712
            )
        )
    )
    counts: dict[str, set[str]] = {}
    virtual_sources: dict[str, list[str]] = {}
    has_active_ditto = False
    has_active_mew = False
    for row in rows:
        species = pokemon_catalog.get_species(row.species_id)
        if row.species_id == DITTO_SPECIES_ID:
            has_active_ditto = True
            continue
        if row.species_id == MEW_SPECIES_ID:
            has_active_mew = True
        for type_ in _species_types(species):
            if type_ not in BOND_CONFIGS:
                continue
            counts.setdefault(type_, set()).add(_species_chain_key(row.species_id))

    ditto_type = choices.get("ditto_type")
    if has_active_ditto and ditto_type in BOND_CONFIGS:
        counts.setdefault(ditto_type, set()).add("virtual:ditto")
        virtual_sources.setdefault(ditto_type, []).append("百变怪属性选择 +1")

    active_bonds: list[dict] = []
    modifiers = _default_modifiers()
    for type_ in TYPE_ORDER:
        config = BOND_CONFIGS.get(type_)
        if config is None:
            continue
        count = len(counts.get(type_, set()))
        level = _bond_level(count, config.thresholds)
        if _mew_bonus_applies(
            has_active_mew=has_active_mew,
            selected_type=choices.get("mew_bonus_type"),
            type_=type_,
            count=count,
            level=level,
            max_level=len(config.thresholds),
        ):
            level += 1
            virtual_sources.setdefault(type_, []).append("梦幻等级提升 +1")
        if level <= 0:
            continue
        runtime_summary = _apply_bond_effect(modifiers, type_, level) if config.has_runtime_effect else ""
        summary = _bond_summary(config, runtime_summary)
        active_bonds.append(
            {
                "type": type_,
                "name": config.name,
                "count": count,
                "level": level,
                "max_level": len(config.thresholds),
                "thresholds": list(config.thresholds),
                "count_basis": "evolution_chain",
                "virtual_sources": virtual_sources.get(type_, []),
                "effect_status": "active" if runtime_summary else "planned",
                "effect_summary": summary,
            }
        )
    _apply_special_species_effects(modifiers, rows)
    _configure_auto_kitchen_speed(modifiers, rows)
    return active_bonds, modifiers


def _default_modifiers() -> dict:
    return {
        "patience_multiplier": 1.0,
        "cook_time_multiplier": 1.0,
        "serve_time_multiplier": 1.0,
        "clear_time_multiplier": 1.0,
        "berry_multiplier": 1.0,
        "instant_cook_chance": 0.0,
        "ingredient_refund_chance": 0.0,
        "stamina_cost_multiplier": 1.0,
        "psychic_serve_seconds": 0.0,
        "psychic_clear_seconds": 0.0,
        "psychic_stamina_multiplier": 1.0,
        "patience_freeze_seconds": 0.0,
        "customer_interval_multiplier": 1.0,
        "advanced_customer_weight_multiplier": 1.0,
        "advanced_customer_weight_bonus": 0.0,
        "daily_berry_bonus_rate": 0.0,
        "delivery_interval_game_hours": 0.0,
        "prevent_patience_expire": False,
        "flat_berry_tip": 0,
        "evening_berry_multiplier": 1.0,
        "seat_capacity_bonus": 0,
        "business_end_game_hour": 20.0,
        "auto_kitchen_slots": 0,
        "auto_kitchen_base_cook_seconds": 0.0,
        "articuno_best_rating": False,
        "zapdos_cook_time_multiplier": 1.0,
        "moltres_berry_multiplier": 1.0,
        "mewtwo_stamina_threshold": 0.0,
        "mewtwo_task_time_multiplier": 1.0,
    }


def bond_choices_for_player(player: Player | None) -> dict[str, str | None]:
    raw = player.bond_choice_state if player is not None and isinstance(player.bond_choice_state, dict) else {}
    return {
        "ditto_type": _valid_choice(raw.get("ditto_type")),
        "mew_bonus_type": _valid_choice(raw.get("mew_bonus_type")),
    }


def normalize_bond_choice(type_: str | None) -> str | None:
    return _valid_choice(type_)


def _valid_choice(type_: object) -> str | None:
    if not isinstance(type_, str) or not type_:
        return None
    return type_ if type_ in BOND_CONFIGS else None


def _bond_level(count: int, thresholds: tuple[int, ...]) -> int:
    level = 0
    for threshold in thresholds:
        if count >= threshold:
            level += 1
    return level


def _mew_bonus_applies(
    *,
    has_active_mew: bool,
    selected_type: str | None,
    type_: str,
    count: int,
    level: int,
    max_level: int,
) -> bool:
    if not has_active_mew or selected_type != type_:
        return False
    if level >= max_level:
        return False
    return level > 0 or count > 0


def _bond_summary(config: BondConfig, runtime_summary: str) -> str:
    if runtime_summary:
        return f"当前实装：{runtime_summary}；V2目标：{config.v2_effect_summary}"
    return f"已触发，效果后续接入：{config.v2_effect_summary}"


def _apply_bond_effect(modifiers: dict, type_: str, level: int) -> str:
    idx = max(0, level - 1)
    if type_ == "一般":
        values = (1.2, 1.4, 1.6, 2.0)
        value = _value_for_level(values, idx)
        modifiers["patience_multiplier"] = max(modifiers["patience_multiplier"], value)
        return f"顾客耐心 ×{value:.2g}"
    if type_ == "水":
        values = (0.9, 0.8, 0.7, 0.5)
        value = _value_for_level(values, idx)
        modifiers["serve_time_multiplier"] = min(modifiers["serve_time_multiplier"], value)
        modifiers["clear_time_multiplier"] = min(modifiers["clear_time_multiplier"], value)
        return f"送餐/清理时长 ×{value:.2g}"
    if type_ == "火":
        values = (0.9, 0.8, 0.7, 0.5)
        value = _value_for_level(values, idx)
        modifiers["cook_time_multiplier"] = min(modifiers["cook_time_multiplier"], value)
        return f"做菜时长 ×{value:.2g}"
    if type_ == "电":
        values = (0.05, 0.10, 0.15, 0.30)
        value = _value_for_level(values, idx)
        modifiers["instant_cook_chance"] = max(modifiers["instant_cook_chance"], value)
        return f"做菜 {value * 100:.0f}% 概率瞬间完成"
    if type_ == "草":
        values = (0.05, 0.10, 0.15, 0.25)
        value = _value_for_level(values, idx)
        modifiers["daily_berry_bonus_rate"] = max(modifiers["daily_berry_bonus_rate"], value)
        return f"打烊按顾客订单利润额外结算树果 {value * 100:.0f}%"
    if type_ == "冰":
        values = (2.0, 4.0, 8.0)
        value = _value_for_level(values, idx)
        modifiers["patience_freeze_seconds"] = max(modifiers["patience_freeze_seconds"], value)
        return f"入座耐心冻结 {int(value)} 秒"
    if type_ == "格斗":
        values = (0.9, 0.7, 0.5)
        value = _value_for_level(values, idx)
        modifiers["stamina_cost_multiplier"] = min(modifiers["stamina_cost_multiplier"], value)
        return f"体力消耗 ×{value:.2g}"
    if type_ == "毒":
        values = (0.05, 0.10, 0.20, 0.30)
        value = _value_for_level(values, idx)
        modifiers["ingredient_refund_chance"] = max(modifiers["ingredient_refund_chance"], value)
        return f"做菜 {value * 100:.0f}% 概率回收食材"
    if type_ == "地面":
        values = (1, 2, 3, 5)
        value = int(_value_for_level(values, idx))
        modifiers["seat_capacity_bonus"] = max(int(modifiers.get("seat_capacity_bonus", 0) or 0), value)
        return f"餐位 +{value}"
    if type_ == "超能力":
        serve_values = (1.0, 1.0, 1.0, 1.0)
        clear_values = (0.0, 1.0, 1.0, 1.0)
        stamina_values = (1.0, 1.0, 0.5, 0.25)
        serve_seconds = _value_for_level(serve_values, idx)
        clear_seconds = _value_for_level(clear_values, idx)
        stamina_multiplier = _value_for_level(stamina_values, idx)
        modifiers["psychic_serve_seconds"] = (
            serve_seconds
            if modifiers["psychic_serve_seconds"] <= 0
            else min(modifiers["psychic_serve_seconds"], serve_seconds)
        )
        if clear_seconds > 0:
            modifiers["psychic_clear_seconds"] = (
                clear_seconds
                if modifiers["psychic_clear_seconds"] <= 0
                else min(modifiers["psychic_clear_seconds"], clear_seconds)
            )
        modifiers["psychic_stamina_multiplier"] = min(
            modifiers["psychic_stamina_multiplier"],
            stamina_multiplier,
        )
        parts = [f"超能力员工送餐 {serve_seconds:g} 秒"]
        if clear_seconds > 0:
            parts.append(f"清理 {clear_seconds:g} 秒")
        if stamina_multiplier < 1.0:
            parts.append(f"全部体力消耗 ×{stamina_multiplier:g}")
        return "，".join(parts)
    if type_ == "飞行":
        values = (1.0, 0.75, 0.5, 0.25)
        value = _value_for_level(values, idx)
        current = float(modifiers.get("delivery_interval_game_hours", 0.0) or 0.0)
        modifiers["delivery_interval_game_hours"] = value if current <= 0 else min(current, value)
        minutes = int(round(value * 60))
        return f"每 {minutes} 分钟生成外送订单"
    if type_ == "虫":
        values = (0.9, 0.8, 0.7, 0.5)
        value = _value_for_level(values, idx)
        modifiers["customer_interval_multiplier"] = min(modifiers["customer_interval_multiplier"], value)
        return f"顾客到店间隔 ×{value:.2g}"
    if type_ == "岩石":
        values = (1.0, 2.0, 3.0, 4.0)
        value = _value_for_level(values, idx)
        modifiers["advanced_customer_weight_bonus"] = max(
            modifiers["advanced_customer_weight_bonus"], value
        )
        return f"阶段2/传说顾客权重 +{value:g}"
    if type_ == "幽灵":
        values = (21.0, 22.0, 24.0)
        value = float(_value_for_level(values, idx))
        modifiers["business_end_game_hour"] = max(
            float(modifiers.get("business_end_game_hour", 20.0) or 20.0), value
        )
        return f"营业延长至 {int(value):02d}:00"
    if type_ == "龙":
        values = (1.5, 1.8, 2.0)
        value = _value_for_level(values, idx)
        modifiers["evening_berry_multiplier"] = max(modifiers["evening_berry_multiplier"], value)
        return f"18:00 后顾客订单利润 ×{value:.2g}"
    if type_ == "妖精":
        values = (0, 1, 2)
        value = int(_value_for_level(values, idx))
        modifiers["prevent_patience_expire"] = True
        modifiers["flat_berry_tip"] = max(int(modifiers.get("flat_berry_tip", 0) or 0), value)
        suffix = f"，支付树果 +{value}" if value > 0 else ""
        return f"营业期间有菜可做时顾客不会因等待超时离开，缺料或收尾时正常离店{suffix}"
    if type_ == "钢":
        values = (2, 3, 5)
        value = int(_value_for_level(values, idx))
        modifiers["auto_kitchen_slots"] = max(int(modifiers.get("auto_kitchen_slots", 0) or 0), value)
        return f"自动厨房槽 +{value}"
    return ""


def _apply_special_species_effects(modifiers: dict, rows: list[PlayerPokemon]) -> None:
    active_species_ids = {str(row.species_id) for row in rows}
    if ARTICUNO_SPECIES_ID in active_species_ids:
        modifiers["articuno_best_rating"] = True
    if ZAPDOS_SPECIES_ID in active_species_ids:
        modifiers["zapdos_cook_time_multiplier"] = 0.5
    if MOLTRES_SPECIES_ID in active_species_ids:
        modifiers["moltres_berry_multiplier"] = 1.4
    if MEWTWO_SPECIES_ID in active_species_ids:
        modifiers["mewtwo_stamina_threshold"] = 0.7
        modifiers["mewtwo_task_time_multiplier"] = 0.5


def _configure_auto_kitchen_speed(modifiers: dict, rows: list[PlayerPokemon]) -> None:
    if int(modifiers.get("auto_kitchen_slots", 0) or 0) <= 0:
        return
    speed = 45
    for row in rows:
        if str(row.species_id) not in MAGNEMITE_CHAIN_IDS:
            continue
        species = pokemon_catalog.get_species(row.species_id)
        speed = max(speed, int(getattr(species, "speed", 45) or 45))
    modifiers["auto_kitchen_base_cook_seconds"] = round(max(2.5, min(10.0, 5.0 * 70.0 / max(1, speed))), 4)


def _value_for_level(values: tuple, idx: int):
    return values[min(idx, len(values) - 1)]


def _species_types(species) -> tuple[str, ...]:
    if species is None:
        return ()
    if getattr(species, "types", None):
        return tuple(type_ for type_ in species.types if type_)
    result = [getattr(species, "type1", None), getattr(species, "type2", None)]
    return tuple(type_ for type_ in result if type_)


def _species_chain_key(species_id: str) -> str:
    root_id = species_id
    seen: set[str] = set()
    while root_id and root_id not in seen:
        seen.add(root_id)
        species = pokemon_catalog.get_species(root_id)
        parent_id = getattr(species, "p_stage_id", None) if species is not None else None
        if not parent_id:
            break
        root_id = parent_id
    return root_id or species_id
