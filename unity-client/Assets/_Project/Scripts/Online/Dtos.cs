using System;
using System.Collections.Generic;

namespace PokemonPicnic.Online
{
    // 字段命名沿用后端 snake_case，Newtonsoft.Json 默认按字段名序列化，无需额外特性。
    // （如需 C# 风格命名，可加 [JsonProperty("xxx")]，记得在 asmdef 已引用 Newtonsoft.Json.dll）

    #region Auth
    public class LoginRequest
    {
        public string username;
        public string password;
        public string risk_ticket;
    }

    public class RegisterRequest
    {
        public string username;
        public string email;
        public string password;
        public string code; // 邮箱验证码
    }

    public class SendCodeRequest
    {
        public string email;
        public string purpose = "register"; // register | reset
        public string username; // purpose=register 时带上，提前校验用户名唯一
        public string risk_ticket;
    }

    public class SendCodeResult
    {
        public bool ok;
        public string detail;
        /// <summary>仅开发模式（MAIL_DEV_MODE）返回，便于联调；正式为 null。</summary>
        public string dev_code;
    }

    public class CaptchaSessionRequest
    {
        public string email;
        public string purpose = "register";
        public string username;
    }

    public class CaptchaSessionResult
    {
        public bool enabled;
        public string session_id;
        public string verify_url;
        public int expires_in_seconds;
    }

    public class CaptchaSessionStatusResult
    {
        public string status;
        public string risk_ticket;
    }

    public class ResetPasswordRequest
    {
        public string email;
        public string username;
        public string code;
        public string new_password;
    }

    public class PlayerDto
    {
        public int id;
        public string username;
        public string email;
        public int coins;
        public Dictionary<string, int> berries;
        public Dictionary<string, int> ingredients;
        public SessionState session_state;
        public PlayerCapabilitiesDto capabilities;
        public PlayerP5State p5;
        public DateTime created_at;
    }

    public class PlayerCapabilitiesDto
    {
        public bool can_view_business_debug;
    }

    /// <summary>登录/注册返回：玩家信息 + 令牌。</summary>
    public class TokenResponse : PlayerDto
    {
        public string access_token;
        public string account_token;
        public string token_type;
        public SaveSlotSummaryDto[] save_slots;
        public bool requires_slot_selection;
    }

    public class SaveSlotSummaryDto
    {
        public int id;
        public int slot_index;
        public string slot_name;
        public bool is_main;
        public int pokedex_count;
        public int restaurant_level;
        public int coins;
        public int game_day;
        public DateTime updated_at;
    }

    public class SaveSlotListResult
    {
        public SaveSlotSummaryDto[] save_slots;
    }

    public class SaveSlotRequest
    {
        public int slot_id;
    }
    #endregion

    #region Game State
    public class ProgressSync
    {
        public SessionState session_state;
    }

    /// <summary>会话/进度存档：第几天、营业阶段、时钟、是否收尾。退出存、重进读。</summary>
    public class SessionState
    {
        public int day = 1;
        public string phase = "Ready";
        public float hour = 8f;
        public bool isClosing;
    }

    public class SyncResult { public bool ok; }
    #endregion

    #region Economy (P4 服务端权威)
    public class BuyIngredientRequest { public string ingredient; public int qty; }
    public class BuyIngredientsRequest { public Dictionary<string, int> ingredients; }
    public class BuyDishRequest { public string dish_id; public int qty; }
    public class CookDishRequest { public string dish_id; }
    public class BuyResult { public int coins; public Dictionary<string, int> ingredients; }
    public class CookDishResult { public Dictionary<string, int> ingredients; }
    public class SellBerriesRequest { public string berry; public int qty; }
    public class SellIngredientRequest { public string ingredient; public int qty; }
    public class SellResult
    {
        public int coins;
        public Dictionary<string, int> berries;
        public string berry;
        public int qty;
        public int unit_price;
        public int earned_coins;
    }
    public class SellIngredientResult
    {
        public int coins;
        public Dictionary<string, int> ingredients;
        public string ingredient;
        public int qty;
        public int unit_price;
        public int earned_coins;
    }
    public class EarnBerriesRequest { public string berry; public int qty; }
    public class EarnBerriesResult { public Dictionary<string, int> berries; }
    #endregion

