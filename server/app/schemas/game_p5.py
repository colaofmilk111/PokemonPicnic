"""P5 Pokemon identity, shiny, recruitment, and evolution DTOs."""

from __future__ import annotations

from datetime import datetime
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field, field_validator

from app.schemas.common import BerryMap, IngredientMap
from app.schemas.pokemon import PokemonSpeciesOut


class WantedDishOut(BaseModel):
    dish_id: str
    display_name: str
    preference_rank: int = Field(ge=0)
    preference_score: int = Field(ge=1)


class PlayerSpeciesAffectionOut(BaseModel):
    species_id: str = Field(min_length=4, max_length=4)
    current_affection: int = Field(ge=0)
    affection_cap: int = Field(ge=1)
    can_recruit: bool = False


class PlayerPokemonOut(BaseModel):
    id: int
    species_id: str = Field(min_length=4, max_length=4)
    is_shiny: bool = False
    evolution_affection_current: int = Field(ge=0)
    evolution_affection_cap: int = Field(ge=1)
    is_active: bool = False
    staff_role: Literal["chef", "waiter"] = "waiter"
    stamina: float = Field(default=70, ge=0)
    max_stamina: float = Field(default=70, ge=1)
    recommended_staff_role: Literal["chef", "waiter"] = "waiter"
    chef_score: float = Field(default=0, ge=0)
    waiter_score: float = Field(default=0, ge=0)
    chef_efficiency: float = Field(default=1.0, ge=0.8, le=1.2)
    waiter_efficiency: float = Field(default=1.0, ge=0.8, le=1.2)
    created_at: datetime
    updated_at: datetime
    species: PokemonSpeciesOut | None = None
    available_evolutions: list[PokemonSpeciesOut] = Field(default_factory=list)


class RosterUpdateRequest(BaseModel):
    active_pokemon_ids: list[int] = Field(default_factory=list)
    staff_roles: dict[int, Literal["chef", "waiter"]] | None = Field(default_factory=dict)


class RosterUpdateResult(BaseModel):
    pokemon: list[PlayerPokemonOut] = Field(default_factory=list)


class PokedexProgressOut(BaseModel):
    registered_count: int = Field(ge=0)
    total_species: int = Field(ge=1)
    is_complete: bool = False
    shiny_denominator: int = Field(ge=1)
    registered_species_ids: list[str] = Field(default_factory=list)


class RestaurantProgressOut(BaseModel):
    level: int = Field(ge=1)
    level_name: str
    registered_species_count: int = Field(ge=0)
    total_species: int = Field(ge=1)
    next_level_species_required: int | None = Field(default=None, ge=0)
    max_dish_tier: int = Field(ge=1, le=5)
    unlocked_species_ids: list[str] = Field(default_factory=list)
    unlocked_species_count: int = Field(ge=0)
    unlocked_base_species_limit: int = Field(ge=0)
    unlocked_stage1_species_limit: int = Field(ge=0)
    unlocked_stage2_species_limit: int = Field(ge=0)
    legendary_event_unlocked: bool = False
    secret_spice_event_unlocked: bool = False
    legendary_dish_unlocked: bool = False
    legendary_unlocked_types: list[str] = Field(default_factory=list)
    legendary_unlocked_species_ids: list[str] = Field(default_factory=list)
    secret_spice_daily_limit: int = Field(default=0, ge=0)
    secret_spice_purchases_today: dict[str, int] = Field(default_factory=dict)
    area_name: str
    seat_capacity: int = Field(ge=1)
    customer_interval_multiplier: float = Field(ge=0)
    active_roster_limit: int = Field(ge=1)
    note: str = ""


class ActiveBondOut(BaseModel):
    type: str
    name: str
    count: int = Field(ge=0)
    level: int = Field(ge=1, le=4)
    max_level: int = Field(default=3, ge=1, le=4)
    thresholds: list[int] = Field(default_factory=list)
    count_basis: str = "active_pokemon"
    virtual_sources: list[str] = Field(default_factory=list)
    effect_status: str = "active"
    effect_summary: str = ""


class BondChoicesOut(BaseModel):
    ditto_type: str | None = None
    mew_bonus_type: str | None = None


class BondChoicesUpdateRequest(BaseModel):
    ditto_type: str | None = None
    mew_bonus_type: str | None = None


