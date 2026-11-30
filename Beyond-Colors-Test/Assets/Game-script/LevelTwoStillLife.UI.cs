using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BeyondColors
{
    public sealed partial class LevelTwoStillLife
    {
        private struct LabelButton
        {
            public UnityEngine.UI.Button button;
            public TMP_Text text;
        }

        private static readonly Color PanelColor = new Color32(15, 17, 21, 242);
        private static readonly Color ButtonColor = new Color32(45, 49, 55, 255);
        private static readonly Color GoldColor = new Color32(230, 197, 118, 255);
        private static readonly Color GreenColor = new Color32(130, 229, 166, 255);
        private GameObject uiRoot, previewRig;
        private RectTransform sidebar, tableStrip, modalRoot, previewCard, rotationControls;
        private TMP_Text inventoryHeading, promptText, modalTitle, modalHelp;
        private LabelButton confirm, close, done;
        private LabelButton[] itemButtons, displayButtons;
        private RawImage previewImage;
        private RenderTexture previewTexture;
        private Transform previewPivot;
        private Vector2Int heldRotation;
        private float nextHoldStep;

        private void BuildUI()
        {
            uiRoot = new GameObject("Chapter 2 Still Life UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(uiRoot, gameObject.scene);
            var canvas = uiRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 45;
            var scaler = uiRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var root = (RectTransform)uiRoot.transform;
            sidebar = Panel("Inventory", root, new Vector2(0.977f, 0.51f), new Vector2(286, 580), PanelColor);
            sidebar.pivot = new Vector2(1f, 0.5f);
            inventoryHeading = Text("Inventory Heading", sidebar, new Vector2(0.5f, 0.93f), new Vector2(250, 50), 27);
            itemButtons = new LabelButton[clues.Length];
            for (int row = 0; row < itemButtons.Length; row++)
            {
                int itemRow = row;
                itemButtons[row] = MakeButton("Inventory Item " + (row + 1), sidebar, new Vector2(0.5f, 0.82f - row * 0.083f),
                    new Vector2(244, 41), () => { if (itemRow < inventory.Count) SelectItem(inventory[itemRow]); });
            }

            RectTransform promptPanel = Panel("Interaction Prompt Background", root, new Vector2(0.5f, 0.29f), new Vector2(735, 52), PanelColor);
            promptText = Text("Interaction Prompt", promptPanel, new Vector2(0.5f, 0.5f), new Vector2(720, 52), 26);

            tableStrip = Panel("Display Choices", root, new Vector2(0.5f, 0.16f), new Vector2(650, 83), PanelColor, true);
            displayButtons = new LabelButton[displays.Length];
            for (int index = 0; index < displayButtons.Length; index++)
            {
                int slot = index;
                displayButtons[index] = MakeButton("Display " + (index + 1), tableStrip, new Vector2((index + 0.5f) / 3f, 0.5f),
                    new Vector2(198, 55), () => SelectDisplay(slot));
            }

            modalRoot = Panel("Rotation Modal", root, new Vector2(0.5f, 0.5f), Vector2.zero, new Color(0f, 0f, 0f, 0.04f), true);
            Stretch(modalRoot);
            previewCard = Panel("Object Inspection", modalRoot, new Vector2(0.5f, 0.52f), new Vector2(650, 620), PanelColor, true);
            modalTitle = Text("Object Name", previewCard, new Vector2(0.5f, 0.925f), new Vector2(510, 58), 33);
            close = MakeButton("Cancel", previewCard, new Vector2(0.933f, 0.93f), new Vector2(50, 46), CloseModal);
            confirm = MakeButton("Confirm", previewCard, new Vector2(0.5f, 0.083f), new Vector2(240, 53), ConfirmClue);
            var imageRect = MakeRect("Object Preview", previewCard, new Vector2(0.5f, 0.525f), new Vector2(524, 385));
            previewImage = imageRect.gameObject.AddComponent<RawImage>();
            previewImage.raycastTarget = false;

            rotationControls = Panel("Rotation Controls", modalRoot, new Vector2(0.5f, 0.135f), new Vector2(492, 139), PanelColor, true);
            modalHelp = Text("Rotation Hint", rotationControls, new Vector2(0.5f, 0.79f), new Vector2(462, 37), 22);
            AddArrow("←", rotationControls, 0.115f, -1, 0);
            AddArrow("↑", rotationControls, 0.265f, 0, -1);
            AddArrow("↓", rotationControls, 0.415f, 0, 1);
            AddArrow("→", rotationControls, 0.565f, 1, 0);
            done = MakeButton("Close Rotation", rotationControls, new Vector2(0.81f, 0.34f), new Vector2(148, 54), CloseModal);
            uiRoot.SetActive(false);
            RefreshLabels();
        }

        private void AddArrow(string arrow, RectTransform parent, float x, int horizontal, int vertical)
        {
            LabelButton control = MakeButton(arrow, parent, new Vector2(x, 0.34f), new Vector2(61, 54), null);
            SetLabel(control.text, arrow);
            var trigger = control.button.gameObject.AddComponent<EventTrigger>();
            AddPointerEvent(trigger, EventTriggerType.PointerDown, data =>
            {
                if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left)
                {
                    heldRotation = new Vector2Int(horizontal, vertical);
                    nextHoldStep = Time.unscaledTime + 0.32f;
                    Rotate(horizontal, vertical);
                }
            });
            AddPointerEvent(trigger, EventTriggerType.PointerUp, _ => StopRotationHold());
            AddPointerEvent(trigger, EventTriggerType.PointerExit, _ => StopRotationHold());
        }

        private static void AddPointerEvent(EventTrigger trigger, EventTriggerType kind, UnityAction<BaseEventData> callback)
        {
            var entry = new EventTrigger.Entry { eventID = kind };
            entry.callback.AddListener(callback);
            trigger.triggers.Add(entry);
        }

        private void UpdateRotationHold()
        {
            if (heldRotation == Vector2Int.zero) return;
            if (Mouse.current == null || !Mouse.current.leftButton.isPressed)
            {
                StopRotationHold();
                return;
            }
            if (Time.unscaledTime < nextHoldStep) return;
            nextHoldStep = Time.unscaledTime + 0.11f;
            Rotate(heldRotation.x, heldRotation.y);
        }

        private void StopRotationHold() => heldRotation = Vector2Int.zero;

        private void SetPrompt(string value)
        {
            if (promptText.text != value) SetLabel(promptText, value);
            promptText.transform.parent.gameObject.SetActive(value.Length != 0);
        }

        private void RefreshLabels()
        {
            if (uiRoot == null) return;
            sidebar.gameObject.SetActive(!Modal);
            SetLabel(inventoryHeading, L("INVENTORY", "背包") + $"  {inventory.Count}/{clues.Length}");
            for (int row = 0; row < itemButtons.Length; row++)
            {
                var control = itemButtons[row];
                bool occupied = row < inventory.Count;
                control.button.gameObject.SetActive(occupied);
                if (!occupied) continue;
                int index = inventory[row];
                SetLabel(control.text, ItemLabel(index));
                control.text.color = selected == index ? GoldColor : Color.white;
            }
            tableStrip.gameObject.SetActive(nearTable && !Modal);
            for (int index = 0; index < displayButtons.Length; index++)
            {
                var display = displays[index];
                var control = displayButtons[index];
                string label = L($"DISPLAY {index + 1}", $"摆台 {index + 1}");
                if (display.solved) label += L("  ·  MATCHED", " · 已匹配");
                else if (display.item >= 0) label += L("  ·  ROTATE", " · 旋转");
                SetLabel(control.text, label);
                control.text.color = display.solved ? GreenColor : Color.white;
                control.button.interactable = !display.solved;
            }

            modalRoot.gameObject.SetActive(Modal);
            bool inspecting = preview >= 0;
            previewCard.gameObject.SetActive(inspecting);
            rotationControls.anchorMin = rotationControls.anchorMax = new Vector2(0.5f, inspecting ? 0.155f : 0.16f);
            done.button.gameObject.SetActive(true);
            SetLabel(done.text, inspecting ? L("BACK", "返回") : L("DONE", "完成"));
            SetLabel(close.text, "×");
            SetLabel(confirm.text, L("CONFIRM", "确认收起"));
            if (inspecting) SetLabel(modalTitle, ItemLabel(preview));
            SetLabel(modalHelp, inspecting ? L("Click or hold an arrow to rotate", "点击或按住箭头旋转") :
                L("Rotate the item on the display", "旋转摆台上的物品"));
        }

        private void SetLabel(TMP_Text label, string value)
        {
            if (languageMenu != null) languageMenu.SetText(label, value);
            else label.text = value;
        }

        private static RectTransform MakeRect(string name, Transform parent, Vector2 anchor, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 size, Color color, bool blocksClicks = false)
        {
            var rect = MakeRect(name, parent, anchor, size);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = blocksClicks;
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private TMP_Text Text(string name, Transform parent, Vector2 anchor, Vector2 size, float fontSize)
        {
            var label = MakeRect(name, parent, anchor, size).gameObject.AddComponent<TextMeshProUGUI>();
            if (uiFont != null) label.font = uiFont;
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize * 0.7f;
            label.fontSizeMax = fontSize;
            return label;
        }

        private LabelButton MakeButton(string name, Transform parent, Vector2 anchor, Vector2 size, UnityAction action)
        {
            var rect = Panel(name, parent, anchor, size, ButtonColor, true);
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = rect.GetComponent<UnityEngine.UI.Image>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (action != null) button.onClick.AddListener(action);
            var text = Text("Label", rect, new Vector2(0.5f, 0.5f), size - new Vector2(10f, 4f), 25f);
            return new LabelButton { button = button, text = text };
        }

        private void CreatePreview(Transform model)
        {
            DestroyPreview();
            if (previewTexture == null)
                previewTexture = new RenderTexture(768, 564, 24) { name = "Still Life Inspection" };
            previewImage.texture = previewTexture;

            previewRig = new GameObject("Still Life Preview Rig");
            SceneManager.MoveGameObjectToScene(previewRig, gameObject.scene);
            // Keep the portrait rig outside the classroom and its gameplay camera's far plane.
            previewRig.transform.position = playerCamera.transform.position + Vector3.down * (playerCamera.farClipPlane + 200f);
            previewPivot = new GameObject("Preview Pivot").transform;
            previewPivot.SetParent(previewRig.transform, false);

            var filters = new List<MeshFilter>();
            var bounds = new Bounds();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || filter.name == "Interaction Outline" ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                if (filters.Count == 0) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                filters.Add(filter);
            }

            float scale = 1.65f / Mathf.Max(0.001f, bounds.size.magnitude);
            foreach (var filter in filters)
            {
                var mesh = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer));
                mesh.transform.SetParent(previewPivot, false);
                mesh.transform.localPosition = (filter.transform.position - bounds.center) * scale;
                mesh.transform.localRotation = filter.transform.rotation;
                mesh.transform.localScale = filter.transform.lossyScale * scale;
                mesh.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = mesh.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            var camera = new GameObject("Preview Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(previewRig.transform, false);
            camera.transform.localPosition = new Vector3(0f, 0f, -4f);
            camera.orthographic = true;
            camera.orthographicSize = 1.04f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 10f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(22, 24, 28, 255);
            camera.cullingMask = 1;
            camera.targetTexture = previewTexture;
            camera.useOcclusionCulling = false;

            AddPreviewLight(new Vector3(-1.8f, 2.1f, -2.6f), new Color(1f, 0.94f, 0.83f), 9f);
            AddPreviewLight(new Vector3(1.7f, 0.3f, -1.5f), new Color(0.72f, 0.84f, 1f), 4f);
        }

        private void AddPreviewLight(Vector3 position, Color color, float intensity)
        {
            var light = new GameObject("Preview Light", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(previewRig.transform, false);
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.range = 9f;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        private void DestroyPreview()
        {
            if (previewRig == null) return;
            previewRig.SetActive(false);
            Destroy(previewRig);
            previewRig = null;
            previewPivot = null;
        }
    }
}