    #region P5 Pokemon Progression
    public class PokemonSpeciesDto
    {
        public string id;
        public string name_en;
        public string name_cn;
        public string type1;
        public string type2;
        public string[] types;
        public int hp;
        public int attack;
        public int defense;
        public int special_attack;
        public int special_defense;
        public int speed;
        public int serving_speed;
        public int base_stat_total;
        public int affection_max;
        public int affection_full_days_min;
        public int affection_full_days_max;
        public int max_stamina;
        public int daily_stamina_recovery;
        public float rating_green_threshold;
        public float rating_yellow_threshold;
        public float patience_seconds;
        public float chef_score;
        public float waiter_score;
        public float chef_efficiency = 1f;
        public float waiter_efficiency = 1f;
        public string recommended_staff_role;
        public int stage;
        public string p_stage_id;
        public string[] n_stage_ids;
        public bool is_special;
        public string recruitment_action;
        public string recruitment_requires_species_id;
    }

    public class WantedDishDto
    {
        public string dish_id;
        public string display_name;
        public int preference_rank;
        public int preference_score;
    }

    public class PlayerSpeciesAffectionDto
    {
        public string species_id;
        public int current_affection;
        public int affection_cap;
        public bool can_recruit;
    }

    public class PlayerPokemonDto
    {
        public int id;
        public string species_id;
        public bool is_shiny;
        public int evolution_affection_current;
        public int evolution_affection_cap;
        public bool is_active;
        public string staff_role;
        public float stamina;
        public float max_stamina;
        public string recommended_staff_role;
        public float chef_score;
        public float waiter_score;
        public float chef_efficiency = 1f;
        public float waiter_efficiency = 1f;
        public DateTime created_at;
        public DateTime updated_at;
        public PokemonSpeciesDto species;
        public PokemonSpeciesDto[] available_evolutions;
    }

    public class RosterUpdateRequest
    {
        public int[] active_pokemon_ids;
        public Dictionary<string, string> staff_roles;
    }

    public class RosterUpdateResult
    {
        public PlayerPokemonDto[] pokemon;
    }

    public class PokedexProgressDto
    {
        public int registered_count;
        public int total_species;
        public bool is_complete;
        public int shiny_denominator;
        public string[] registered_species_ids;
    }

    public class RestaurantProgressDto
    {
        public int level;
        public string level_name;
        public int registered_species_count;
        public int total_species;
        public int? next_level_species_required;
        public int max_dish_tier;
        public string[] unlocked_species_ids;
        public int unlocked_species_count;
        public int unlocked_base_species_limit;
        public int unlocked_stage1_species_limit;
        public int unlocked_stage2_species_limit;
        public bool legendary_event_unlocked;
        public bool secret_spice_event_unlocked;
        public bool legendary_dish_unlocked;
        public string[] legendary_unlocked_types;
        public string[] legendary_unlocked_species_ids;
        public int secret_spice_daily_limit;
        public Dictionary<string, int> secret_spice_purchases_today;
        public string area_name;
        public int seat_capacity;
        public float customer_interval_multiplier;
        public int active_roster_limit;
        public string note;
    }

    public class ActiveBondDto
    {
        public string type;
        public string name;
        public int count;
        public int level;
        public int max_level;
        public int[] thresholds;
        public string count_basis;
        public string[] virtual_sources;
        public string effect_status;
        public string effect_summary;
    }

    public class BondChoicesDto
    {
        public string ditto_type;
        public string mew_bonus_type;
    }

