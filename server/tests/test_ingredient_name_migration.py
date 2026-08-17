import json
import tempfile
from pathlib import Path
from unittest import TestCase

from alembic import command
from alembic.config import Config
from sqlalchemy import create_engine, text

from app.config import settings


def _json_value(value):
    return json.loads(value) if isinstance(value, str) else value


class IngredientNameMigrationTests(TestCase):
    def setUp(self):
        self.temp_dir = tempfile.TemporaryDirectory()
        self.database_path = Path(self.temp_dir.name) / "ingredients.sqlite"
        self.database_url = f"sqlite:///{self.database_path}"
        self.original_database_url = settings.database_url
        settings.database_url = self.database_url
        self.config = Config("alembic.ini")

    def tearDown(self):
        settings.database_url = self.original_database_url
        self.temp_dir.cleanup()

    def test_upgrade_merges_player_secret_state_and_restorable_snapshot_aliases(self):
        command.upgrade(self.config, "0011_account_save_slots")
        engine = create_engine(self.database_url)
        inventory = json.dumps(
            {
                "水": 2,
                "美味之水": 3,
                "袋装蘑菇": 1,
                "面包丁": 4,
                "葱": 2,
                "秘传：鲜味": 1,
                "秘传：全味": 2,
            },
            ensure_ascii=False,
        )
        secret_state = json.dumps(
            {
                "day": 4,
                "purchases": {
                    "秘传：咸味": 1,
                    "秘传：咸味料": 2,
                    "秘传：鲜味": 1,
                },
            },
            ensure_ascii=False,
        )
        snapshot = json.dumps(
            {
                "ingredients": {
                    "辣椒": 2,
                    "小辣椒": 1,
                    "酸味调料": 3,
                    "面包丁": 8,
                }
            },
            ensure_ascii=False,
        )
        request_payload = json.dumps(
            {"client_summary": {"ingredients_spent": {"水": 1}}},
            ensure_ascii=False,
        )
        with engine.begin() as connection:
            connection.execute(
                text(
                    "INSERT INTO accounts (id, username, email, password_hash) "
                    "VALUES (1, 'legacy', 'legacy@example.test', 'hash')"
                )
            )
            connection.execute(
                text(
                    "INSERT INTO accounts (id, username, email, password_hash) "
                    "VALUES (2, 'negative', 'negative@example.test', 'hash')"
                )
            )
            connection.execute(
                text(
                    "INSERT INTO players "
                    "(id, username, email, password_hash, coins, berries, ingredients, "
                    "secret_spice_purchase_state, account_id, slot_index, slot_name, is_main) "
                    "VALUES (1, 'legacy', 'legacy@example.test', 'hash', 300, '{}', "
                    ":ingredients, :secret_state, 1, 1, '存档 1', 1)"
                ),
                {"ingredients": inventory, "secret_state": secret_state},
            )
            connection.execute(
                text(
                    "INSERT INTO players "
                    "(id, username, email, password_hash, coins, berries, ingredients, "
                    "account_id, slot_index, slot_name, is_main) VALUES "
                    "(2, 'negative', 'negative@example.test', 'hash', 50, '{}', "
                    ":ingredients, 2, 1, '存档 1', 1)"
                ),
                {
                    "ingredients": json.dumps(
                        {"面包丁": -3, "葱": 0},
                        ensure_ascii=False,
                    )
                },
            )
            connection.execute(
                text(
                    "INSERT INTO player_business_sessions "
                    "(id, player_id, status, day, rules_version, seed, max_speed, chunk_seconds, "
                    "start_game_hour, last_confirmed_game_hour, last_confirmed_chunk, checksum, "
                    "snapshot, server_state) VALUES "
                    "('session-1', 1, 'interrupted', 4, 'legacy', 1, 3, 10, 8, 9, 0, "
                    "'checksum', :snapshot, '{}')"
                ),
                {"snapshot": snapshot},
            )
            connection.execute(
                text(
                    "INSERT INTO player_business_chunks "
                    "(session_id, player_id, chunk_index, from_game_hour, to_game_hour, "
                    "real_elapsed_seconds, speed_segments, client_summary, request_payload, "
                    "request_hash, server_summary, previous_checksum, checksum, status) VALUES "
                    "('session-1', 1, 0, 8, 9, 30, '[]', "
                    ":client_summary, :request_payload, 'legacy-request-hash', :server_summary, "
                    "'previous-checksum', 'legacy-checksum', 'accepted')"
                ),
                {
                    "client_summary": json.dumps(
                        {"ingredients_spent": {"水": 1}}, ensure_ascii=False
                    ),
                    "request_payload": request_payload,
                    "server_summary": json.dumps(
                        {"ingredients_spent": {"水": 1}}, ensure_ascii=False
                    ),
                },
            )

        command.upgrade(self.config, "head")
        with engine.connect() as connection:
            coins_after_first_upgrade = connection.execute(
                text("SELECT coins FROM players WHERE id = 1")
            ).scalar_one()
        command.upgrade(self.config, "head")

        with engine.connect() as connection:
            player = connection.execute(
                text(
                    "SELECT coins, ingredients, secret_spice_purchase_state "
                    "FROM players WHERE id = 1"
                )
            ).one()
            negative_player = connection.execute(
                text("SELECT coins, ingredients FROM players WHERE id = 2")
            ).one()
            session_snapshot = connection.execute(
                text("SELECT snapshot FROM player_business_sessions WHERE id = 'session-1'")
            ).scalar_one()
            chunk = connection.execute(
                text(
                    "SELECT client_summary, request_payload, request_hash, server_summary, "
                    "previous_checksum, checksum FROM player_business_chunks "
                    "WHERE session_id = 'session-1' AND chunk_index = 0"
                )
            ).one()

        self.assertEqual(
            _json_value(player.ingredients),
            {"美味之水": 5, "袋装蕈菇": 1},
        )
        self.assertEqual(coins_after_first_upgrade, 534)
        self.assertEqual(player.coins, 534)
        self.assertEqual(negative_player.coins, 50)
        self.assertEqual(_json_value(negative_player.ingredients), {})
        self.assertEqual(
            _json_value(player.secret_spice_purchase_state),
            {"day": 4, "purchases": {"秘传：咸味料": 3}},
        )
        self.assertEqual(
            _json_value(session_snapshot),
            {"ingredients": {"小辣椒": 3, "醋": 3}},
        )
        self.assertEqual(
            _json_value(chunk.client_summary),
            {"ingredients_spent": {"水": 1}},
        )
        self.assertEqual(_json_value(chunk.request_payload), _json_value(request_payload))
        self.assertEqual(chunk.request_hash, "legacy-request-hash")
        self.assertEqual(
            _json_value(chunk.server_summary),
            {"ingredients_spent": {"水": 1}},
        )
        self.assertEqual(chunk.previous_checksum, "previous-checksum")
        self.assertEqual(chunk.checksum, "legacy-checksum")

        command.downgrade(self.config, "0011_account_save_slots")
        with engine.connect() as connection:
            downgraded = connection.execute(
                text("SELECT coins, ingredients FROM players WHERE id = 1")
            ).one()
        self.assertEqual(downgraded.coins, 534)
        self.assertEqual(
            _json_value(downgraded.ingredients),
            {"水": 5, "袋装蘑菇": 1},
        )
        engine.dispose()
