using NUnit.Framework;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Online;

namespace PokemonPicnic.Tests.EditMode
{
    public sealed class AutoKitchenTimingTests
    {
        [Test]
        public void DurationSeconds_AppliesAutoBaseAndCookMultipliers()
        {
            var modifiers = CreateModifiers(
                slots: 2,
                autoBaseSeconds: 7.7778f,
                cookMultiplier: 0.8f,
                zapdosMultiplier: 0.5f);

            float duration = AutoKitchenTiming.DurationSeconds(modifiers, instantCookApplied: false);

            Assert.That(duration, Is.EqualTo(7.7778f * 0.8f * 0.5f).Within(0.00001f));
        }

        [Test]
        public void DurationSeconds_UsesProtocolDefaultsForZeroLegacyValues()
        {
            var modifiers = new BondModifiersDto
            {
                auto_kitchen_slots = 1,
                auto_kitchen_base_cook_seconds = 0f,
                cook_time_multiplier = 0f,
                zapdos_cook_time_multiplier = 0f,
            };

            Assert.That(
                AutoKitchenTiming.DurationSeconds(modifiers, instantCookApplied: false),
                Is.EqualTo(AutoKitchenTiming.DefaultBaseCookSeconds));
        }

        [Test]
        public void DurationSeconds_InstantCookHasNoDuration()
        {
            var modifiers = CreateModifiers(slots: 1, autoBaseSeconds: 10f);

            Assert.That(AutoKitchenTiming.DurationSeconds(modifiers, instantCookApplied: true), Is.Zero);
        }

        [Test]
        public void SafeEndGameHour_RoundsUpToServerIntervalPrecision()
        {
            float end = AutoKitchenTiming.SafeEndGameHour(startGameHour: 8f, durationSeconds: 2.5f);

            Assert.That(end, Is.EqualTo(8.0834f).Within(0.000001f));
        }

        [Test]
        public void SafeEndGameHour_DoesNotAdvanceAnExactBoundary()
        {
            float end = AutoKitchenTiming.SafeEndGameHour(startGameHour: 8f, durationSeconds: 3f);

            Assert.That(end, Is.EqualTo(8.1f).Within(0.000001f));
        }

        [Test]
        public void CookWindow_RemainingSecondsClampsAtEndAndNextStartNeverMovesBackward()
        {
            var window = new AutoKitchenCookWindow(slotIndex: 0, startGameHour: 8f, endGameHour: 8.1f);

            Assert.That(window.RemainingSeconds(8f), Is.EqualTo(3f).Within(0.0001f));
            Assert.That(window.RemainingSeconds(8.1f), Is.Zero);
            Assert.That(window.RemainingSeconds(8.2f), Is.Zero);
            Assert.That(AutoKitchenTiming.NextStartGameHour(8.05f, window.EndGameHour), Is.EqualTo(8.1f));
            Assert.That(AutoKitchenTiming.NextStartGameHour(8.2f, window.EndGameHour), Is.EqualTo(8.2f));
        }

        [TestCase(0f, true)]
        [TestCase(23.9999f, true)]
        [TestCase(24f, false)]
        [TestCase(24.1f, false)]
        [TestCase(-0.1f, false)]
        public void CanStartAtGameHour_RejectsUnrepresentableMidnightStarts(float gameHour, bool expected)
        {
            Assert.That(AutoKitchenTiming.CanStartAtGameHour(gameHour), Is.EqualTo(expected));
        }

        [Test]
        public void TryGetRecoveredWindow_BuildsValidatedAutoWindow()
        {
            var modifiers = CreateModifiers(slots: 2, autoBaseSeconds: 2.5f, zapdosMultiplier: 1f);
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 10f, slotIndex: 1);

            bool ok = AutoKitchenTiming.TryGetRecoveredWindow(customerEvent, modifiers, out var window);

            Assert.That(ok, Is.True);
            Assert.That(window.SlotIndex, Is.EqualTo(1));
            Assert.That(window.StartGameHour, Is.EqualTo(10f));
            Assert.That(window.EndGameHour, Is.EqualTo(10.0834f).Within(0.000001f));
        }

        [Test]
        public void TryGetRecoveredWindow_InstantWindowEndsAtStart()
        {
            var modifiers = CreateModifiers(slots: 1, autoBaseSeconds: 5f);
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 12.25f, slotIndex: 0);
            customerEvent.instant_cook_applied = true;

            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(customerEvent, modifiers, out var window), Is.True);
            Assert.That(window.EndGameHour, Is.EqualTo(window.StartGameHour));
            Assert.That(window.RemainingSeconds(window.StartGameHour), Is.Zero);
        }

        [Test]
        public void TryGetRecoveredWindow_RejectsInvalidEvents()
        {
            var modifiers = CreateModifiers(slots: 1, autoBaseSeconds: 5f);

            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(null, modifiers, out _), Is.False);
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(CreateAutoEvent(8f, 0), null, out _), Is.False);

            BusinessCustomerEventDto missingDish = CreateAutoEvent(8f, 0);
            missingDish.cooked_dish_id = null;
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(missingDish, modifiers, out _), Is.False);

            BusinessCustomerEventDto staffCook = CreateAutoEvent(8f, 0);
            staffCook.cook_source = "staff";
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(staffCook, modifiers, out _), Is.False);

            BusinessCustomerEventDto missingStart = CreateAutoEvent(8f, 0);
            missingStart.cooked_game_hour = null;
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(missingStart, modifiers, out _), Is.False);

            BusinessCustomerEventDto missingSlot = CreateAutoEvent(8f, 0);
            missingSlot.auto_slot_index = null;
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(missingSlot, modifiers, out _), Is.False);

            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(CreateAutoEvent(8f, -1), modifiers, out _), Is.False);
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(CreateAutoEvent(8f, 1), modifiers, out _), Is.False);
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(CreateAutoEvent(-0.01f, 0), modifiers, out _), Is.False);
            Assert.That(AutoKitchenTiming.TryGetRecoveredWindow(CreateAutoEvent(24.01f, 0), modifiers, out _), Is.False);
        }

        private static BondModifiersDto CreateModifiers(
            int slots,
            float autoBaseSeconds,
            float cookMultiplier = 1f,
            float zapdosMultiplier = 1f)
        {
            return new BondModifiersDto
            {
                auto_kitchen_slots = slots,
                auto_kitchen_base_cook_seconds = autoBaseSeconds,
                cook_time_multiplier = cookMultiplier,
                zapdos_cook_time_multiplier = zapdosMultiplier,
            };
        }

        private static BusinessCustomerEventDto CreateAutoEvent(float startGameHour, int slotIndex)
        {
            return new BusinessCustomerEventDto
            {
                customer_id = "c0001",
                cooked_dish_id = "lettuce_salad",
                cooked_game_hour = startGameHour,
                cook_source = "auto",
                auto_slot_index = slotIndex,
            };
        }
    }
}
