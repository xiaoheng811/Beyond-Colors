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

        [SerializeField, HideInInspector] private GameObject displayPanel;
        [Header("Table rotation")]
        [SerializeField] private GameObject tablePrompt;
        [SerializeField] private Button rotateLeftButton;
        [SerializeField] private Button rotateRightButton;

        [Header("Manual inventory with one reusable row")]
        [SerializeField] private GameObject inventoryPanel;
        [SerializeField] private TMP_Text inventoryTitle;
        [SerializeField] private RectTransform inventoryRows;
        [SerializeField] private Button inventoryItemTemplate;

        private Button[] inventoryButtons;
        private TMP_Text[] inventoryLabels;
        private TMP_Text inspectBackText, inspectConfirmText;

        private bool BindCanvas()
        {
            if (interactionCanvas == null || promptPanel == null || promptText == null ||
                inspectBar == null || inspectHint == null || inspectBack == null || inspectConfirm == null ||
                inventoryPanel == null || inventoryTitle == null || inventoryRows == null || inventoryItemTemplate == null ||
                inventoryItemTemplate.GetComponentInChildren<TMP_Text>(true) == null)
            {
                if (interactionCanvas != null) interactionCanvas.gameObject.SetActive(false);
                Debug.LogError("Chapter 2 Puzzle: connect the manual Canvas fields, including the inventory template's TMP label.", this);
                return false;
            }

            if (!BindTableUi())
            {
                interactionCanvas.gameObject.SetActive(false);
                return false;
            }

            inspectBack.onClick.AddListener(CloseInspection);
            inspectConfirm.onClick.AddListener(ConfirmClue);
            if (displayPanel != null) displayPanel.SetActive(false);
            inspectBackText = inspectBack.GetComponentInChildren<TMP_Text>(true);
            inspectConfirmText = inspectConfirm.GetComponentInChildren<TMP_Text>(true);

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
            inventoryPanel.SetActive(preview < 0);
            SetLabel(inventoryTitle, L("INVENTORY", "背包") + $"  {inventory.Count}/{clues.Length}");
            for (int row = 0; row < inventoryButtons.Length; row++)
            {
                bool occupied = row < inventory.Count;
                inventoryButtons[row].gameObject.SetActive(occupied);
                if (!occupied) continue;
                int index = inventory[row];
                SetLabel(inventoryLabels[row], ItemLabel(index));
                inventoryButtons[row].interactable = nearTable && !exiting;
                inventoryLabels[row].color = Color.white;
            }

            inspectBar.SetActive(preview >= 0);
            SetLabel(inspectHint, L("Use the arrow keys to rotate", "使用键盘方向键旋转"));
            SetLabel(inspectBackText, L("BACK", "返回"));
            SetLabel(inspectConfirmText, L("CONFIRM", "确认拾取"));
        }

        private bool BindTableUi()
        {
            if (tablePrompt == null || rotateLeftButton == null || rotateRightButton == null ||
                rotateLeftButton == rotateRightButton ||
                !rotateLeftButton.transform.IsChildOf(interactionCanvas.transform) ||
                !rotateRightButton.transform.IsChildOf(interactionCanvas.transform))
            {
                Debug.LogError("Chapter 2 Puzzle: assign Table Prompt and both rotation buttons under Chapter 2 Interaction Canvas.", this);
                return false;
            }

            tablePrompt.SetActive(false);
            rotateLeftButton.onClick.AddListener(() => RotateTableItem(-1));
            rotateRightButton.onClick.AddListener(() => RotateTableItem(1));
            rotateLeftButton.interactable = false;
            rotateRightButton.interactable = false;
            return true;
        }

        private void UpdateTableUi(bool available)
        {
            tablePrompt.SetActive(available && worldChoice == -1);
            bool visible = Gameplay && !exiting && preview < 0;
            bool canRotate = available && selectedTableSlot >= 0 && displays[selectedTableSlot].item >= 0;
            rotateLeftButton.gameObject.SetActive(visible);
            rotateRightButton.gameObject.SetActive(visible);
            rotateLeftButton.interactable = canRotate;
            rotateRightButton.interactable = canRotate;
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
