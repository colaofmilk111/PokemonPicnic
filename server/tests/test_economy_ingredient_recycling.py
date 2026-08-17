from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

from fastapi import HTTPException
from pydantic import ValidationError

from app.api import game
from app.schemas.economy import SellIngredientRequest
from app.services import economy


class FakeDb:
    def __init__(self):
        self.commits = 0

    def commit(self):
        self.commits += 1


class SellIngredientTests(TestCase):
    def setUp(self):
        self.db = FakeDb()
        self.player = SimpleNamespace(id=1, coins=20, ingredients={"盐": 5, "秘传：鲜味": 1})

    def test_recycles_at_full_purchase_price_and_commits_once(self):
        coins, ingredients, unit_price, earned_coins = economy.sell_ingredient(
            self.db,
            self.player,
            "盐",
            3,
        )

        self.assertEqual(coins, 29)
        self.assertEqual(ingredients, {"盐": 2, "秘传：鲜味": 1})
        self.assertEqual(unit_price, economy.INGREDIENT_BUY_PRICE["盐"])
        self.assertEqual(earned_coins, 9)
        self.assertEqual(self.db.commits, 1)

    def test_invalid_quantity_does_not_mutate_player(self):
        original_ingredients = dict(self.player.ingredients)

        with self.assertRaises(HTTPException) as raised:
            economy.sell_ingredient(self.db, self.player, "盐", 0)

        self.assertEqual(raised.exception.detail, "数量必须大于 0")
        self.assertEqual(self.player.coins, 20)
        self.assertEqual(self.player.ingredients, original_ingredients)
        self.assertEqual(self.db.commits, 0)

    def test_unknown_and_unpriced_ingredients_are_rejected(self):
        with self.assertRaises(HTTPException) as unknown:
            economy.sell_ingredient(self.db, self.player, "不存在的食材", 1)
        self.assertEqual(unknown.exception.detail, "未知食材: 不存在的食材")

        with self.assertRaises(HTTPException) as unpriced:
            economy.sell_ingredient(self.db, self.player, "秘传：鲜味", 1)
        self.assertEqual(unpriced.exception.detail, "未知食材: 秘传：鲜味")
        self.assertEqual(self.player.coins, 20)
        self.assertEqual(self.db.commits, 0)

    def test_insufficient_stock_does_not_mutate_player(self):
        original_ingredients = dict(self.player.ingredients)

        with self.assertRaises(HTTPException) as raised:
            economy.sell_ingredient(self.db, self.player, "盐", 6)

        self.assertEqual(raised.exception.detail, "食材不足")
        self.assertEqual(self.player.coins, 20)
        self.assertEqual(self.player.ingredients, original_ingredients)
        self.assertEqual(self.db.commits, 0)

    def test_request_rejects_non_positive_quantity(self):
        with self.assertRaises(ValidationError):
            SellIngredientRequest(ingredient="盐", qty=0)

    @patch.object(game.economy, "sell_ingredient")
    @patch.object(game.business_session, "ensure_no_active_business")
    def test_active_business_guard_runs_before_recycling(self, ensure_no_active_business, sell_ingredient):
        ensure_no_active_business.side_effect = HTTPException(status_code=400, detail="营业期间不能回收食材")

        with self.assertRaises(HTTPException) as raised:
            game.sell_ingredient(
                SellIngredientRequest(ingredient="盐", qty=1),
                current=self.player,
                db=self.db,
            )

        self.assertEqual(raised.exception.detail, "营业期间不能回收食材")
        ensure_no_active_business.assert_called_once_with(self.db, self.player.id, "营业期间不能回收食材")
        sell_ingredient.assert_not_called()