    public class BondChoicesUpdateRequest
    {
        public string ditto_type;
        public string mew_bonus_type;
    }

    public class BondModifiersDto
    {
        public float patience_multiplier = 1f;
        public float cook_time_multiplier = 1f;
        public float serve_time_multiplier = 1f;
        public float clear_time_multiplier = 1f;
        public float berry_multiplier = 1f;
        public float instant_cook_chance = 0f;
        public float ingredient_refund_chance = 0f;
        public float stamina_cost_multiplier = 1f;
        public float psychic_serve_seconds = 0f;
        public float psychic_clear_seconds = 0f;
        public float psychic_stamina_multiplier = 1f;
        public float patience_freeze_seconds = 0f;
        public float customer_interval_multiplier = 1f;
        public float advanced_customer_weight_multiplier = 1f;
        public float advanced_customer_weight_bonus = 0f;
        public float daily_berry_bonus_rate = 0f;
        public float delivery_interval_game_hours = 0f;
        public bool prevent_patience_expire;
        public int flat_berry_tip;
        public float evening_berry_multiplier = 1f;
        public int seat_capacity_bonus;
        public float business_end_game_hour = 20f;
        public int auto_kitchen_slots;
        public float auto_kitchen_base_cook_seconds;
        public bool articuno_best_rating;
        public float zapdos_cook_time_multiplier = 1f;
        public float moltres_berry_multiplier = 1f;
        public float mewtwo_stamina_threshold;
        public float mewtwo_task_time_multiplier = 1f;
    }

    public class PlayerP5State
    {
        public PlayerSpeciesAffectionDto[] species_affection;
        public PlayerPokemonDto[] pokemon;
        public PokedexProgressDto pokedex;
        public RestaurantProgressDto restaurant_progress;
        public ActiveBondDto[] active_bonds;
        public BondChoicesDto bond_choices;
        public BondModifiersDto bond_modifiers;
    }

    public class CustomerVisitDto
    {
        public string id;
        public string species_id;
        public PokemonSpeciesDto species;
        public bool is_shiny;
        public WantedDishDto[] wants;
        public string status;
        public float patience_seconds;
        public float rating_patience_seconds;
        public float patience_freeze_seconds;
        public float rating_green_threshold = 0.5f;
        public float rating_yellow_threshold = 0.2f;
        public DateTime created_at;
    }

    public class SpawnCustomerRequest
    {
        public int want_count = 1;
        public int dish_tier = 1;
        public int? species_stage;
    }

    public class SettleCustomerRequest
    {
        public string visit_id;
        public string dish_id;
        public int speed_score = 5;
    }

    public class SettleCustomerResult
    {
        public Dictionary<string, int> berries;
        public string berry;
        public int berry_qty;
        public int base_affection_gain;
        public int affection_gain;
        public int evolution_affection_gain;
        public int rating;
        public bool same_chain_bonus_applied;
        public float same_chain_bonus_multiplier;
        public bool can_recruit_visit;
        public PlayerSpeciesAffectionDto recruit_affection;
        public PlayerPokemonDto[] updated_pokemon;
        public PokedexProgressDto pokedex;
        public RestaurantProgressDto restaurant_progress;
    }

    public class CustomerVisitListOut
    {
        public CustomerVisitDto[] visits;
    }

    public class RecruitRequest { public string visit_id; }

    public class AbandonCustomerRequest
    {
        public string visit_id;
        public string reason = "abandoned";
    }

    public class AbandonCustomerResult
    {
        public CustomerVisitDto visit;
    }

    public class RecruitResult
    {
        public PlayerPokemonDto pokemon;
        public PlayerSpeciesAffectionDto recruit_affection;
        public PokedexProgressDto pokedex;
        public RestaurantProgressDto restaurant_progress;
    }

    public class EvolveRequest
    {
        public int pokemon_id;
        public string target_species_id;
    }

