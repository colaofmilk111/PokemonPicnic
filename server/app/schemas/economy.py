"""经济（贩卖树果 / 购买与回收食材）DTO。P4 服务端权威版。"""

from __future__ import annotations

from typing import Annotated

from pydantic import BaseModel, Field

from app.schemas.common import BerryMap, IngredientMap


class BuyIngredientRequest(BaseModel):
    ingredient: str = Field(min_length=1, max_length=32)
    qty: int = Field(gt=0)


class BuyIngredientsRequest(BaseModel):
    ingredients: dict[str, Annotated[int, Field(gt=0)]] = Field(min_length=1, max_length=72)


class BuyDishRequest(BaseModel):
    dish_id: str = Field(min_length=1, max_length=64)
    qty: int = Field(gt=0)


class CookDishRequest(BaseModel):
    dish_id: str = Field(min_length=1, max_length=64)


class BuyResult(BaseModel):
    coins: int
    ingredients: IngredientMap


class CookDishResult(BaseModel):
    ingredients: IngredientMap


class SellBerriesRequest(BaseModel):
    berry: str = Field(min_length=1, max_length=32)
    qty: int = Field(gt=0)


class SellResult(BaseModel):
    coins: int
    berries: BerryMap
    berry: str
    qty: int = Field(gt=0)
    unit_price: int = Field(gt=0)
    earned_coins: int = Field(gt=0)


class SellIngredientRequest(BaseModel):
    ingredient: str = Field(min_length=1, max_length=32)
    qty: int = Field(gt=0)


class SellIngredientResult(BaseModel):
    coins: int
    ingredients: IngredientMap
    ingredient: str
    qty: int = Field(gt=0)
    unit_price: int = Field(gt=0)
    earned_coins: int = Field(gt=0)


class EarnBerriesRequest(BaseModel):
    berry: str = Field(min_length=1, max_length=32)
    qty: int = Field(gt=0)


class EarnBerriesResult(BaseModel):
    berries: BerryMap
