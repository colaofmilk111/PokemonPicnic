using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using PokemonPicnic.Data;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Online;
using UnityEngine;

namespace PokemonPicnic.Tests.PlayMode
{
    public sealed class AutoKitchenRecoveryPlayModeTests
    {
        private const string DishId = "lettuce_salad";

        [Test]
        public void ApplyRecoveredCookedState_BeforeAutoEndRestoresCookingState()
        {
            Customer customer = CreateCustomer();
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 10f, instant: false);
            BondModifiersDto modifiers = CreateModifiers(autoBaseSeconds: 2.5f);

            ApplyRecoveredCookedState(customer, customerEvent, modifiers, currentGameHour: 10.05f);

            Assert.That(customer.ServiceState, Is.EqualTo(CustomerServiceState.Cooking));
            Assert.That(customer.BeingServed, Is.True);
            Assert.That(customer.PreparedDishId, Is.EqualTo(DishId));
            Assert.That(customer.PreparedDishName, Is.EqualTo("Test Salad"));
            Assert.That(customer.CookSource, Is.EqualTo("auto"));
            Assert.That(customer.AutoKitchenSlotIndex, Is.Zero);
            Assert.That(customer.CookStartedGameHour, Is.EqualTo(10f));
            Assert.That(customer.CookExpectedEndGameHour, Is.EqualTo(10.0834f).Within(0.000001f));
        }

        [Test]
        public void ApplyRecoveredCookedState_AtAutoEndRestoresReadyToServeState()
        {
            Customer customer = CreateCustomer();
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 10f, instant: false);
            BondModifiersDto modifiers = CreateModifiers(autoBaseSeconds: 2.5f);
            float endGameHour = AutoKitchenTiming.SafeEndGameHour(10f, 2.5f);

            ApplyRecoveredCookedState(customer, customerEvent, modifiers, currentGameHour: endGameHour);