class BondModifiersOut(BaseModel):
    patience_multiplier: float = Field(default=1.0, ge=0)
    cook_time_multiplier: float = Field(default=1.0, ge=0)
    serve_time_multiplier: float = Field(default=1.0, ge=0)
    clear_time_multiplier: float = Field(default=1.0, ge=0)
    berry_multiplier: float = Field(default=1.0, ge=0)
    instant_cook_chance: float = Field(default=0.0, ge=0, le=1)
    ingredient_refund_chance: float = Field(default=0.0, ge=0, le=1)
    stamina_cost_multiplier: float = Field(default=1.0, ge=0)
    psychic_serve_seconds: float = Field(default=0.0, ge=0)
    psychic_clear_seconds: float = Field(default=0.0, ge=0)
    psychic_stamina_multiplier: float = Field(default=1.0, ge=0)
    patience_freeze_seconds: float = Field(default=0.0, ge=0)
    customer_interval_multiplier: float = Field(default=1.0, ge=0)
    advanced_customer_weight_multiplier: float = Field(default=1.0, ge=0)
    advanced_customer_weight_bonus: float = Field(default=0.0, ge=0)
    daily_berry_bonus_rate: float = Field(default=0.0, ge=0)
    delivery_interval_game_hours: float = Field(default=0.0, ge=0)
    prevent_patience_expire: bool = False
    flat_berry_tip: int = Field(default=0, ge=0)
    evening_berry_multiplier: float = Field(default=1.0, ge=0)
    seat_capacity_bonus: int = Field(default=0, ge=0)
    business_end_game_hour: float = Field(default=20.0, ge=20, le=24)
    auto_kitchen_slots: int = Field(default=0, ge=0)
    auto_kitchen_base_cook_seconds: float = Field(default=0.0, ge=0)
    articuno_best_rating: bool = False
    zapdos_cook_time_multiplier: float = Field(default=1.0, ge=0)
    moltres_berry_multiplier: float = Field(default=1.0, ge=0)
    mewtwo_stamina_threshold: float = Field(default=0.0, ge=0, le=1)
    mewtwo_task_time_multiplier: float = Field(default=1.0, ge=0)


class BusinessDeliveryOrderOut(BaseModel):
    order_id: str
    trigger_game_hour: float = Field(ge=0, le=24)
    berry: str
    berry_qty: int = Field(ge=1)
    source_bond: str = "飞行"


class CustomerVisitOut(BaseModel):
    id: str
    species_id: str = Field(min_length=4, max_length=4)
    species: PokemonSpeciesOut
    is_shiny: bool
    wants: list[WantedDishOut]
    status: Literal["waiting", "settled", "recruited", "abandoned", "expired"]
    patience_seconds: float = Field(default=24.0, gt=0)
    rating_patience_seconds: float = Field(default=0.0, ge=0)
    patience_freeze_seconds: float = Field(default=0.0, ge=0)
    rating_green_threshold: float = Field(default=0.50, ge=0, le=1)
    rating_yellow_threshold: float = Field(default=0.20, ge=0, le=1)
    created_at: datetime


class CustomerVisitListOut(BaseModel):
    visits: list[CustomerVisitOut] = Field(default_factory=list)


class SpawnCustomerRequest(BaseModel):
    want_count: int = Field(default=1, ge=1, le=3)
    dish_tier: int | None = Field(default=None, ge=1, le=5)
    species_stage: int | None = Field(default=None, ge=0, le=4)


class SettleCustomerRequest(BaseModel):
    visit_id: str
    dish_id: str
    speed_score: Literal[1, 3, 5] = 5


class SettleCustomerResult(BaseModel):
    berries: BerryMap
    berry: str
    berry_qty: int = Field(ge=1)
    base_affection_gain: int = Field(ge=1)
    affection_gain: int = Field(ge=1)
    evolution_affection_gain: int = Field(ge=0)
    rating: int = Field(ge=0, le=100)
    same_chain_bonus_applied: bool = False
    same_chain_bonus_multiplier: float = Field(default=1.0, ge=1.0)
    can_recruit_visit: bool = False
    recruit_affection: PlayerSpeciesAffectionOut
    updated_pokemon: list[PlayerPokemonOut] = Field(default_factory=list)
    pokedex: PokedexProgressOut
    restaurant_progress: RestaurantProgressOut


