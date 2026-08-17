from datetime import datetime
import hashlib
import json
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

from app.api import game
from app.schemas.economy import BuyResult, SellIngredientRequest
from app.schemas.game_p5 import BusinessChunkRequest, BusinessChunkSummary
from app.schemas.player import PlayerOut
from app.services import business_session, dish_catalog, economy, restaurant_progress
from app.services.ingredient_names import (
    LEGACY_INGREDIENT_ALIASES,
    canonical_ingredient_name,
    normalize_ingredient_counts,
    normalize_ingredient_fields,
)


class FakeDb:
    def __init__(self, player=None):
        self.player = player
        self.commits = 0

    def commit(self):
        self.commits += 1

    def get(self, _model, _player_id):
        return self.player


class IngredientNameCompatibilityTests(TestCase):
    def setUp(self):
        self.progress = SimpleNamespace(max_dish_tier=5, secret_spice_event_unlocked=True)

    def test_all_legacy_names_map_to_wiki_names_and_merge(self):
        self.assertEqual(canonical_ingredient_name("袋装蘑菇"), "袋装蕈菇")
        self.assertEqual(canonical_ingredient_name("辣椒"), "小辣椒")
        self.assertEqual(canonical_ingredient_name("酸味调料"), "醋")
        self.assertEqual(canonical_ingredient_name("水"), "美味之水")
        self.assertEqual(canonical_ingredient_name("秘传：咸味"), "秘传：咸味料")
        self.assertEqual(
            normalize_ingredient_counts({"袋装蘑菇": 2, "袋装蕈菇": 3, "盐": 1}),
            {"袋装蕈菇": 5, "盐": 1},
        )

    def test_authoritative_catalog_only_uses_canonical_alias_keys(self):
        catalog_names = set(dish_catalog.INGREDIENT_TIERS) | set(dish_catalog.INGREDIENT_BUY_PRICE)
        recipe_names = {
            ingredient
            for recipe in dish_catalog.RECIPES.values()
            for ingredient in recipe
        }
        for legacy_name, canonical_name in LEGACY_INGREDIENT_ALIASES.items():
            self.assertNotIn(legacy_name, catalog_names)
            self.assertNotIn(legacy_name, recipe_names)
            self.assertIn(canonical_name, catalog_names)
        for inactive_name in ("面包丁", "葱", "秘传：鲜味", "秘传：全味"):
            self.assertNotIn(inactive_name, catalog_names)
            self.assertNotIn(inactive_name, recipe_names)

    def test_catalog_crafts_from_legacy_and_mixed_inventory(self):
        self.assertTrue(
            dish_catalog.can_craft_dish(
                "mushroom_soup",
                {"袋装蘑菇": 1, "鲜鲜奶油": 1, "洋葱片": 1},
            )
        )
        self.assertTrue(
            dish_catalog.can_craft_dish(
                "salt_noodle",
                {"面条": 1, "盐": 1, "水": 1, "美味之水": 0},
            )
        )

    @patch.object(economy.restaurant_progress, "build_restaurant_progress")
    def test_legacy_purchase_merges_inventory_and_writes_canonical_key(self, build_progress):
        build_progress.return_value = self.progress
        player = SimpleNamespace(
            id=1,
            coins=30,
            ingredients={"水": 1, "美味之水": 2},
            session_state={"day": 1},
            secret_spice_purchase_state=None,
        )
        db = FakeDb(player)

        coins, ingredients = economy.buy_ingredient(db, player, "水", 2)

        self.assertEqual(coins, 26)
        self.assertEqual(ingredients, {"美味之水": 5})
        self.assertEqual(player.ingredients, {"美味之水": 5})
        self.assertEqual(db.commits, 1)

    @patch.object(economy, "_ensure_dish_unlocked")
    def test_legacy_inventory_can_be_cooked_and_is_written_canonically(self, _ensure_unlocked):
        player = SimpleNamespace(
            id=1,
            ingredients={"面条": 1, "盐": 1, "水": 1, "美味之水": 1},
        )
        db = FakeDb(player)

        ingredients = economy.cook_dish(db, player, "salt_noodle")

        self.assertEqual(ingredients, {"面条": 0, "盐": 0, "美味之水": 1})
        self.assertNotIn("水", ingredients)

    def test_legacy_recycling_uses_combined_stock_and_writes_canonical_key(self):
        player = SimpleNamespace(
            id=1,
            coins=10,
            ingredients={"袋装蘑菇": 2, "袋装蕈菇": 1},
        )
        db = FakeDb(player)

        coins, ingredients, unit_price, earned = economy.sell_ingredient(
            db,
            player,
            "袋装蘑菇",
            2,
        )

        self.assertEqual((coins, unit_price, earned), (18, 4, 8))
        self.assertEqual(ingredients, {"袋装蕈菇": 1})

    def test_secret_purchase_state_aliases_merge_in_public_progress(self):
        player = SimpleNamespace(
            session_state={"day": 3},
            secret_spice_purchase_state={
                "day": 3,
                "purchases": {"秘传：咸味": 1, "秘传：咸味料": 2},
            },
        )
        purchases = restaurant_progress.secret_spice_purchases_today(FakeDb(player), 1)
        self.assertEqual(purchases, {"秘传：咸味料": 3})

    def test_response_models_and_business_summaries_emit_canonical_keys(self):
        buy = BuyResult(coins=1, ingredients={"辣椒": 1, "小辣椒": 2})
        player = PlayerOut(
            id=1,
            username="tester",
            email="tester@example.test",
            coins=1,
            berries={},
            ingredients={"酸味调料": 2, "醋": 1},
            created_at=datetime(2026, 1, 1),
        )
        summary = BusinessChunkSummary(
            ingredients_spent={"秘传：苦味": 1, "秘传：苦味料": 1}
        )

        self.assertEqual(buy.ingredients, {"小辣椒": 3})
        self.assertEqual(player.ingredients, {"醋": 3})
        self.assertEqual(summary.ingredients_spent, {"秘传：苦味料": 2})

    def test_nested_business_payloads_and_summary_merge_canonicalize_aliases(self):
        payload = normalize_ingredient_fields(
            {
                "ingredients": {"水": 1, "美味之水": 2},
                "audit": {"ingredients_saved": {"袋装蘑菇": 1}},
            }
        )
        merged = business_session._merge_summary(
            {"ingredients_spent": {"辣椒": 1}},
            {"ingredients_spent": {"小辣椒": 2}},
        )

        self.assertEqual(payload["ingredients"], {"美味之水": 3})
        self.assertEqual(payload["audit"]["ingredients_saved"], {"袋装蕈菇": 1})
        self.assertEqual(merged["ingredients_spent"], {"小辣椒": 3})

    def test_legacy_accepted_chunk_hash_matches_without_rewriting_stored_hash(self):
        legacy_payload = {
            "session_id": "session-1",
            "chunk_index": 0,
            "from_game_hour": 8.0,
            "to_game_hour": 8.1,
            "real_elapsed_seconds": 3.0,
            "speed_segments": [{"real_seconds": 3.0, "speed": 1}],
            "previous_server_checksum": "previous",
            "client_summary": {"ingredients_spent": {"水": 1}},
            "cooked_dishes": [],
            "served_customers": [],
            "expired_customers": [],
        }
        incoming = BusinessChunkRequest.model_validate(legacy_payload)
        incoming_payload = business_session._chunk_request_payload(incoming)
        stored_payload = dict(incoming_payload)
        stored_payload["client_summary"] = dict(incoming_payload["client_summary"])
        stored_payload["client_summary"]["ingredients_spent"] = {"水": 1}
        legacy_raw = json.dumps(
            stored_payload,
            ensure_ascii=False,
            sort_keys=True,
            separators=(",", ":"),
        )
        legacy_hash = hashlib.sha256(legacy_raw.encode("utf-8")).hexdigest()
        chunk = SimpleNamespace(request_hash=legacy_hash, request_payload=stored_payload)
        incoming_hash = business_session._payload_hash(incoming_payload)

        self.assertNotEqual(legacy_hash, incoming_hash)
        self.assertEqual(
            incoming_payload["client_summary"]["ingredients_spent"],
            {"美味之水": 1},
        )
        self.assertTrue(
            business_session._chunk_request_matches(chunk, incoming_payload, incoming_hash)
        )
        db = FakeDb()
        with patch.object(
            business_session,
            "_chunk_result_from_existing",
            return_value="restored",
        ) as build_result:
            result = business_session._handle_existing_chunk(
                db,
                SimpleNamespace(id=1),
                SimpleNamespace(id="session-1"),
                chunk,
                incoming_payload,
                incoming_hash,
            )
        self.assertEqual(result, "restored")
        self.assertEqual(db.commits, 1)
        build_result.assert_called_once()

    @patch.object(game.economy, "sell_ingredient")
    @patch.object(game.business_session, "ensure_no_active_business")
    def test_sell_api_echoes_canonical_name(self, _guard, sell_ingredient):
        sell_ingredient.return_value = (20, {"袋装蕈菇": 1}, 4, 4)
        result = game.sell_ingredient(
            SellIngredientRequest(ingredient="袋装蘑菇", qty=1),
            current=SimpleNamespace(id=1),
            db=FakeDb(),
        )
        self.assertEqual(result.ingredient, "袋装蕈菇")
