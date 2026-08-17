"""宝可梦图鉴 species catalog API。"""

from __future__ import annotations

from fastapi import APIRouter, HTTPException, Query, status

from app.schemas.pokemon import PokemonSpeciesOut
from app.services import pokemon_catalog

router = APIRouter()


@router.get("/species", response_model=list[PokemonSpeciesOut])
def list_species(
    type: str | None = Query(default=None, description="按属性过滤，匹配 type1 或 type2"),  # noqa: A002 - API 字段名就是 type
    stage: int | None = Query(default=None, description="按阶段过滤：0/1/2/4"),
    q: str | None = Query(default=None, description="按 id/name_en/name_cn 模糊搜索"),
):
    return pokemon_catalog.list_species(type_=type, stage=stage, q=q)


@router.get("/species/{species_id}", response_model=PokemonSpeciesOut)
def get_species(species_id: str):
    species = pokemon_catalog.get_species(species_id)
    if species is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, detail="宝可梦图鉴条目不存在")
    return species
