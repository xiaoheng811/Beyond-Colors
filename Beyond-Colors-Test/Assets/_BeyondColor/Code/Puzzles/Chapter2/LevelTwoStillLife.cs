using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed partial class LevelTwoStillLife : MonoBehaviour
    {
        private enum ClueKind { Cup, Bottle, Pear }

        [Serializable]
        private sealed class Clue
        {
            public Transform model;
            public string englishName;
            public string chineseName;
            public Sprite inventoryIcon;
            public ClueKind kind;
            [Tooltip("Requires opening the locker before this item can be picked up.")]
            public bool insideLocker;
            [Tooltip("Optional Box Collider on the object's support, such as an easel. It still blocks the player but does not hide this clue.")]
            public Collider supportCollider;
            [NonSerialized] public OutlineMesh[] outlines;
            [NonSerialized] public Bounds localBounds;
            [NonSerialized] public ItemPose originalPose;
        }

        [Serializable]
        private sealed class Display
        {
            public Transform anchor;
            [Tooltip("Optional decorative tabletop model used to set this position. Overrides Anchor when Stay Table is assigned.")]
            public Transform placementReference;
            public Transform correctItem;
            public ClueKind kind;
            [Tooltip("Signed number of 10-degree turns from the placed pose that count as correct. Left is negative.")]
            public int targetYawSteps;
            [Tooltip("Set the placed model's starting angle independently of Target Yaw Steps.")]
            public bool useFixedStartingYaw;
            [Tooltip("Starting angle in degrees relative to Placement Reference, or Anchor if no reference is assigned.")]
            public float startingYawOffsetDegrees;
            public Vector3 modelTilt;
            [Min(0.01f)] public float modelScale = 1f;
            public Canvas rotationCanvas;
            [NonSerialized] public int item = -1;
            [NonSerialized] public int yaw;
            [NonSerialized] public Transform itemPivot;
            [NonSerialized] public Bounds placedBounds;
            [NonSerialized] public Collider[] disabledColliders;
            [NonSerialized] public Rigidbody[] kinematicBodies;
        }

        private struct OutlineMesh
        {
            public MeshRenderer mask;
            public MeshRenderer edge;
        }

        private struct ItemPose
        {
            public Transform parent;
            public int sibling;
            public Vector3 position, scale;
            public Quaternion rotation;
        }

        [Header("Player and chapter UI")]
        [SerializeField] private ClassroomPlayerController player;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private GameObject gameplayHud;
        [SerializeField] private ChapterOneUI chapterUI;

        [Header("Nine clues and three table positions")]
        [SerializeField] private Clue[] clues = new Clue[9];
        [SerializeField] private Transform tableApproach;
        [SerializeField] private BoxCollider stayTable;
        [SerializeField] private Display[] displays =
        {
            new Display { kind = ClueKind.Cup, targetYawSteps = 4 },
            new Display { kind = ClueKind.Bottle, targetYawSteps = 6 },
            new Display { kind = ClueKind.Pear, targetYawSteps = 4 }
        };
        [SerializeField, Min(0.1f)] private float pickupDistance = 0.95f;
        [SerializeField, Min(0.1f)] private float tableDistance = 2.5f;
        [SerializeField] private AudioSource placementAudioSource;
        [SerializeField] private AudioClip placementSound;
        [SerializeField] private AudioClip clueSuccessSound;

        [Header("Table rotation hint")]
        [SerializeField] private GameObject tableRotationHint;

        [Header("Locker and exit")]
        [SerializeField] private Transform lockerDoor;
        [SerializeField] private Transform lockerHinge;
        [SerializeField] private Collider lockerBodyCollider;
        [SerializeField, Min(0.1f)] private float lockerDistance = 1.2f;
        [SerializeField, Min(0.1f)] private float lockerItemDistance = 1.6f;
        [SerializeField] private Vector3 lockerOpenEulerOffset = new Vector3(0f, 95f, 0f);
        [SerializeField] private LevelExitSlidingDoor exitDoor;
        [SerializeField] private Shader outlineShader;
        [SerializeField, Min(0.001f)] private float outlineThickness = 0.012f;

        [Header("Chapter completion")]
        [SerializeField] private Collider exitLock;
        [SerializeField, Min(0.1f)] private float exitInteractionDistance = 1.7f;
        [SerializeField] private string mainMenuScene = "Assets/UI Beyond Color.unity";
        [SerializeField] private GameObject walkToExitPrompt;
        [SerializeField] private GameObject clickExitLockPrompt;

        private const int TableStepDegrees = 10;
        private const int TableStepsPerTurn = 360 / TableStepDegrees;
        private static readonly Vector3[] BoundsSamples =
        {
            Vector3.zero, Vector3.left, Vector3.right, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };
        private readonly List<int> inventory = new List<int>(9);
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private readonly RaycastHit[] visibilityHits = new RaycastHit[32];
        private OutlineMesh[] lockerOutline;
        private Material nearbyOutline, solvedOutline, outlineMask;
        private Bounds lockerBounds;
        private Vector3 tableCenter;
        private MainMenu languageMenu;
        private int worldChoice = -1;
        private int selectedTableSlot = -1;
        private int previousMatchedCount;
        private bool lockerOpen, lockerOpening, nearTable, tableSolved, exiting, ready;
        private bool chinese, languageSet;
        private bool Gameplay => gameplayHud == null || gameplayHud.activeInHierarchy;

        private void Start()
        {
            if (!SetupIsValid())
            {
                Debug.LogError("Level Two Still Life needs the player, camera, HUD, 9 mesh clues, 3 configured table positions with different correct items, locker door/hinge, exit door and outline shader.", this);
                enabled = false;
                return;
            }

            if (!BindCanvas())
            {
                enabled = false;
                return;
            }

            ConfigureTablePositions();
            languageMenu = FindFirstObjectByType<MainMenu>();
            if (lockerBodyCollider == null && lockerDoor.parent != null)
            {
                Transform lockerBody = lockerDoor.parent.Find("locker01_open");
                if (lockerBody != null && lockerBody != lockerDoor)
                    lockerBodyCollider = lockerBody.GetComponent<BoxCollider>();
            }
            nearbyOutline = CreateOutlineMaterial(new Color(1.5f, 0.95f, 0.25f, 1f));
            solvedOutline = CreateOutlineMaterial(new Color(0.35f, 2.1f, 1.1f, 1f));
            outlineMask = CreateOutlineMaterial(Color.clear, true);
            foreach (var clue in clues)
            {
                clue.localBounds = FindLocalBounds(clue.model);
                clue.originalPose = CapturePose(clue.model);
                clue.outlines = CreateOutlineMeshes(clue.model);
            }
            lockerBounds = FindLocalBounds(lockerDoor);
            lockerOutline = CreateOutlineMeshes(lockerDoor);
            UpdateTableControls(false);
            UpdateExitPrompts(false);
            ready = true;
            if (chapterUI != null)
                chapterUI.SetClueCount(0);
        }

        private bool SetupIsValid()
        {
            if (player == null || playerCamera == null || gameplayHud == null || (stayTable == null && tableApproach == null) ||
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
            var kinds = new HashSet<ClueKind>();
            var anchors = new HashSet<Transform>();
            foreach (var display in displays)
            {
                if (display == null ||
                    (display.placementReference == null
                        ? display.anchor == null || !anchors.Add(display.anchor)
                        : stayTable == null || models.Contains(display.placementReference) ||
                          !Array.Exists(display.placementReference.GetComponentsInChildren<MeshFilter>(true), mesh => mesh.sharedMesh != null)) ||
                    !kinds.Add(display.kind) || Array.FindAll(clues, clue => clue.kind == display.kind).Length != 3 ||
                    !Array.Exists(clues, clue => clue.kind == display.kind && clue.model == display.correctItem))
                    return false;
            }
            return lockerDoor == lockerHinge || lockerDoor.IsChildOf(lockerHinge);
        }

        private void ConfigureTablePositions()
        {
            tableCenter = stayTable != null
                ? stayTable.transform.TransformPoint(stayTable.center + Vector3.up * (stayTable.size.y * 0.5f))
                : tableApproach.position;

            foreach (var display in displays)
            {
                Transform reference = display.placementReference;
                if (reference == null) continue;

                Vector3 position = FindMeshBounds(reference, Matrix4x4.identity).center;
                position.y = tableCenter.y;
                float yaw = reference.eulerAngles.y;
                Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
                display.modelTilt = (Quaternion.Inverse(heading) * reference.rotation).eulerAngles;
                display.modelScale = Mathf.Abs(reference.lossyScale.x) /
                    Mathf.Max(0.001f, Mathf.Abs(display.correctItem.lossyScale.x));

                display.anchor = new GameObject(display.kind + " Table Position").transform;
                SceneManager.MoveGameObjectToScene(display.anchor.gameObject, gameObject.scene);
                float anchorYaw = display.useFixedStartingYaw ? yaw : yaw - display.targetYawSteps * TableStepDegrees;
                display.anchor.SetPositionAndRotation(position, Quaternion.Euler(0f, anchorYaw, 0f));
                reference.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (!ready) return;
            if (!Gameplay || exiting)
            {
                interactionCanvas.gameObject.SetActive(false);
                UpdateExitPrompts(false);
                ClearNearbyOutlines();
                return;
            }

            interactionCanvas.gameObject.SetActive(true);
            bool newLanguage = languageMenu != null && languageMenu.IsChinese;
            if (!languageSet || newLanguage != chinese)
            {
                chinese = newLanguage;
                languageSet = true;
                RefreshLabels();
            }

            if (tableSolved)
            {
                UpdateExitPrompts(true);
                return;
            }

            Vector3 toTable = tableCenter - player.transform.position;
            toTable.y = 0f;
            bool inRange = toTable.sqrMagnitude <= tableDistance * tableDistance;
            if (nearTable != inRange)
            {
                nearTable = inRange;
                RefreshLabels();
            }

            UpdateNearbyChoice();
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (worldChoice == -2) StartCoroutine(OpenLocker());
                else if (worldChoice >= 0) CollectClue(worldChoice);
            }
        }

        private void LateUpdate()
        {
            if (!ready) return;

            bool available = Gameplay && !tableSolved && !exiting && nearTable;
            if (!available && !exiting)
                SelectTableSlot(-1);

            if ((available || (Gameplay && tableSolved && !exiting && IsNearExitLock())) &&
                Cursor.lockState != CursorLockMode.Locked &&
                Mouse.current is Mouse mouse && mouse.leftButton.wasPressedThisFrame)
            {
                Vector2 pointer = mouse.position.ReadValue();
                if (!IsClickOnInteractiveUi(pointer))
                {
                    Ray ray = playerCamera.ScreenPointToRay(pointer);
                    if (tableSolved)
                        TryOpenExit(ray);
                    else
                        SelectTableSlot(FindClickedTableSlot(ray));
                }
            }

            UpdateTableControls(available);
        }

        private bool IsClickOnInteractiveUi(Vector2 pointer)
        {
            EventSystem events = EventSystem.current;
            if (events == null) return false;

            events.RaycastAll(new PointerEventData(events) { position = pointer }, uiHits);
            foreach (RaycastResult hit in uiHits)
            {
                if (hit.module is GraphicRaycaster &&
                    (ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject) != null ||
                     ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject) != null))
                    return true;
            }

            return false;
        }

        private void SelectTableSlot(int slot)
        {
            if (selectedTableSlot == slot) return;
            if (selectedTableSlot >= 0 && displays[selectedTableSlot].item >= 0)
                SetOutline(clues[displays[selectedTableSlot].item].outlines, false, nearbyOutline);

            selectedTableSlot = slot;
            if (selectedTableSlot >= 0)
                SetOutline(clues[displays[selectedTableSlot].item].outlines, true, nearbyOutline);
        }

        private void UpdateTableControls(bool available)
        {
            bool showRotationHint = available && selectedTableSlot < 0 && tableRotationHint != null &&
                                    Array.Exists(displays, display => display.item >= 0);
            if (tableRotationHint != null && tableRotationHint.activeSelf != showRotationHint)
                tableRotationHint.SetActive(showRotationHint);
            UpdateTableUi(available && !showRotationHint && selectedTableSlot < 0);

            for (int slot = 0; slot < displays.Length; slot++)
            {
                Display display = displays[slot];
                if (display.rotationCanvas == null) continue;

                bool visible = available && slot == selectedTableSlot && display.item >= 0;
                GameObject controls = display.rotationCanvas.gameObject;
                if (controls.activeSelf != visible) controls.SetActive(visible);
            }
        }

        private int FindClickedTableSlot(Ray ray)
        {
            float closest = float.PositiveInfinity;
            int selectedSlot = -1;
            for (int slot = 0; slot < displays.Length; slot++)
            {
                Display display = displays[slot];
                if (display.item < 0) continue;

                Transform pivot = display.itemPivot;
                var localRay = new Ray(pivot.InverseTransformPoint(ray.origin),
                    pivot.InverseTransformVector(ray.direction));
                var clickBounds = display.placedBounds;
                // Give small tabletop items a little room at the edge of their silhouette.
                clickBounds.Expand(0.03f);
                if (!clickBounds.IntersectRay(localRay, out float localDistance)) continue;

                Vector3 point = pivot.TransformPoint(localRay.GetPoint(localDistance));
                float depth = Vector3.Dot(point - ray.origin, ray.direction);
                if (depth < 0f || depth > closest) continue;

                closest = depth;
                selectedSlot = slot;
            }
            return selectedSlot;
        }

        private void UpdateNearbyChoice()
        {
            worldChoice = -1;
            float best = float.PositiveInfinity;
            int lockerItemChoice = -1;
            float bestLockerAim = float.PositiveInfinity;
            for (int index = 0; index < clues.Length; index++)
            {
                var clue = clues[index];
                if (IsOnDisplay(index)) continue;
                if (clue.insideLocker)
                {
                    float aim = 0f;
                    bool canInspect = lockerOpen && clue.model.gameObject.activeInHierarchy &&
                        TryAimAtLockerItem(clue, out aim);
                    SetOutline(clue.outlines, canInspect, nearbyOutline);
                    if (canInspect && aim < bestLockerAim)
                    {
                        bestLockerAim = aim;
                        lockerItemChoice = index;
                    }
                    continue;
                }

                float score = 0f;
                bool near = clue.model.gameObject.activeInHierarchy &&
                    TryNearby(clue.model, clue.localBounds, pickupDistance, 0.60f, clue.supportCollider, out score);
                SetOutline(clue.outlines, near, nearbyOutline);
                if (near && score < best)
                {
                    best = score;
                    worldChoice = index;
                }
            }
            bool nearLocker = !lockerOpen && !lockerOpening &&
                TryNearby(lockerDoor, lockerBounds, lockerDistance, 0.65f, lockerBodyCollider, out _);
            SetOutline(lockerOutline, nearLocker, nearbyOutline);
            if (nearLocker)
                worldChoice = -2;
            else if (lockerItemChoice >= 0)
                worldChoice = lockerItemChoice;

            if (worldChoice == -2) SetPrompt(L("[E] Open locker", "[E] 打开柜门"));
            else if (worldChoice >= 0) SetPrompt(L("[E] Pick up", "[E] 拾取"));
            else SetPrompt(string.Empty);
        }

        private bool TryAimAtLockerItem(Clue clue, out float aim)
        {
            aim = float.PositiveInfinity;
            Vector3 center = clue.model.TransformPoint(clue.localBounds.center);
            Vector3 offset = center - playerCamera.transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > lockerItemDistance * lockerItemDistance) return false;

            // Solid box colliders around the cabinet can cover the whole interior even after the door opens.
            Vector3 viewport = playerCamera.WorldToViewportPoint(center);
            if (viewport.z <= playerCamera.nearClipPlane || viewport.x < 0.18f || viewport.x > 0.82f ||
                viewport.y < 0.06f || viewport.y > 0.94f) return false;

            aim = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f).sqrMagnitude;
            return true;
        }

        private bool TryNearby(Transform target, Bounds bounds, float range, float minimumFacing,
            Collider ignoredCollider, out float score)
        {
            Vector3 eye = playerCamera.transform.position;
            // Try the closest surface first so a supporting prop does not have to expose the model's center.
            Vector3 surface = bounds.ClosestPoint(target.InverseTransformPoint(eye));
            if (TryVisiblePoint(target, target.TransformPoint(surface), range, minimumFacing,
                ignoredCollider, out score)) return true;

            foreach (Vector3 sample in BoundsSamples)
            {
                Vector3 point = target.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, sample * 0.90f));
                if (TryVisiblePoint(target, point, range, minimumFacing, ignoredCollider, out score))
                    return true;
            }
            return false;
        }

        private bool TryVisiblePoint(Transform target, Vector3 point, float range, float minimumFacing,
            Collider ignoredCollider, out float score)
        {
            Vector3 delta = point - playerCamera.transform.position;
            float distance = delta.magnitude;
            score = distance;
            Vector3 fromPlayer = point - player.transform.position;
            fromPlayer.y = 0f;
            if (fromPlayer.sqrMagnitude > range * range || Mathf.Abs(delta.y) > 1.7f) return false;
            if (distance < 0.001f) return true;

            Vector3 direction = delta / distance;
            float facing = Vector3.Dot(playerCamera.transform.forward, direction);
            if (facing < minimumFacing) return false;
            int count = Physics.RaycastNonAlloc(playerCamera.transform.position, direction, visibilityHits,
                Mathf.Max(0f, distance - 0.015f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                Collider obstacle = visibilityHits[index].collider;
                if (obstacle == ignoredCollider) continue;
                Transform hit = obstacle.transform;
                if (!hit.IsChildOf(target) && !hit.IsChildOf(player.transform)) return false;
            }
            score += 0.75f * (1f - facing);
            return true;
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

        private void CollectClue(int index)
        {
            Clue clue = clues[index];
            SetOutline(clue.outlines, false, nearbyOutline);
            clue.model.gameObject.SetActive(false);
            inventory.Add(index);
            worldChoice = -1;
            SetPrompt(string.Empty);
            RefreshLabels();
        }

        private void SelectItem(int index)
        {
            if (!Gameplay || tableSolved || exiting || !nearTable || !inventory.Contains(index)) return;

            var clue = clues[index];
            var display = Array.Find(displays, position => position.kind == clue.kind);
            SelectTableSlot(-1);
            if (display.item >= 0)
                ReturnTableItem(display);

            inventory.Remove(index);
            display.item = index;
            display.yaw = 0;
            if (display.itemPivot == null)
            {
                display.itemPivot = new GameObject("Placed Item Pivot").transform;
                display.itemPivot.SetParent(display.anchor, false);
            }
            display.itemPivot.localRotation = GetPlacedItemRotation(display);

            var model = clue.model;
            Vector3 scale = model.lossyScale * display.modelScale;
            model.SetParent(display.itemPivot, false);
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(display.modelTilt));
            model.localScale = scale;
            var bounds = FindMeshBounds(model, display.itemPivot.worldToLocalMatrix);
            Vector3 placementOffset = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            model.localPosition = placementOffset;
            bounds.center += placementOffset;
            display.placedBounds = bounds;

            display.disabledColliders = Array.FindAll(model.GetComponentsInChildren<Collider>(true), collider => collider.enabled);
            display.kinematicBodies = Array.FindAll(model.GetComponentsInChildren<Rigidbody>(true), body => !body.isKinematic);
            foreach (var collider in display.disabledColliders) collider.enabled = false;
            foreach (var body in display.kinematicBodies) body.isKinematic = true;
            model.gameObject.SetActive(true);
            if (placementAudioSource != null && placementSound != null)
                placementAudioSource.PlayOneShot(placementSound);

            RefreshLabels();
            CheckTable();
        }

        private void ReturnTableItem(Display display)
        {
            var clue = clues[display.item];
            clue.model.gameObject.SetActive(false);
            RestorePose(clue.model, clue.originalPose);
            foreach (var collider in display.disabledColliders)
                if (collider != null) collider.enabled = true;
            foreach (var body in display.kinematicBodies)
                if (body != null) body.isKinematic = false;
            inventory.Add(display.item);
            display.item = -1;
        }

        public void RotateTableLeft(int slot) => RotateTableItem(slot, -1);

        public void RotateTableRight(int slot) => RotateTableItem(slot, 1);

        private void RotateTableItem(int slot, int direction)
        {
            if (!Gameplay || !nearTable || tableSolved || exiting || slot != selectedTableSlot ||
                (uint)slot >= (uint)displays.Length) return;

            var display = displays[slot];
            if (display.item < 0) return;

            display.yaw = Wrap(display.yaw + direction, TableStepsPerTurn);
            display.itemPivot.localRotation = GetPlacedItemRotation(display);
            CheckTable();
        }

        private static Quaternion GetPlacedItemRotation(Display display)
        {
            float startingOffset = display.useFixedStartingYaw ? display.startingYawOffsetDegrees : 0f;
            return Quaternion.Euler(0f, startingOffset + display.yaw * TableStepDegrees, 0f);
        }

        private static int Wrap(int steps, int perTurn) => (steps % perTurn + perTurn) % perTurn;

        private void CheckTable()
        {
            int matched = 0;
            foreach (var display in displays)
                if (display.item >= 0 && clues[display.item].model == display.correctItem &&
                    display.yaw == Wrap(display.targetYawSteps, TableStepsPerTurn))
                    matched++;

            if (chapterUI != null) chapterUI.SetClueCount(matched);

            if (matched > previousMatchedCount && placementAudioSource != null && clueSuccessSound != null)
                placementAudioSource.PlayOneShot(clueSuccessSound, 0.75f);

            previousMatchedCount = matched;
            if (matched != displays.Length || tableSolved) return;

            tableSolved = true;
            SelectTableSlot(-1);
            nearTable = false;
            ClearNearbyOutlines();
            RefreshLabels();
            foreach (var display in displays)
                SetOutline(clues[display.item].outlines, true, solvedOutline);
            UpdateTableControls(false);
            SetPrompt(string.Empty);
            UpdateExitPrompts(true);
        }

        private void UpdateExitPrompts(bool show)
        {
            bool nearExit = show && IsNearExitLock();
            bool showWalkPrompt = show && !nearExit;
            if (walkToExitPrompt != null && walkToExitPrompt.activeSelf != showWalkPrompt)
                walkToExitPrompt.SetActive(showWalkPrompt);
            if (clickExitLockPrompt != null && clickExitLockPrompt.activeSelf != nearExit)
                clickExitLockPrompt.SetActive(nearExit);
        }

        private bool IsNearExitLock()
        {
            if (exitLock == null || !exitLock.enabled || !exitLock.gameObject.activeInHierarchy)
                return false;

            Vector3 offset = exitLock.bounds.center - player.transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= exitInteractionDistance * exitInteractionDistance;
        }

        private void TryOpenExit(Ray ray)
        {
            if (!exitLock.Raycast(ray, out _, exitInteractionDistance + 2f) ||
                !exitDoor.TryOpenAndLoadSceneDirectly(mainMenuScene))
                return;

            Michsky.UI.Dark.SplashScreenManager.skipSplashScreen = true;
            exiting = true;
            player.enabled = false;
            UpdateExitPrompts(false);
        }

        private static ItemPose CapturePose(Transform model) => new ItemPose
        {
            parent = model.parent,
            sibling = model.GetSiblingIndex(),
            position = model.localPosition,
            rotation = model.localRotation,
            scale = model.localScale
        };

        private static void RestorePose(Transform model, ItemPose pose)
        {
            model.SetParent(pose.parent, false);
            model.SetLocalPositionAndRotation(pose.position, pose.rotation);
            model.localScale = pose.scale;
            model.SetSiblingIndex(pose.sibling);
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

        private Material CreateOutlineMaterial(Color color, bool mask = false)
        {
            var material = new Material(outlineShader);
            material.SetColor("_Color", color);
            material.SetFloat("_Thickness", mask ? 0f : outlineThickness);
            material.SetInt("_ColorWrite", mask ? 0 : 15);
            material.SetInt("_StencilCompare", (int)(mask ? CompareFunction.Always : CompareFunction.NotEqual));
            material.SetInt("_StencilPass", (int)(mask ? StencilOp.Replace : StencilOp.Keep));
            material.renderQueue = (int)RenderQueue.Transparent + (mask ? 8 : 9);
            return material;
        }

        private OutlineMesh[] CreateOutlineMeshes(Transform model)
        {
            var outlineMeshes = new List<OutlineMesh>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out var source) || !source.enabled) continue;
                outlineMeshes.Add(new OutlineMesh
                {
                    mask = CreateOutlinePart(filter, "Interaction Outline Mask", outlineMask),
                    edge = CreateOutlinePart(filter, "Interaction Outline Edge", nearbyOutline)
                });
            }
            return outlineMeshes.ToArray();
        }

        private static MeshRenderer CreateOutlinePart(MeshFilter filter, string partName, Material material)
        {
            var child = new GameObject(partName, typeof(MeshFilter), typeof(MeshRenderer));
            child.layer = filter.gameObject.layer;
            child.transform.SetParent(filter.transform, false);
            child.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var renderer = child.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            var properties = new MaterialPropertyBlock();
            properties.SetVector("_MeshCenterOS", filter.sharedMesh.bounds.center);
            renderer.SetPropertyBlock(properties);
            SetAllSubmeshMaterials(renderer, material);
            return renderer;
        }

        private static void SetAllSubmeshMaterials(Renderer renderer, Material material)
        {
            var materials = new Material[renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount];
            for (int index = 0; index < materials.Length; index++) materials[index] = material;
            renderer.sharedMaterials = materials;
        }

        private static void SetOutline(OutlineMesh[] renderers, bool visible, Material material)
        {
            if (renderers == null) return;
            foreach (var pair in renderers)
            {
                if (pair.mask == null || pair.edge == null) continue;
                if (visible && pair.edge.sharedMaterial != material) SetAllSubmeshMaterials(pair.edge, material);
                pair.mask.enabled = visible;
                pair.edge.enabled = visible;
            }
        }

        private static Bounds FindLocalBounds(Transform model) => FindMeshBounds(model, model.worldToLocalMatrix);

        private static Bounds FindMeshBounds(Transform model, Matrix4x4 worldToSpace)
        {
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool seeded = false;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out _)) continue;
                Bounds meshBounds = filter.sharedMesh.bounds;
                Matrix4x4 toLocal = worldToSpace * filter.transform.localToWorldMatrix;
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
            if (nearbyOutline != null) Destroy(nearbyOutline);
            if (solvedOutline != null) Destroy(solvedOutline);
            if (outlineMask != null) Destroy(outlineMask);
        }
    }
}
