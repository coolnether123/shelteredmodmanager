using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ModAPI.Spine;
using ShelteredAPI.UI.Compatibility;
using ShelteredAPI.UI.FieldManual.Panels;
using ShelteredAPI.UI.FieldManual.Primitives;
using ShelteredAPI.UI.Internal.Spine;
using ShelteredAPI.UI.Spine;
using UnityEngine;

namespace ShelteredAPI.UI.Compatibility.Settings
{
    /// <summary>
    /// Builds Sheltered book-style widgets for ordinary Spine settings.
    /// Keeps theme/layout concerns out of ModSettingsPanel orchestration.
    /// </summary>
    internal sealed class ModSettingsBookWidgetRenderer
    {
        private static readonly Color ColorHeader = new Color(0.17f, 0.13f, 0.09f, 1f);
        private static readonly Color ColorText = new Color(0.12f, 0.09f, 0.06f, 1f);
        private static readonly Color ColorRowRule = new Color(0.35f, 0.25f, 0.16f, 0.28f);
        private static readonly Color ColorTrack = new Color(0.25f, 0.18f, 0.12f, 0.72f);
        private static readonly Color ColorTrackFill = new Color(0.56f, 0.38f, 0.22f, 0.96f);
        private static readonly Color ColorValue = new Color(0.20f, 0.14f, 0.09f, 1f);
        private static readonly Color ColorInputValue = new Color(0.93f, 0.88f, 0.80f, 1f);
        private static readonly Color ColorInputBackground = new Color(0.18f, 0.13f, 0.09f, 0.52f);
        private static readonly Color ColorSwatchBorder = new Color(0.18f, 0.11f, 0.06f, 0.82f);
        private static readonly Color ColorBoolOnActive = new Color(0.20f, 0.39f, 0.22f, 0.96f);
        private static readonly Color ColorBoolOnHover = new Color(0.25f, 0.47f, 0.27f, 1f);
        private static readonly Color ColorBoolOffActive = new Color(0.47f, 0.18f, 0.12f, 0.92f);
        private static readonly Color ColorBoolOffHover = new Color(0.55f, 0.22f, 0.15f, 1f);
        private static readonly Color ColorBoolInactive = new Color(0.68f, 0.57f, 0.39f, 0.54f);
        private static readonly Color ColorBoolInactiveHover = new Color(0.78f, 0.66f, 0.46f, 0.72f);
        private static readonly Color ColorBoolActiveText = new Color(0.97f, 0.92f, 0.79f, 1f);
        private static readonly Color ColorBoolInactiveText = new Color(0.16f, 0.11f, 0.07f, 1f);

        private const int ColumnWidth = 980;
        private const int LabelWidth = 430;
        private const int TrackWidth = 170;
        private const int TrackHeight = 16;
        private const int SliderThumbWidth = 58;
        private const int SliderThumbHeight = 28;
        private const int SmallButtonWidth = 38;
        private const int SmallButtonHeight = 34;
        private const int CycleValueWidth = 140;
        private const int CycleValueHeight = 36;
        private const int HeaderFontSize = 24;
        private const int LabelFontSize = 16;
        private const int ValueFontSize = 16;
        private const int ControlFontSize = 15;
        private const float LabelY = 0f;
        private const float ControlY = 0f;
        private const float RuleY = -26f;
        private const float TrackCenterX = 750f;
        private const string NumericInputValueLabelName = "NumericInputValue";
        private const float NumericTrackCenterX = 748f;
        private const float DecreaseX = 600f;
        private const float IncreaseX = 930f;
        private const float CyclePreviousX = 630f;
        private const float CycleNextX = 870f;
        private const int BoolSegmentWidth = 112;
        private const int BoolSegmentHeight = 36;
        private const float BoolSegmentGap = 6f;
        private const string BoolSegmentLabelName = "BoolSegmentLabel";

        private readonly FieldManualWindowChrome _chrome;
        private readonly Texture2D _whiteTexture;
        private readonly UIFont _bitmapFont;
        private readonly Font _ttfFont;
        private readonly ModSettingsPanel _panel;

        private sealed class NumericSliderVisual
        {
            public GameObject HitRoot;
            public GameObject ThumbRoot;
            public UITexture Fill;
            public UILabel ValueLabel;
            public UIInput ValueInput;
        }

        private sealed class BoolToggleVisual
        {
            public GameObject OnRoot;
            public GameObject OffRoot;
            public UITexture OnBackground;
            public UITexture OffBackground;
            public UILabel OnLabel;
            public UILabel OffLabel;
            public HoverVisualState OnHover;
            public HoverVisualState OffHover;
        }

        public ModSettingsBookWidgetRenderer(
            FieldManualWindowChrome chrome,
            Texture2D whiteTexture,
            UIFont bitmapFont,
            Font ttfFont,
            ModSettingsPanel panel)
        {
            _chrome = chrome;
            _whiteTexture = whiteTexture;
            _bitmapFont = bitmapFont;
            _ttfFont = ttfFont;
            _panel = panel;
        }

