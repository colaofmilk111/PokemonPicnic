using System.Collections.Generic;
using PokemonPicnic.Data;

namespace PokemonPicnic.Gameplay
{
    public enum CustomerServiceState
    {
        Waiting,
        Cooking,
        ReadyToServe,
        Serving,
        Eating,
        PaidWaitingClear,
        Clearing
    }

    /// <summary>
    /// 一位到访顾客：想吃的菜品（按 最想/想/能 排序，1-3 道）、耐心。
    /// P2 只承载「需求侧」数据；P3 员工出餐后由 CustomerManager.Satisfy 满足。
    /// </summary>
    public class Customer
    {
        public List<Dish> Wants;     // 排序：[0]最想 → 越后越「能」
        public float Patience;       // 剩余耐心(秒)
        public float MaxPatience;    // 满耐心
        public float RatingPatienceSeconds; // 评价百分比使用的耐心池，不包含冰系冻结秒数
        public float PatienceFreezeSeconds; // 入座后冻结池，用于本地乐观评分
        public float RatingGreenThreshold = 0.5f;
        public float RatingYellowThreshold = 0.2f;
        public float FreezePatienceRemaining; // 入座后耐心冻结剩余秒数（羁绊）
        public int SeatIndex = -1;   // 占用的餐位下标，-1=未入座
        public bool BeingServed;     // 正在被出餐（耐心暂停，不会超时离开）
        public string VisitId;       // 服务端顾客票据 id（P5）
        public string SpeciesId;     // 宝可梦图鉴 id（P5）
        public string SpeciesName;   // 展示名
        public string[] SpeciesTypes; // 属性（P5）
        public bool IsShiny;         // 是否闪光
        public bool CanRecruit;      // 结算后是否可招募
        public bool IsRecoveredRecruitable; // 面板从服务端恢复的已结算顾客
        public CustomerServiceState ServiceState = CustomerServiceState.Waiting;
        public string PreparedDishId;
        public string PreparedDishName;
        public bool ElectricInstantCookApplied;
        public string CookSource = "staff";
        public int AutoKitchenSlotIndex = -1;
        public float CookStartedGameHour = -1f;
        public float CookExpectedEndGameHour = -1f;
        public bool MewtwoCookBoostApplied;
        public bool MewtwoServeBoostApplied;
        public bool MewtwoClearBoostApplied;
        public bool FairyPatienceHeld;
        public float EatingSecondsRemaining;
        public string PendingBerry;
        public int PendingBerryQty;
        public string BusinessCustomerId;
        public int DeliveryWorkerId;
        public float DeliveryStartedGameHour = -1f;
        public float ClearStartedGameHour = -1f;
        public float ArrivalGameHour;
        public bool BatchResultRecorded;

        public bool IsLeaving => Patience <= 0f;
        /// <summary>耐心比例 0~1（供进度条显示）。</summary>
        public float PatienceRatio => MaxPatience > 0f ? Patience / MaxPatience : 0f;
        public float RatingPatienceRatio => RatingPatienceSeconds > 0f ? Patience / RatingPatienceSeconds : PatienceRatio;

        public void SetRatingThresholds(float greenThreshold, float yellowThreshold)
        {
            RatingGreenThreshold = ClampThreshold(greenThreshold, 0.5f);
            float yellow = ClampThreshold(yellowThreshold, 0.2f);
            RatingYellowThreshold = yellow > RatingGreenThreshold ? RatingGreenThreshold : yellow;
        }

        public Customer(List<Dish> wants, float patienceSeconds, string visitId = null, string speciesId = null, string speciesName = null, bool isShiny = false, string[] speciesTypes = null)
        {
            Wants = wants;
            MaxPatience = patienceSeconds;
            Patience = patienceSeconds;
            RatingPatienceSeconds = patienceSeconds;
            VisitId = visitId;
            SpeciesId = speciesId;
            SpeciesName = string.IsNullOrEmpty(speciesName) ? "顾客" : speciesName;
            SpeciesTypes = speciesTypes;
            IsShiny = isShiny;
        }

        public void ConfigurePatienceForRating(float ratingPatienceSeconds, float freezeSeconds)
        {
            if (ratingPatienceSeconds > 0f)
            {
                RatingPatienceSeconds = ratingPatienceSeconds;
                MaxPatience = ratingPatienceSeconds;
                if (Patience > MaxPatience) Patience = MaxPatience;
            }
            PatienceFreezeSeconds = freezeSeconds > 0f ? freezeSeconds : 0f;
        }

        private static float ClampThreshold(float value, float fallback)
        {
            if (value <= 0f || value > 1f) return fallback;
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        public Customer(List<Dish> wants, string visitId, string speciesId, string speciesName, bool isShiny, bool canRecruit, string[] speciesTypes = null)
            : this(wants, 0f, visitId, speciesId, speciesName, isShiny, speciesTypes)
        {
            CanRecruit = canRecruit;
            IsRecoveredRecruitable = true;
        }

        /// <summary>想吃的菜的文字（最想在前）。</summary>
        public string WantsText()
        {
            var names = new List<string>(Wants.Count);
            foreach (var d in Wants) names.Add(d.displayName);
            return string.Join("、", names);
        }

        public string DisplayName => $"{(IsShiny ? "闪光 " : "")}{SpeciesName}";

        public string StatusText()
        {
            switch (ServiceState)
            {
                case CustomerServiceState.Cooking: return "\u5236\u4f5c\u4e2d";
                case CustomerServiceState.ReadyToServe: return "\u5f85\u9001\u9910";
                case CustomerServiceState.Serving: return "\u9001\u9910\u4e2d";
                case CustomerServiceState.Eating:
                    return EatingSecondsRemaining > 0f ? $"\u5c31\u9910\u4e2d {System.Math.Ceiling(EatingSecondsRemaining)}s" : "\u5c31\u9910\u4e2d";
                case CustomerServiceState.PaidWaitingClear:
                    return string.IsNullOrEmpty(PendingBerry) ? "\u5df2\u652f\u4ed8\u5f85\u6e05\u7406" : $"\u5df2\u652f\u4ed8 {PendingBerry}\u00d7{PendingBerryQty} \u5f85\u6e05\u7406";
                case CustomerServiceState.Clearing: return "\u6e05\u7406\u4e2d";
                default:
                    if (FairyPatienceHeld) return "\u7b49\u5f85\u4e2d(\u5996\u7cbe\u7f81\u7eca\u7559\u4f4f)";
                    return FreezePatienceRemaining > 0f ? "\u7b49\u5f85\u4e2d(\u51bb\u7ed3)" : "\u7b49\u5f85\u4e2d";
            }
        }
    }
}
