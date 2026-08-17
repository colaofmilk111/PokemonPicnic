using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using PokemonPicnic.Core;
using PokemonPicnic.Data;
using PokemonPicnic.Gameplay;
using PokemonPicnic.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace PokemonPicnic.Tests.PlayMode
{
    public sealed class RestaurantWorldPlayModeTests
    {
        [UnityTest]
        public IEnumerator GameFlow_GatesUiAndWorldRootsTogether()
        {
            var authRoot = new GameObject("AuthRoot_Test");
            var gameRoot = new GameObject("GameRoot_Test");
            var worldRoot = new GameObject("RestaurantWorldRoot_Test");
            var flowObject = new GameObject("GameFlow_Test");
            flowObject.SetActive(false);
            var flow = flowObject.AddComponent<GameFlow>();
            SetPrivateField(flow, "authRoot", authRoot);
            SetPrivateField(flow, "gameRoot", gameRoot);
            SetPrivateField(flow, "gameWorldRoot", worldRoot);

            flowObject.SetActive(true);
            yield return null;

            Assert.That(flow.Current, Is.EqualTo(GameFlow.Phase.Auth));
            Assert.That(authRoot.activeSelf, Is.True);
            Assert.That(gameRoot.activeSelf, Is.False);
            Assert.That(worldRoot.activeSelf, Is.False);

            flow.EnterGame();

            Assert.That(flow.Current, Is.EqualTo(GameFlow.Phase.InGame));
            Assert.That(authRoot.activeSelf, Is.False);
            Assert.That(gameRoot.activeSelf, Is.True);
            Assert.That(worldRoot.activeSelf, Is.True);
            Assert.That(flow.GameWorldRoot, Is.SameAs(worldRoot));

            flow.ExitToAuth();

            Assert.That(flow.Current, Is.EqualTo(GameFlow.Phase.Auth));
            Assert.That(authRoot.activeSelf, Is.True);
            Assert.That(gameRoot.activeSelf, Is.False);
            Assert.That(worldRoot.activeSelf, Is.False);

            Object.Destroy(flowObject);
            Object.Destroy(authRoot);
            Object.Destroy(gameRoot);
            Object.Destroy(worldRoot);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Presenter_RebuildsIdempotentlyAndClearsTrackedActors()
        {
            var managerObject = new GameObject("CustomerManager_Test");
            managerObject.SetActive(false);
            var customerManager = managerObject.AddComponent<CustomerManager>();

            var worldRoot = new GameObject("RestaurantWorldRoot_Test");
            worldRoot.SetActive(false);
            var presenter = worldRoot.AddComponent<RestaurantWorldPresenter>();
            RestaurantLayout layout = RestaurantLayout.CreateDefault();
            presenter.Configure(
                source: customerManager,
                cycle: null,
                restaurantLayout: layout,
                floor: null,
                counter: null,
                stool: null,
                cushion: null,
                expansionA: null,
                expansionB: null,
                entrance: null,
                fallbackCustomer: null,
                berryPile: null,
                shiny: null,
                waiting: null,
                cooking: null,
                serving: null,
                eating: null,
                paid: null,
                clearing: null,
                availableSpeciesSprites: new List<SpeciesWorldSprite>());

            AssertStaticWorld(worldRoot.transform, presenter);

            presenter.RebuildStaticWorld();
            yield return null;
            AssertStaticWorld(worldRoot.transform, presenter);

            presenter.RebuildStaticWorld();
            yield return null;
            AssertStaticWorld(worldRoot.transform, presenter);

            var customer = new Customer(
                new List<Dish>(),
                patienceSeconds: 10f,
                speciesId: "0001",
                speciesName: "Test Customer");
            customer.SeatIndex = 0;
            CustomerList(customerManager).Add(customer);
            presenter.ReconcileCustomers();

            Assert.That(presenter.ActiveActorCount, Is.EqualTo(1));
            Assert.That(worldRoot.transform.Find("Customers").childCount, Is.EqualTo(1));

            presenter.ClearActorsImmediate();

            Assert.That(presenter.ActiveActorCount, Is.Zero);
            yield return null;
            Assert.That(worldRoot.transform.Find("Customers").childCount, Is.Zero);

            presenter.RemoveGeneratedObjectsForSceneSave();
            yield return null;
            Assert.That(worldRoot.transform.Find("Environment"), Is.Null);
            Assert.That(worldRoot.transform.Find("Seats"), Is.Null);
            Assert.That(worldRoot.transform.Find("Customers"), Is.Null);

            presenter.RebuildStaticWorld();
            yield return null;
            AssertStaticWorld(worldRoot.transform, presenter);

            Object.Destroy(layout);
            Object.Destroy(worldRoot);
            Object.Destroy(managerObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Presenter_FollowsManagerEventsWithoutDuplicatesAndKeepsPaidPresentationUntilExit()
        {
            var managerObject = new GameObject("CustomerManager_EventsTest");
            managerObject.SetActive(false);
            var customerManager = managerObject.AddComponent<CustomerManager>();
            var worldRoot = new GameObject("RestaurantWorldRoot_EventsTest");
            var presenter = worldRoot.AddComponent<RestaurantWorldPresenter>();
            RestaurantLayout layout = RestaurantLayout.CreateDefault();
            var texture = new Texture2D(2, 2);
            Sprite fallbackSprite = CreateTestSprite(texture);
            Sprite speciesSprite = CreateTestSprite(texture);
            Sprite waitingSprite = CreateTestSprite(texture);
            Sprite paidSprite = CreateTestSprite(texture);
            Sprite berrySprite = CreateTestSprite(texture);

            presenter.Configure(
                source: customerManager,
                cycle: null,
                restaurantLayout: layout,
                floor: null,
                counter: null,
                stool: null,
                cushion: null,
                expansionA: null,
                expansionB: null,
                entrance: null,
                fallbackCustomer: fallbackSprite,
                berryPile: berrySprite,
                shiny: null,
                waiting: waitingSprite,
                cooking: null,
                serving: null,
                eating: null,
                paid: paidSprite,
                clearing: null,
                availableSpeciesSprites: new List<SpeciesWorldSprite>
                {
                    new SpeciesWorldSprite("0001", speciesSprite),
                });

            var customer = new Customer(
                new List<Dish>(),
                patienceSeconds: 10f,
                speciesId: "0001",
                speciesName: "Event Customer");
            customer.SeatIndex = 0;
            customer.PendingBerry = "待确认树果";
            CustomerList(customerManager).Add(customer);

            customerManager.NotifyCustomerChanged();
            customerManager.NotifyCustomerChanged();

            Assert.That(presenter.ActiveActorCount, Is.EqualTo(1));
            Assert.That(presenter.TryGetActor(customer, out CustomerActorView actor), Is.True);
            Assert.That(actor.transform.Find("Body").GetComponent<SpriteRenderer>().sprite, Is.SameAs(speciesSprite));

            customer.ServiceState = CustomerServiceState.PaidWaitingClear;
            customerManager.NotifyCustomerChanged();

            Assert.That(actor.transform.Find("Status").GetComponent<SpriteRenderer>().sprite, Is.SameAs(paidSprite));
            var berryRenderer = actor.transform.Find("BerryPile").GetComponent<SpriteRenderer>();
            Assert.That(berryRenderer.gameObject.activeSelf, Is.True);
            Assert.That(berryRenderer.sprite, Is.SameAs(berrySprite), "待确认树果应继续使用通用树果堆");

            customer.PendingBerry = "橙橙果";
            customerManager.NotifyCustomerChanged();

            Assert.That(berryRenderer.sprite, Is.SameAs(BerryIconCatalog.Get("橙橙果")));
            Assert.That(berryRenderer.bounds.size.x, Is.LessThanOrEqualTo(0.701f));
            Assert.That(berryRenderer.bounds.size.y, Is.LessThanOrEqualTo(0.701f));

            customer.PendingBerry = "不存在的树果";
            customerManager.NotifyCustomerChanged();
            Assert.That(berryRenderer.sprite, Is.SameAs(berrySprite), "未知树果应回退通用树果堆");

            float exitDuration = CustomerActorView.CalculateMoveDuration(
                actor.transform.position,
                layout.EntranceWorldPosition);
            customerManager.Satisfy(customer);

            Assert.That(presenter.ActiveActorCount, Is.Zero);
            Assert.That(actor.IsLeaving, Is.True);
            Assert.That(actor.transform.Find("BerryPile").gameObject.activeSelf, Is.True);
            yield return new WaitForSecondsRealtime(exitDuration + 0.1f);
            Assert.That(worldRoot.transform.Find("Customers").childCount, Is.Zero);

            Object.Destroy(worldRoot);
            Object.Destroy(managerObject);
            Object.Destroy(layout);
            Object.Destroy(fallbackSprite);
            Object.Destroy(speciesSprite);
            Object.Destroy(waitingSprite);
            Object.Destroy(paidSprite);
            Object.Destroy(berrySprite);
            Object.Destroy(texture);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CustomerActor_UsesReadableDistanceBasedSpeedAndChangesWalkFrames()
        {
            var actorObject = new GameObject("CustomerActor_WalkTest");
            var texture = new Texture2D(4, 4);
            var frames = new Sprite[SpeciesWorldSprite.TotalWalkFrames];
            for (int i = 0; i < frames.Length; i++) frames[i] = CreateTestSprite(texture);

            Customer customer = CreateCustomer("0001", 0);
            var visual = new SpeciesWorldSprite("0001", null, frames, new Sprite[0]);
            var actor = actorObject.AddComponent<CustomerActorView>();
            actor.Initialize(
                customer,
                frames[0],
                visual,
                shinySprite: null,
                berrySprite: null,
                waitingSprite: null,
                cookingSprite: null,
                servingSprite: null,
                eatingSprite: null,
                paidSprite: null,
                clearingSprite: null);

            var entrance = Vector3.zero;
            var destination = new Vector3(8f, 0f, 0f);
            Assert.That(
                CustomerActorView.CalculateMoveDuration(entrance, destination),
                Is.EqualTo(8f / 3f).Within(0.001f));

            actor.PlaceAt(
                destination,
                orderBase: 0,
                animateFromEntrance: true,
                entrancePosition: entrance);
            SpriteRenderer body = actor.transform.Find("Body").GetComponent<SpriteRenderer>();
            float deadline = Time.realtimeSinceStartup + 0.5f;
            while (body.sprite == frames[0] && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(body.sprite, Is.Not.SameAs(frames[0]), "walking must visibly advance the sprite frame");
            Assert.That(actor.transform.position.x, Is.GreaterThan(entrance.x));
            Assert.That(actor.transform.position.x, Is.LessThan(destination.x), "the actor must not reach a distant seat immediately");

            Object.Destroy(actorObject);
            yield return null;
            foreach (Sprite frame in frames) Object.Destroy(frame);
            Object.Destroy(texture);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Presenter_ConfigureRebindsCustomerEventSource()
        {
            var oldManagerObject = new GameObject("CustomerManager_OldTest");
            oldManagerObject.SetActive(false);
            var oldManager = oldManagerObject.AddComponent<CustomerManager>();
            var newManagerObject = new GameObject("CustomerManager_NewTest");
            newManagerObject.SetActive(false);
            var newManager = newManagerObject.AddComponent<CustomerManager>();
            var worldRoot = new GameObject("RestaurantWorldRoot_RebindTest");
            var presenter = worldRoot.AddComponent<RestaurantWorldPresenter>();
            RestaurantLayout layout = RestaurantLayout.CreateDefault();

            ConfigureWithoutArt(presenter, oldManager, layout);
            var oldCustomer = CreateCustomer("old", 0);
            CustomerList(oldManager).Add(oldCustomer);
            oldManager.NotifyCustomerChanged();
            Assert.That(presenter.ActiveActorCount, Is.EqualTo(1));

            ConfigureWithoutArt(presenter, newManager, layout);
            Assert.That(presenter.ActiveActorCount, Is.Zero);

            var newCustomer = CreateCustomer("new", 1);
            CustomerList(newManager).Add(newCustomer);
            oldManager.NotifyCustomerChanged();
            Assert.That(presenter.ActiveActorCount, Is.Zero, "old manager must be unsubscribed");

            newManager.NotifyCustomerChanged();
            Assert.That(presenter.ActiveActorCount, Is.EqualTo(1));
            Assert.That(presenter.TryGetActor(newCustomer, out _), Is.True);

            Object.Destroy(worldRoot);
            Object.Destroy(oldManagerObject);
            Object.Destroy(newManagerObject);
            Object.Destroy(layout);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Presenter_ClearsAndReconcilesAfterBothRuntimeResetEvents()
        {
            var gameManagerObject = new GameObject("GameManager_ResetTest");
            gameManagerObject.SetActive(false);
            var gameManager = gameManagerObject.AddComponent<GameManager>();
            var managerObject = new GameObject("CustomerManager_ResetTest");
            managerObject.SetActive(false);
            var customerManager = managerObject.AddComponent<CustomerManager>();
            AddPrivateHandler(gameManager, "OnLocalStateReset", customerManager, "ResetRuntimeState");
            AddPrivateHandler(gameManager, "OnBusinessRuntimeReset", customerManager, "ResetBusinessRuntimeState");

            var worldRoot = new GameObject("RestaurantWorldRoot_ResetTest");
            worldRoot.SetActive(false);
            var presenter = worldRoot.AddComponent<RestaurantWorldPresenter>();
            RestaurantLayout layout = RestaurantLayout.CreateDefault();
            ConfigureWithoutArt(presenter, customerManager, layout);
            worldRoot.SetActive(true);

            CustomerList(customerManager).Add(CreateCustomer("0001", 0));
            customerManager.NotifyCustomerChanged();
            Assert.That(presenter.ActiveActorCount, Is.EqualTo(1));

            InvokeEvent(gameManager, "OnLocalStateReset");
            Assert.That(presenter.ActiveActorCount, Is.Zero);
            yield return null;
            Assert.That(presenter.ActiveActorCount, Is.Zero);
            Assert.That(worldRoot.transform.Find("Customers").childCount, Is.Zero);

            CustomerList(customerManager).Add(CreateCustomer("0004", 1));
            customerManager.NotifyCustomerChanged();
            Assert.That(presenter.ActiveActorCount, Is.EqualTo(1));

            InvokeEvent(gameManager, "OnBusinessRuntimeReset");
            Assert.That(presenter.ActiveActorCount, Is.Zero);
            yield return null;
            Assert.That(presenter.ActiveActorCount, Is.Zero);
            Assert.That(worldRoot.transform.Find("Customers").childCount, Is.Zero);

            worldRoot.SetActive(false);
            Object.Destroy(worldRoot);
            Object.Destroy(managerObject);
            Object.Destroy(gameManagerObject);
            Object.Destroy(layout);
            yield return null;
        }

        private static void AssertStaticWorld(Transform worldRoot, RestaurantWorldPresenter presenter)
        {
            Transform environment = worldRoot.Find("Environment");
            Transform seats = worldRoot.Find("Seats");
            Transform customers = worldRoot.Find("Customers");

            Assert.That(environment, Is.Not.Null);
            Assert.That(seats, Is.Not.Null);
            Assert.That(customers, Is.Not.Null);
            Assert.That(seats.childCount, Is.EqualTo(RestaurantLayout.DefaultSeatCount));
            Assert.That(presenter.VisibleSeatCount, Is.EqualTo(5));

            for (int seatIndex = 0; seatIndex < RestaurantLayout.DefaultSeatCount; seatIndex++)
            {
                Assert.That(presenter.TryGetSeatObject(seatIndex, out GameObject seat), Is.True);
                Assert.That(seat, Is.Not.Null);
            }
        }

        private static List<Customer> CustomerList(CustomerManager manager)
        {
            FieldInfo field = typeof(CustomerManager).GetField("_customers", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            var customers = field.GetValue(manager) as List<Customer>;
            Assert.That(customers, Is.Not.Null);
            return customers;
        }

        private static void ConfigureWithoutArt(
            RestaurantWorldPresenter presenter,
            CustomerManager manager,
            RestaurantLayout layout)
        {
            presenter.Configure(
                source: manager,
                cycle: null,
                restaurantLayout: layout,
                floor: null,
                counter: null,
                stool: null,
                cushion: null,
                expansionA: null,
                expansionB: null,
                entrance: null,
                fallbackCustomer: null,
                berryPile: null,
                shiny: null,
                waiting: null,
                cooking: null,
                serving: null,
                eating: null,
                paid: null,
                clearing: null,
                availableSpeciesSprites: new List<SpeciesWorldSprite>());
        }

        private static Customer CreateCustomer(string speciesId, int seatIndex)
        {
            var customer = new Customer(
                new List<Dish>(),
                patienceSeconds: 10f,
                speciesId: speciesId,
                speciesName: speciesId);
            customer.SeatIndex = seatIndex;
            return customer;
        }

        private static Sprite CreateTestSprite(Texture2D texture)
        {
            return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), Vector2.one * 0.5f, 32f);
        }

        private static void AddPrivateHandler(
            GameManager source,
            string eventName,
            CustomerManager target,
            string methodName)
        {
            EventInfo eventInfo = typeof(GameManager).GetEvent(eventName);
            MethodInfo method = typeof(CustomerManager).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(eventInfo, Is.Not.Null, eventName);
            Assert.That(method, Is.Not.Null, methodName);
            System.Delegate handler = System.Delegate.CreateDelegate(eventInfo.EventHandlerType, target, method);
            eventInfo.AddEventHandler(source, handler);
        }

        private static void InvokeEvent(GameManager source, string eventName)
        {
            FieldInfo field = typeof(GameManager).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, eventName);
            Assert.That(field.GetValue(source), Is.InstanceOf<System.Action>());
            ((System.Action)field.GetValue(source)).Invoke();
        }

        private static void SetPrivateField<T>(object target, string fieldName, T value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, fieldName);
            field.SetValue(target, value);
        }
    }
}
