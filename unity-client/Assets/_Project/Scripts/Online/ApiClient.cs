using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PokemonPicnic.Core;
using PokemonPicnic.Data;
using PokemonPicnic.Network;
using UnityEngine;

namespace PokemonPicnic.Online
{
    /// <summary>后端 REST 客户端。持有 BaseUrl 与 JWT，提供各业务的异步调用。</summary>
    public class ApiClient : Singleton<ApiClient>
    {
        [SerializeField] private string baseUrl = "http://127.0.0.1:8000/api/v1";
        [SerializeField] private string webGlBasePath = "/api/v1";
        [SerializeField, Min(5f)] private float sessionCheckIntervalSeconds = 10f;

        private const string TokenKey = "pp_jwt";
        private const string AccountTokenKey = "pp_account_jwt";
        /// <summary>PlayerPrefs 中保存登录 token 的键名（供编辑器工具引用）。</summary>
        public const string PrefKeyToken = TokenKey;
        public const string PrefKeyAccountToken = AccountTokenKey;

        public string Token { get; private set; }
        public string AccountToken { get; private set; }
        public bool IsLoggedIn => !string.IsNullOrEmpty(Token);
        public bool HasAccountToken => !string.IsNullOrEmpty(AccountToken);
        public bool HasAnyToken => IsLoggedIn || HasAccountToken;
        public SaveSlotSummaryDto[] CachedSaveSlots { get; private set; } = Array.Empty<SaveSlotSummaryDto>();
        public event Action<string> AuthenticationInvalidated;

        private float _nextSessionCheckAt;
        private bool _sessionCheckInFlight;

        /// <summary>最近一次请求失败时后端返回的 detail（如"用户名已被占用"），供 UI 展示具体原因。</summary>
        public string LastErrorDetail { get; private set; } = "";
        /// <summary>最近一次请求的 HTTP 状态码；连接失败时通常为 0。</summary>
        public int LastStatusCode { get; private set; }

        public string LastErrorOr(string fallback)
            => string.IsNullOrEmpty(LastErrorDetail) ? fallback : LastErrorDetail;

        public void ClearLastError()
        {
            LastErrorDetail = "";
            LastStatusCode = 0;
        }

        protected override void Awake()
        {
            base.Awake();
            Token = PlayerPrefs.GetString(TokenKey, null);
            AccountToken = PlayerPrefs.GetString(AccountTokenKey, null);
            ScheduleSessionCheck();
        }

        public void SetToken(string token)
        {
            Token = token;
            if (string.IsNullOrEmpty(token)) PlayerPrefs.DeleteKey(TokenKey);
            else PlayerPrefs.SetString(TokenKey, token);
            PlayerPrefs.Save();
            ScheduleSessionCheck();
        }

        public void SetAccountToken(string token)
        {
            AccountToken = token;
            if (string.IsNullOrEmpty(token)) PlayerPrefs.DeleteKey(AccountTokenKey);
            else PlayerPrefs.SetString(AccountTokenKey, token);
            PlayerPrefs.Save();
        }

        public void SetSelectedSaveTokens(string saveToken, string accountToken = null)
        {
            SetToken(saveToken);
            if (!string.IsNullOrEmpty(accountToken)) SetAccountToken(accountToken);
        }

        public void Logout()
        {
            SetToken(null);
            SetAccountToken(null);
            CachedSaveSlots = Array.Empty<SaveSlotSummaryDto>();
        }

        private void Update()
        {
            if (!IsLoggedIn || _sessionCheckInFlight || Time.unscaledTime < _nextSessionCheckAt) return;
            _sessionCheckInFlight = true;
            ScheduleSessionCheck();
            _ = CheckSessionAsync();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && IsLoggedIn) _nextSessionCheckAt = 0f;
        }

        private void OnApplicationPause(bool isPaused)
        {
            if (!isPaused && IsLoggedIn) _nextSessionCheckAt = 0f;
        }

        private void ScheduleSessionCheck()
        {
            _nextSessionCheckAt = Time.unscaledTime + Mathf.Max(5f, sessionCheckIntervalSeconds);
        }

        private async Task CheckSessionAsync()
        {
            try
            {
                await SendAsync<SendCodeResult>(HttpMethod.GET, "/auth/session", silent: true);
            }
            finally
            {
                _sessionCheckInFlight = false;
            }
        }

        private string Url(string path) => $"{ResolveBaseUrl().TrimEnd('/')}/{path.TrimStart('/')}";

        private string ResolveBaseUrl()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!string.IsNullOrWhiteSpace(webGlBasePath)
                && Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var pageUri)
                && Uri.TryCreate(pageUri, webGlBasePath, out var apiUri))
            {
                return apiUri.GetLeftPart(UriPartial.Path);
            }