        public GameObject CreateWidget(GameObject contentRoot, SettingDefinition def, object settingsObject, bool isSectionHeader)
        {
            if (contentRoot == null || def == null)
                return null;

            if (isSectionHeader || def.Type == SettingType.Header)
                return CreateHeaderWidget(contentRoot, def);

            GameObject row = _chrome.Ui.CreateChild(contentRoot, "BookSetting_" + def.Id, Vector3.zero);
            CreateRowRule(row);
            CreateSettingLabel(row, def);

            switch (def.Type)
            {
                case SettingType.Bool:
                    BuildBoolControl(row, def, settingsObject);
                    break;
                case SettingType.Float:
                    BuildNumericControl(row, def, settingsObject, false);
                    break;
                case SettingType.Int:
                case SettingType.NumericInt:
                    BuildNumericControl(row, def, settingsObject, true);
                    break;
                case SettingType.Enum:
                    BuildEnumControl(row, def, settingsObject);
                    break;
                case SettingType.Choice:
                    BuildChoiceControl(row, def, settingsObject);
                    break;
                case SettingType.String:
                    BuildStringControl(row, def, settingsObject);
                    break;
                case SettingType.Color:
                    BuildColorControl(row, def, settingsObject);
                    break;
                case SettingType.Button:
                    BuildActionControl(row, def, settingsObject);
                    break;
                case SettingType.Keybind:
                    BuildSingleKeybindControl(row, def, settingsObject);
                    break;
                case SettingType.Spacer:
                    break;
                default:
                    BuildReadOnlyValue(row, def.Type.ToString());
                    break;
            }

            return row;
        }

        public static void ApplyStyle(GameObject widget, bool isSectionHeader)
        {
            if (widget == null)
                return;

            UILabel[] labels = widget.GetComponentsInChildren<UILabel>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                UILabel label = labels[i];
                if (label == null)
                    continue;

                label.color = isSectionHeader
                    ? ColorHeader
                    : ResolveStyledLabelColor(label);
                if (label.fontSize <= 0)
                    continue;

                label.overflowMethod = UILabel.Overflow.ShrinkContent;
            }
        }

        private GameObject CreateHeaderWidget(GameObject contentRoot, SettingDefinition def)
        {
            GameObject row = _chrome.Ui.CreateChild(contentRoot, "BookHeader_" + (def != null ? def.Id : "Settings"), Vector3.zero);
            string labelText = def != null ? SpineWidgetRuntime.GetLabel(def) : null;
            string label = !string.IsNullOrEmpty(labelText) ? labelText.ToUpperInvariant() : "SETTINGS";
            Color color = def != null && def.HeaderColor.HasValue ? def.HeaderColor.Value : ColorHeader;
            UILabel header = _chrome.Ui.CreateLabel(row, "HeaderLabel", label, new Vector3(0f, 6f, 0f), HeaderFontSize, color, ColumnWidth, 34, NGUIText.Alignment.Left, UIWidget.Pivot.Left, _chrome.Ui.NextDepth());
            header.overflowMethod = UILabel.Overflow.ShrinkContent;
            _chrome.Ui.CreateQuad(row, "HeaderRule", _whiteTexture, new Vector3(ColumnWidth * 0.5f, -22f, 0f), ColumnWidth, 3, ColorRowRule, _chrome.Ui.NextDepth());
            return row;
        }

        private void CreateRowRule(GameObject row)
        {
            _chrome.Ui.CreateQuad(row, "RowRule", _whiteTexture, new Vector3(ColumnWidth * 0.5f, RuleY, 0f), ColumnWidth, 2, ColorRowRule, _chrome.Ui.NextDepth());
        }

        private UILabel CreateSettingLabel(GameObject row, SettingDefinition def)
        {
            string text = def != null ? SpineWidgetRuntime.GetLabel(def) : string.Empty;
            UILabel label = _chrome.Ui.CreateLabel(row, "Label", text, new Vector3(0f, LabelY, 0f), LabelFontSize, ColorText, LabelWidth, 34, NGUIText.Alignment.Left, UIWidget.Pivot.Left, _chrome.Ui.NextDepth());
            label.overflowMethod = UILabel.Overflow.ShrinkContent;
            if (def != null)
                SpineWidgetRuntime.SetTooltip(label.gameObject, def);
            return label;
        }

        private void BuildBoolControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            Func<bool> read = delegate { return SpineWidgetRuntime.GetValue<bool>(def, settingsObject); };
            BoolToggleVisual visual = null;

