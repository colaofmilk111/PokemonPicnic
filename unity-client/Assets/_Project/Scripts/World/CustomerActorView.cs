using System;
using System.Collections;
using PokemonPicnic.Data;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Grid_;
using PokemonPicnic.UI;
using UnityEngine;

namespace PokemonPicnic.World
{
    /// <summary>Presentation-only world actor for one Customer model instance.</summary>
    public sealed class CustomerActorView : MonoBehaviour
    {
        private const float WalkSpeedWorldUnitsPerSecond = 3f;
        private const float MinimumMoveDuration = 0.8f;
        private const float MaximumMoveDuration = 3.5f;
        private const float WalkFramesPerSecond = 9f;
        private const float BerryMaximumWorldSize = 0.7f;

        private SpriteRenderer bodyRenderer;
        private SpriteRenderer statusRenderer;
        private SpriteRenderer berryRenderer;
        private SpriteRenderer shinyRenderer;
        private TextMesh nameLabel;
        private Customer customer;
        private SpeciesWorldSprite speciesVisual;
        private Sprite fallbackBerrySprite;
        private Coroutine movement;
        private int sortingOrderBase;
        private bool leaving;

        public Customer Customer => customer;
        public bool IsLeaving => leaving;

        public void Initialize(
            Customer model,
            Sprite bodySprite,
            SpeciesWorldSprite bodyVisual,
            Sprite shinySprite,
            Sprite berrySprite,
            Sprite waitingSprite,
            Sprite cookingSprite,
            Sprite servingSprite,
            Sprite eatingSprite,
            Sprite paidSprite,
            Sprite clearingSprite)
        {
            customer = model ?? throw new ArgumentNullException(nameof(model));
            speciesVisual = bodyVisual;
            fallbackBerrySprite = berrySprite;
            gameObject.name = $"Customer_{StableDebugId(model)}";

            bodyRenderer = CreateRenderer("Body", bodySprite);
            bodyRenderer.transform.localPosition = new Vector3(0f, 0.58f, 0f);
            ScaleToFit(bodyRenderer.transform, bodySprite, 1.15f, 1.4f);

            berryRenderer = CreateRenderer("BerryPile", berrySprite);
            berryRenderer.transform.localPosition = new Vector3(0.34f, 0.12f, 0f);
            ScaleRendererToFit(berryRenderer, BerryMaximumWorldSize, BerryMaximumWorldSize);
            berryRenderer.gameObject.SetActive(false);

            statusRenderer = CreateRenderer("Status", waitingSprite);
            statusRenderer.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            shinyRenderer = CreateRenderer("Shiny", shinySprite);
            shinyRenderer.transform.localPosition = new Vector3(-0.5f, 1.35f, 0f);
            shinyRenderer.gameObject.SetActive(model.IsShiny && shinySprite != null);

            nameLabel = CreateNameLabel(model.DisplayName);
            nameLabel.transform.localPosition = new Vector3(0f, 1.95f, 0f);

            WaitingSprite = waitingSprite;
            CookingSprite = cookingSprite;
            ServingSprite = servingSprite;
            EatingSprite = eatingSprite;
            PaidSprite = paidSprite;
            ClearingSprite = clearingSprite;
            RefreshState();
        }

        private Sprite WaitingSprite { get; set; }
        private Sprite CookingSprite { get; set; }
        private Sprite ServingSprite { get; set; }
        private Sprite EatingSprite { get; set; }
        private Sprite PaidSprite { get; set; }
        private Sprite ClearingSprite { get; set; }

        public void PlaceAt(Vector3 position, int orderBase, bool animateFromEntrance, Vector3 entrancePosition)
        {
            sortingOrderBase = orderBase;
            if (movement != null) StopCoroutine(movement);
            transform.position = animateFromEntrance ? entrancePosition : position;
            SetAlpha(1f);
            if (animateFromEntrance)
                movement = StartCoroutine(MoveTo(position, false, null));
            else
                SetWalkFrame(PokemonWalkDirection.Down, 0);
            ApplySorting();
        }

