"""Gameplay balance configuration loaded from JSON.

Values are read from app/balance/game_rules.json whenever rules are needed,
so small manual balance tweaks take effect without restarting the backend.
"""

from __future__ import annotations

import json
from pathlib import Path

from pydantic import BaseModel, Field


class ShinyRules(BaseModel):
    base_denominator: int = Field(default=4096, ge=1)
    completed_pokedex_denominator: int = Field(default=2048, ge=1)


class ScoringRules(BaseModel):
    berry_quantity_multiplier: float = Field(default=1.0, ge=0)
    affection_gain_multiplier: float = Field(default=1.0, ge=0)
    recruit_affection_gain_multiplier: float = Field(default=3.0, ge=0)
    evolution_affection_gain_multiplier: float = Field(default=0.1, ge=0)
    same_chain_bonus_multiplier: float = Field(default=1.3, ge=1.0)
    active_same_species_multiplier: float = Field(default=2.0, ge=0)
    active_other_species_multiplier: float = Field(default=1.0, ge=0)
    bench_same_species_multiplier: float = Field(default=1.0, ge=0)
    rating_denominator: int = Field(default=10, ge=1)


class RosterRules(BaseModel):
    min_active_pokemon: int = Field(default=0, ge=0)
    max_active_pokemon: int = Field(default=15, ge=1)


class CustomerRules(BaseModel):
    initial_species_ids: list[str] = Field(
        default_factory=lambda: [
            "0010",
            "0013",
            "0016",
            "0019",
            "0021",
            "0025",
            "0035",
            "0039",
            "0052",
            "0054",
        ]
    )
    stage_weights: dict[int, float] = Field(default_factory=lambda: {0: 100.0, 1: 25.0, 2: 8.0, 4: 1.0})
    active_chain_stage_weight_bonus: dict[int, float] = Field(
        default_factory=lambda: {-2: 0.0, -1: 1.0, 0: 3.0, 1: 2.0, 2: 1.0}
    )
    active_type_weight_bonus: float = Field(default=1.0, ge=0)
    default_dish_tier: int = Field(default=1, ge=1, le=5)
    max_dish_tier: int = Field(default=5, ge=1, le=5)


class RestaurantLevelRule(BaseModel):
    level: int = Field(ge=1)
    species_required: int = Field(ge=0)
    name: str
    max_dish_tier: int = Field(ge=1, le=5)
    base_species_limit: int = Field(ge=0)
    stage1_species_limit: int = Field(default=0, ge=0)
    stage2_species_limit: int = Field(default=0, ge=0)
    include_legendary_event: bool = False
    area_name: str
    seat_capacity: int = Field(default=5, ge=1)
    customer_interval_multiplier: float = Field(default=1.0, ge=0.1)
    active_roster_limit: int = Field(default=3, ge=1)
    note: str = ""


class RestaurantRules(BaseModel):
    levels: list[RestaurantLevelRule] = Field(
        default_factory=lambda: [
            RestaurantLevelRule(
                level=1,
                species_required=3,
                name="Lv1",
                max_dish_tier=1,
                base_species_limit=10,
                area_name="吧台 5 位",
                seat_capacity=5,
                note="默认节奏",
            )
        ]
    )


class GameRules(BaseModel):
    shiny: ShinyRules = Field(default_factory=ShinyRules)
    scoring: ScoringRules = Field(default_factory=ScoringRules)
    roster: RosterRules = Field(default_factory=RosterRules)
    customers: CustomerRules = Field(default_factory=CustomerRules)
    restaurant: RestaurantRules = Field(default_factory=RestaurantRules)


RULES_PATH = Path(__file__).resolve().parents[1] / "balance" / "game_rules.json"


def get_game_rules() -> GameRules:
    if not RULES_PATH.exists():
        return GameRules()
    with RULES_PATH.open("r", encoding="utf-8") as f:
        data = json.load(f)
    return GameRules.model_validate(data)


def reload_game_rules() -> GameRules:
    return get_game_rules()