    public class EvolveResult
    {
        public PlayerPokemonDto pokemon;
        public PokedexProgressDto pokedex;
        public RestaurantProgressDto restaurant_progress;
    }

    public class BusinessSpeedSegmentDto
    {
        public float real_seconds;
        public int speed = 1;
    }

    public class BusinessChunkSummaryDto
    {
        public int served_customers;
        public int dishes_cooked;
        public Dictionary<string, int> berries_earned = new Dictionary<string, int>();
        public Dictionary<string, int> ingredients_spent = new Dictionary<string, int>();
        public int recruit_affection_gain;
        public int evolution_affection_gain;
        public float game_hours;
        public string note;
        public int delivery_orders_completed;
        public Dictionary<string, int> bond_bonus_berries = new Dictionary<string, int>();
        public Dictionary<string, Dictionary<string, int>> bond_bonus_berries_by_source = new Dictionary<string, Dictionary<string, int>>();
    }

    public class BusinessCustomerEventDto
    {
        public string customer_id;
        public float arrival_game_hour;
        public float patience_seconds;
        public float rating_patience_seconds;
        public float patience_freeze_seconds;
        public float rating_green_threshold = 0.5f;
        public float rating_yellow_threshold = 0.2f;
        public string species_id;
        public PokemonSpeciesDto species;
        public bool is_shiny;
        public WantedDishDto[] wants;
        public string status;
        public string cooked_dish_id;
        public int? cooked_chunk_index;
        public float? cooked_game_hour;
        public int? cooked_worker_id;
        public float cook_worker_efficiency = 1f;
        public string cook_source = "staff";
        public int? auto_slot_index;
        public float zapdos_cook_multiplier = 1f;
        public bool mewtwo_cook_boost_applied;
        public bool instant_cook_applied;
        public bool ingredient_refund_applied;
        public string served_dish_id;
        public int? served_chunk_index;
        public int? served_worker_id;
        public int? clear_worker_id;
        public float serve_worker_efficiency = 1f;
        public float clear_worker_efficiency = 1f;
        public float? delivery_started_game_hour;
        public float? clear_started_game_hour;
        public bool mewtwo_serve_boost_applied;
        public bool mewtwo_clear_boost_applied;
        public int? speed_score;
    }

    public class BusinessDishCookResultDto
    {
        public string customer_id;
        public string dish_id;
        public float cooked_game_hour;
        public int worker_id;
        public string cook_source = "staff";
        public int? auto_slot_index;
    }

    public class BusinessCustomerServiceResultDto
    {
        public string customer_id;
        public string dish_id;
        public float served_game_hour;
        public int speed_score = 5;
        public int worker_id;
        public int clear_worker_id;
        public float? delivery_started_game_hour;
        public float? clear_started_game_hour;
    }

    public class BusinessCustomerExpiredResultDto
    {
        public string customer_id;
        public float expired_game_hour;
    }

    public class BusinessScoringSnapshotDto
    {
        public float berry_quantity_multiplier = 0.25f;
        public float recruit_affection_gain_multiplier = 3f;
        public float evolution_affection_gain_multiplier = 0.1f;
        public float same_chain_bonus_multiplier = 1.3f;
    }

    public class BusinessDailySpecialDto
    {
        public string dish_id;
        public string display_name;
        public float bonus_multiplier = 1f;
        public string reason;
    }

    public class BusinessDishModifierDto
    {
        public string dish_id;
        public string display_name;
        public string[] tags;
        public float value_multiplier = 1f;
        public string risk;
        public string description;
        public int tier = 1;
        public int recipe_cost_coins;
        public float base_profit_rate;
        public int tier_service_fee_coins;
    }

