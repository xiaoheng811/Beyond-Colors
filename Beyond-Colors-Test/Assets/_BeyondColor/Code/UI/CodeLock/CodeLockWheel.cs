using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectMask2D))]
    public sealed class CodeLockWheel : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        [SerializeField] private TMP_Text[] digitRows = new TMP_Text[5];
        [SerializeField, Min(1f)] private float rowHeight = 72f;
        [SerializeField, Min(0.01f)] private float snapSeconds = 0.12f;
        [SerializeField] private Image feedbackSymbol;
        [SerializeField] private Image glow;
        [SerializeField] private Sprite correctIcon;
        [SerializeField] private Sprite wrongIcon;
        [SerializeField] private Color dimDigitColor = new Color32(115, 115, 115, 255);
        [SerializeField] private Color selectedDigitColor = Color.white;
        [SerializeField] private Color correctGreen = new Color32(33, 167, 87, 255);
        [SerializeField] private Color brightGreen = new Color32(134, 255, 159, 255);
        [SerializeField] private Color wrongRed = new Color32(255, 64, 64, 255);
        [SerializeField, Min(0.01f)] private float glowSeconds = 0.4f;
        [SerializeField, Range(0f, 1f)] private float glowOpacity = 0.38f;

        private static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
        private float offset;
        private float previousDragY;
        private bool dragging;
        private bool brighten;
        private float glowElapsed;

        public int Value { get; private set; }
        public bool InputEnabled { get; set; } = true;

        private void OnEnable()
        {
            dragging = false;
            offset = 0f;
            DrawRows();
        }

        private void Update()
        {
            if (!dragging && offset != 0f)
            {
                offset = Mathf.MoveTowards(offset, 0f, rowHeight * Time.unscaledDeltaTime / snapSeconds);
                DrawRows();
            }

            if (brighten)
            {
                glowElapsed += Time.unscaledDeltaTime;
                SetGlowLevel(Mathf.Clamp01(glowElapsed / glowSeconds));
                brighten = glowElapsed < glowSeconds;
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!InputEnabled || eventData.button != PointerEventData.InputButton.Left ||
                !ReadLocalY(eventData, out previousDragY))
                return;

            offset = 0f;
            dragging = true;
            DrawRows();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!InputEnabled || !dragging || !ReadLocalY(eventData, out float y))
                return;

            offset += y - previousDragY;
            previousDragY = y;
            int wholeSteps = (int)(offset / rowHeight);
            Value = Wrap(Value + wholeSteps);
            offset -= wholeSteps * rowHeight;
            DrawRows();
        }

        public void OnEndDrag(PointerEventData eventData) => FinishDrag();

        public void OnScroll(PointerEventData eventData)
        {
            if (eventData.scrollDelta.y > 0f)
                Previous();
            else if (eventData.scrollDelta.y < 0f)
                Next();
        }

        public void Previous() => Step(-1);
        public void Next() => Step(1);

        public void FinishDrag()
        {
            if (!dragging)
                return;

            dragging = false;
            if (Mathf.Abs(offset) >= rowHeight * 0.5f)
            {
                int step = offset > 0f ? 1 : -1;
                Value = Wrap(Value + step);
                offset -= step * rowHeight;
            }
            DrawRows();
        }

        public void ClearFeedback()
        {
            brighten = false;
            if (feedbackSymbol != null)
                feedbackSymbol.enabled = false;
            if (glow != null)
                glow.enabled = false;
        }

        public void ShowFeedback(bool correct)
        {
            brighten = correct;
            glowElapsed = 0f;
            if (feedbackSymbol != null)
            {
                feedbackSymbol.sprite = correct ? correctIcon : wrongIcon;
                feedbackSymbol.enabled = feedbackSymbol.sprite != null;
                feedbackSymbol.color = correct ? correctGreen : wrongRed;
            }
            if (glow != null)
            {
                glow.enabled = correct;
                if (correct)
                    SetGlowLevel(0f);
            }
        }

        private void SetGlowLevel(float amount)
        {
            if (feedbackSymbol != null)
                feedbackSymbol.color = Color.Lerp(correctGreen, brightGreen, amount);
            if (glow != null)
                glow.color = new Color(brightGreen.r, brightGreen.g, brightGreen.b, glowOpacity * amount);
        }

        private void Step(int direction)
        {
            if (!InputEnabled)
                return;

            FinishDrag();
            Value = Wrap(Value + direction);
            offset = -direction * rowHeight;
            DrawRows();
        }

        private void DrawRows()
        {
            for (int index = 0; index < digitRows.Length; index++)
            {
                TMP_Text row = digitRows[index];
                if (row == null)
                    continue;

                int relativeIndex = index - 2;
                float y = -relativeIndex * rowHeight + offset;
                row.rectTransform.anchoredPosition = new Vector2(0f, y);
                row.text = Digits[Wrap(Value + relativeIndex)];
                row.color = Color.Lerp(dimDigitColor, selectedDigitColor, 1f - Mathf.Clamp01(Mathf.Abs(y) / rowHeight));
            }
        }

        private bool ReadLocalY(PointerEventData eventData, out float y)
        {
            bool hit = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)transform, eventData.position, eventData.pressEventCamera, out Vector2 point);
            y = point.y;
            return hit;
        }

        private static int Wrap(int value) => (value % Digits.Length + Digits.Length) % Digits.Length;
    }
}
