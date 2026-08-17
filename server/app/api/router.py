"""聚合所有业务路由。"""

from __future__ import annotations

from fastapi import APIRouter

from app.api import auth, game, leaderboard, pokemon

api_router = APIRouter()
api_router.include_router(auth.router, prefix="/auth", tags=["auth"])
api_router.include_router(game.router, prefix="/game", tags=["game"])
api_router.include_router(pokemon.router, prefix="/pokemon", tags=["pokemon"])
api_router.include_router(leaderboard.router, prefix="/leaderboard", tags=["leaderboard"])