            Assert.That(customer.ServiceState, Is.EqualTo(CustomerServiceState.ReadyToServe));
            Assert.That(customer.BeingServed, Is.True);
            Assert.That(customer.CookExpectedEndGameHour, Is.EqualTo(endGameHour));
        }

        [Test]
        public void ApplyRecoveredCookedState_InstantCookRestoresReadyToServeState()
        {
            Customer customer = CreateCustomer();
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 12.25f, instant: true);
            BondModifiersDto modifiers = CreateModifiers(autoBaseSeconds: 5f);

            ApplyRecoveredCookedState(customer, customerEvent, modifiers, currentGameHour: 12.25f);

            Assert.That(customer.ServiceState, Is.EqualTo(CustomerServiceState.ReadyToServe));
            Assert.That(customer.BeingServed, Is.True);
            Assert.That(customer.ElectricInstantCookApplied, Is.True);
            Assert.That(customer.CookStartedGameHour, Is.EqualTo(12.25f));
            Assert.That(customer.CookExpectedEndGameHour, Is.EqualTo(12.25f));
        }

        [Test]
        public void ReconcileRecoveredAutoCookJobsAt_RestoresOneTaskIdempotently()
        {
            Customer customer = CreateCustomer();
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 10f, instant: false);
            BondModifiersDto modifiers = CreateModifiers(autoBaseSeconds: 2.5f);
            ApplyRecoveredCookedState(customer, customerEvent, modifiers, currentGameHour: 10.05f);

            CreateKitchenFixture(out GameObject managerObject, out CustomerManager manager, out GameObject kitchenObject, out KitchenManager kitchen);
            try
            {
                CustomerList(manager).Add(customer);

                ReconcileRecoveredAutoCookJobsAt(kitchen, currentGameHour: 10.05f);
                Assert.That(kitchen.ActiveTaskCount, Is.EqualTo(1));

                ReconcileRecoveredAutoCookJobsAt(kitchen, currentGameHour: 10.05f);
                Assert.That(kitchen.ActiveTaskCount, Is.EqualTo(1), "repeated reconciliation must not duplicate the recovered job");
                Assert.That(customer.ServiceState, Is.EqualTo(CustomerServiceState.Cooking));
            }
            finally
            {
                Object.DestroyImmediate(kitchenObject);
                Object.DestroyImmediate(managerObject);
            }
        }

        [Test]
        public void ReconcileRecoveredAutoCookJobsAt_AtEndFinishesWithoutCreatingTask()
        {
            Customer customer = CreateCustomer();
            BusinessCustomerEventDto customerEvent = CreateAutoEvent(startGameHour: 10f, instant: false);
            BondModifiersDto modifiers = CreateModifiers(autoBaseSeconds: 2.5f);
            ApplyRecoveredCookedState(customer, customerEvent, modifiers, currentGameHour: 10.05f);
            float endGameHour = customer.CookExpectedEndGameHour;

            CreateKitchenFixture(out GameObject managerObject, out CustomerManager manager, out GameObject kitchenObject, out KitchenManager kitchen);
            try
            {
                CustomerList(manager).Add(customer);

                ReconcileRecoveredAutoCookJobsAt(kitchen, currentGameHour: endGameHour);

                Assert.That(customer.ServiceState, Is.EqualTo(CustomerServiceState.ReadyToServe));
                Assert.That(customer.BeingServed, Is.True);
                Assert.That(kitchen.ActiveTaskCount, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(kitchenObject);
                Object.DestroyImmediate(managerObject);
            }
        }

        private static void ApplyRecoveredCookedState(
            Customer customer,
            BusinessCustomerEventDto customerEvent,
            BondModifiersDto modifiers,
            float currentGameHour)
        {
            MethodInfo method = typeof(CustomerManager).GetMethod(
                "ApplyRecoveredCookedState",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method.Invoke(null, new object[] { customer, customerEvent, modifiers, currentGameHour });
        }

        private static void ReconcileRecoveredAutoCookJobsAt(KitchenManager kitchen, float currentGameHour)
        {
            MethodInfo method = typeof(KitchenManager).GetMethod(
                "ReconcileRecoveredAutoCookJobsAt",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method.Invoke(kitchen, new object[] { currentGameHour });
        }

        private static void CreateKitchenFixture(
            out GameObject managerObject,
            out CustomerManager manager,
            out GameObject kitchenObject,
            out KitchenManager kitchen)
        {
            managerObject = new GameObject("CustomerManager_AutoRecoveryTest");
            managerObject.SetActive(false);
            manager = managerObject.AddComponent<CustomerManager>();

            kitchenObject = new GameObject("KitchenManager_AutoRecoveryTest");
            kitchenObject.SetActive(false);
            kitchen = kitchenObject.AddComponent<KitchenManager>();
            SetPrivateField(kitchen, "customerManager", manager);
        }

        private static List<Customer> CustomerList(CustomerManager manager)
        {
            FieldInfo field = typeof(CustomerManager).GetField("_customers", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            var customers = field.GetValue(manager) as List<Customer>;
            Assert.That(customers, Is.Not.Null);
            return customers;
        }

        private static void SetPrivateField<T>(object target, string fieldName, T value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, fieldName);
            field.SetValue(target, value);
        }

        private static Customer CreateCustomer()
        {
            return new Customer(
                new List<Dish>
                {
                    new Dish { id = DishId, displayName = "Test Salad", tier = 1 },
                },
                patienceSeconds: 10f,
                speciesId: "0001",
                speciesName: "Test Customer");
        }

        private static BusinessCustomerEventDto CreateAutoEvent(float startGameHour, bool instant)
        {
            return new BusinessCustomerEventDto
            {
                customer_id = "c0048",
                cooked_dish_id = DishId,
                cooked_game_hour = startGameHour,
                cook_source = "auto",
                auto_slot_index = 0,
                instant_cook_applied = instant,
            };
        }

        private static BondModifiersDto CreateModifiers(float autoBaseSeconds)
        {
            return new BondModifiersDto
            {
                auto_kitchen_slots = 1,
                auto_kitchen_base_cook_seconds = autoBaseSeconds,
                cook_time_multiplier = 1f,
                zapdos_cook_time_multiplier = 1f,
            };
        }
    }
}
