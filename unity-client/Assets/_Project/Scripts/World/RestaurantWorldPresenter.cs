using System;
using System.Collections;
using System.Collections.Generic;
using PokemonPicnic.Core;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Grid_;
using UnityEngine;

namespace PokemonPicnic.World
{
    public enum PokemonWalkDirection
    {
        Down = 0,
        Left = 1,
        Right = 2,
        Up = 3,
    }

    [Serializable]
    public sealed class SpeciesWorldSprite
    {
        public const int DirectionCount = 4;
        public const int FramesPerDirection = 4;
        public const int TotalWalkFrames = DirectionCount * FramesPerDirection;

        [SerializeField] private string speciesId;
        [SerializeField] private Sprite sprite;
        [SerializeField] private Sprite[] normalWalkFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] shinyWalkFrames = Array.Empty<Sprite>();

        public string SpeciesId => speciesId;
        public Sprite Sprite => sprite != null ? sprite : FirstAvailable(normalWalkFrames);
        public bool HasVisual => Sprite != null;

        public SpeciesWorldSprite(string speciesId, Sprite sprite)
        {
            this.speciesId = speciesId;
            this.sprite = sprite;
        }

        public SpeciesWorldSprite(
            string speciesId,
            Sprite fallbackSprite,
            Sprite[] normalFrames,
            Sprite[] shinyFrames)
        {
            this.speciesId = speciesId;
            sprite = fallbackSprite;
            normalWalkFrames = ValidFramesOrEmpty(normalFrames);
            shinyWalkFrames = ValidFramesOrEmpty(shinyFrames);
        }

        public bool HasDirectionalAnimation(bool isShiny)
        {
            return ResolveFrames(isShiny).Length == TotalWalkFrames;
        }

        public Sprite ResolveIdleSprite(bool isShiny)
        {
            return ResolveWalkFrame(isShiny, PokemonWalkDirection.Down, 0);
        }

        public Sprite ResolveWalkFrame(bool isShiny, PokemonWalkDirection direction, int frameIndex)
        {
            Sprite[] frames = ResolveFrames(isShiny);
            if (frames.Length == TotalWalkFrames)
            {
                int directionIndex = Mathf.Clamp((int)direction, 0, DirectionCount - 1);
                int normalizedFrame = ((frameIndex % FramesPerDirection) + FramesPerDirection) % FramesPerDirection;
                Sprite frame = frames[directionIndex * FramesPerDirection + normalizedFrame];
                if (frame != null) return frame;
            }
            return sprite != null ? sprite : FirstAvailable(normalWalkFrames);
        }

        private Sprite[] ResolveFrames(bool isShiny)
        {
            if (isShiny && shinyWalkFrames != null && shinyWalkFrames.Length == TotalWalkFrames)
                return shinyWalkFrames;
            return normalWalkFrames ?? Array.Empty<Sprite>();
        }

        private static Sprite[] ValidFramesOrEmpty(Sprite[] frames)
        {
            return frames != null && frames.Length == TotalWalkFrames ? frames : Array.Empty<Sprite>();
        }

