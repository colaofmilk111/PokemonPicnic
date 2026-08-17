"""Pydantic DTO。字段命名 snake_case，与 docs/api-contract.md 一致，Unity 端镜像。"""

from app.schemas.common import BerryMap, IngredientMap, Token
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
from app.schemas.leaderboard import LeaderboardRow
from app.schemas.player import (
    LoginRequest,
    MessageResult,
    PlayerOut,
    PlayerWithToken,
    ProgressSync,
    RegisterRequest,
    ResetPasswordRequest,
    SendCodeRequest,
    SendCodeResult,
    SyncResult,
)
from app.schemas.pokemon import PokemonSpeciesOut

__all__ = [
    "Token",
    "LoginRequest",
    "RegisterRequest",
    "SendCodeRequest",
    "SendCodeResult",
    "ResetPasswordRequest",
    "MessageResult",
    "PlayerOut",
    "PlayerWithToken",
    "ProgressSync",
    "SyncResult",
    "BerryMap",
    "IngredientMap",
    "BuyIngredientRequest",
    "BuyIngredientsRequest",
    "BuyDishRequest",
    "CookDishRequest",
    "BuyResult",
    "CookDishResult",
    "SellBerriesRequest",
    "SellIngredientRequest",
    "SellIngredientResult",
    "SellResult",
    "EarnBerriesRequest",
    "EarnBerriesResult",
    "PokemonSpeciesOut",
    "LeaderboardRow",
]
