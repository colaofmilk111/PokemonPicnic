import tempfile
from pathlib import Path
from unittest import TestCase

from alembic import command
from alembic.config import Config
from sqlalchemy import create_engine, text

from app.config import settings


class AccountSaveSlotMigrationTests(TestCase):
    def setUp(self):
        self.temp_dir = tempfile.TemporaryDirectory()
        self.database_path = Path(self.temp_dir.name) / "migration.sqlite"
        self.database_url = f"sqlite:///{self.database_path}"
        self.original_database_url = settings.database_url
        settings.database_url = self.database_url
        self.config = Config("alembic.ini")

    def tearDown(self):
        settings.database_url = self.original_database_url
        self.temp_dir.cleanup()

    def test_legacy_player_and_p5_foreign_keys_survive_idempotent_upgrade(self):
        command.upgrade(self.config, "0010_player_login_session")
        engine = create_engine(self.database_url)
        with engine.begin() as connection:
            connection.execute(
                text(
                    "INSERT INTO players "
                    "(id, username, email, password_hash, coins, berries, ingredients, permissions, login_session_id) "
                    "VALUES (17, 'legacy', 'legacy@example.com', 'hash', 888, '{}', '{}', "
                    "'{\"business_debug\": true}', 'legacy-sid')"
                )
            )
            connection.execute(
                text(
                    "INSERT INTO player_pokemon "
                    "(id, player_id, species_id, is_shiny, evolution_affection_current, "
                    "evolution_affection_cap, is_active, staff_role, stamina, max_stamina, stamina_last_recovery_day) "
                    "VALUES (23, 17, '0001', 0, 9, 318, 1, 'chef', 180, 180, 0)"
                )
            )

        command.upgrade(self.config, "head")
        command.upgrade(self.config, "head")

        with engine.connect() as connection:
            account = connection.execute(
                text(
                    "SELECT id, username, email, login_session_id, selected_player_id "
                    "FROM accounts WHERE id = 17"
                )
            ).one()
            player = connection.execute(
                text(
                    "SELECT id, account_id, slot_index, slot_name, is_main, coins "
                    "FROM players WHERE id = 17"
                )
            ).one()
            pokemon = connection.execute(
                text("SELECT id, player_id, evolution_affection_current FROM player_pokemon WHERE id = 23")
            ).one()

        self.assertEqual(tuple(account), (17, "legacy", "legacy@example.com", "legacy-sid", 17))
        self.assertEqual(tuple(player), (17, 17, 1, "存档 1", 1, 888))
        self.assertEqual(tuple(pokemon), (23, 17, 9))
        engine.dispose()