        private static Sprite FirstAvailable(Sprite[] frames)
        {
            if (frames == null) return null;
            foreach (Sprite frame in frames)
                if (frame != null) return frame;
            return null;
        }
    }

    /// <summary>Mirrors CustomerManager state into the presentation-only isometric world.</summary>
    [DisallowMultipleComponent]
    public sealed class RestaurantWorldPresenter : MonoBehaviour
    {
        private const int FloorSortOrder = -20000;
        private const int ClothSortOrder = -15000;
        private const int CustomerSortBase = 100;

        [Header("Runtime sources")]
        [SerializeField] private CustomerManager customerManager;
        [SerializeField] private DayCycle dayCycle;
        [SerializeField] private RestaurantLayout layout = null;

        [Header("Generated roots")]
        [SerializeField] private Transform environmentRoot;
        [SerializeField] private Transform seatRoot;
        [SerializeField] private Transform actorRoot;

        [Header("Environment art")]
        [SerializeField] private Sprite floorSprite;
        [SerializeField] private Sprite counterSprite;
        [SerializeField] private Sprite stoolSprite;
        [SerializeField] private Sprite cushionSprite;
        [SerializeField] private Sprite expansionASprite;
        [SerializeField] private Sprite expansionBSprite;
        [SerializeField] private Sprite entranceSprite;

        [Header("Customer art")]
        [SerializeField] private Sprite fallbackCustomerSprite;
        [SerializeField] private Sprite berryPileSprite;
        [SerializeField] private Sprite shinySprite;
        [SerializeField] private Sprite waitingSprite;
        [SerializeField] private Sprite cookingSprite;
        [SerializeField] private Sprite servingSprite;
        [SerializeField] private Sprite eatingSprite;
        [SerializeField] private Sprite paidSprite;
        [SerializeField] private Sprite clearingSprite;
        [SerializeField] private List<SpeciesWorldSprite> speciesSprites = new();

        private readonly Dictionary<Customer, CustomerActorView> actors = new();
        private readonly Dictionary<int, GameObject> seatObjects = new();
        private readonly Dictionary<RestaurantArea, GameObject> areaObjects = new();
        private readonly Dictionary<string, SpeciesWorldSprite> speciesSpriteLookup = new(StringComparer.OrdinalIgnoreCase);
        private CustomerManager subscribedCustomerManager;
        private GameManager subscribedGameManager;
        private Coroutine resetReconcile;
        private bool initialSync = true;

        public RestaurantLayout Layout => layout;
        public int ActiveActorCount => actors.Count;
        public int VisibleSeatCount { get; private set; }
        public CustomerManager CustomerManager => customerManager;

        private void Awake()
        {
            EnsureLayout();
            EnsureRoots();
            BuildSpeciesLookup();
        }

        private void OnEnable()
        {
            EnsureLayout();
            EnsureRoots();
            BuildSpeciesLookup();
            if (environmentRoot.childCount == 0 || seatRoot.childCount == 0) RebuildStaticWorld();
            Subscribe();
            initialSync = true;
            ReconcileCustomers();
        }

        private void OnDisable()
        {
            if (resetReconcile != null) StopCoroutine(resetReconcile);
            resetReconcile = null;
            Unsubscribe();
            ClearActorsImmediate();
        }

        public void Configure(
            CustomerManager source,
            DayCycle cycle,
            RestaurantLayout restaurantLayout,
            Sprite floor,
            Sprite counter,
            Sprite stool,
            Sprite cushion,
            Sprite expansionA,
            Sprite expansionB,
            Sprite entrance,
            Sprite fallbackCustomer,
            Sprite berryPile,
            Sprite shiny,
            Sprite waiting,
            Sprite cooking,
            Sprite serving,
            Sprite eating,
            Sprite paid,
            Sprite clearing,
            List<SpeciesWorldSprite> availableSpeciesSprites)
        {
            bool sourceChanged = customerManager != source;
            if (isActiveAndEnabled) Unsubscribe();
            customerManager = source;
            dayCycle = cycle;
            layout = restaurantLayout ?? RestaurantLayout.CreateDefault();
            floorSprite = floor;
            counterSprite = counter;
            stoolSprite = stool;
            cushionSprite = cushion;
            expansionASprite = expansionA;
            expansionBSprite = expansionB;
            entranceSprite = entrance;
            fallbackCustomerSprite = fallbackCustomer;
            berryPileSprite = berryPile;
            shinySprite = shiny;
            waitingSprite = waiting;
            cookingSprite = cooking;
            servingSprite = serving;
            eatingSprite = eating;
            paidSprite = paid;
            clearingSprite = clearing;
            speciesSprites = availableSpeciesSprites ?? new List<SpeciesWorldSprite>();
            BuildSpeciesLookup();
            EnsureRoots();
            RebuildStaticWorld();
            if (isActiveAndEnabled)
            {
                if (sourceChanged) ClearActorsImmediate();
                Subscribe();
                ReconcileCustomers();
            }
        }

        [ContextMenu("Rebuild Static Restaurant World")]
        public void RebuildStaticWorld()
        {
            EnsureLayout();
            EnsureRoots();
            ClearChildren(environmentRoot);
            ClearChildren(seatRoot);
            seatObjects.Clear();
            areaObjects.Clear();

            BuildFloor();
            BuildAreaArt();
            BuildSeats();
            RefreshSeatVisibility();
        }

        public bool TryGetSeatObject(int seatIndex, out GameObject seatObject)
        {
            return seatObjects.TryGetValue(seatIndex, out seatObject);
        }

        public bool TryGetActor(Customer model, out CustomerActorView view)
        {
            return actors.TryGetValue(model, out view);
        }

        public void ReconcileCustomers()
        {
            if (customerManager == null || layout == null) return;

            var activeModels = new HashSet<Customer>(customerManager.Customers);
            var removed = new List<Customer>();
            foreach (KeyValuePair<Customer, CustomerActorView> pair in actors)
            {
                if (!activeModels.Contains(pair.Key)) removed.Add(pair.Key);
            }

            foreach (Customer model in removed)
            {
                CustomerActorView view = actors[model];
                actors.Remove(model);
                view.BeginExit(layout.EntranceWorldPosition, DestroyExitedActor);
            }

            foreach (Customer model in customerManager.Customers)
            {
                if (!layout.TryGetSeat(model.SeatIndex, out SeatAnchorDefinition seat))
                {
                    Debug.LogWarning($"[RestaurantWorld] Missing anchor for occupied seat {model.SeatIndex}");
                    continue;
                }

                if (!actors.TryGetValue(model, out CustomerActorView view))
                {
                    view = CreateActor(model);
                    actors.Add(model, view);
                    view.PlaceAt(
                        seat.WorldPosition,
                        CustomerSortBase + seat.SortingOrderBase,
                        animateFromEntrance: !initialSync,
                        layout.EntranceWorldPosition);
                }
                else
                {
                    view.MoveToSeat(seat.WorldPosition, CustomerSortBase + seat.SortingOrderBase);
                }

                view.RefreshState();
            }

            initialSync = false;
            RefreshSeatVisibility();
        }

        public void ClearActorsImmediate()
        {
            if (actorRoot != null)
            {
                for (int i = actorRoot.childCount - 1; i >= 0; i--)
                {
                    GameObject actorObject = actorRoot.GetChild(i).gameObject;
                    actorObject.SetActive(false);
                    if (Application.isPlaying) Destroy(actorObject);
                    else DestroyImmediate(actorObject);
                }
            }
            actors.Clear();
            initialSync = true;
        }

        /// <summary>
        /// Generated render objects are deterministic runtime state. The editor builder
        /// removes them before saving so the scene stores configuration instead of hundreds
        /// of tile GameObjects.
        /// </summary>
        public void RemoveGeneratedObjectsForSceneSave()
        {
            ClearActorsImmediate();
            RemoveGeneratedRoot(ref environmentRoot);
            RemoveGeneratedRoot(ref seatRoot);
            RemoveGeneratedRoot(ref actorRoot);
            seatObjects.Clear();
            areaObjects.Clear();
            VisibleSeatCount = 0;
        }

        private void Subscribe()
        {
            subscribedCustomerManager = customerManager;
            if (subscribedCustomerManager != null)
                subscribedCustomerManager.OnCustomersChanged += ReconcileCustomers;
            subscribedGameManager = UnityEngine.Object.FindObjectOfType<GameManager>(true);
            if (subscribedGameManager == null) return;
            subscribedGameManager.OnStateChanged += RefreshSeatVisibility;
            subscribedGameManager.OnLocalStateReset += HandleRuntimeReset;
            subscribedGameManager.OnBusinessRuntimeReset += HandleRuntimeReset;
        }

        private void Unsubscribe()
        {
            if (subscribedCustomerManager != null)
                subscribedCustomerManager.OnCustomersChanged -= ReconcileCustomers;
            subscribedCustomerManager = null;
            if (subscribedGameManager == null) return;
            subscribedGameManager.OnStateChanged -= RefreshSeatVisibility;
            subscribedGameManager.OnLocalStateReset -= HandleRuntimeReset;
            subscribedGameManager.OnBusinessRuntimeReset -= HandleRuntimeReset;
            subscribedGameManager = null;
        }

        private void HandleRuntimeReset()
        {
            ClearActorsImmediate();
            RefreshSeatVisibility();
            if (resetReconcile != null) StopCoroutine(resetReconcile);
            resetReconcile = StartCoroutine(ReconcileAfterReset());
        }

        private IEnumerator ReconcileAfterReset()
        {
            yield return null;
            resetReconcile = null;
            initialSync = true;
            ReconcileCustomers();
        }

        private CustomerActorView CreateActor(Customer model)
        {
            var actorObject = new GameObject();
            actorObject.transform.SetParent(actorRoot, false);
            var view = actorObject.AddComponent<CustomerActorView>();
            SpeciesWorldSprite speciesVisual = ResolveSpeciesVisual(model.SpeciesId);
            Sprite bodySprite = speciesVisual?.ResolveIdleSprite(model.IsShiny) ?? fallbackCustomerSprite;
            view.Initialize(
                model,
                bodySprite,
                speciesVisual,
                shinySprite,
                berryPileSprite,
                waitingSprite,
                cookingSprite,
                servingSprite,
                eatingSprite,
                paidSprite,
                clearingSprite);
            return view;
        }

        private SpeciesWorldSprite ResolveSpeciesVisual(string speciesId)
        {
            if (!string.IsNullOrEmpty(speciesId) &&
                speciesSpriteLookup.TryGetValue(speciesId, out SpeciesWorldSprite visual) &&
                visual != null && visual.HasVisual)
                return visual;
            return null;
        }

        private void BuildSpeciesLookup()
        {
            speciesSpriteLookup.Clear();
            if (speciesSprites == null) return;
            foreach (SpeciesWorldSprite entry in speciesSprites)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.SpeciesId) || !entry.HasVisual) continue;
                speciesSpriteLookup[entry.SpeciesId.Trim()] = entry;
            }
        }

        private void BuildFloor()
        {
            if (floorSprite == null) return;
            for (int gx = layout.MinimumGridCoordinate.x; gx <= layout.MaximumGridCoordinate.x; gx++)
            {
                for (int gy = layout.MinimumGridCoordinate.y; gy <= layout.MaximumGridCoordinate.y; gy++)
                {
                    CreateStaticSprite(
                        environmentRoot,
                        $"Floor_{gx}_{gy}",
                        floorSprite,
                        IsometricGrid.GridToWorld(gx, gy),
                        FloorSortOrder);
                }
            }
        }

        private void BuildAreaArt()
        {
            GameObject bar = CreateAreaRoot(RestaurantArea.Bar, "BarArea");
            for (int i = 0; i < 5; i++)
            {
                if (!layout.TryGetSeat(i, out SeatAnchorDefinition seat)) continue;
                Vector3 counterPosition = seat.WorldPosition + new Vector3(0f, 0.86f, 0f);
                CreateStaticSprite(bar.transform, $"Counter_{i}", counterSprite, counterPosition,
                    IsometricGrid.GetSortOrder(
                        seat.WorldPosition,
                        CustomerSortBase + seat.SortingOrderBase + 1));
            }

            GameObject expansionA = CreateAreaRoot(RestaurantArea.ExpansionA, "ExpansionAreaA");
            CreateStaticSprite(expansionA.transform, "ExpansionClothA", expansionASprite,
                AverageSeatPosition(RestaurantArea.ExpansionA), ClothSortOrder);

            GameObject expansionB = CreateAreaRoot(RestaurantArea.ExpansionB, "ExpansionAreaB");
            CreateStaticSprite(expansionB.transform, "ExpansionClothB", expansionBSprite,
                AverageSeatPosition(RestaurantArea.ExpansionB), ClothSortOrder);

            CreateStaticSprite(environmentRoot, "Entrance", entranceSprite,
                layout.EntranceWorldPosition, IsometricGrid.GetSortOrder(layout.EntranceWorldPosition, -150));
        }

        private GameObject CreateAreaRoot(RestaurantArea area, string objectName)
        {
            var areaObject = new GameObject(objectName);
            areaObject.transform.SetParent(environmentRoot, false);
            areaObjects[area] = areaObject;
            return areaObject;
        }

        private void BuildSeats()
        {
            foreach (SeatAnchorDefinition seat in layout.Seats)
            {
                if (seat == null) continue;
                var seatObject = new GameObject($"Seat_{seat.SeatIndex:00}_{seat.Area}");
                seatObject.transform.SetParent(seatRoot, false);
                seatObject.transform.position = seat.WorldPosition;
                var renderer = seatObject.AddComponent<SpriteRenderer>();
                renderer.sprite = seat.Area == RestaurantArea.Bar ? stoolSprite : cushionSprite;
                renderer.sortingOrder = seat.GetSortingOrder(seat.WorldPosition);
                seatObjects[seat.SeatIndex] = seatObject;
            }
        }

        private void RefreshSeatVisibility()
        {
            if (layout == null) return;
            int capacity = customerManager != null ? customerManager.SeatCount : 5;
            var occupied = new HashSet<int>();
            if (customerManager != null)
            {
                foreach (Customer customer in customerManager.Customers)
                    if (customer != null && customer.SeatIndex >= 0) occupied.Add(customer.SeatIndex);
            }

            VisibleSeatCount = 0;
            var visibleAreas = new HashSet<RestaurantArea> { RestaurantArea.Bar };
            foreach (SeatAnchorDefinition seat in layout.Seats)
            {
                if (seat == null || !seatObjects.TryGetValue(seat.SeatIndex, out GameObject seatObject)) continue;
                bool visible = layout.ShouldDisplaySeat(seat.SeatIndex, capacity, occupied.Contains(seat.SeatIndex));
                seatObject.SetActive(visible);
                if (!visible) continue;
                VisibleSeatCount++;
                visibleAreas.Add(seat.Area);
            }

            foreach (KeyValuePair<RestaurantArea, GameObject> pair in areaObjects)
                pair.Value.SetActive(visibleAreas.Contains(pair.Key));
        }

        private Vector3 AverageSeatPosition(RestaurantArea area)
        {
            Vector3 total = Vector3.zero;
            int count = 0;
            foreach (SeatAnchorDefinition seat in layout.Seats)
            {
                if (seat == null || seat.Area != area) continue;
                total += seat.WorldPosition;
                count++;
            }
            return count > 0 ? total / count : Vector3.zero;
        }

        private static SpriteRenderer CreateStaticSprite(Transform parent, string objectName, Sprite sprite, Vector3 position, int sortingOrder)
        {
            if (sprite == null) return null;
            var child = new GameObject(objectName);
            child.transform.SetParent(parent, false);
            child.transform.position = position;
            var renderer = child.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            return renderer;
        }

        private void EnsureLayout()
        {
            layout ??= RestaurantLayout.CreateDefault();
            if (!layout.Validate(out string error)) Debug.LogError($"[RestaurantWorld] {error}");
        }

        private void EnsureRoots()
        {
            environmentRoot = EnsureChild(environmentRoot, "Environment");
            seatRoot = EnsureChild(seatRoot, "Seats");
            actorRoot = EnsureChild(actorRoot, "Customers");
        }

        private Transform EnsureChild(Transform current, string objectName)
        {
            if (current != null) return current;
            Transform existing = transform.Find(objectName);
            if (existing != null) return existing;
            var child = new GameObject(objectName);
            child.transform.SetParent(transform, false);
            return child.transform;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }

        private static void RemoveGeneratedRoot(ref Transform root)
        {
            if (root == null) return;
            GameObject rootObject = root.gameObject;
            root = null;
            rootObject.SetActive(false);
            if (Application.isPlaying) Destroy(rootObject);
            else DestroyImmediate(rootObject);
        }

        private void DestroyExitedActor(CustomerActorView view)
        {
            if (view != null) Destroy(view.gameObject);
        }
    }
}
