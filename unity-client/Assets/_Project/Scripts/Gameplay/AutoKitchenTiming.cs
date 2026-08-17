using System;
using PokemonPicnic.Online;
using UnityEngine;

namespace PokemonPicnic.Gameplay
{
    public readonly struct AutoKitchenCookWindow
    {
        public AutoKitchenCookWindow(int slotIndex, float startGameHour, float endGameHour)
        {
            SlotIndex = slotIndex;
            StartGameHour = startGameHour;
            EndGameHour = endGameHour;
        }

        public int SlotIndex { get; }
        public float StartGameHour { get; }
        public float EndGameHour { get; }

        public float RemainingSeconds(float currentGameHour)
        {
            return AutoKitchenTiming.RemainingSeconds(EndGameHour, currentGameHour);
        }
    }

    public static class AutoKitchenTiming
    {
        public const float SecondsPerGameHour = 30f;
        public const float DefaultBaseCookSeconds = 5f;
        private const double GameHourPrecision = 10000d;
        private const double FloatBoundaryEpsilon = 0.01d;

        public static float DurationSeconds(BondModifiersDto modifiers, bool instantCookApplied)
        {
            if (instantCookApplied) return 0f;

            float baseSeconds = Mathf.Max(
                0.05f,
                ValueOrDefault(modifiers?.auto_kitchen_base_cook_seconds ?? 0f, DefaultBaseCookSeconds));
            float cookMultiplier = ValueOrDefault(modifiers?.cook_time_multiplier ?? 0f, 1f);
            float zapdosMultiplier = ValueOrDefault(modifiers?.zapdos_cook_time_multiplier ?? 0f, 1f);
            return Mathf.Max(0.05f, baseSeconds * cookMultiplier * zapdosMultiplier);
        }

        public static float SafeEndGameHour(float startGameHour, float durationSeconds)
        {
            if (durationSeconds <= 0f) return startGameHour;

            double rawEnd = startGameHour + durationSeconds / (double)SecondsPerGameHour;
            // Match the server's four-decimal interval boundary while ignoring float noise at exact boundaries.
            double safeEnd = Math.Ceiling(rawEnd * GameHourPrecision - FloatBoundaryEpsilon) / GameHourPrecision;
            return (float)safeEnd;
        }

        public static float NextStartGameHour(float currentGameHour, float previousSafeEndGameHour)
        {
            return Mathf.Max(currentGameHour, previousSafeEndGameHour);
        }

        public static bool CanStartAtGameHour(float gameHour)
        {
            return gameHour >= 0f && gameHour < 24f;
        }

        public static float RemainingSeconds(float safeEndGameHour, float currentGameHour)
        {
            return Mathf.Max(0f, (safeEndGameHour - currentGameHour) * SecondsPerGameHour);
        }

        public static bool TryGetRecoveredWindow(
            BusinessCustomerEventDto customerEvent,
            BondModifiersDto modifiers,
            out AutoKitchenCookWindow window)
        {
            window = default;
            if (customerEvent == null || modifiers == null) return false;
            if (string.IsNullOrEmpty(customerEvent.cooked_dish_id)) return false;
            if (!string.Equals(customerEvent.cook_source, "auto", StringComparison.Ordinal)) return false;
            if (!customerEvent.cooked_game_hour.HasValue || !customerEvent.auto_slot_index.HasValue) return false;

            int slotIndex = customerEvent.auto_slot_index.Value;
            if (slotIndex < 0 || slotIndex >= Mathf.Max(0, modifiers.auto_kitchen_slots)) return false;

            float startGameHour = customerEvent.cooked_game_hour.Value;
            if (startGameHour < 0f || startGameHour > 24f) return false;

            float durationSeconds = DurationSeconds(modifiers, customerEvent.instant_cook_applied);
            window = new AutoKitchenCookWindow(
                slotIndex,
                startGameHour,
                SafeEndGameHour(startGameHour, durationSeconds));
            return true;
        }

        private static float ValueOrDefault(float value, float fallback)
        {
            return value == 0f ? fallback : value;
        }
    }
}