class RecruitRequest(BaseModel):
    visit_id: str


class AbandonCustomerRequest(BaseModel):
    visit_id: str
    reason: Literal["abandoned", "expired"] = "abandoned"


class AbandonCustomerResult(BaseModel):
    visit: CustomerVisitOut


class RecruitResult(BaseModel):
    pokemon: PlayerPokemonOut
    recruit_affection: PlayerSpeciesAffectionOut
    pokedex: PokedexProgressOut
    restaurant_progress: RestaurantProgressOut


class EvolveRequest(BaseModel):
    pokemon_id: int = Field(gt=0)
    target_species_id: str = Field(min_length=1, max_length=4)


class EvolveResult(BaseModel):
    pokemon: PlayerPokemonOut
    pokedex: PokedexProgressOut
    restaurant_progress: RestaurantProgressOut


class BusinessSpeedSegment(BaseModel):
    real_seconds: float = Field(gt=0)
    speed: int = Field(ge=1, le=8)


class BusinessChunkSummary(BaseModel):
    served_customers: int = Field(default=0, ge=0)
    dishes_cooked: int = Field(default=0, ge=0)
    berries_earned: dict[str, int] = Field(default_factory=dict)
    ingredients_spent: IngredientMap = Field(default_factory=dict)
    recruit_affection_gain: int = Field(default=0, ge=0)
    evolution_affection_gain: int = Field(default=0, ge=0)
    game_hours: float = Field(default=0, ge=0)
    note: str = ""
    delivery_orders_completed: int = Field(default=0, ge=0)
    bond_bonus_berries: dict[str, int] = Field(default_factory=dict)
    bond_bonus_berries_by_source: dict[str, dict[str, int]] = Field(default_factory=dict)

    @field_validator("berries_earned", "ingredients_spent", "bond_bonus_berries", mode="before")
    @classmethod
    def _none_dict_to_empty(cls, value):
        return {} if value is None else value

    @field_validator("bond_bonus_berries_by_source", mode="before")
    @classmethod
    def _none_nested_dict_to_empty(cls, value):
        return {} if value is None else value


class BusinessCustomerEvent(BaseModel):
    customer_id: str
    arrival_game_hour: float = Field(ge=0, le=24)
    patience_seconds: float = Field(default=24.0, gt=0)
    rating_patience_seconds: float = Field(default=0.0, ge=0)
    patience_freeze_seconds: float = Field(default=0.0, ge=0)
    rating_green_threshold: float = Field(default=0.50, ge=0, le=1)
    rating_yellow_threshold: float = Field(default=0.20, ge=0, le=1)
    species_id: str = Field(min_length=4, max_length=4)
    species: PokemonSpeciesOut
    is_shiny: bool = False
    wants: list[WantedDishOut] = Field(default_factory=list)
    status: Literal["pending", "served", "expired"] = "pending"
    cooked_dish_id: str | None = None
    cooked_chunk_index: int | None = None
    cooked_game_hour: float | None = Field(default=None, ge=0, le=24)
    cooked_worker_id: int | None = Field(default=None, ge=0)
    cook_worker_efficiency: float = Field(default=1.0, ge=0.1)
    cook_source: Literal["staff", "auto"] = "staff"
    auto_slot_index: int | None = Field(default=None, ge=0)
    zapdos_cook_multiplier: float = Field(default=1.0, ge=0)
    mewtwo_cook_boost_applied: bool = False
    instant_cook_applied: bool = False
    ingredient_refund_applied: bool = False
    served_dish_id: str | None = None
    served_chunk_index: int | None = None
    served_worker_id: int | None = Field(default=None, ge=0)
    clear_worker_id: int | None = Field(default=None, ge=0)
    serve_worker_efficiency: float = Field(default=1.0, ge=0.1)
    clear_worker_efficiency: float = Field(default=1.0, ge=0.1)
    delivery_started_game_hour: float | None = Field(default=None, ge=0, le=24)
    clear_started_game_hour: float | None = Field(default=None, ge=0, le=24)
    mewtwo_serve_boost_applied: bool = False
    mewtwo_clear_boost_applied: bool = False
    speed_score: int | None = None


