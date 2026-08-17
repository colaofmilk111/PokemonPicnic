using UnityEngine;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    /// <summary>全局 Toast 提示：Toast.Show(msg) 任意位置调用，自动淡出。</summary>
    public class Toast : MonoBehaviour
    {
        private static Toast _inst;
        private Text _text;
        private CanvasGroup _cg;
        private RectTransform _rectTransform;
        private Vector2 _baseSize;
        private float _timer;

        public static void Show(string msg, float duration = 2.5f)
        {
            if (_inst != null) _inst.ShowInternal(msg, duration);
        }

        private void ShowInternal(string msg, float duration)
        {
            _text.text = msg;
            ResizeToContent();
            _cg.alpha = 1f;
            _timer = duration;
        }

        private void Awake()
        {
            _inst = this;
            _text = GetComponentInChildren<Text>();
            var background = GetComponent<Image>();
            if (background != null) background.color = UiDefaults.ToastColor;
            _rectTransform = transform as RectTransform;
            _baseSize = _rectTransform != null ? _rectTransform.sizeDelta : new Vector2(600f, 44f);
            if (_text != null)
            {
                _text.horizontalOverflow = HorizontalWrapMode.Wrap;
                _text.verticalOverflow = VerticalWrapMode.Overflow;
                _text.fontSize = 16;
                UiDefaults.StyleText(_text, inverse: true);
            }
            _cg = gameObject.GetComponent<CanvasGroup>();
            if (_cg == null) _cg = gameObject.AddComponent<CanvasGroup>();
            _cg.alpha = 0f;
            _cg.blocksRaycasts = false; // Toast 是纯展示，不拦截任何点击
        }

        private void ResizeToContent()
        {
            if (_text == null || _rectTransform == null) return;
            float availableWidth = Screen.width > 0 ? Screen.width - 40f : 860f;
            float maxWidth = Mathf.Max(280f, Mathf.Min(860f, availableWidth));
            float minWidth = Mathf.Min(Mathf.Max(280f, _baseSize.x), maxWidth);
            float targetWidth = Mathf.Clamp(_text.preferredWidth + 36f, minWidth, maxWidth);
            _rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            Canvas.ForceUpdateCanvases();
            float targetHeight = Mathf.Clamp(_text.preferredHeight + 18f, Mathf.Max(44f, _baseSize.y), 180f);
            _rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);
        }

        private void Update()
        {
            if (_timer <= 0f) return;
            _timer -= Time.deltaTime;
            if (_timer <= 0f) _cg.alpha = 0f;
            else _cg.alpha = _timer < 0.5f ? _timer / 0.5f : 1f;
        }
    }
}
