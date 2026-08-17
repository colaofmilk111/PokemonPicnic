using UnityEngine;
using PokemonPicnic.Grid_;

namespace PokemonPicnic.World
{
    /// <summary>Frames the complete restaurant layout inside the usable viewport.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class ResponsiveOrthographicCamera : MonoBehaviour
    {
        [Tooltip("Optional override. Uses the Camera on this GameObject when empty.")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private RestaurantLayout layout = null;
        [SerializeField, Min(0f)] private float horizontalPadding = 1f;
        [SerializeField, Min(0f)] private float verticalPadding = 1f;
        [SerializeField] private bool respectSafeArea = true;
        [SerializeField] private bool snapToPixelGrid = true;
        [Tooltip("Left, bottom, right and top normalized viewport space reserved by UI.")]
        [SerializeField] private Vector4 viewportInsets;

        private int lastPixelWidth = -1;
        private int lastPixelHeight = -1;
        private Rect lastSafeArea;

        public RestaurantLayout Layout
        {
            get => layout;
            set
            {
                layout = value;
                Invalidate();
                FrameLayout();
            }
        }

        public Camera TargetCamera => ResolveCamera();

        private void Reset()
        {
            targetCamera = GetComponent<Camera>();
            FrameLayout();
        }

        private void OnEnable()
        {
            Invalidate();
            FrameLayout();
        }

        private void OnValidate()
        {
            horizontalPadding = Mathf.Max(0f, horizontalPadding);
            verticalPadding = Mathf.Max(0f, verticalPadding);
            viewportInsets.x = Mathf.Clamp(viewportInsets.x, 0f, 0.45f);
            viewportInsets.y = Mathf.Clamp(viewportInsets.y, 0f, 0.45f);
            viewportInsets.z = Mathf.Clamp(viewportInsets.z, 0f, 0.45f);
            viewportInsets.w = Mathf.Clamp(viewportInsets.w, 0f, 0.45f);
            Invalidate();
            FrameLayout();
        }

        private void LateUpdate()
        {
            Camera cameraToFrame = ResolveCamera();
            if (cameraToFrame == null)
            {
                return;
            }

            Rect safeArea = respectSafeArea ? Screen.safeArea : default;
            if (lastPixelWidth != cameraToFrame.pixelWidth ||
                lastPixelHeight != cameraToFrame.pixelHeight ||
                (respectSafeArea && safeArea != lastSafeArea))
            {
                FrameLayout();
            }
        }

        public void Configure(RestaurantLayout restaurantLayout, Vector2 worldPadding, Vector4 normalizedInsets)
        {
            layout = restaurantLayout;
            horizontalPadding = Mathf.Max(0f, worldPadding.x);
            verticalPadding = Mathf.Max(0f, worldPadding.y);
            viewportInsets = normalizedInsets;
            OnValidate();
        }

        public void FrameLayout()
        {
            Camera cameraToFrame = ResolveCamera();
            if (cameraToFrame == null || layout == null)
            {
                return;
            }

            cameraToFrame.orthographic = true;
            Bounds bounds = layout.GetWorldBounds(transform.position.z);
            Vector4 insets = GetEffectiveInsets();
            float usableWidth = Mathf.Max(0.1f, 1f - insets.x - insets.z);
            float usableHeight = Mathf.Max(0.1f, 1f - insets.y - insets.w);
            float aspect = GetCameraAspect(cameraToFrame);

            float contentWidth = bounds.size.x + horizontalPadding * 2f;
            float contentHeight = bounds.size.y + verticalPadding * 2f;
            float sizeForWidth = contentWidth / (2f * aspect * usableWidth);
            float sizeForHeight = contentHeight / (2f * usableHeight);
            float orthographicSize = Mathf.Max(0.01f, sizeForWidth, sizeForHeight);
            if (snapToPixelGrid)
                orthographicSize = Mathf.Ceil(orthographicSize * IsometricGrid.PixelsPerUnit) / IsometricGrid.PixelsPerUnit;
            cameraToFrame.orthographicSize = orthographicSize;

            float horizontalOffset = (insets.x - insets.z) * orthographicSize * aspect;
            float verticalOffset = (insets.y - insets.w) * orthographicSize;
            Vector3 position = cameraToFrame.transform.position;
            position.x = bounds.center.x - horizontalOffset;
            position.y = bounds.center.y - verticalOffset;
            if (snapToPixelGrid)
            {
                position.x = Mathf.Round(position.x * IsometricGrid.PixelsPerUnit) / IsometricGrid.PixelsPerUnit;
                position.y = Mathf.Round(position.y * IsometricGrid.PixelsPerUnit) / IsometricGrid.PixelsPerUnit;
            }
            cameraToFrame.transform.position = position;

            lastPixelWidth = cameraToFrame.pixelWidth;
            lastPixelHeight = cameraToFrame.pixelHeight;
            lastSafeArea = respectSafeArea ? Screen.safeArea : default;
        }

        private Camera ResolveCamera()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
            }

            return targetCamera;
        }

        private Vector4 GetEffectiveInsets()
        {
            Vector4 effective = viewportInsets;
            if (!respectSafeArea || Screen.width <= 0 || Screen.height <= 0)
            {
                return ClampInsets(effective);
            }

            Rect safe = Screen.safeArea;
            effective.x = Mathf.Max(effective.x, safe.xMin / Screen.width);
            effective.y = Mathf.Max(effective.y, safe.yMin / Screen.height);
            effective.z = Mathf.Max(effective.z, 1f - safe.xMax / Screen.width);
            effective.w = Mathf.Max(effective.w, 1f - safe.yMax / Screen.height);
            return ClampInsets(effective);
        }

        private static Vector4 ClampInsets(Vector4 insets)
        {
            insets.x = Mathf.Clamp(insets.x, 0f, 0.45f);
            insets.y = Mathf.Clamp(insets.y, 0f, 0.45f);
            insets.z = Mathf.Clamp(insets.z, 0f, 0.45f);
            insets.w = Mathf.Clamp(insets.w, 0f, 0.45f);
            return insets;
        }

        private static float GetCameraAspect(Camera cameraToFrame)
        {
            if (cameraToFrame.pixelHeight > 0)
            {
                return Mathf.Max(0.01f, (float)cameraToFrame.pixelWidth / cameraToFrame.pixelHeight);
            }

            return Mathf.Max(0.01f, cameraToFrame.aspect);
        }

        private void Invalidate()
        {
            lastPixelWidth = -1;
            lastPixelHeight = -1;
        }
    }
}