        public void MoveToSeat(Vector3 position, int orderBase)
        {
            sortingOrderBase = orderBase;
            if ((transform.position - position).sqrMagnitude < 0.0001f) return;
            if (movement != null) StopCoroutine(movement);
            movement = StartCoroutine(MoveTo(position, false, null));
        }

        public void RefreshState()
        {
            if (customer == null || statusRenderer == null) return;

            statusRenderer.sprite = customer.ServiceState switch
            {
                CustomerServiceState.Cooking => CookingSprite,
                CustomerServiceState.ReadyToServe => ServingSprite,
                CustomerServiceState.Serving => ServingSprite,
                CustomerServiceState.Eating => EatingSprite,
                CustomerServiceState.PaidWaitingClear => PaidSprite,
                CustomerServiceState.Clearing => ClearingSprite,
                _ => WaitingSprite,
            };

            bool hasPaid = customer.ServiceState == CustomerServiceState.PaidWaitingClear ||
                           customer.ServiceState == CustomerServiceState.Clearing;
            if (berryRenderer != null)
            {
                Sprite berrySprite = ResolveBerrySprite(customer.PendingBerry, fallbackBerrySprite);
                if (berryRenderer.sprite != berrySprite)
                {
                    berryRenderer.sprite = berrySprite;
                    ScaleRendererToFit(berryRenderer, BerryMaximumWorldSize, BerryMaximumWorldSize);
                }
                berryRenderer.gameObject.SetActive(hasPaid && berrySprite != null);
            }
            if (nameLabel != null && nameLabel.text != customer.DisplayName) nameLabel.text = customer.DisplayName;
        }

        private static Sprite ResolveBerrySprite(string berryKey, Sprite fallback)
        {
            return BerryIconCatalog.Get(berryKey) ?? fallback;
        }

        public void BeginExit(Vector3 entrancePosition, Action<CustomerActorView> completed)
        {
            if (leaving) return;
            leaving = true;
            if (movement != null) StopCoroutine(movement);
            movement = StartCoroutine(MoveTo(entrancePosition, true, completed));
        }

        private void Update()
        {
            ApplySorting();
            if (customer?.ServiceState == CustomerServiceState.Eating && bodyRenderer != null)
            {
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * 7f) * 0.025f;
                bodyRenderer.transform.localScale = new Vector3(pulse, pulse, 1f) * BodyBaseScale;
            }
            else if (bodyRenderer != null)
            {
                bodyRenderer.transform.localScale = Vector3.one * BodyBaseScale;
            }
        }

        private float BodyBaseScale { get; set; } = 1f;

        private IEnumerator MoveTo(Vector3 destination, bool fade, Action<CustomerActorView> completed)
        {
            Vector3 start = transform.position;
            float duration = CalculateMoveDuration(start, destination);
            PokemonWalkDirection direction = ResolveWalkDirection(destination - start);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
                float eased = t * t * (3f - 2f * t);
                transform.position = Vector3.LerpUnclamped(start, destination, eased);
                SetWalkFrame(direction, Mathf.FloorToInt(elapsed * WalkFramesPerSecond));
                if (fade) SetAlpha(1f - t);
                yield return null;
            }

