"""通用 DTO：令牌、树果/食材映射等。"""

from __future__ import annotations

from typing import Annotated

from pydantic import BaseModel, BeforeValidator, Field

from app.services.ingredient_names import normalize_ingredient_counts

# 树果/食材数量映射：{"<key>": <count>}
BerryMap = dict[str, Annotated[int, Field(ge=0)]]
IngredientMap = Annotated[
    dict[str, Annotated[int, Field(ge=0)]],
    BeforeValidator(normalize_ingredient_counts),
]


class Token(BaseModel):
    access_token: str
    token_type: str = "bearer"
