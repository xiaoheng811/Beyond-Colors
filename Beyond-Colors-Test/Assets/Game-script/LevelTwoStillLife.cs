using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed partial class LevelTwoStillLife : MonoBehaviour
    {
        [Serializable]
        private sealed class Clue
        {
            public Transform model;
            public string englishName;
            public string chineseName;
            [Tooltip("Requires opening the locker before this item can be picked up. Correct items are assigned on the displays.")]
            public bool insideLocker;
            [NonSerialized] public Renderer[] outlines;
            [NonSerialized] public Bounds localBounds;
        }

        [Serializable]
        private sealed class Display
        {
            public Transform cylinder;
            public Transform anchor;
            public Transform correctItem;
            public int targetPitchSteps;
            public int targetYawSteps;
            [NonSerialized] public int item = -1;
            [NonSerialized] public int pitch, yaw;
            [NonSerialized] public bool solved;
            [NonSerialized] public Transform itemPivot;
            [NonSerialized] public Renderer[] outlines;
        }

        [Header("Player and chapter UI")]
        [SerializeField] private ClassroomPlayerController player;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private GameObject gameplayHud;
        [SerializeField] private ChapterOneUI chapterUI;
        [SerializeField] private TMP_FontAsset uiFont;

        [Header("Nine clues and three displays")]
        [SerializeField] private Clue[] clues = new Clue[9];
        [SerializeField] private Transform tableApproach;
        [SerializeField] private Display[] displays =
        {
            new Display { targetYawSteps = 2 },
            new Display { targetYawSteps = 3 },
            new Display { targetPitchSteps = 1, targetYawSteps = 2 }
        };
        [SerializeField, Min(0.1f)] private float pickupDistance = 2f;
        [SerializeField, Min(0.1f)] private float tableDistance = 2.5f;

        [Header("Locker and exit")]
        [SerializeField] private Transform lockerDoor;
        [SerializeField] private Transform lockerHinge;
        [SerializeField] private Vector3 lockerOpenEulerOffset = new Vector3(0f, 95f, 0f);
        [SerializeField] private LevelExitSlidingDoor exitDoor;
        [SerializeField] private Shader outlineShader;
        [SerializeField, Min(0.001f)] private float outlineThickness = 0.012f;

        private const int StepDegrees = 20;
        private const int StepsPerTurn = 18;
        private readonly List<int> inventory = new List<int>(9);
        private readonly RaycastHit[] visibilityHits = new RaycastHit[32];
        private Renderer[] lockerOutline;
        private Material nearbyOutline, solvedOutline;
        private Bounds lockerBounds;
        private MainMenu languageMenu;
        private int worldChoice = -1, selected = -1, preview = -1, adjusting = -1;
        private int previewPitch, previewYaw, solvedCount;
        private bool lockerOpen, lockerOpening, nearTable, wasNearTable, turnBlocked, exiting;
        private bool chinese, languageSet;
        private float messageUntil;
        private string messageEN, messageZH;

        private bool Modal => preview >= 0 || adjusting >= 0;
        private bool Gameplay => gameplayHud == null || gameplayHud.activeInHierarchy;

        private void Start()
        {
            if (!SetupIsValid())
            {
                Debug.LogError("Level Two Still Life needs the player, camera, HUD, 9 mesh clues, 3 displays with different correct items, locker door/hinge, exit door and outline shader.", this);
                enabled = false;
                return;
            }

            languageMenu = FindFirstObjectByType<MainMenu>();
            nearbyOutline = CreateOutlineMaterial(new Color(1.5f, 0.95f, 0.25f, 1f));
            solvedOutline = CreateOutlineMaterial(new Color(0.35f, 2.1f, 1.1f, 1f));
            foreach (var clue in clues)
            {
                clue.localBounds = FindLocalBounds(clue.model);
                clue.outlines = CreateOutlineMeshes(clue.model);
            }
            foreach (var display in displays)
                display.outlines = CreateOutlineMeshes(display.cylinder);
            lockerBounds = FindLocalBounds(lockerDoor);
            lockerOutline = CreateOutlineMeshes(lockerDoor);
            BuildUI();
            if (chapterUI != null)
                chapterUI.SetClueCount(0);
        }

        private bool SetupIsValid()
        {
            if (player == null || playerCamera == null || gameplayHud == null || tableApproach == null ||
                lockerDoor == null || lockerHinge == null || exitDoor == null || outlineShader == null ||
                clues.Length != 9 || displays.Length != 3)
                return false;

            var models = new HashSet<Transform>();
            foreach (var clue in clues)
            {
                if (clue == null || clue.model == null || !models.Add(clue.model) ||
                    !Array.Exists(clue.model.GetComponentsInChildren<MeshFilter>(true), mesh => mesh.sharedMesh != null && mesh.TryGetComponent<MeshRenderer>(out _)))
                    return false;
            }
            var assigned = new HashSet<Transform>();
            var cylinders = new HashSet<Transform>();
            foreach (var display in displays)
                if (display == null || display.cylinder == null || display.anchor == null || display.correctItem == null ||
                    !models.Contains(display.correctItem) || !assigned.Add(display.correctItem) || !cylinders.Add(display.cylinder))
                    return false;
            return lockerDoor == lockerHinge || lockerDoor.IsChildOf(lockerHinge);
        }

        private void Update()
        {
            if (uiRoot == null) return;
            if (!Gameplay || exiting)
            {
                if (Modal) CloseModal();
                uiRoot.SetActive(false);
                ClearNearbyOutlines();
                return;
            }
            uiRoot.SetActive(true);
            bool newLanguage = languageMenu != null && languageMenu.IsChinese;
            if (!languageSet || newLanguage != chinese)
            {
                chinese = newLanguage;
                languageSet = true;
                RefreshLabels();
            }

            nearTable = Vector3.Distance(player.transform.position, tableApproach.position) <= tableDistance;
            if (nearTable != wasNearTable)
            {
                wasNearTable = nearTable;
                if (!nearTable) selected = -1;
                RefreshLabels();
            }

            if (Modal)
            {
                ClearNearbyOutlines();
                SetPrompt(string.Empty);
                UpdateRotationHold();
                return;
            }

            UpdateNearbyChoice();
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (worldChoice == -2) StartCoroutine(OpenLocker());
                else if (worldChoice >= 0) OpenClue(worldChoice);
            }
            if (!Modal && nearTable && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                TryClickCylinder(Mouse.current.position.ReadValue());
        }

        private void UpdateNearbyChoice()
        {
            worldChoice = -1;
            float best = float.PositiveInfinity;
            for (int index = 0; index < clues.Length; index++)
            {
                var clue = clues[index];
                if (IsOnDisplay(index)) continue;
                float score = 0f;
                bool near = clue.model.gameObject.activeInHierarchy && (!clue.insideLocker || lockerOpen) &&
                    TryNearby(clue.model, clue.localBounds.center, out score);
                SetOutline(clue.outlines, near, nearbyOutline);
                if (near && score < best)
                {
                    best = score;
                    worldChoice = index;
                }
            }
            float lockerScore = 0f;
            bool nearLocker = !lockerOpen && !lockerOpening && TryNearby(lockerDoor, lockerBounds.center, out lockerScore);
            SetOutline(lockerOutline, nearLocker, nearbyOutline);
            if (nearLocker && lockerScore < best)
                worldChoice = -2;

            if (Time.unscaledTime < messageUntil) SetPrompt(L(messageEN, messageZH));
            else if (worldChoice == -2) SetPrompt(L("[E] Open locker", "[E] 打开柜门"));
            else if (worldChoice >= 0) SetPrompt(L("[E] Inspect and pick up", "[E] 查看并拾取") + "  ·  " + ItemLabel(worldChoice));
            else if (nearTable) SetPrompt(L("Select an item, then a display.", "先选背包物品，再选摆台。"));
            else SetPrompt(string.Empty);
        }

        private bool TryNearby(Transform target, Vector3 localCenter, out float score)
        {
            Vector3 point = target.TransformPoint(localCenter);
            Vector3 delta = point - playerCamera.transform.position;
            float distance = delta.magnitude;
            score = distance;
            if (distance > pickupDistance) return false;
            if (distance < 0.001f) return true;

            Vector3 direction = delta / distance;
            int count = Physics.RaycastNonAlloc(playerCamera.transform.position, direction, visibilityHits,
                Mathf.Max(0f, distance - 0.015f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                Transform hit = visibilityHits[index].collider.transform;
                if (!hit.IsChildOf(target) && !hit.IsChildOf(player.transform)) return false;
            }
            score += 0.75f * (1f - Vector3.Dot(playerCamera.transform.forward, direction));
            return true;
        }

        private void TryClickCylinder(Vector2 screenPoint)
        {
            if (!Physics.Raycast(playerCamera.ScreenPointToRay(screenPoint), out var hit, tableDistance + 2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            for (int slot = 0; slot < displays.Length; slot++)
            {
                var display = displays[slot];
                if (hit.transform.IsChildOf(display.cylinder) ||
                    (display.item >= 0 && hit.transform.IsChildOf(clues[display.item].model)))
                {
                    SelectDisplay(slot);
                    return;
                }
            }
        }

        private IEnumerator OpenLocker()
        {
            lockerOpening = true;
            ClearNearbyOutlines();
            Quaternion start = lockerHinge.localRotation;
            Quaternion end = start * Quaternion.Euler(lockerOpenEulerOffset);
            const float duration = 0.65f;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                lockerHinge.localRotation = Quaternion.Slerp(start, end, Mathf.SmoothStep(0f, 1f, elapsed / duration));
                yield return null;
            }
            lockerHinge.localRotation = end;
            lockerOpen = true;
            lockerOpening = false;
        }

        private void OpenClue(int index)
        {
            CreatePreview(clues[index].model);
            clues[index].model.gameObject.SetActive(false);
            preview = index;
            previewPitch = previewYaw = 0;
            BeginModal();
        }

        private void ConfirmClue()
        {
            if (preview < 0) return;
            int item = preview;
            inventory.Add(item);
            preview = -1;
            CloseModal();
        }

        private void SelectItem(int index)
        {
            if (!Gameplay || Modal || exiting || !inventory.Contains(index)) return;
            selected = selected == index ? -1 : index;
            if (!nearTable && selected >= 0) ShowMessage("Walk up to the display table.", "请走到静物摆台旁。");
            RefreshLabels();
        }

        private void SelectDisplay(int index)
        {
            if (!Gameplay || !nearTable || Modal || exiting) return;
            var display = displays[index];
            if (display.item >= 0)
            {
                if (display.solved) return;
                adjusting = index;
                BeginModal();
                return;
            }
            if (selected < 0)
            {
                ShowMessage("Choose an item in your inventory.", "请先选择一件背包物品。");
                return;
            }
            var model = clues[selected].model;
            if (model != display.correctItem)
            {
                ShowMessage("This item does not fit this display.", "这件物品不适合这个摆台。");
                return;
            }

            display.item = selected;
            inventory.Remove(selected);
            selected = -1;
            display.itemPivot = new GameObject("Placed Item Pivot").transform;
            display.itemPivot.SetParent(display.anchor, false);
            model.SetParent(display.itemPivot, true);
            model.localRotation = Quaternion.identity;
            Bounds bounds = clues[display.item].localBounds;
            Vector3 baseCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            model.localPosition = -Vector3.Scale(baseCenter, model.localScale);
            model.gameObject.SetActive(true);
            adjusting = index;
            BeginModal();
            CheckDisplay(index);
        }

        private void Rotate(int horizontal, int vertical)
        {
            if (preview >= 0)
            {
                previewPitch = Wrap(previewPitch + vertical);
                previewYaw = Wrap(previewYaw + horizontal);
                previewPivot.localRotation = Rotation(previewPitch, previewYaw);
            }
            else if (adjusting >= 0)
            {
                var display = displays[adjusting];
                display.pitch = Wrap(display.pitch + vertical);
                display.yaw = Wrap(display.yaw + horizontal);
                display.itemPivot.localRotation = Rotation(display.pitch, display.yaw);
                CheckDisplay(adjusting);
            }
        }

        private static int Wrap(int steps) => (steps % StepsPerTurn + StepsPerTurn) % StepsPerTurn;
        private static Quaternion Rotation(int pitch, int yaw) => Quaternion.Euler(Wrap(pitch) * StepDegrees, Wrap(yaw) * StepDegrees, 0f);

        private void CheckDisplay(int index)
        {
            var display = displays[index];
            Quaternion target = Rotation(display.targetPitchSteps, display.targetYawSteps);
            if (display.solved || Quaternion.Angle(Rotation(display.pitch, display.yaw), target) > 0.5f) return;

            display.solved = true;
            solvedCount++;
            SetOutline(display.outlines, true, solvedOutline);
            SetOutline(clues[display.item].outlines, true, solvedOutline);
            if (chapterUI != null) chapterUI.SetClueCount(solvedCount);
            CloseModal();
            if (solvedCount == displays.Length) StartCoroutine(CompleteChapter());
            else ShowMessage("Matched", "匹配成功");
        }

        private IEnumerator CompleteChapter()
        {
            exiting = true;
            player.enabled = false;
            yield return new WaitForSecondsRealtime(0.8f);
            exitDoor.OpenAndLoadNextScene();
        }

        private void BeginModal()
        {
            turnBlocked = player.enabled;
            player.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            RefreshLabels();
        }

        private void CloseModal()
        {
            if (preview >= 0) clues[preview].model.gameObject.SetActive(true);
            preview = -1;
            adjusting = -1;
            StopRotationHold();
            DestroyPreview();
            if (turnBlocked && Gameplay && !exiting) player.enabled = true;
            turnBlocked = false;
            RefreshLabels();
        }

        private void ShowMessage(string english, string chineseText)
        {
            messageEN = english;
            messageZH = chineseText;
            messageUntil = Time.unscaledTime + 2.1f;
        }

        private bool IsOnDisplay(int item) => Array.Exists(displays, display => display.item == item);
        private string L(string english, string chineseText) => chinese ? chineseText : english;
        private string ItemLabel(int index)
        {
            var clue = clues[index];
            string label = L(clue.englishName, clue.chineseName);
            return string.IsNullOrWhiteSpace(label) ? L($"Item {index + 1}", $"物品 {index + 1}") : label;
        }

        private void ClearNearbyOutlines()
        {
            for (int i = 0; i < clues.Length; i++)
                if (!IsOnDisplay(i)) SetOutline(clues[i].outlines, false, nearbyOutline);
            SetOutline(lockerOutline, false, nearbyOutline);
        }

        private Material CreateOutlineMaterial(Color color)
        {
            var material = new Material(outlineShader);
            material.SetColor("_Color", color);
            material.SetFloat("_Thickness", outlineThickness);
            return material;
        }

        private Renderer[] CreateOutlineMeshes(Transform model)
        {
            var outlineMeshes = new List<Renderer>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out _)) continue;
                var child = new GameObject("Interaction Outline", typeof(MeshFilter), typeof(MeshRenderer));
                child.layer = filter.gameObject.layer;
                child.transform.SetParent(filter.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                outlineMeshes.Add(renderer);
            }
            return outlineMeshes.ToArray();
        }

        private static void SetOutline(Renderer[] renderers, bool visible, Material material)
        {
            foreach (var renderer in renderers)
            {
                if (visible && renderer.sharedMaterial != material)
                {
                    int count = renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
                    var materials = new Material[count];
                    for (int index = 0; index < count; index++) materials[index] = material;
                    renderer.sharedMaterials = materials;
                }
                renderer.enabled = visible;
            }
        }

        private static Bounds FindLocalBounds(Transform model)
        {
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool seeded = false;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out _)) continue;
                Bounds meshBounds = filter.sharedMesh.bounds;
                Matrix4x4 toLocal = model.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = meshBounds.center + Vector3.Scale(meshBounds.extents, new Vector3(
                        (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                    point = toLocal.MultiplyPoint3x4(point);
                    if (seeded) bounds.Encapsulate(point);
                    else { bounds = new Bounds(point, Vector3.zero); seeded = true; }
                }
            }
            return bounds;
        }

        private void OnDestroy()
        {
            DestroyPreview();
            if (previewTexture != null)
            {
                previewTexture.Release();
                Destroy(previewTexture);
            }
            if (uiRoot != null) Destroy(uiRoot);
            if (nearbyOutline != null) Destroy(nearbyOutline);
            if (solvedOutline != null) Destroy(solvedOutline);
        }
    }
}
