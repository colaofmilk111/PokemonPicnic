"""Species-based customer patience and rating thresholds."""

from __future__ import annotations

from dataclasses import dataclass
from typing import Any


DEFAULT_GREEN_THRESHOLD = 0.58
DEFAULT_YELLOW_THRESHOLD = 0.28


@dataclass(frozen=True)
class CustomerDifficulty:
    patience_seconds: float
    rating_patience_seconds: float
    patience_freeze_seconds: float
    rating_green_threshold: float
    rating_yellow_threshold: float


def build_customer_difficulty(
    species: Any,
    *,
    patience_multiplier: float = 1.0,
    patience_bonus_seconds: float = 0.0,
) -> CustomerDifficulty:
    base_patience = _base_patience_seconds(species)
    rating_patience = max(5.0, base_patience * max(0.1, float(patience_multiplier)))
    freeze_seconds = max(0.0, float(patience_bonus_seconds))
    patience = rating_patience + freeze_seconds
    green, yellow = rating_thresholds(species)
    return CustomerDifficulty(
        patience_seconds=round(patience, 2),
        rating_patience_seconds=round(rating_patience, 2),
        patience_freeze_seconds=round(freeze_seconds, 2),
        rating_green_threshold=green,
        rating_yellow_threshold=yellow,
    )


def rating_thresholds(species: Any) -> tuple[float, float]:
    offense = max(_stat(species, "attack", 70), _stat(species, "special_attack", 70))
    green = _clamp(DEFAULT_GREEN_THRESHOLD + (offense - 70.0) * 0.0015, 0.52, 0.70)
    yellow = _clamp(DEFAULT_YELLOW_THRESHOLD + (offense - 70.0) * 0.0010, 0.24, 0.38)
    return round(green, 4), round(yellow, 4)


def speed_score_from_ratio(
    remaining_ratio: float,
    *,
    green_threshold: float = DEFAULT_GREEN_THRESHOLD,
    yellow_threshold: float = DEFAULT_YELLOW_THRESHOLD,
) -> int:
    ratio = _clamp(float(remaining_ratio), 0.0, 1.0)
    green = _valid_threshold(green_threshold, DEFAULT_GREEN_THRESHOLD)
    yellow = min(green, _valid_threshold(yellow_threshold, DEFAULT_YELLOW_THRESHOLD))
    if ratio >= green:
        return 5
    if ratio >= yellow:
        return 3
    return 1


def remaining_ratio_at(
    *,
    arrival_game_hour: float,
    reference_game_hour: float,
    patience_seconds: float,
    seconds_per_game_hour: float,
    rating_patience_seconds: float | None = None,
    patience_freeze_seconds: float = 0.0,
) -> float:
    freeze_seconds = max(0.0, float(patience_freeze_seconds))
    if rating_patience_seconds is None or rating_patience_seconds <= 0:
        rating_patience_seconds = max(0.01, float(patience_seconds) - freeze_seconds)
    patience = max(0.01, float(rating_patience_seconds))
    spent_seconds = max(0.0, float(reference_game_hour) - float(arrival_game_hour)) * float(seconds_per_game_hour)
    rating_spent_seconds = max(0.0, spent_seconds - freeze_seconds)
    return _clamp((patience - rating_spent_seconds) / patience, 0.0, 1.0)


def _base_patience_seconds(species: Any) -> float:
    stage = int(_stat(species, "stage", 0))
    stage_base = {0: 22.0, 1: 20.0, 2: 18.0, 4: 16.0}.get(stage, 19.0)
    bulk = max(_stat(species, "defense", 70), _stat(species, "special_defense", 70))
    bulk_bonus = _clamp((bulk - 70.0) / 15.0, -3.0, 5.0)
    return _clamp(stage_base + bulk_bonus, 12.0, 30.0)


def _stat(species: Any, name: str, default: float) -> float:
    if species is None:
        return float(default)
    if isinstance(species, dict):
        value = species.get(name, default)
    else:
        value = getattr(species, name, default)
    try:
        return float(value)
    except (TypeError, ValueError):
        return float(default)


def _valid_threshold(value: float, default: float) -> float:
    try:
        value = float(value)
    except (TypeError, ValueError):
        return default
    if value <= 0.0 or value > 1.0:
        return default
    return value


def _clamp(value: float, low: float, high: float) -> float:
    return max(low, min(high, value))
