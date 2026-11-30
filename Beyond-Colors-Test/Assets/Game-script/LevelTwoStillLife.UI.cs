using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BeyondColors
{
    public sealed partial class LevelTwoStillLife
    {
        private enum KeyControlDirection { None, Left, Right, Up, Down }

        [Header("Canvas and E prompt")]
        [SerializeField] private Canvas interactionCanvas;
        [SerializeField] private GameObject promptPanel;
        [SerializeField] private TMP_Text promptText;

        [Header("Manual inspect bar")]
        [SerializeField] private GameObject inspectBar;
        [SerializeField] private TMP_Text inspectHint;
        [SerializeField] private Button inspectBack;
        [SerializeField] private Button inspectConfirm;

        [Header("Manual display panel")]
        [SerializeField] private GameObject displayPanel;
        [SerializeField] private TMP_Text displayTitle;
        [SerializeField] private TMP_Text displayHint;
        [SerializeField] private Button displayPlace;
        [SerializeField] private Button displayBack;

        [Header("Manual inventory with one reusable row")]
        [SerializeField] private GameObject inventoryPanel;
        [SerializeField] private TMP_Text inventoryTitle;
        [SerializeField] private RectTransform inventoryRows;
        [SerializeField] private Button inventoryItemTemplate;

        private Button[] inventoryButtons;
        private TMP_Text[] inventoryLabels;
        private TMP_Text inspectBackText, inspectConfirmText, placeText, displayBackText;
        private bool displayError;

        private bool BindCanvas()
        {
            if (interactionCanvas == null || promptPanel == null || promptText == null ||
                inspectBar == null || inspectHint == null || inspectBack == null || inspectConfirm == null ||
                displayPanel == null || displayTitle == null || displayHint == null || displayPlace == null || displayBack == null ||
                inventoryPanel == null || inventoryTitle == null || inventoryRows == null || inventoryItemTemplate == null ||
                inventoryItemTemplate.GetComponentInChildren<TMP_Text>(true) == null)
            {
                if (interactionCanvas != null) interactionCanvas.gameObject.SetActive(false);
                Debug.LogError("Chapter 2 Puzzle: connect the manual Canvas fields, including the inventory template's TMP label.", this);
                return false;
            }

            inspectBack.onClick.AddListener(CloseInspection);
            inspectConfirm.onClick.AddListener(ConfirmClue);
            displayPlace.onClick.AddListener(PlaceSelectedItem);
            displayBack.onClick.AddListener(CloseDisplaySelection);
            inspectBackText = inspectBack.GetComponentInChildren<TMP_Text>(true);
            inspectConfirmText = inspectConfirm.GetComponentInChildren<TMP_Text>(true);
            placeText = displayPlace.GetComponentInChildren<TMP_Text>(true);
            displayBackText = displayBack.GetComponentInChildren<TMP_Text>(true);

            inventoryItemTemplate.gameObject.SetActive(false);
            inventoryButtons = new Button[clues.Length];
            inventoryLabels = new TMP_Text[clues.Length];
            for (int i = 0; i < inventoryButtons.Length; i++)
            {
                int row = i;
                var button = Instantiate(inventoryItemTemplate, inventoryRows, false);
                button.name = $"Inventory Item {i + 1}";
                button.onClick.AddListener(() =>
                {
                    if (row < inventory.Count) SelectItem(inventory[row]);
                });
                inventoryButtons[i] = button;
                inventoryLabels[i] = button.GetComponentInChildren<TMP_Text>(true);
            }
            SetPrompt(string.Empty);
            RefreshLabels();
            interactionCanvas.gameObject.SetActive(false);
            return true;
        }

        private void SetPrompt(string value)
        {
            if (promptText.text != value) SetLabel(promptText, value);
            promptPanel.SetActive(value.Length != 0);
        }

        private void RefreshLabels()
        {
            inventoryPanel.SetActive(!InspectingOrRotating);
            SetLabel(inventoryTitle, L("INVENTORY", "背包") + $"  {inventory.Count}/{clues.Length}");
            for (int row = 0; row < inventoryButtons.Length; row++)
            {
                bool occupied = row < inventory.Count;
                inventoryButtons[row].gameObject.SetActive(occupied);
                if (!occupied) continue;
                int index = inventory[row];
                SetLabel(inventoryLabels[row], ItemLabel(index));
                inventoryLabels[row].color = selected == index ? new Color32(230, 197, 118, 255) : Color.white;
            }

            inspectBar.SetActive(InspectingOrRotating);
            inspectConfirm.gameObject.SetActive(preview >= 0);
            bool matched = adjusting >= 0 && displays[adjusting].solved;
            SetLabel(inspectHint, matched ? L("Matched · Arrow keys to rotate", "已匹配 · 方向键旋转") :
                L("Use the arrow keys to rotate", "使用键盘方向键旋转"));
            SetLabel(inspectBackText, L("BACK", "返回"));
            SetLabel(inspectConfirmText, L("CONFIRM", "确认拾取"));

            displayPanel.SetActive(chosenDisplay >= 0);
            if (chosenDisplay < 0) return;

            var display = displays[chosenDisplay];
            SetLabel(displayTitle, L($"DISPLAY {chosenDisplay + 1}", $"摆台 {chosenDisplay + 1}"));
            bool available = display.item < 0;
            displayPlace.gameObject.SetActive(available);
            displayPlace.interactable = selected >= 0;
            SetLabel(placeText, L("PLACE", "摆放"));
            SetLabel(displayBackText, L("BACK", "返回"));
            if (display.solved)
                SetLabel(displayHint, L("Matched", "已匹配"));
            else if (displayError)
                SetLabel(displayHint, L("This item does not fit this display.", "这件物品不适合这个摆台。"));
            else if (selected >= 0)
                SetLabel(displayHint, ItemLabel(selected));
            else
                SetLabel(displayHint, L("Choose an item in your inventory.", "请在背包里选一件物品。"));
        }

        private void SetLabel(TMP_Text label, string value)
        {
            if (label == null) return;
            if (languageMenu != null) languageMenu.SetText(label, value);
            else label.text = value;
        }

        private void UpdateKeyboardRotation()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            KeyControlDirection direction = keyboard.leftArrowKey.isPressed ? KeyControlDirection.Left :
                keyboard.rightArrowKey.isPressed ? KeyControlDirection.Right :
                keyboard.upArrowKey.isPressed ? KeyControlDirection.Up :
                keyboard.downArrowKey.isPressed ? KeyControlDirection.Down : KeyControlDirection.None;
            if (direction == KeyControlDirection.None)
            {
                heldDirection = direction;
                return;
            }

            bool firstStep = heldDirection != direction;
            if (!firstStep && Time.unscaledTime < repeatAt) return;
            heldDirection = direction;
            repeatAt = Time.unscaledTime + (firstStep ? 0.32f : 0.11f);
            switch (direction)
            {
                case KeyControlDirection.Left: Rotate(-1, 0); break;
                case KeyControlDirection.Right: Rotate(1, 0); break;
                case KeyControlDirection.Up: Rotate(0, -1); break;
                case KeyControlDirection.Down: Rotate(0, 1); break;
            }
        }
    }
}
