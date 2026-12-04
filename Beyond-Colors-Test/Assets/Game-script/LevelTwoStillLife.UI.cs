using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeyondColors
{
    public sealed partial class LevelTwoStillLife
    {
        [Header("Canvas and E prompt")]
        [SerializeField] private Canvas interactionCanvas;
        [SerializeField] private GameObject promptPanel;
        [SerializeField] private TMP_Text promptText;

        [SerializeField, HideInInspector] private GameObject inspectBar;
        [SerializeField, HideInInspector] private GameObject displayPanel;
        [SerializeField, HideInInspector] private Button rotateLeftButton;
        [SerializeField, HideInInspector] private Button rotateRightButton;

        [Header("Table prompt")]
        [SerializeField] private GameObject tablePrompt;

        [Header("Manual inventory with one reusable row")]
        [SerializeField] private GameObject inventoryPanel;
        [SerializeField] private TMP_Text inventoryTitle;
        [SerializeField] private RectTransform inventoryRows;
        [SerializeField] private Button inventoryItemTemplate;

        private Button[] inventoryButtons;
        private TMP_Text[] inventoryLabels;
        private Image[] inventoryIcons;

        private bool BindCanvas()
        {
            if (interactionCanvas == null || promptPanel == null || promptText == null ||
                tablePrompt == null ||
                inventoryPanel == null || inventoryTitle == null || inventoryRows == null || inventoryItemTemplate == null ||
                inventoryItemTemplate.GetComponentInChildren<TMP_Text>(true) == null)
            {
                if (interactionCanvas != null) interactionCanvas.gameObject.SetActive(false);
                Debug.LogError("Chapter 2 Puzzle: connect the manual Canvas fields, including the inventory template's TMP label.", this);
                return false;
            }

            if (inspectBar != null) inspectBar.SetActive(false);
            if (displayPanel != null) displayPanel.SetActive(false);
            if (rotateLeftButton != null) rotateLeftButton.gameObject.SetActive(false);
            if (rotateRightButton != null) rotateRightButton.gameObject.SetActive(false);
            UpdateTableUi(false);
            inventoryPanel.SetActive(true);

            inventoryItemTemplate.gameObject.SetActive(false);
            inventoryButtons = new Button[clues.Length];
            inventoryLabels = new TMP_Text[clues.Length];
            inventoryIcons = new Image[clues.Length];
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
                inventoryIcons[i] = button.transform.Find("Icon")?.GetComponent<Image>();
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

                Image icon = inventoryIcons[row];
                if (icon != null)
                {
                    icon.sprite = clues[index].inventoryIcon;
                    icon.enabled = icon.sprite != null;
                }
            }

        }

        private void UpdateTableUi(bool available)
        {
            tablePrompt.SetActive(available && worldChoice == -1);
        }

        private void SetLabel(TMP_Text label, string value)
        {
            if (label == null) return;
            if (languageMenu != null) languageMenu.SetText(label, value);
            else label.text = value;
        }
    }
}
