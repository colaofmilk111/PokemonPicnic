from unittest import TestCase

from app.services import pokemon_catalog, pokemon_species_stats


class StarterRoleRecommendationTests(TestCase):
    def test_bulbasaur_is_recommended_as_chef(self):
        bulbasaur = pokemon_catalog.get_species("0001")

        chef_score, waiter_score = pokemon_species_stats.staff_role_scores(bulbasaur)

        self.assertGreater(chef_score, waiter_score)
        self.assertEqual(pokemon_species_stats.recommended_staff_role(bulbasaur), "chef")
        self.assertEqual(pokemon_species_stats.STARTER_ROLE_OVERRIDES["0001"], "chef")