    public class BusinessDishEconomySnapshotDto
    {
        public string version;
        public string settlement_model;
        public Dictionary<string, int> berry_sell_prices;
        public int quality_score_min = 2;
        public int quality_score_max = 10;
        public float quality_factor_min = 0.125f;
        public float max_profit_multiplier = 3.5f;
        public Dictionary<string, float> customer_stage_profit_bonus;
        public float daily_special_bonus_multiplier = 1f;
        public float new_dish_bonus_multiplier = 1f;
        public Dictionary<string, float> diversity_bonus_steps;
        public Dictionary<string, BusinessDishModifierDto> dish_modifiers;
    }

    public class BusinessDeliveryOrderDto
    {
        public string order_id;
        public float trigger_game_hour;
        public string berry;
        public int berry_qty;
        public string source_bond;
    }

    public class BusinessSnapshotDto
    {
        public int day;
        public float start_game_hour;
        public Dictionary<string, object>[] active_roster;
        public RestaurantProgressDto restaurant_progress;
        public PokemonSpeciesDto[] unlocked_species;
        public BusinessCustomerEventDto[] customer_timeline;
        public ActiveBondDto[] active_bonds;
        public BondModifiersDto bond_modifiers;
        public Dictionary<string, int> ingredients;
        public Dictionary<string, int> berries;
        public BusinessScoringSnapshotDto scoring;
        public BusinessDailySpecialDto[] daily_specials;
        public BusinessDishEconomySnapshotDto dish_economy;
        public BusinessDeliveryOrderDto[] delivery_orders;
        public string rules_version;
    }

    public class BusinessSessionDto
    {
        public string session_id;
        public string status;
        public int day;
        public string rules_version;
        public int seed;
        public int chunk_seconds;
        public int max_speed;
        public float start_game_hour;
        public float last_confirmed_game_hour;
        public int last_confirmed_chunk;
        public string checksum;
        public BusinessSnapshotDto snapshot;
        public BusinessChunkSummaryDto last_summary;
        public string anomaly_reason;
    }

    public class BusinessStartRequest
    {
        public int day = 1;
        public float start_game_hour = 8f;
    }

    public class BusinessStartResult
    {
        public BusinessSessionDto session;
        public string[] warnings;
    }

    public class BusinessChunkRequest
    {
        public string session_id;
        public int chunk_index;
        public float from_game_hour;
        public float to_game_hour;
        public float real_elapsed_seconds;
        public BusinessSpeedSegmentDto[] speed_segments;
        public string previous_server_checksum;
        public BusinessChunkSummaryDto client_summary = new BusinessChunkSummaryDto();
        public BusinessDishCookResultDto[] cooked_dishes;
        public BusinessCustomerServiceResultDto[] served_customers;
        public BusinessCustomerExpiredResultDto[] expired_customers;
    }

    public class BusinessChunkResult
    {
        public BusinessSessionDto session;
        public BusinessChunkSummaryDto server_summary;
        public Dictionary<string, int> ingredients;
        public Dictionary<string, int> berries;
        public PokedexProgressDto pokedex;
        public RestaurantProgressDto restaurant_progress;
        public PlayerPokemonDto[] updated_pokemon;
        public BusinessCustomerSettlementResultDto[] customer_settlements;
        public bool suspicious;
        public string detail;
    }

