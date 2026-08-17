from unittest import TestCase

from fastapi import HTTPException
from sqlalchemy import create_engine, func, select
from sqlalchemy.orm import Session
from sqlalchemy.pool import StaticPool
from starlette.requests import Request

from app import models  # noqa: F401
from app.api import auth
from app.core import deps
from app.core.security import create_access_token, hash_password
from app.database import Base
from app.models.account import Account
from app.models.business_session import PlayerBusinessSession
from app.models.player import Player
from app.models.player_pokemon import PlayerPokedexSpecies, PlayerPokemon
from app.schemas.player import LoginRequest
from app.services import login_sessions, save_slots


class AccountSaveSlotTests(TestCase):
    def setUp(self):
        self.engine = create_engine(
            "sqlite+pysqlite:///:memory:",
            connect_args={"check_same_thread": False},
            poolclass=StaticPool,
        )
        Base.metadata.create_all(self.engine)
        self.db = Session(self.engine)
        self.account, self.primary = self._create_account("misty")

    def tearDown(self):
        self.db.close()
        self.engine.dispose()

    def _create_account(self, username: str) -> tuple[Account, Player]:
        account = Account(
            username=username,
            email=f"{username}@example.com",
            password_hash=hash_password("secret123"),
            permissions={"business_debug": True},
        )
        self.db.add(account)
        self.db.flush()
        player = Player(
            account_id=account.id,
            slot_index=1,
            slot_name="存档 1",
            is_main=True,
            username=username,
            email=account.email,
            password_hash=account.password_hash,
            coins=777,
            berries={"橙橙果": 4},
            ingredients={"盐": 2},
        )
        self.db.add(player)
        self.db.flush()
        account.selected_player_id = player.id
        self.db.commit()
        return account, player

    def _unlock_second_slot(self, player: Player) -> None:
        self.db.add_all(
            PlayerPokedexSpecies(player_id=player.id, species_id=f"{2000 + index:04d}")
            for index in range(save_slots.SECOND_SLOT_POKEDEX_REQUIREMENT)
        )
        self.db.commit()

    def _request(self) -> Request:
        return Request(
            {
                "type": "http",
                "method": "POST",
                "path": "/api/v1/auth/login",
                "headers": [],
                "client": ("127.0.0.1", 12345),
            }
        )

    def test_token_scopes_and_legacy_token(self):
        login_sessions.rotate_session(self.account)
        save_token = login_sessions.issue_save_token(self.account, self.primary)
        account_token = login_sessions.issue_account_token(self.account)
        legacy_token = create_access_token(
            self.primary.id,
            {login_sessions.JWT_SESSION_CLAIM: self.account.login_session_id},
        )

        self.assertEqual(deps.get_current_player(token=save_token, db=self.db).id, self.primary.id)
        self.assertEqual(deps.get_current_account(token=account_token, db=self.db).id, self.account.id)
        self.assertEqual(deps.get_current_player(token=legacy_token, db=self.db).id, self.primary.id)
        with self.assertRaises(HTTPException):
            deps.get_current_player(token=account_token, db=self.db)
        with self.assertRaises(HTTPException):
            deps.get_current_account(token=save_token, db=self.db)

    def test_login_single_slot_is_flat_and_second_login_invalidates_tokens(self):
        first = auth.login(LoginRequest(username="misty", password="secret123"), self._request(), self.db)

        self.assertFalse(first.requires_slot_selection)
        self.assertEqual(first.id, self.primary.id)
        self.assertIsNotNone(first.access_token)
        self.assertEqual(len(first.save_slots), 1)
        old_save_token = first.access_token

        second = auth.login(LoginRequest(username="misty", password="secret123"), self._request(), self.db)
        self.assertIsNotNone(second.access_token)
        with self.assertRaises(HTTPException):
            deps.get_current_player(token=old_save_token, db=self.db)

    def test_multi_slot_login_requires_selection(self):
        self._unlock_second_slot(self.primary)
        secondary = save_slots.create_slot(self.db, self.account)

        result = auth.login(LoginRequest(username="misty", password="secret123"), self._request(), self.db)

        self.assertTrue(result.requires_slot_selection)
        self.assertFalse(hasattr(result, "access_token"))
        self.assertFalse(hasattr(result, "id"))
        self.assertEqual([slot.id for slot in result.save_slots], [self.primary.id, secondary.id])

    def test_selecting_another_slot_invalidates_previous_save_token(self):
        self._unlock_second_slot(self.primary)
        secondary = save_slots.create_slot(self.db, self.account)
        login_sessions.rotate_session(self.account)
        self.account.selected_player_id = self.primary.id
        previous_token = login_sessions.issue_save_token(self.account, self.primary)
        self.db.commit()

        save_slots.select_slot(self.db, self.account, secondary.id)
        with self.assertRaises(HTTPException):
            deps.get_current_player(token=previous_token, db=self.db)
        current_token = login_sessions.issue_save_token(self.account, secondary)
        self.assertEqual(deps.get_current_player(token=current_token, db=self.db).id, secondary.id)

    def test_create_slot_requires_unlock_and_provisions_clean_starters(self):
        with self.assertRaises(HTTPException) as raised:
            save_slots.create_slot(self.db, self.account)
        self.assertIn("146", str(raised.exception.detail))

        self._unlock_second_slot(self.primary)
        secondary = save_slots.create_slot(self.db, self.account)

        self.assertEqual(secondary.slot_index, 2)
        self.assertEqual(secondary.slot_name, "存档 2")
        self.assertEqual(secondary.coins, 300)
        self.assertEqual(secondary.berries, {})
        self.assertEqual(secondary.ingredients, {})
        pokemon_count = self.db.scalar(
            select(func.count()).select_from(PlayerPokemon).where(PlayerPokemon.player_id == secondary.id)
        )
        self.assertEqual(pokemon_count, 3)
        with self.assertRaises(HTTPException):
            save_slots.create_slot(self.db, self.account)

    def test_set_main_delete_guards_and_slot_index_is_not_reused(self):
        self._unlock_second_slot(self.primary)
        secondary = save_slots.create_slot(self.db, self.account)

        with self.assertRaises(HTTPException):
            save_slots.set_main_slot(self.db, self.account, secondary.id)
        with self.assertRaises(HTTPException):
            save_slots.delete_slot(self.db, self.account, self.primary.id)

        self.account.selected_player_id = secondary.id
        self.db.commit()
        with self.assertRaises(HTTPException):
            save_slots.delete_slot(self.db, self.account, secondary.id)

        self.account.selected_player_id = self.primary.id
        self.db.commit()
        save_slots.delete_slot(self.db, self.account, secondary.id)
        self.assertIsNotNone(self.db.get(Player, secondary.id).deleted_at)

        replacement = save_slots.create_slot(self.db, self.account)
        self.assertEqual(replacement.slot_index, 3)
        self.assertEqual(replacement.slot_name, "存档 3")

        self._unlock_second_slot(replacement)
        save_slots.set_main_slot(self.db, self.account, replacement.id)
        self.assertTrue(self.db.get(Player, replacement.id).is_main)
        self.assertFalse(self.db.get(Player, self.primary.id).is_main)

    def test_any_active_business_blocks_account_slot_operations(self):
        self.db.add(
            PlayerBusinessSession(
                id="active-business",
                player_id=self.primary.id,
                status="active",
                day=1,
                rules_version="test",
                seed=1,
                max_speed=3,
                chunk_seconds=10,
                start_game_hour=8.0,
                last_confirmed_game_hour=8.0,
                last_confirmed_chunk=-1,
                checksum="checksum",
                snapshot={},
                server_state={},
            )
        )
        self.db.commit()

        with self.assertRaises(HTTPException) as raised:
            save_slots.select_slot(self.db, self.account, self.primary.id)
        self.assertIn("营业期间", str(raised.exception.detail))