class BusinessDishCookResult(BaseModel):
    customer_id: str
    dish_id: str
    cooked_game_hour: float = Field(ge=0, le=24)
    worker_id: int | None = Field(default=None, ge=0)
    cook_source: Literal["staff", "auto"] = "staff"
    auto_slot_index: int | None = Field(default=None, ge=0)


class BusinessCustomerServiceResult(BaseModel):
    customer_id: str
    dish_id: str
    served_game_hour: float = Field(ge=0, le=24)
    speed_score: Literal[1, 3, 5] = 5
    worker_id: int | None = Field(default=None, ge=0)
    clear_worker_id: int | None = Field(default=None, ge=0)
    delivery_started_game_hour: float | None = Field(default=None, ge=0, le=24)
    clear_started_game_hour: float | None = Field(default=None, ge=0, le=24)


class BusinessCustomerExpiredResult(BaseModel):
    customer_id: str
    expired_game_hour: float = Field(ge=0, le=24)


class BusinessScoringSnapshot(BaseModel):
    berry_quantity_multiplier: float = Field(default=1.0, ge=0)
    recruit_affection_gain_multiplier: float = Field(default=3.0, ge=0)
    evolution_affection_gain_multiplier: float = Field(default=0.1, ge=0)
    same_chain_bonus_multiplier: float = Field(default=1.3, ge=1.0)


class BusinessDailySpecialOut(BaseModel):
    dish_id: str
    display_name: str
    bonus_multiplier: float = Field(default=1.0, ge=1.0)
    reason: str = ""


class BusinessDishModifierOut(BaseModel):
    dish_id: str
    display_name: str
    tags: list[str] = Field(default_factory=list)
    value_multiplier: float = Field(default=1.0, ge=0)
    risk: str = "stable"
    description: str = ""
    tier: int = Field(default=1, ge=1, le=5)
    recipe_cost_coins: int = Field(default=0, ge=0)
    base_profit_rate: float = Field(default=0.0, ge=0)
    tier_service_fee_coins: int = Field(default=0, ge=0)


class BusinessDishEconomySnapshot(BaseModel):
    version: str = ""
    settlement_model: str = "legacy_multiplier_v1"
    berry_sell_prices: dict[str, int] = Field(default_factory=dict)
    quality_score_min: int = 2
    quality_score_max: int = 10
    quality_factor_min: float = Field(default=0.125, ge=0)
    max_profit_multiplier: float = Field(default=3.5, ge=1.0)
    customer_stage_profit_bonus: dict[str, float] = Field(default_factory=dict)
    daily_special_bonus_multiplier: float = Field(default=1.0, ge=1.0)
    new_dish_bonus_multiplier: float = Field(default=1.0, ge=1.0)
    diversity_bonus_steps: dict[str, float] = Field(default_factory=dict)
    dish_modifiers: dict[str, BusinessDishModifierOut] = Field(default_factory=dict)


class BusinessSnapshot(BaseModel):
    day: int = Field(ge=1)
    start_game_hour: float = Field(ge=0, le=24)
    active_roster: list[dict] = Field(default_factory=list)
    restaurant_progress: RestaurantProgressOut
    unlocked_species: list[PokemonSpeciesOut] = Field(default_factory=list)
    customer_timeline: list[BusinessCustomerEvent] = Field(default_factory=list)
    active_bonds: list[ActiveBondOut] = Field(default_factory=list)
    bond_modifiers: BondModifiersOut = Field(default_factory=BondModifiersOut)
    ingredients: IngredientMap = Field(default_factory=dict)
    berries: dict[str, int] = Field(default_factory=dict)
    scoring: BusinessScoringSnapshot = Field(default_factory=BusinessScoringSnapshot)
    daily_specials: list[BusinessDailySpecialOut] = Field(default_factory=list)
    dish_economy: BusinessDishEconomySnapshot = Field(default_factory=BusinessDishEconomySnapshot)
    delivery_orders: list[BusinessDeliveryOrderOut] = Field(default_factory=list)
    rules_version: str


