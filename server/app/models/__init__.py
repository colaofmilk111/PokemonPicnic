"""ORM 模型聚合。导入即可让 Alembic autogroup 检测到所有表。"""

from app.models.account import Account
from app.models.email_code import EmailCode
from app.models.business_session import PlayerBusinessChunk, PlayerBusinessSession
from app.models.customer_visit import PlayerCustomerVisit
from app.models.leaderboard import LeaderboardEntry
from app.models.player import Player
from app.models.player_pokemon import PlayerPokedexSpecies, PlayerPokemon, PlayerSpeciesAffection

__all__ = [
    "Account",
    "Player",
    "LeaderboardEntry",
    "EmailCode",
    "PlayerBusinessSession",
    "PlayerBusinessChunk",
    "PlayerSpeciesAffection",
    "PlayerPokemon",
    "PlayerPokedexSpecies",
    "PlayerCustomerVisit",
]
