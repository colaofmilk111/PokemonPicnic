from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

from fastapi import HTTPException
from pydantic import ValidationError

from app.schemas.economy import BuyIngredientsRequest
from app.services import economy


class FakeDb:
    def __init__(self):
        self.commits = 0

    def commit(self):
        self.commits += 1


class BuyIngredientsTests(TestCase):
    def setUp(self):
        self.db = FakeDb()
        self.player = SimpleNamespace(
            id=1,
            coins=30,
            ingredients={"盐": 2},
            session_state={"day": 1},
            secret_spice_purchase_state=None,
        )
        self.progress = SimpleNamespace(max_dish_tier=5, secret_spice_event_unlocked=True)

    @patch.object(economy.restaurant_progress, "build_restaurant_progress")
    @patch.object(economy, "_ensure_ingredient_unlocked")
    def test_combined_purchase_commits_once(self, ensure_unlocked, build_progress):
        build_progress.return_value = self.progress
        coins, ingredients = economy.buy_ingredients(
            self.db,
            self.player,
            {"盐": 3, "水": 2},
        )

        self.assertEqual(coins, 17)
        self.assertEqual(ingredients, {"盐": 5, "美味之水": 2})
        self.assertEqual(self.db.commits, 1)
        self.assertEqual(ensure_unlocked.call_count, 2)
        build_progress.assert_called_once_with(self.db, self.player.id)

    @patch.object(economy.restaurant_progress, "build_restaurant_progress")
    @patch.object(economy, "_ensure_ingredient_unlocked")
    def test_insufficient_coins_does_not_mutate_player(self, _ensure_unlocked, build_progress):
        build_progress.return_value = self.progress
        original_ingredients = dict(self.player.ingredients)

        with self.assertRaises(HTTPException) as raised:
            economy.buy_ingredients(self.db, self.player, {"盐": 11})

        self.assertEqual(raised.exception.detail, "币不足，还差 3 币")
        self.assertEqual(self.player.coins, 30)
        self.assertEqual(self.player.ingredients, original_ingredients)
        self.assertEqual(self.db.commits, 0)

    def test_request_rejects_empty_or_non_positive_items(self):
        with self.assertRaises(ValidationError):
            BuyIngredientsRequest(ingredients={})
        with self.assertRaises(ValidationError):
            BuyIngredientsRequest(ingredients={"盐": 0})