#endif
            return baseUrl;
        }

        private async Task<T> SendAsync<T>(
            HttpMethod method,
            string path,
            object body = null,
            int timeoutSeconds = 15,
            bool silent = false,
            string authToken = null)
        {
            if (!silent) ClearLastError();
            string json = body == null ? null : JsonConvert.SerializeObject(body);
            string requestToken = authToken ?? Token;
            var resp = await UnityHttpClient.SendAsync(method, Url(path), json, requestToken, timeoutSeconds);
            if (!silent) LastStatusCode = resp.status;
            if (!resp.ok)
            {
                string detail = BuildErrorDetail(resp);
                if (!silent) LastErrorDetail = detail; // 透传后端 detail；连接失败时给出本地可读原因。
                if (!silent || resp.status == 401) Debug.LogError($"[ApiClient] {method} {path} -> {resp}");
                if (ShouldInvalidateAuthentication(path, requestToken, resp))
                    InvalidateAuthentication(detail);
                return default;
            }
            if (!silent) LastErrorDetail = "";
            return string.IsNullOrEmpty(resp.body) ? default : JsonConvert.DeserializeObject<T>(resp.body);
        }

        private bool ShouldInvalidateAuthentication(string path, string requestToken, HttpResponse resp)
        {
            return resp.status == 401
                   && !string.IsNullOrEmpty(requestToken)
                   && (requestToken == Token || requestToken == AccountToken)
                   && !string.Equals(path, "/auth/login", StringComparison.OrdinalIgnoreCase);
        }

        private void InvalidateAuthentication(string detail)
        {
            if (!HasAnyToken) return;
            Logout();
            AuthenticationInvalidated?.Invoke(
                string.IsNullOrEmpty(detail) ? "登录已失效，请重新登录" : detail);
        }

        /// <summary>从错误响应体解析 detail 字段（FastAPI 统一为 {"detail": "..."}）。</summary>
        private static string ParseErrorDetail(string errorBody)
        {
            if (string.IsNullOrEmpty(errorBody)) return "";
            try
            {
                var d = JToken.Parse(errorBody)["detail"];
                if (d == null) return "";
                return d.Type == JTokenType.String ? d.ToString() : "请求参数有误";
            }
            catch { return ""; }
        }

        private static string BuildErrorDetail(HttpResponse resp)
        {
            string detail = ParseErrorDetail(resp.body);
            if (!string.IsNullOrEmpty(detail)) return detail;
            if (!string.IsNullOrEmpty(resp.error)) return resp.error;
            if (!string.IsNullOrEmpty(resp.body)) return resp.body;
            return resp.status <= 0 ? "无法连接服务器" : $"HTTP {resp.status} 请求失败";
        }

        #region Auth
        /// <summary>发送邮箱验证码（purpose: register / reset）。
        /// register 时可传 username，后端会提前校验用户名/邮箱唯一。开发模式下 result.dev_code 带回验证码。</summary>
        public Task<CaptchaSessionResult> CreateCaptchaSessionAsync(string email, string purpose = "register", string username = null)
            => SendAsync<CaptchaSessionResult>(HttpMethod.POST, "/auth/captcha/session",
                new CaptchaSessionRequest { email = string.IsNullOrEmpty(email) ? null : email, purpose = purpose, username = username });

        public Task<CaptchaSessionStatusResult> GetCaptchaSessionStatusAsync(string sessionId)
            => SendAsync<CaptchaSessionStatusResult>(HttpMethod.GET, $"/auth/captcha/session/{sessionId}");

        public Task<SendCodeResult> SendCodeAsync(string email, string purpose = "register", string username = null, string riskTicket = null)
            => SendAsync<SendCodeResult>(HttpMethod.POST, "/auth/send-code",
                new SendCodeRequest { email = string.IsNullOrEmpty(email) ? null : email, purpose = purpose, username = username, risk_ticket = riskTicket }, timeoutSeconds: 45);

        /// <summary>邮箱 + 验证码注册（账号与邮箱绑定，一个邮箱一个账号）。</summary>
        public async Task<TokenResponse> RegisterAsync(string username, string email, string password, string code)
        {
            var t = await SendAsync<TokenResponse>(HttpMethod.POST, "/auth/register",
                new RegisterRequest { username = username, email = email, password = password, code = code });
            if (t != null)
            {
                SetToken(t.access_token);
                SetAccountToken(t.account_token);
                CachedSaveSlots = t.save_slots ?? Array.Empty<SaveSlotSummaryDto>();
            }
            return t;
        }

        public async Task<TokenResponse> LoginAsync(string username, string password, string riskTicket = null)
        {
            var t = await SendAsync<TokenResponse>(HttpMethod.POST, "/auth/login",
                new LoginRequest { username = username, password = password, risk_ticket = riskTicket });
            if (t != null)
            {
                SetAccountToken(t.account_token);
                SetToken(t.requires_slot_selection ? null : t.access_token);
                CachedSaveSlots = t.save_slots ?? Array.Empty<SaveSlotSummaryDto>();
            }
            return t;
        }

        /// <summary>忘记密码：用邮箱验证码重置密码。</summary>
        public Task<SendCodeResult> ResetPasswordAsync(string identifier, string code, string newPassword)
        {
            bool isEmail = !string.IsNullOrEmpty(identifier) && identifier.Contains("@");
            return SendAsync<SendCodeResult>(HttpMethod.POST, "/auth/reset-password",
                new ResetPasswordRequest { email = isEmail ? identifier : null, username = isEmail ? null : identifier, code = code, new_password = newPassword });
        }

        public Task<PlayerDto> GetMeAsync() => SendAsync<PlayerDto>(HttpMethod.GET, "/game/me");

        public async Task<SaveSlotListResult> GetSaveSlotsAsync()
        {
            var result = await SendAsync<SaveSlotListResult>(
                HttpMethod.GET, "/auth/save-slots", authToken: AccountToken);
            if (result?.save_slots != null) CachedSaveSlots = result.save_slots;
            return result;
        }

        public async Task<TokenResponse> SelectSaveSlotAsync(int slotId)
        {
            var result = await SendAsync<TokenResponse>(
                HttpMethod.POST,
                "/auth/save-slots/select",
                new SaveSlotRequest { slot_id = slotId },
                authToken: AccountToken);
            if (result?.save_slots != null) CachedSaveSlots = result.save_slots;
            return result;
        }

        public async Task<SaveSlotListResult> CreateSaveSlotAsync()
        {
            var result = await SendAsync<SaveSlotListResult>(
                HttpMethod.POST, "/auth/save-slots/create", authToken: AccountToken);
            if (result?.save_slots != null) CachedSaveSlots = result.save_slots;
            return result;
        }

        public async Task<SaveSlotListResult> SetMainSaveSlotAsync(int slotId)
        {
            var result = await SendAsync<SaveSlotListResult>(
                HttpMethod.POST,
                "/auth/save-slots/set-main",
                new SaveSlotRequest { slot_id = slotId },
                authToken: AccountToken);
            if (result?.save_slots != null) CachedSaveSlots = result.save_slots;
            return result;
        }

        public async Task<SaveSlotListResult> DeleteSaveSlotAsync(int slotId)
        {
            var result = await SendAsync<SaveSlotListResult>(
                HttpMethod.POST,
                "/auth/save-slots/delete",
                new SaveSlotRequest { slot_id = slotId },
                authToken: AccountToken);
            if (result?.save_slots != null) CachedSaveSlots = result.save_slots;
            return result;
        }
        #endregion

        #region Game State
        public Task<SyncResult> SyncProgressAsync(ProgressSync payload)
            => SendAsync<SyncResult>(HttpMethod.POST, "/game/sync", payload);
        #endregion

        #region Economy (P4 服务端权威)
        public Task<BuyResult> BuyIngredientAsync(string ingredient, int qty)
            => SendAsync<BuyResult>(HttpMethod.POST, "/game/buy-ingredient",
                new BuyIngredientRequest { ingredient = IngredientCatalog.NormalizeKey(ingredient), qty = qty });

        public Task<BuyResult> BuyIngredientsAsync(System.Collections.Generic.Dictionary<string, int> ingredients)
            => SendAsync<BuyResult>(HttpMethod.POST, "/game/buy-ingredients",
                new BuyIngredientsRequest { ingredients = IngredientCatalog.NormalizeCounts(ingredients) });

        public Task<BuyResult> BuyDishAsync(string dishId, int qty)
            => SendAsync<BuyResult>(HttpMethod.POST, "/game/buy-dish", new BuyDishRequest { dish_id = dishId, qty = qty });

        public Task<CookDishResult> CookDishAsync(string dishId)
            => SendAsync<CookDishResult>(HttpMethod.POST, "/game/cook-dish", new CookDishRequest { dish_id = dishId });

        public Task<SellResult> SellBerriesAsync(string berry, int qty)
            => SendAsync<SellResult>(HttpMethod.POST, "/game/sell-berries", new SellBerriesRequest { berry = berry, qty = qty });

        public Task<SellIngredientResult> SellIngredientAsync(string ingredient, int qty)
            => SendAsync<SellIngredientResult>(HttpMethod.POST, "/game/sell-ingredient",
                new SellIngredientRequest { ingredient = IngredientCatalog.NormalizeKey(ingredient), qty = qty });

        public Task<EarnBerriesResult> EarnBerriesAsync(string berry, int qty)
            => SendAsync<EarnBerriesResult>(HttpMethod.POST, "/game/earn-berries", new EarnBerriesRequest { berry = berry, qty = qty });
        #endregion

        #region P5 Pokemon Progression
        public Task<CustomerVisitDto> SpawnCustomerAsync(int wantCount = 1, int dishTier = 1, int? speciesStage = null)
            => SendAsync<CustomerVisitDto>(HttpMethod.POST, "/game/customers/spawn",
                new SpawnCustomerRequest { want_count = wantCount, dish_tier = dishTier, species_stage = speciesStage });

        public Task<PokemonSpeciesDto[]> GetPokemonSpeciesAsync()
            => SendAsync<PokemonSpeciesDto[]>(HttpMethod.GET, "/pokemon/species");

        public Task<SettleCustomerResult> SettleCustomerAsync(string visitId, string dishId, int speedScore)
            => SendAsync<SettleCustomerResult>(HttpMethod.POST, "/game/customers/settle",
                new SettleCustomerRequest { visit_id = visitId, dish_id = dishId, speed_score = speedScore });

        public Task<CustomerVisitListOut> GetRecruitableCustomersAsync()
            => SendAsync<CustomerVisitListOut>(HttpMethod.GET, "/game/customers/recruitable");

        public Task<AbandonCustomerResult> AbandonCustomerAsync(string visitId, string reason = "abandoned")
            => SendAsync<AbandonCustomerResult>(HttpMethod.POST, "/game/customers/abandon",
                new AbandonCustomerRequest { visit_id = visitId, reason = reason });

        public Task<RosterUpdateResult> UpdateRosterAsync(int[] activePokemonIds, System.Collections.Generic.Dictionary<string, string> staffRoles = null)
            => SendAsync<RosterUpdateResult>(HttpMethod.POST, "/game/roster",
                new RosterUpdateRequest { active_pokemon_ids = activePokemonIds, staff_roles = staffRoles ?? new System.Collections.Generic.Dictionary<string, string>() });

        public Task<RecruitResult> RecruitAsync(string visitId)
            => SendAsync<RecruitResult>(HttpMethod.POST, "/game/recruit", new RecruitRequest { visit_id = visitId });

        public Task<EvolveResult> EvolveAsync(int pokemonId, string targetSpeciesId)
            => SendAsync<EvolveResult>(HttpMethod.POST, "/game/evolve",
                new EvolveRequest { pokemon_id = pokemonId, target_species_id = targetSpeciesId });

        public Task<BusinessStartResult> StartBusinessAsync(int day, float startGameHour)
            => SendAsync<BusinessStartResult>(HttpMethod.POST, "/game/business/start",
                new BusinessStartRequest { day = day, start_game_hour = startGameHour }, timeoutSeconds: 30);

        public Task<BusinessChunkResult> SubmitBusinessChunkAsync(BusinessChunkRequest payload)
            => SendAsync<BusinessChunkResult>(HttpMethod.POST, "/game/business/chunk", payload, timeoutSeconds: 30);

        public Task<BusinessFinishResult> FinishBusinessAsync(string sessionId, float finalGameHour, string previousChecksum)
            => SendAsync<BusinessFinishResult>(HttpMethod.POST, "/game/business/finish",
                new BusinessFinishRequest { session_id = sessionId, final_game_hour = finalGameHour, previous_server_checksum = previousChecksum }, timeoutSeconds: 30);

        public Task<BusinessCurrentResult> GetCurrentBusinessAsync()
            => SendAsync<BusinessCurrentResult>(HttpMethod.GET, "/game/business/current", timeoutSeconds: 30);

        public Task<BusinessLogCurrentResult> GetCurrentBusinessLogAsync()
            => SendAsync<BusinessLogCurrentResult>(HttpMethod.GET, "/game/business/log/current", timeoutSeconds: 30);

        public Task<BusinessDebugCurrentResult> GetCurrentBusinessDebugAsync()
            => SendAsync<BusinessDebugCurrentResult>(HttpMethod.GET, "/game/business/debug/current", timeoutSeconds: 30);

        public Task<PlayerP5State> UpdateBondChoicesAsync(string dittoType, string mewBonusType)
            => SendAsync<PlayerP5State>(HttpMethod.POST, "/game/bonds/choices",
                new BondChoicesUpdateRequest { ditto_type = string.IsNullOrEmpty(dittoType) ? null : dittoType, mew_bonus_type = string.IsNullOrEmpty(mewBonusType) ? null : mewBonusType });
        #endregion

        #region Leaderboard
        public Task<LeaderboardRow[]> GetLeaderboardAsync(string metric = "coins", int limit = 20)
            => SendAsync<LeaderboardRow[]>(HttpMethod.GET, $"/leaderboard?metric={metric}&limit={limit}");
        #endregion
    }
}