class BusinessSessionOut(BaseModel):
    session_id: str
    status: Literal["active", "closing", "finished", "interrupted", "expired", "suspicious"]
    day: int = Field(ge=1)
    rules_version: str
    seed: int
    chunk_seconds: int = Field(ge=1)
    max_speed: int = Field(ge=1)
    start_game_hour: float = Field(ge=0, le=24)
    last_confirmed_game_hour: float = Field(ge=0, le=24)
    last_confirmed_chunk: int = Field(ge=-1)
    checksum: str
    snapshot: BusinessSnapshot
    last_summary: BusinessChunkSummary = Field(default_factory=BusinessChunkSummary)
    anomaly_reason: str | None = None


class BusinessStartRequest(BaseModel):
    day: int = Field(default=1, ge=1)
    start_game_hour: float = Field(default=8.0, ge=0, le=24)


class BusinessStartResult(BaseModel):
    session: BusinessSessionOut
    warnings: list[str] = Field(default_factory=list)


class BusinessChunkRequest(BaseModel):
    session_id: str
    chunk_index: int = Field(ge=0)
    from_game_hour: float = Field(ge=0, le=24)
    to_game_hour: float = Field(ge=0, le=24)
    real_elapsed_seconds: float = Field(gt=0)
    speed_segments: list[BusinessSpeedSegment] = Field(min_length=1)
    previous_server_checksum: str
    client_summary: BusinessChunkSummary = Field(default_factory=BusinessChunkSummary)
    cooked_dishes: list[BusinessDishCookResult] = Field(default_factory=list)
    served_customers: list[BusinessCustomerServiceResult] = Field(default_factory=list)
    expired_customers: list[BusinessCustomerExpiredResult] = Field(default_factory=list)


class BusinessCustomerSettlementResult(BaseModel):
    customer_id: str
    species_id: str = Field(min_length=4, max_length=4)
    species_name: str
    is_shiny: bool = False
    dish_id: str
    berry: str
    berry_qty: int = Field(ge=1)
    speed_score: int = Field(ge=1)
    remaining_patience_ratio: float = Field(default=1.0, ge=0, le=1)
    rating_patience_seconds: float = Field(default=0.0, ge=0)
    patience_freeze_seconds: float = Field(default=0.0, ge=0)
    rating_green_threshold: float = Field(default=0.50, ge=0, le=1)
    rating_yellow_threshold: float = Field(default=0.20, ge=0, le=1)
    preference_score: int = Field(ge=1)
    base_score: int = Field(ge=1)
    same_chain_bonus_applied: bool = False
    same_chain_bonus_multiplier: float = Field(default=1.0, ge=1.0)
    berry_multiplier: float = Field(default=1.0, ge=0)
    dish_value_multiplier: float = Field(default=1.0, ge=0)
    daily_special_bonus_multiplier: float = Field(default=1.0, ge=1.0)
    diversity_bonus_multiplier: float = Field(default=1.0, ge=1.0)
    final_berry_multiplier: float = Field(default=1.0, ge=0)
    daily_special_hit: bool = False
    new_dish_today: bool = False
    instant_cook_applied: bool = False
    ingredient_refund_applied: bool = False
    cook_source: Literal["staff", "auto"] = "staff"
    auto_slot_index: int | None = Field(default=None, ge=0)
    articuno_best_rating_applied: bool = False
    articuno_bonus_berries: int = Field(default=0, ge=0)
    articuno_recruit_affection_bonus: int = Field(default=0, ge=0)
    articuno_evolution_affection_bonus: int = Field(default=0, ge=0)
    zapdos_cook_multiplier: float = Field(default=1.0, ge=0)
    moltres_berry_multiplier: float = Field(default=1.0, ge=0)
    moltres_bonus_berries: int = Field(default=0, ge=0)
    mewtwo_cook_boost_applied: bool = False
    mewtwo_serve_boost_applied: bool = False
    mewtwo_clear_boost_applied: bool = False
    fairy_tip_berries: int = Field(default=0, ge=0)
    dragon_evening_multiplier: float = Field(default=1.0, ge=0)
    dragon_evening_bonus_applied: bool = False
    dragon_evening_bonus_berries: int = Field(default=0, ge=0)
    recipe_cost_coins: int = Field(default=0, ge=0)
    quality_factor: float = Field(default=1.0, ge=0)
    base_profit_coins: int = Field(default=0, ge=0)
    profit_bonus_rate: float = Field(default=0.0, ge=0)
    target_gross_coins: int = Field(default=0, ge=0)
    paid_coin_value: int = Field(default=0, ge=0)
    estimated_profit_coins: int = 0
    recruit_affection_gain: int = Field(ge=0)
    recruit_affection_current: int = Field(ge=0)
    recruit_affection_cap: int = Field(ge=1)
    can_recruit: bool = False
    recruitable_visit_id: str | None = None
    recruitable_visit_created: bool = False
    evolution_affection_gain: int = Field(ge=0)
    evolution_updated_pokemon_ids: list[int] = Field(default_factory=list)


