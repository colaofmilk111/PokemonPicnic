"""宝可梦图鉴 species catalog DTO。"""

from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, ConfigDict, Field


class PokemonSpeciesOut(BaseModel):
    model_config = ConfigDict(extra="forbid")

    id: str = Field(min_length=4, max_length=4)
    name_en: str
    name_cn: str
    type1: str
    type2: str | None = None
    types: list[str]
    hp: int = Field(ge=1)
    attack: int = Field(ge=1)
    defense: int = Field(ge=1)
    special_attack: int = Field(ge=1)
    special_defense: int = Field(ge=1)
    speed: int = Field(ge=1)
    serving_speed: int = Field(ge=1)
    base_stat_total: int = Field(ge=1)
    affection_max: int = Field(ge=1)
    affection_full_days_min: int = Field(ge=1)
    affection_full_days_max: int = Field(ge=1)
    max_stamina: int = Field(ge=1)
    daily_stamina_recovery: int = Field(ge=1)
    rating_green_threshold: float = Field(ge=0, le=1)
    rating_yellow_threshold: float = Field(ge=0, le=1)
    patience_seconds: float = Field(ge=0)
    chef_score: float = Field(ge=0)
    waiter_score: float = Field(ge=0)
    chef_efficiency: float = Field(default=1.0, ge=0.8, le=1.2)
    waiter_efficiency: float = Field(default=1.0, ge=0.8, le=1.2)
    recommended_staff_role: Literal["chef", "waiter"] = "waiter"
    stage: int
    p_stage_id: str | None = None
    n_stage_ids: list[str]
    is_special: bool = False
    recruitment_action: Literal["recruit", "evolve", "special_recruit"]
    recruitment_requires_species_id: str | None = None