            Action<bool> apply = delegate(bool next)
            {
                if (read() == next)
                {
                    UpdateBoolToggleVisual(visual, next);
                    return;
                }

                if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, next))
                {
                    UpdateBoolToggleVisual(visual, next);
                    SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                }
            };

            visual = CreateBoolToggle(row, def, apply);
            UpdateBoolToggleVisual(visual, read());
        }

        private void BuildNumericControl(GameObject row, SettingDefinition def, object settingsObject, bool snapToInt)
        {
            float min = def.MinValue.HasValue ? def.MinValue.Value : 0f;
            float max = def.MaxValue.HasValue ? def.MaxValue.Value : (snapToInt ? 100f : 1f);
            if (Mathf.Abs(max - min) < 0.0001f)
                max = min + 1f;

            Func<float> read = delegate
            {
                return snapToInt
                    ? (float)SpineWidgetRuntime.GetValue<int>(def, settingsObject)
                    : SpineWidgetRuntime.GetValue<float>(def, settingsObject);
            };

            NumericSliderVisual sliderVisual = CreateSliderTrack(row, min, max, read(), FormatNumeric(def, read(), snapToInt));
            UILabel value = sliderVisual.ValueLabel;

            Action<float> apply = delegate(float raw)
            {
                float clamped = Mathf.Clamp(raw, min, max);
                object next;
                if (snapToInt)
                {
                    float step = ResolveSliderStep(def, true);
                    int stepped = Mathf.RoundToInt(ShouldSnapSliderToStep(def) ? Mathf.Round(clamped / step) * step : clamped);
                    stepped = Mathf.Clamp(stepped, Mathf.RoundToInt(min), Mathf.RoundToInt(max));
                    next = stepped;
                    clamped = stepped;
                }
                else
                {
                    if (ShouldSnapSliderToStep(def))
                    {
                        float step = ResolveSliderStep(def, false);
                        clamped = Mathf.Round(clamped / step) * step;
                    }
                    next = clamped;
                }

                if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, next))
                {
                    UpdateSliderVisual(sliderVisual, min, max, clamped, FormatNumeric(def, clamped, snapToInt));
                    SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                }
            };

            AddSliderInput(sliderVisual.HitRoot, sliderVisual.HitRoot, min, max, apply);
            var editor = sliderVisual.HitRoot.AddComponent<MenuText>();
            editor.Read = () => read().ToString(System.Globalization.CultureInfo.InvariantCulture);
            editor.Write = text => {
                float number;
                if (float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number)
                    && !float.IsNaN(number) && !float.IsInfinity(number)) apply(number);
            };
            AttachTooltip(sliderVisual.HitRoot, BuildNumericTooltip(def, min, max, snapToInt));
            AttachTooltip(sliderVisual.ThumbRoot, BuildNumericTooltip(def, min, max, snapToInt));

            if (def.ShowValueInput)
                sliderVisual.ValueInput = AddNumericValueInput(sliderVisual.ThumbRoot, value, def, settingsObject, snapToInt, min, max, apply);

            AddSliderThumbInput(sliderVisual.ThumbRoot, sliderVisual.HitRoot, sliderVisual.ValueInput, min, max, apply);

            if (def.ShowStepperButtons)
            {
                GameObject dec = CreateButton(row, "Dec", "<", new Vector3(DecreaseX, ControlY, 0f), 18, SmallButtonWidth, SmallButtonHeight, delegate { apply(read() - ResolveButtonStep(def, min, max, snapToInt)); });
                GameObject inc = CreateButton(row, "Inc", ">", new Vector3(IncreaseX, ControlY, 0f), 18, SmallButtonWidth, SmallButtonHeight, delegate { apply(read() + ResolveButtonStep(def, min, max, snapToInt)); });
                AttachTooltip(dec, BuildStepTooltip(def, min, max, snapToInt, false));
                AttachTooltip(inc, BuildStepTooltip(def, min, max, snapToInt, true));
            }
        }

        private void BuildEnumControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            Array values = def.EnumType != null ? Enum.GetValues(def.EnumType) : null;
            Func<object> read = delegate { return SpineWidgetRuntime.GetValue<object>(def, settingsObject); };
            GameObject valueButton = null;

            Action<int> cycle = delegate(int delta)
            {
                if (values == null || values.Length == 0)
                    return;

                object current = read();
                int index = Array.IndexOf(values, current);
                if (index < 0) index = 0;
                else index = (index + delta) % values.Length;
                if (index < 0) index += values.Length;

                object selectedValue = values.GetValue(index);
                if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, selectedValue))
                {
                    UpdateButtonLabel(valueButton, FormatObjectValue(selectedValue));
                    SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                }
            };

            GameObject previousButton = CreateButton(row, "PrevEnum", "<", new Vector3(CyclePreviousX, LabelY, 0f), 18, SmallButtonWidth, SmallButtonHeight, delegate { cycle(-1); });
            valueButton = CreateButton(row, "EnumValue", FormatObjectValue(read()), new Vector3(TrackCenterX, LabelY, 0f), ControlFontSize, CycleValueWidth, CycleValueHeight, delegate { cycle(1); });
            GameObject nextButton = CreateButton(row, "NextEnum", ">", new Vector3(CycleNextX, LabelY, 0f), 18, SmallButtonWidth, SmallButtonHeight, delegate { cycle(1); });
            AttachTooltip(previousButton, BuildPreviousOptionTooltip(def));
            AttachTooltip(valueButton, BuildNextOptionTooltip(def));
            AttachTooltip(nextButton, BuildNextOptionTooltip(def));
        }

        private void BuildChoiceControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            Func<string> read = delegate { return SpineWidgetRuntime.GetValue<string>(def, settingsObject) ?? "None"; };
            GameObject valueButton = null;

            Action<int> cycle = delegate(int delta)
            {
                List<string> options = def.GetOptions != null ? def.GetOptions(settingsObject).ToList() : new List<string>();
                if (options.Count == 0)
                    return;

                string current = read();
                int index = options.FindIndex(delegate(string option) { return string.Equals(option, current, StringComparison.OrdinalIgnoreCase); });
                if (index < 0) index = 0;
                else index = (index + delta) % options.Count;
                if (index < 0) index += options.Count;

                string selectedValue = options[index];
                if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, selectedValue))
                {
                    UpdateButtonLabel(valueButton, selectedValue);
                    SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                }
            };

            GameObject previousButton = CreateButton(row, "PrevChoice", "<", new Vector3(CyclePreviousX, LabelY, 0f), 18, SmallButtonWidth, SmallButtonHeight, delegate { cycle(-1); });
            valueButton = CreateButton(row, "ChoiceValue", read(), new Vector3(TrackCenterX, LabelY, 0f), ControlFontSize, CycleValueWidth, CycleValueHeight, delegate { cycle(1); });
            GameObject nextButton = CreateButton(row, "NextChoice", ">", new Vector3(CycleNextX, LabelY, 0f), 18, SmallButtonWidth, SmallButtonHeight, delegate { cycle(1); });
            AttachTooltip(previousButton, BuildPreviousOptionTooltip(def));
            AttachTooltip(valueButton, BuildNextOptionTooltip(def));
            AttachTooltip(nextButton, BuildNextOptionTooltip(def));
        }

        private void BuildStringControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            string current = SpineWidgetRuntime.GetValue<string>(def, settingsObject) ?? string.Empty;
            CreateTextInput(row, def, settingsObject, current);
        }

        private void BuildActionControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            string label = string.IsNullOrEmpty(def.ActionLabel) ? "Execute" : def.ActionLabel;
            GameObject button = CreateButton(row, "Execute", label, new Vector3(TrackCenterX, LabelY, 0f), 15, 150, 36, delegate
            {
                if (def.OnChanged != null)
                    def.OnChanged(settingsObject);
                _panel.OnSettingChanged();
            });
            AttachTooltip(button, SpineWidgetRuntime.GetTooltip(def));
        }

        private void BuildSingleKeybindControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            Func<string> display = delegate { return SpineWidgetRuntime.FormatKeyCode(SpineWidgetRuntime.GetValue<KeyCode>(def, settingsObject)); };
            UILabel value = CreateValueLabel(row, display(), new Vector3(TrackCenterX - 52f, LabelY, 0f), 112);

            KeybindCaptureListener capture = row.AddComponent<KeybindCaptureListener>();
            capture.ValueLabel = value;
            capture.DisplayTextProvider = display;
            capture.OnCanceled = delegate { value.text = display(); };
            capture.OnCaptured = delegate(KeyCode key)
            {
                if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, key))
                {
                    value.text = display();
                    SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                }
            };

            GameObject button = CreateButton(row, "Rebind", "Rebind", new Vector3(ColumnWidth - 48f, ControlY, 0f), 14, 96, SmallButtonHeight, capture.StartCapture);
            AttachTooltip(button, SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Keybind.Change",
                "Change {0}.",
                SafeLabel(def)));
        }

        private void BuildColorControl(GameObject row, SettingDefinition def, object settingsObject)
        {
            Color current = SpineWidgetRuntime.GetValue<Color>(def, settingsObject);
            GameObject swatchRoot = _chrome.Ui.CreateChild(row, "ColorSwatch", new Vector3(TrackCenterX - 35f, LabelY, 0f));
            _chrome.Ui.CreateQuad(swatchRoot, "Border", _whiteTexture, Vector3.zero, 76, 34, ColorSwatchBorder, _chrome.Ui.NextDepth());
            UITexture swatch = _chrome.Ui.CreateQuad(swatchRoot, "Color", _whiteTexture, Vector3.zero, 66, 24, current, _chrome.Ui.NextDepth());
            _chrome.Ui.AddClickCollider(swatchRoot, 76, 34, null);

            UILabel value = CreateValueLabel(row, FormatColor(current), new Vector3(TrackCenterX + 64f, LabelY, 0f), 130);
            GameObject edit = CreateButton(row, "EditColor", "Pick", new Vector3(ColumnWidth - 48f, ControlY, 0f), 14, 96, SmallButtonHeight, delegate
            {
                ModColorPickerPanel.Show(current, delegate(Color selected)
                {
                    if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, selected))
                    {
                        current = selected;
                        swatch.color = selected;
                        value.text = FormatColor(selected);
                        SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                    }
                });
            });

            AttachTooltip(swatchRoot, SpineWidgetRuntime.GetTooltip(def));
            AttachTooltip(edit, SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Color.Choose",
                "Choose a color for {0}.",
                SafeLabel(def)));
        }

        private void BuildReadOnlyValue(GameObject row, string text)
        {
            CreateValueLabel(row, text ?? string.Empty, new Vector3(TrackCenterX, LabelY, 0f), 220);
        }

        private void CreateTextInput(GameObject row, SettingDefinition def, object settingsObject, string current)
        {
            int inputWidth = 220;
            _chrome.Ui.CreateQuad(row, "StringInputBackground", _whiteTexture, new Vector3(TrackCenterX, LabelY, 0f),
                inputWidth, 32, ColorInputBackground, _chrome.Ui.NextDepth());

            UILabel value = CreateValueLabel(row, string.IsNullOrEmpty(current) ? ResolvePlaceholder(def) : current,
                new Vector3(TrackCenterX, LabelY, 0f), inputWidth - 16);
            value.color = string.IsNullOrEmpty(current) ? _chrome.Palette.InkFaded : ColorValue;

            UIInput input = value.gameObject.AddComponent<UIInput>();
            input.label = value;
            input.value = current ?? string.Empty;
            input.activeTextColor = ColorValue;
            input.caretColor = ColorValue;
            input.selectionColor = new Color(0.35f, 0.25f, 0.16f, 0.35f);

            BoxCollider collider = value.gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(inputWidth, 32, 1);
            collider.center = Vector3.zero;

            Action apply = delegate
            {
                string next = input.value ?? string.Empty;
                if (SpineWidgetRuntime.TryApplyValue(def, settingsObject, next))
                {
                    value.text = string.IsNullOrEmpty(next) ? ResolvePlaceholder(def) : next;
                    value.color = string.IsNullOrEmpty(next) ? _chrome.Palette.InkFaded : ColorValue;
                    SpineWidgetRuntime.NotifyChange(def, settingsObject, _panel);
                }
                else
                {
                    input.value = SpineWidgetRuntime.GetValue<string>(def, settingsObject) ?? string.Empty;
                }
            };

            EventDelegate.Add(input.onSubmit, delegate { apply(); });
            GameObject ok = CreateButton(row, "ApplyText", "OK", new Vector3(ColumnWidth - 48f, ControlY, 0f), 14, 96, SmallButtonHeight, delegate
            {
                apply();
                input.RemoveFocus();
            });

            AttachTooltip(value.gameObject, SpineWidgetRuntime.GetTooltip(def));
            AttachTooltip(ok, SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Text.Apply",
                "Apply text for {0}.",
                SafeLabel(def)));
        }

        private UILabel CreateValueLabel(GameObject parent, string text, Vector3 position, int width)
        {
            UILabel value = _chrome.Ui.CreateLabel(parent, "Value", text ?? string.Empty, position, ValueFontSize, ColorValue, width, 30, NGUIText.Alignment.Center, UIWidget.Pivot.Center, _chrome.Ui.NextDepth());
            value.overflowMethod = UILabel.Overflow.ShrinkContent;
            return value;
        }

        private NumericSliderVisual CreateSliderTrack(GameObject row, float min, float max, float value, string displayText)
        {
            _chrome.Ui.CreateQuad(row, "SliderTrackShadow", _whiteTexture, new Vector3(NumericTrackCenterX + 1f, ControlY - 1f, 0f), TrackWidth + 6, TrackHeight + 6, new Color(0.08f, 0.04f, 0.02f, 0.28f), _chrome.Ui.NextDepth());
            _chrome.Ui.CreateQuad(row, "SliderTrack", _whiteTexture, new Vector3(NumericTrackCenterX, ControlY, 0f), TrackWidth, TrackHeight, ColorTrack, _chrome.Ui.NextDepth());
            UITexture fill = _chrome.Ui.CreateQuad(row, "SliderFill", _whiteTexture, new Vector3(NumericTrackCenterX - TrackWidth * 0.5f, ControlY, 0f), 1, TrackHeight - 4, ColorTrackFill, _chrome.Ui.NextDepth());
            fill.pivot = UIWidget.Pivot.Left;

            GameObject hit = _chrome.Ui.CreateChild(row, "SliderHit", new Vector3(NumericTrackCenterX, ControlY, 0f));
            BoxCollider collider = hit.AddComponent<BoxCollider>();
            collider.size = new Vector3(TrackWidth, 38f, 1f);
            collider.center = Vector3.zero;

            GameObject thumb = _chrome.Ui.CreateChild(row, "SliderThumb", Vector3.zero);
            _chrome.Ui.CreateQuad(thumb, "SliderThumbBackground", _whiteTexture, Vector3.zero,
                SliderThumbWidth, SliderThumbHeight, ColorInputBackground, _chrome.Ui.NextDepth());
            UILabel valueLabel = _chrome.Ui.CreateLabel(thumb, NumericInputValueLabelName, displayText,
                Vector3.zero, ValueFontSize, ColorInputValue,
                SliderThumbWidth - 8, SliderThumbHeight - 4, NGUIText.Alignment.Center, UIWidget.Pivot.Center, _chrome.Ui.NextDepth());
            valueLabel.overflowMethod = UILabel.Overflow.ShrinkContent;

            BoxCollider thumbCollider = thumb.AddComponent<BoxCollider>();
            thumbCollider.size = new Vector3(SliderThumbWidth, SliderThumbHeight, 1f);
            thumbCollider.center = Vector3.zero;

            NumericSliderVisual visual = new NumericSliderVisual
            {
                HitRoot = hit,
                ThumbRoot = thumb,
                Fill = fill,
                ValueLabel = valueLabel
            };
            UpdateSliderVisual(visual, min, max, value, displayText);
            return visual;
        }

        private UIInput AddNumericValueInput(GameObject inputHost, UILabel label, SettingDefinition def, object settingsObject, bool snapToInt, float min, float max, Action<float> apply)
        {
            if (inputHost == null || label == null || apply == null)
                return null;

            label.name = NumericInputValueLabelName;
            label.color = ColorInputValue;

            UIInput input = label.gameObject.AddComponent<UIInput>();
            input.label = label;
            input.value = label.text ?? string.Empty;
            input.validation = def != null && !string.IsNullOrEmpty(def.UnitSuffix)
                ? UIInput.Validation.None
                : (snapToInt ? UIInput.Validation.Integer : UIInput.Validation.Float);
            input.activeTextColor = ColorInputValue;
            input.caretColor = ColorInputValue;
            input.selectionColor = new Color(0.35f, 0.25f, 0.16f, 0.35f);

            Action submit = delegate
            {
                float parsed;
                if (TryParseNumericInput(input.value, def, out parsed))
                    apply(Mathf.Clamp(parsed, min, max));

                input.RemoveFocus();
            };

            EventDelegate.Add(input.onSubmit, delegate { submit(); });

            NumericInputSubmitListener submitListener = label.gameObject.AddComponent<NumericInputSubmitListener>();
            submitListener.Input = input;
            submitListener.Submit = submit;

            AttachTooltip(inputHost, BuildValueInputTooltip(def, min, max, snapToInt));
            return input;
        }

        private static bool TryParseNumericInput(string raw, SettingDefinition def, out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(raw))
                return false;

            string text = raw.Trim();
            if (def != null && !string.IsNullOrEmpty(def.UnitSuffix) && text.EndsWith(def.UnitSuffix, StringComparison.OrdinalIgnoreCase))
                text = text.Substring(0, text.Length - def.UnitSuffix.Length).Trim();

            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private GameObject CreateButton(GameObject parent, string name, string text, Vector3 position, int fontSize, int width, int height, Action onClick)
        {
            if (_chrome == null || _chrome.Buttons == null || parent == null)
                return null;

            return _chrome.Buttons.Build(parent, name, text, position, width, height, fontSize, onClick);
        }

        private BoolToggleVisual CreateBoolToggle(GameObject row, SettingDefinition def, Action<bool> apply)
        {
            float offset = (BoolSegmentWidth + BoolSegmentGap) * 0.5f;
            BoolToggleVisual visual = new BoolToggleVisual();
            visual.OnRoot = CreateBoolSegment(
                row,
                "BoolOn",
                FormatBool(def, true),
                new Vector3(TrackCenterX - offset, LabelY, 0f),
                delegate { if (apply != null) apply(true); },
                out visual.OnBackground,
                out visual.OnLabel,
                out visual.OnHover);
            visual.OffRoot = CreateBoolSegment(
                row,
                "BoolOff",
                FormatBool(def, false),
                new Vector3(TrackCenterX + offset, LabelY, 0f),
                delegate { if (apply != null) apply(false); },
                out visual.OffBackground,
                out visual.OffLabel,
                out visual.OffHover);

            AttachTooltip(visual.OnRoot, BuildBoolTooltip(def, true));
            AttachTooltip(visual.OffRoot, BuildBoolTooltip(def, false));
            return visual;
        }

        private GameObject CreateBoolSegment(
            GameObject parent,
            string name,
            string text,
            Vector3 position,
            Action onClick,
            out UITexture background,
            out UILabel label,
            out HoverVisualState hover)
        {
            GameObject root = _chrome.Ui.CreateChild(parent, name, position);
            background = _chrome.Ui.CreateQuad(root, name + "Bg", _whiteTexture, Vector3.zero,
                BoolSegmentWidth, BoolSegmentHeight, ColorBoolInactive, _chrome.Ui.NextDepth());
            label = _chrome.Ui.CreateLabel(root, BoolSegmentLabelName, text,
                Vector3.zero, ControlFontSize, ColorBoolInactiveText,
                BoolSegmentWidth - 16, BoolSegmentHeight - 6, NGUIText.Alignment.Center, UIWidget.Pivot.Center, _chrome.Ui.NextDepth());
            label.overflowMethod = UILabel.Overflow.ShrinkContent;
            _chrome.Ui.AddClickCollider(root, BoolSegmentWidth, BoolSegmentHeight, onClick);

            hover = root.AddComponent<HoverVisualState>();
            hover.Widgets = new UIWidget[] { background, label };
            hover.ScaleTarget = root.transform;
            hover.RestScale = 1f;
            hover.HoverScale = 1.025f;
            return root;
        }

        private static void UpdateBoolToggleVisual(BoolToggleVisual visual, bool value)
        {
            if (visual == null)
                return;

            ApplyBoolSegmentVisual(visual.OnBackground, visual.OnLabel, visual.OnHover, value, true);
            ApplyBoolSegmentVisual(visual.OffBackground, visual.OffLabel, visual.OffHover, !value, false);
        }

        private static void ApplyBoolSegmentVisual(UITexture background, UILabel label, HoverVisualState hover, bool active, bool trueSegment)
        {
            Color restBackground = active
                ? (trueSegment ? ColorBoolOnActive : ColorBoolOffActive)
                : ColorBoolInactive;
            Color hoverBackground = active
                ? (trueSegment ? ColorBoolOnHover : ColorBoolOffHover)
                : ColorBoolInactiveHover;
            Color restText = active ? ColorBoolActiveText : ColorBoolInactiveText;
            Color hoverText = active ? ColorBoolActiveText : ColorText;

            if (background != null)
                background.color = restBackground;
            if (label != null)
                label.color = restText;

            if (hover == null)
                return;

            hover.RestColors = new Color[] { restBackground, restText };
            hover.HoverColors = new Color[] { hoverBackground, hoverText };
        }

        private static void UpdateSliderVisual(NumericSliderVisual visual, float min, float max, float value, string displayText)
        {
            if (visual == null)
                return;

            float normalized = Mathf.Clamp01(Mathf.InverseLerp(min, max, value));
            if (visual.Fill != null)
                visual.Fill.width = Mathf.Max(1, Mathf.RoundToInt(TrackWidth * normalized));
            if (visual.ThumbRoot != null)
            {
                float x = NumericTrackCenterX - TrackWidth * 0.5f + TrackWidth * normalized;
                visual.ThumbRoot.transform.localPosition = new Vector3(x, ControlY, 0f);
            }
            if (visual.ValueLabel != null)
            {
                visual.ValueLabel.text = displayText ?? string.Empty;
                UIInput input = visual.ValueInput;
                if (input != null && !input.isSelected)
                    input.value = visual.ValueLabel.text;
            }
        }

        private static void AddSliderInput(GameObject target, GameObject coordinateRoot, float min, float max, Action<float> apply)
        {
            if (target == null || coordinateRoot == null || apply == null)
                return;

            UIEventListener listener = UIEventListener.Get(target);
            listener.onClick = delegate(GameObject go)
            {
                ApplySliderPointer(coordinateRoot, min, max, apply);
            };
            listener.onDrag = delegate(GameObject go, Vector2 delta)
            {
                ApplySliderPointer(coordinateRoot, min, max, apply);
            };
            listener.onPress = delegate(GameObject go, bool pressed)
            {
                if (pressed)
                    ApplySliderPointer(coordinateRoot, min, max, apply);
            };
        }

        private static void AddSliderThumbInput(GameObject thumb, GameObject coordinateRoot, UIInput input, float min, float max, Action<float> apply)
        {
            if (thumb == null || coordinateRoot == null || apply == null)
                return;

            SliderThumbInteraction interaction = thumb.AddComponent<SliderThumbInteraction>();
            interaction.CoordinateRoot = coordinateRoot;
            interaction.ValueInput = input;
            interaction.Min = min;
            interaction.Max = max;
            interaction.TrackWidth = TrackWidth;
            interaction.Apply = apply;
        }

        private static void ApplySliderPointer(GameObject hit, float min, float max, Action<float> apply)
        {
            Vector3 world;
            if (!TryGetCurrentPointerWorld(hit, out world))
                world = UICamera.lastHit.point;

            Vector3 local = hit.transform.InverseTransformPoint(world);
            float normalized = Mathf.Clamp01((local.x + TrackWidth * 0.5f) / TrackWidth);
            apply(Mathf.Lerp(min, max, normalized));
        }

        private static bool TryGetCurrentPointerWorld(GameObject hit, out Vector3 world)
        {
            world = Vector3.zero;
            if (hit == null)
                return false;

            Camera camera = UICamera.currentCamera;
            if (camera == null)
                camera = Camera.main;
            if (camera == null)
                return false;

            Ray ray = camera.ScreenPointToRay(UnityEngine.Input.mousePosition);
            Plane plane = new Plane(hit.transform.forward, hit.transform.position);
            float distance;
            if (!plane.Raycast(ray, out distance))
                return false;

            world = ray.GetPoint(distance);
            return true;
        }

        private static bool ShouldSnapSliderToStep(SettingDefinition def)
        {
            return def != null && def.SliderStepMode == SliderStepMode.Stepped;
        }

        private static float ResolveSliderStep(SettingDefinition def, bool snapToInt)
        {
            if (def != null && def.StepSize.HasValue && def.StepSize.Value > 0f)
                return def.StepSize.Value;

            return snapToInt ? 1f : 0.01f;
        }

        private static float ResolveButtonStep(SettingDefinition def, float min, float max, bool snapToInt)
        {
            if (IsShiftHeld() && def != null && def.LargeStepSize.HasValue && def.LargeStepSize.Value > 0f)
                return def.LargeStepSize.Value;
            if (def != null && def.FineStepSize.HasValue && def.FineStepSize.Value > 0f)
                return def.FineStepSize.Value;
            if (def != null && def.StepSize.HasValue && def.StepSize.Value > 0f)
                return def.StepSize.Value;

            return snapToInt ? 1f : Mathf.Max(0.01f, Mathf.Abs(max - min) / 20f);
        }

        private static bool IsShiftHeld()
        {
            return UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift);
        }

        private static string FormatNumeric(SettingDefinition def, float value, bool snapToInt)
        {
            string format = def != null ? def.ValueFormat : null;
            string formatted;
            if (snapToInt)
                formatted = string.IsNullOrEmpty(format)
                    ? Mathf.RoundToInt(value).ToString()
                    : value.ToString(format, CultureInfo.InvariantCulture);
            else
                formatted = string.IsNullOrEmpty(format)
                    ? value.ToString("0.00", CultureInfo.InvariantCulture)
                    : value.ToString(format, CultureInfo.InvariantCulture);

            if (def != null && !string.IsNullOrEmpty(def.UnitSuffix))
                formatted += def.UnitSuffix;

            return formatted;
        }

        private static string FormatBool(SettingDefinition def, bool value)
        {
            if (value)
                return def != null && !string.IsNullOrEmpty(def.TrueLabel) ? def.TrueLabel : "ON";

            return def != null && !string.IsNullOrEmpty(def.FalseLabel) ? def.FalseLabel : "OFF";
        }

        private static string FormatObjectValue(object value)
        {
            return value != null ? value.ToString() : string.Empty;
        }

        private static string FormatColor(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGBA(color);
        }

        private static string ResolvePlaceholder(SettingDefinition def)
        {
            return def != null && !string.IsNullOrEmpty(def.Placeholder) ? def.Placeholder : "Enter text";
        }

        private static string SafeLabel(SettingDefinition def)
        {
            if (def == null)
                return "this setting";
            string label = SpineWidgetRuntime.GetLabel(def);
            if (!string.IsNullOrEmpty(label))
                return label;
            return string.IsNullOrEmpty(def.Id) ? "this setting" : def.Id;
        }

        private static string BuildNumericTooltip(SettingDefinition def, float min, float max, bool snapToInt)
        {
            string text = def != null ? SpineWidgetRuntime.GetTooltip(def) : null;
            string range = SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Numeric.Range",
                "Range: {0} to {1}.",
                FormatNumeric(def, min, snapToInt),
                FormatNumeric(def, max, snapToInt));
            string step = def != null && def.SliderStepMode == SliderStepMode.Stepped
                ? SpineWidgetRuntime.ResolveLocalizedText(
                    "Spine.Settings.Tooltip.Numeric.Step",
                    " Slider snaps to {0} increments.",
                    FormatNumeric(def, ResolveSliderStep(def, snapToInt), snapToInt))
                : SpineWidgetRuntime.ResolveLocalizedText(
                    "Spine.Settings.Tooltip.Numeric.FineDrag",
                    " Drag for fine adjustment.");

            return string.IsNullOrEmpty(text) ? range + step : text + "\n" + range + step;
        }

        private static string BuildValueInputTooltip(SettingDefinition def, float min, float max, bool snapToInt)
        {
            return BuildNumericTooltip(def, min, max, snapToInt) + "\n" +
                SpineWidgetRuntime.ResolveLocalizedText(
                    "Spine.Settings.Tooltip.Numeric.ValueInput",
                    "Click the value to type an exact number.");
        }

        private static string BuildPreviousOptionTooltip(SettingDefinition def)
        {
            return SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Option.Previous",
                "Show the previous option for {0}.",
                SafeLabel(def));
        }

        private static string BuildNextOptionTooltip(SettingDefinition def)
        {
            return SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Option.Next",
                "Show the next option for {0}.",
                SafeLabel(def));
        }

        private static string BuildStepTooltip(SettingDefinition def, float min, float max, bool snapToInt, bool increase)
        {
            float step = ResolveButtonStep(def, min, max, snapToInt);
            string text = increase
                ? SpineWidgetRuntime.ResolveLocalizedText(
                    "Spine.Settings.Tooltip.Step.Increase",
                    "Increase by {0}.",
                    FormatNumeric(def, step, snapToInt))
                : SpineWidgetRuntime.ResolveLocalizedText(
                    "Spine.Settings.Tooltip.Step.Decrease",
                    "Decrease by {0}.",
                    FormatNumeric(def, step, snapToInt));
            if (def != null && def.LargeStepSize.HasValue && def.LargeStepSize.Value > 0f)
                text += " " + SpineWidgetRuntime.ResolveLocalizedText(
                    "Spine.Settings.Tooltip.Step.LargeStep",
                    "Hold Shift for {0}.",
                    FormatNumeric(def, def.LargeStepSize.Value, snapToInt));
            return text;
        }

        private static string BuildBoolTooltip(SettingDefinition def, bool targetValue)
        {
            string action = SpineWidgetRuntime.ResolveLocalizedText(
                "Spine.Settings.Tooltip.Bool.Set",
                "Set {0} to {1}.",
                SafeLabel(def),
                FormatBool(def, targetValue));
            string text = def != null ? SpineWidgetRuntime.GetTooltip(def) : null;
            return string.IsNullOrEmpty(text) ? action : text + "\n" + action;
        }

        private static void AttachTooltip(GameObject target, string text)
        {
            SpineWidgetRuntime.SetTooltip(target, text);
        }

        private static Color ResolveStyledLabelColor(UILabel label)
        {
            if (label == null)
                return ColorText;

            if (label.name == NumericInputValueLabelName)
                return ColorInputValue;
            if (label.name == BoolSegmentLabelName)
                return label.color;

            return label.name == "Value" ? ColorValue : ColorText;
        }

        private static void UpdateButtonLabel(GameObject button, string text)
        {
            if (button == null)
                return;

            UILabel[] labels = button.GetComponentsInChildren<UILabel>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] != null && labels[i].enabled)
                    labels[i].text = text ?? string.Empty;
            }
        }

        private sealed class NumericInputSubmitListener : MonoBehaviour
        {
            public UIInput Input;
            public Action Submit;

            private void Update()
            {
                if (Input == null || Submit == null || !Input.isSelected)
                    return;

                if (!UnityEngine.Input.GetKeyDown(KeyCode.Return) && !UnityEngine.Input.GetKeyDown(KeyCode.KeypadEnter))
                    return;

                Submit();
                if (UICamera.selectedObject == gameObject)
                    UICamera.selectedObject = null;
            }
        }
    }

    internal sealed class SliderThumbInteraction : MonoBehaviour
    {
        private const float HoldToDragSeconds = 0.18f;
        private const float DragStartPixels = 5f;

        public GameObject CoordinateRoot;
        public UIInput ValueInput;
        public float Min;
        public float Max;
        public float TrackWidth;
        public Action<float> Apply;

        private bool _pressed;
        private bool _dragging;
        private float _pressTime;
        private Vector3 _pressMousePosition;

        private void OnPress(bool pressed)
        {
            if (pressed)
            {
                _pressed = true;
                _dragging = false;
                _pressTime = Time.realtimeSinceStartup;
                _pressMousePosition = UnityEngine.Input.mousePosition;
                return;
            }

            if (!_pressed)
                return;

            bool shouldSelect = !_dragging;
            _pressed = false;
            _dragging = false;

            if (shouldSelect)
                SelectValueInput();
        }

        private void OnDrag(Vector2 delta)
        {
            if (!_pressed)
                return;

            BeginDrag();
            ApplyPointerValue();
        }

        private void Update()
        {
            if (!_pressed || _dragging)
                return;

            bool heldLongEnough = Time.realtimeSinceStartup - _pressTime >= HoldToDragSeconds;
            bool movedEnough = (UnityEngine.Input.mousePosition - _pressMousePosition).sqrMagnitude >= DragStartPixels * DragStartPixels;
            if (heldLongEnough || movedEnough)
            {
                BeginDrag();
                ApplyPointerValue();
            }
        }

        private void BeginDrag()
        {
            if (_dragging)
                return;

            _dragging = true;
            if (ValueInput != null)
                ValueInput.RemoveFocus();
            if (UICamera.selectedObject == (ValueInput != null ? ValueInput.gameObject : null))
                UICamera.selectedObject = null;
        }

        private void SelectValueInput()
        {
            if (ValueInput == null)
                return;

            ValueInput.isSelected = true;
            UICamera.selectedObject = ValueInput.gameObject;
        }

        private void ApplyPointerValue()
        {
            if (CoordinateRoot == null || Apply == null)
                return;

            Vector3 world = ResolvePointerWorld(CoordinateRoot);
            Vector3 local = CoordinateRoot.transform.InverseTransformPoint(world);
            float width = TrackWidth > 0f ? TrackWidth : 1f;
            float normalized = Mathf.Clamp01((local.x + width * 0.5f) / width);
            Apply(Mathf.Lerp(Min, Max, normalized));
        }

        private static Vector3 ResolvePointerWorld(GameObject target)
        {
            Camera camera = UICamera.currentCamera;
            if (camera == null)
                camera = Camera.main;
            if (camera == null || target == null)
                return UICamera.lastHit.point;

            Ray ray = camera.ScreenPointToRay(UnityEngine.Input.mousePosition);
            Plane plane = new Plane(target.transform.forward, target.transform.position);
            float distance;
            return plane.Raycast(ray, out distance)
                ? ray.GetPoint(distance)
                : UICamera.lastHit.point;
        }
    }
}