    public class BusinessCustomerSettlementResultDto
    {
        public string customer_id;
        public string species_id;
        public string species_name;
        public bool is_shiny;
        public string dish_id;
        public string berry;
        public int berry_qty;
        public int speed_score;
        public float remaining_patience_ratio;
        public float rating_patience_seconds;
        public float patience_freeze_seconds;
        public float rating_green_threshold = 0.5f;
        public float rating_yellow_threshold = 0.2f;
        public int preference_score;
        public int base_score;
        public bool same_chain_bonus_applied;
        public float same_chain_bonus_multiplier;
        public float berry_multiplier;
        public float dish_value_multiplier;
        public float daily_special_bonus_multiplier;
        public float diversity_bonus_multiplier;
        public float final_berry_multiplier;
        public bool daily_special_hit;
        public bool new_dish_today;
        public bool instant_cook_applied;
        public bool ingredient_refund_applied;
        public string cook_source = "staff";
        public int? auto_slot_index;
        public bool articuno_best_rating_applied;
        public int articuno_bonus_berries;
        public int articuno_recruit_affection_bonus;
        public int articuno_evolution_affection_bonus;
        public float zapdos_cook_multiplier = 1f;
        public float moltres_berry_multiplier = 1f;
        public int moltres_bonus_berries;
        public bool mewtwo_cook_boost_applied;
        public bool mewtwo_serve_boost_applied;
        public bool mewtwo_clear_boost_applied;
        public int fairy_tip_berries;
        public float dragon_evening_multiplier = 1f;
        public bool dragon_evening_bonus_applied;
        public int dragon_evening_bonus_berries;
        public int recipe_cost_coins;
        public float quality_factor = 1f;
        public int base_profit_coins;
        public float profit_bonus_rate;
        public int target_gross_coins;
        public int paid_coin_value;
        public int estimated_profit_coins;
        public int recruit_affection_gain;
        public int recruit_affection_current;
        public int recruit_affection_cap;
        public bool can_recruit;
        public string recruitable_visit_id;
        public bool recruitable_visit_created;
        public int evolution_affection_gain;
        public int[] evolution_updated_pokemon_ids;
    }

    public class BusinessFinishRequest
    {
        public string session_id;
        public float? final_game_hour;
        public string previous_server_checksum;
    }

    public class BusinessFinishResult
    {
        public BusinessSessionDto session;
        public BusinessChunkSummaryDto final_summary;
        public Dictionary<string, int> ingredients;
        public Dictionary<string, int> berries;
        public PokedexProgressDto pokedex;
        public RestaurantProgressDto restaurant_progress;
        public PlayerP5State p5;
        public BusinessStaminaAuditDto stamina_audit;
    }

    public class BusinessStaminaChargeDto
    {
        public int pokemon_id;
        public string species_id;
        public string staff_role;
        public float before;
        public float cost;
        public float after;
        public int cook_count;
        public int delivery_count;
        public int clear_count;
    }

    public class BusinessStaminaAuditDto
    {
        public int day;
        public BusinessStaminaChargeDto[] charged;
    }

    public class BusinessCurrentResult
    {
        public BusinessSessionDto session;
        public bool expired;
        public string detail;
    }

    public class BusinessLogChunkDto
    {
        public int chunk_index;
        public float from_game_hour;
        public float to_game_hour;
        public BusinessChunkSummaryDto server_summary;
        public BusinessCustomerSettlementResultDto[] customer_settlements;
        public BusinessCustomerExpiredResultDto[] expired_customers;
        public DateTime? created_at;
    }

    public class BusinessLogSessionDto
    {
        public string session_id;
        public string status;
        public int day;
        public float start_game_hour;
        public float last_confirmed_game_hour;
        public int last_confirmed_chunk;
    }

    public class BusinessLogCurrentResult
    {
        public BusinessLogSessionDto session;
        public BusinessLogChunkDto[] chunks;
        public BusinessChunkSummaryDto final_summary;
        public string detail;
    }

    public class BusinessDebugChunkDto
    {
        public int chunk_index;
        public float from_game_hour;
        public float to_game_hour;
        public string status;
        public string checksum_preview;
        public string previous_checksum_preview;
        public string anomaly_reason;
        public Dictionary<string, object> server_summary;
        public Dictionary<string, object> audit;
        public DateTime? created_at;
    }

    public class BusinessDebugCurrentResult
    {
        public BusinessSessionDto session;
        public string session_checksum_preview;
        public BusinessDebugChunkDto latest_chunk;
        public Dictionary<string, object> last_rejected_chunk_audit;
        public Dictionary<string, object> finish_audit;
        public string detail;
    }
    #endregion

    #region Leaderboard
    public class LeaderboardRow { public int rank; public string username; public int value; }
    #endregion
}
