using UnityEngine;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    public static class UiDefaults
    {
        private static Font _defaultFont;

        public static readonly Color BackdropColor = new Color(0.05f, 0.07f, 0.09f, 0.46f);
        public static readonly Color AppBackgroundColor = new Color(0.80f, 0.84f, 0.86f, 1f);
        public static readonly Color PanelColor = new Color(0.88f, 0.90f, 0.92f, 0.99f);
        public static readonly Color HeaderColor = new Color(0.84f, 0.87f, 0.90f, 1f);
        public static readonly Color CardColor = new Color(0.97f, 0.975f, 0.98f, 1f);
        public static readonly Color AlternateCardColor = new Color(0.91f, 0.94f, 0.96f, 1f);
        public static readonly Color ScrollColor = new Color(0.94f, 0.95f, 0.96f, 0.72f);
        public static readonly Color FieldColor = new Color(0.985f, 0.988f, 0.99f, 1f);
        public static readonly Color ButtonColor = new Color(0.95f, 0.96f, 0.97f, 1f);
        public static readonly Color TabSelectedColor = new Color(0.72f, 0.84f, 0.94f, 1f);
        public static readonly Color AccentColor = new Color(0.22f, 0.46f, 0.64f, 1f);
        public static readonly Color DangerColor = new Color(0.72f, 0.20f, 0.22f, 1f);
        public static readonly Color PrimaryTextColor = new Color(0.12f, 0.15f, 0.18f, 1f);
        public static readonly Color SecondaryTextColor = new Color(0.32f, 0.36f, 0.40f, 1f);
        public static readonly Color MutedTextColor = new Color(0.45f, 0.49f, 0.53f, 0.92f);
        public static readonly Color InverseTextColor = new Color(0.98f, 0.99f, 1f, 1f);
        public static readonly Color ToastColor = new Color(0.14f, 0.18f, 0.21f, 0.96f);

        public static DefaultControls.Resources CreateDefaultControlsResources()
        {
            // Unity 2022 no longer exposes the old UI/Skin/*.psd built-in sprites in every project.
            // Leaving these sprites null keeps generated controls functional and avoids console spam.
            return new DefaultControls.Resources();
        }

        public static Font GetDefaultFont()
        {
            if (_defaultFont != null) return _defaultFont;
            _defaultFont = Resources.Load<Font>("Fonts/NotoSansSC-VF")
                           ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                           ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            return _defaultFont;
        }

        public static void StyleBackdrop(GameObject target)
        {
            var image = target != null ? target.GetComponent<Image>() : null;
            if (image != null) image.color = BackdropColor;
        }

        public static void StylePanel(GameObject target, bool header = false)
        {
            var image = target != null ? target.GetComponent<Image>() : null;
            if (image != null) image.color = header ? HeaderColor : PanelColor;
        }

        public static void StyleCard(GameObject target, bool alternate = false)
        {
            var image = target != null ? target.GetComponent<Image>() : null;
            if (image != null) image.color = alternate ? AlternateCardColor : CardColor;
        }

        public static void StyleText(Text text, bool secondary = false, bool inverse = false)
        {
            if (text == null) return;
            text.font = GetDefaultFont();
            text.color = inverse ? InverseTextColor : secondary ? SecondaryTextColor : PrimaryTextColor;
        }

        public static void StyleButton(Button button, bool selected = false, bool primary = false, bool danger = false)
        {
            if (button == null) return;
            var baseColor = danger ? DangerColor : primary ? AccentColor : selected ? TabSelectedColor : ButtonColor;
            var colors = button.colors;
            colors.normalColor = baseColor;
            colors.highlightedColor = Blend(baseColor, Color.white, 0.12f);
            colors.pressedColor = Blend(baseColor, Color.black, 0.10f);
            colors.selectedColor = selected ? TabSelectedColor : baseColor;
            colors.disabledColor = new Color(0.78f, 0.80f, 0.82f, 0.72f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            var image = button.targetGraphic as Image ?? button.GetComponent<Image>();
            if (image != null)
            {
                image.color = baseColor;
                button.targetGraphic = image;
            }
            foreach (var label in button.GetComponentsInChildren<Text>(true))
                StyleText(label, secondary: !selected && !primary && !danger, inverse: primary || danger);
        }

        public static void StyleTabButton(Button button, bool selected)
        {
            StyleButton(button, selected: selected);
            if (button == null) return;
            foreach (var label in button.GetComponentsInChildren<Text>(true))
                StyleText(label, secondary: !selected);
        }

        public static void StyleInputField(InputField input)
        {
            if (input == null) return;
            var image = input.targetGraphic as Image ?? input.GetComponent<Image>();
            if (image != null)
            {
                image.color = FieldColor;
                input.targetGraphic = image;
            }
            var colors = input.colors;
            colors.normalColor = FieldColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = FieldColor;
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.80f, 0.82f, 0.84f, 0.72f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            input.colors = colors;
            StyleText(input.textComponent);
            if (input.placeholder is Text placeholder) StyleText(placeholder, secondary: true);
            input.selectionColor = TabSelectedColor;
        }

        public static void StyleDropdown(Dropdown dropdown)
        {
            if (dropdown == null) return;
            var image = dropdown.targetGraphic as Image ?? dropdown.GetComponent<Image>();
            if (image != null)
            {
                image.color = FieldColor;
                dropdown.targetGraphic = image;
            }
            var colors = dropdown.colors;
            colors.normalColor = FieldColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = FieldColor;
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.80f, 0.82f, 0.84f, 0.72f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            dropdown.colors = colors;
            if (dropdown.captionText != null) StyleText(dropdown.captionText);
            if (dropdown.itemText != null) StyleText(dropdown.itemText);
        }

        public static void StyleScrollRect(ScrollRect scroll)
        {
            if (scroll == null) return;
            var image = scroll.GetComponent<Image>();
            if (image != null) image.color = ScrollColor;
            if (scroll.verticalScrollbar != null) StyleScrollbar(scroll.verticalScrollbar);
            if (scroll.horizontalScrollbar != null) StyleScrollbar(scroll.horizontalScrollbar);
        }

        public static void StyleSlider(Slider slider)
        {
            if (slider == null) return;
            var background = slider.transform.Find("Background")?.GetComponent<Image>();
            if (background != null) background.color = new Color(0.72f, 0.75f, 0.78f, 1f);
            var fill = slider.fillRect != null ? slider.fillRect.GetComponent<Image>() : null;
            if (fill != null) fill.color = AccentColor;
            var handle = slider.handleRect != null ? slider.handleRect.GetComponent<Image>() : null;
            if (handle != null) handle.color = FieldColor;
            var colors = slider.colors;
            colors.normalColor = FieldColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = TabSelectedColor;
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.78f, 0.80f, 0.82f, 0.72f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            slider.colors = colors;
        }

        public static void ApplyThemeToHierarchy(Transform root)
        {
            if (root == null) return;
            foreach (var input in root.GetComponentsInChildren<InputField>(true)) StyleInputField(input);
            foreach (var dropdown in root.GetComponentsInChildren<Dropdown>(true)) StyleDropdown(dropdown);
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.transition == Selectable.Transition.None) continue;
                StyleButton(button);
            }
            foreach (var scroll in root.GetComponentsInChildren<ScrollRect>(true)) StyleScrollRect(scroll);
            foreach (var slider in root.GetComponentsInChildren<Slider>(true)) StyleSlider(slider);
            foreach (var text in root.GetComponentsInChildren<Text>(true))
            {
                if (text.GetComponentInParent<Button>() != null) continue;
                var input = text.GetComponentInParent<InputField>();
                if (input != null)
                {
                    StyleText(text, secondary: input.placeholder == text);
                    continue;
                }
                var dropdown = text.GetComponentInParent<Dropdown>();
                if (dropdown != null)
                {
                    StyleText(text);
                    continue;
                }
                string objectName = text.gameObject.name;
                bool secondary = objectName.IndexOf("Status", System.StringComparison.OrdinalIgnoreCase) >= 0
                                 || objectName.IndexOf("Hint", System.StringComparison.OrdinalIgnoreCase) >= 0;
                StyleText(text, secondary);
            }
        }

        private static void StyleScrollbar(Scrollbar scrollbar)
        {
            if (scrollbar == null) return;
            var colors = scrollbar.colors;
            colors.normalColor = new Color(0.68f, 0.72f, 0.76f, 0.86f);
            colors.highlightedColor = new Color(0.55f, 0.64f, 0.70f, 0.94f);
            colors.pressedColor = new Color(0.43f, 0.54f, 0.62f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(0.75f, 0.77f, 0.79f, 0.45f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            scrollbar.colors = colors;
        }

        private static Color Blend(Color from, Color to, float amount)
        {
            return Color.Lerp(from, to, Mathf.Clamp01(amount));
        }
    }
}