            transform.position = destination;
            SetWalkFrame(direction, 0);
            movement = null;
            completed?.Invoke(this);
        }

        public static float CalculateMoveDuration(Vector3 start, Vector3 destination)
        {
            float distance = Vector3.Distance(start, destination);
            return Mathf.Clamp(
                distance / WalkSpeedWorldUnitsPerSecond,
                MinimumMoveDuration,
                MaximumMoveDuration);
        }

        public static PokemonWalkDirection ResolveWalkDirection(Vector3 delta)
        {
            if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y))
                return delta.x >= 0f ? PokemonWalkDirection.Right : PokemonWalkDirection.Left;
            return delta.y >= 0f ? PokemonWalkDirection.Up : PokemonWalkDirection.Down;
        }

        private void SetWalkFrame(PokemonWalkDirection direction, int frameIndex)
        {
            if (bodyRenderer == null || speciesVisual == null || customer == null) return;
            Sprite frame = speciesVisual.ResolveWalkFrame(customer.IsShiny, direction, frameIndex);
            if (frame != null) bodyRenderer.sprite = frame;
        }

        private SpriteRenderer CreateRenderer(string objectName, Sprite sprite)
        {
            var child = new GameObject(objectName);
            child.transform.SetParent(transform, false);
            var renderer = child.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            return renderer;
        }

        private TextMesh CreateNameLabel(string value)
        {
            var child = new GameObject("Name");
            child.transform.SetParent(transform, false);
            var text = child.AddComponent<TextMesh>();
            text.text = value;
            text.font = UiDefaults.GetDefaultFont();
            text.fontSize = 32;
            text.characterSize = 0.033f;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(0.98f, 0.99f, 1f, 1f);
            text.richText = false;
            var renderer = child.GetComponent<MeshRenderer>();
            if (text.font != null) renderer.sharedMaterial = text.font.material;
            return text;
        }

        private void ScaleToFit(Transform target, Sprite sprite, float maxWidth, float maxHeight)
        {
            if (sprite == null)
            {
                BodyBaseScale = 1f;
                return;
            }

            Vector2 size = sprite.bounds.size;
            float widthScale = size.x > 0f ? maxWidth / size.x : 1f;
            float heightScale = size.y > 0f ? maxHeight / size.y : 1f;
            BodyBaseScale = Mathf.Min(1f, widthScale, heightScale);
            target.localScale = Vector3.one * BodyBaseScale;
        }

        private static void ScaleRendererToFit(SpriteRenderer renderer, float maxWidth, float maxHeight)
        {
            if (renderer == null) return;
            renderer.transform.localScale = Vector3.one;
            if (renderer.sprite == null) return;

            Vector2 size = renderer.sprite.bounds.size;
            float widthScale = size.x > 0f ? maxWidth / size.x : 1f;
            float heightScale = size.y > 0f ? maxHeight / size.y : 1f;
            renderer.transform.localScale = Vector3.one * Mathf.Min(1f, widthScale, heightScale);
        }

        private void ApplySorting()
        {
            int order = IsometricGrid.GetSortOrder(transform.position, sortingOrderBase);
            if (bodyRenderer != null) bodyRenderer.sortingOrder = order;
            if (berryRenderer != null) berryRenderer.sortingOrder = order + 2;
            if (shinyRenderer != null) shinyRenderer.sortingOrder = order + 8;
            if (statusRenderer != null) statusRenderer.sortingOrder = order + 10;
            if (nameLabel != null)
            {
                var renderer = nameLabel.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sortingOrder = order + 12;
            }
        }

        private void SetAlpha(float alpha)
        {
            SetRendererAlpha(bodyRenderer, alpha);
            SetRendererAlpha(statusRenderer, alpha);
            SetRendererAlpha(berryRenderer, alpha);
            SetRendererAlpha(shinyRenderer, alpha);
            if (nameLabel != null)
            {
                Color color = nameLabel.color;
                color.a = alpha;
                nameLabel.color = color;
            }
        }

        private static void SetRendererAlpha(SpriteRenderer renderer, float alpha)
        {
            if (renderer == null) return;
            Color color = renderer.color;
            color.a = alpha;
            renderer.color = color;
        }

        private static string StableDebugId(Customer model)
        {
            if (!string.IsNullOrEmpty(model.BusinessCustomerId)) return model.BusinessCustomerId;
            if (!string.IsNullOrEmpty(model.VisitId)) return model.VisitId;
            return model.GetHashCode().ToString("X8");
        }
    }
}