class BusinessChunkResult(BaseModel):
    session: BusinessSessionOut
    server_summary: BusinessChunkSummary
    ingredients: IngredientMap = Field(default_factory=dict)
    berries: dict[str, int] = Field(default_factory=dict)
    pokedex: PokedexProgressOut
    restaurant_progress: RestaurantProgressOut
    updated_pokemon: list[PlayerPokemonOut] = Field(default_factory=list)
    customer_settlements: list[BusinessCustomerSettlementResult] = Field(default_factory=list)
    suspicious: bool = False
    detail: str = ""


class BusinessFinishRequest(BaseModel):
    session_id: str
    final_game_hour: float | None = Field(default=None, ge=0)
    previous_server_checksum: str


class BusinessFinishResult(BaseModel):
    session: BusinessSessionOut
    final_summary: BusinessChunkSummary
    ingredients: IngredientMap = Field(default_factory=dict)
    berries: dict[str, int] = Field(default_factory=dict)
    pokedex: PokedexProgressOut
    restaurant_progress: RestaurantProgressOut
    p5: "PlayerP5State"
    stamina_audit: dict = Field(default_factory=dict)


class BusinessCurrentResult(BaseModel):
    session: BusinessSessionOut | None = None
    expired: bool = False
    detail: str = ""


class BusinessLogChunkOut(BaseModel):
    chunk_index: int = Field(ge=0)
    from_game_hour: float = Field(ge=0, le=24)
    to_game_hour: float = Field(ge=0, le=24)
    server_summary: BusinessChunkSummary
    customer_settlements: list[BusinessCustomerSettlementResult] = Field(default_factory=list)
    expired_customers: list[BusinessCustomerExpiredResult] = Field(default_factory=list)
    created_at: datetime | None = None


class BusinessLogSessionOut(BaseModel):
    session_id: str
    status: Literal["active", "closing", "finished", "interrupted", "expired", "suspicious"]
    day: int = Field(ge=1)
    start_game_hour: float = Field(ge=0, le=24)
    last_confirmed_game_hour: float = Field(ge=0, le=24)
    last_confirmed_chunk: int = Field(ge=-1)


class BusinessLogCurrentResult(BaseModel):
    session: BusinessLogSessionOut | None = None
    chunks: list[BusinessLogChunkOut] = Field(default_factory=list)
    final_summary: BusinessChunkSummary = Field(default_factory=BusinessChunkSummary)
    detail: str = ""


class BusinessDebugChunkOut(BaseModel):
    chunk_index: int = Field(ge=0)
    from_game_hour: float = Field(ge=0, le=24)
    to_game_hour: float = Field(ge=0, le=24)
    status: str
    checksum_preview: str = ""
    previous_checksum_preview: str = ""
    anomaly_reason: str | None = None
    server_summary: dict = Field(default_factory=dict)
    audit: dict | None = None
    created_at: datetime | None = None


class BusinessDebugCurrentResult(BaseModel):
    session: BusinessSessionOut | None = None
    session_checksum_preview: str = ""
    latest_chunk: BusinessDebugChunkOut | None = None
    last_rejected_chunk_audit: dict | None = None
    finish_audit: dict | None = None
    detail: str = ""


class PlayerP5State(BaseModel):
    model_config = ConfigDict(extra="forbid")

    species_affection: list[PlayerSpeciesAffectionOut] = Field(default_factory=list)
    pokemon: list[PlayerPokemonOut] = Field(default_factory=list)
    pokedex: PokedexProgressOut
    restaurant_progress: RestaurantProgressOut
    active_bonds: list[ActiveBondOut] = Field(default_factory=list)
    bond_choices: BondChoicesOut = Field(default_factory=BondChoicesOut)
    bond_modifiers: BondModifiersOut = Field(default_factory=BondModifiersOut)
