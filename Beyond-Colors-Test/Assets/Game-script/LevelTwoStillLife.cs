using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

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
            public ClueKind kind;
            [Tooltip("Requires opening the locker before this item can be picked up.")]
            public bool insideLocker;
            [Tooltip("Optional Box Collider on the object's support, such as an easel. It still blocks the player but does not hide this clue.")]
            public Collider supportCollider;
            [NonSerialized] public OutlineMesh[] outlines;
            [NonSerialized] public Bounds localBounds;
            [NonSerialized] public HeldPose originalPose;
        }

        [Serializable]
        private sealed class Display
        {
            public Transform anchor;
            [Tooltip("Optional decorative tabletop model used to set this position. Overrides Anchor when Stay Table is assigned.")]
            public Transform placementReference;
            public Transform correctItem;
            public ClueKind kind;
            public int targetYawSteps;
            public Vector3 modelTilt;
            [Min(0.01f)] public float modelScale = 1f;
            [NonSerialized] public int item = -1;
            [NonSerialized] public int yaw;
            [NonSerialized] public Transform itemPivot;
            [NonSerialized] public Collider[] disabledColliders;
            [NonSerialized] public Rigidbody[] kinematicBodies;
        }

        private struct OutlineMesh
        {
            public MeshRenderer mask;
            public MeshRenderer edge;
        }

        private struct HeldPose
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
        [SerializeField] private Transform inspectAnchor;
        [SerializeField, Min(0.05f)] private float inspectSize = 0.32f;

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

        private const int StepDegrees = 20;
        private const int StepsPerTurn = 18;
        private const int TableStepDegrees = 10;
        private const int TableStepsPerTurn = 360 / TableStepDegrees;
        private static readonly Vector3[] BoundsSamples =
        {
            Vector3.zero, Vector3.left, Vector3.right, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };
        private readonly List<int> inventory = new List<int>(9);
        private readonly RaycastHit[] visibilityHits = new RaycastHit[32];
        private OutlineMesh[] lockerOutline;
        private Material nearbyOutline, solvedOutline, outlineMask;
        private Bounds lockerBounds;
        private Vector3 tableCenter;
        private MainMenu languageMenu;
        private int worldChoice = -1, preview = -1, selectedTableSlot = -1;
        private int previewPitch, previewYaw;
        private bool lockerOpen, lockerOpening, nearTable, exiting, ready;
        private bool chinese, languageSet;
        private Transform heldPivot;
        private Quaternion heldStartRotation;
        private HeldPose heldPose;
        private readonly List<Collider> heldColliders = new();
        private readonly List<Rigidbody> heldBodies = new();
        private KeyControlDirection heldDirection;
        private float repeatAt;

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
            ready = true;
            if (chapterUI != null)
                chapterUI.SetClueCount(0);
        }

        private bool SetupIsValid()
        {
            if (player == null || playerCamera == null || gameplayHud == null || (stayTable == null && tableApproach == null) ||
                inspectAnchor == null || inspectAnchor.parent != playerCamera.transform ||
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
                display.anchor.SetPositionAndRotation(position, Quaternion.Euler(
                    0f, yaw - display.targetYawSteps * TableStepDegrees, 0f));
                reference.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (!ready) return;
            if (!Gameplay || exiting)
            {
                if (preview >= 0) CloseInspection();
                interactionCanvas.gameObject.SetActive(false);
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

            Vector3 toTable = tableCenter - player.transform.position;
            toTable.y = 0f;
            bool inRange = toTable.sqrMagnitude <= tableDistance * tableDistance;
            if (nearTable != inRange)
            {
                nearTable = inRange;
                RefreshLabels();
            }

            if (preview >= 0)
            {
                ClearNearbyOutlines();
                SetPrompt(string.Empty);
                UpdateKeyboardRotation();
                return;
            }

            UpdateNearbyChoice();
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (worldChoice == -2) StartCoroutine(OpenLocker());
                else if (worldChoice >= 0) OpenClue(worldChoice);
            }
        }

        private void LateUpdate()
        {
            if (!ready) return;

            bool available = Gameplay && !exiting && nearTable && preview < 0;
            if (!available)
            {
                selectedTableSlot = -1;
            }
            else if (Mouse.current is Mouse mouse && mouse.leftButton.wasPressedThisFrame &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                selectedTableSlot = FindClickedTableSlot(playerCamera.ScreenPointToRay(mouse.position.ReadValue()));
            }

            UpdateTableUi(available);
        }

        private int FindClickedTableSlot(Ray ray)
        {
            float closest = tableDistance + 3f;
            int hitCount = Physics.RaycastNonAlloc(ray, visibilityHits, closest, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = visibilityHits[i];
                if (!hit.transform.IsChildOf(player.transform))
                    closest = Mathf.Min(closest, hit.distance);
            }

            int selectedSlot = -1;
            for (int slot = 0; slot < displays.Length; slot++)
            {
                int item = displays[slot].item;
                if (item < 0) continue;

                Clue clue = clues[item];
                Transform model = clue.model;
                var localRay = new Ray(model.InverseTransformPoint(ray.origin),
                    model.InverseTransformVector(ray.direction));
                if (!clue.localBounds.IntersectRay(localRay, out float localDistance)) continue;

                Vector3 point = model.TransformPoint(localRay.GetPoint(localDistance));
                float depth = Vector3.Dot(point - ray.origin, ray.direction);
                if (depth < 0f || depth > closest) continue;

                closest = depth;
                selectedSlot = slot;
            }
            return selectedSlot;
        }

        private void PlaceHeldClue(Clue clue)
        {
            Transform view = playerCamera.transform;
            Vector3 eye = view.position;
            Vector3 offset = view.rotation * inspectAnchor.localPosition;
            float distance = offset.magnitude;
            if (distance < 0.001f) return;
            Vector3 direction = offset / distance;
            float obstacle = distance + inspectSize;
            int count = Physics.RaycastNonAlloc(eye, direction, visibilityHits, obstacle,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                Collider hit = visibilityHits[index].collider;
                if (hit.transform.IsChildOf(player.transform) || hit == clue.supportCollider ||
                    (clue.insideLocker && hit == lockerBodyCollider)) continue;
                obstacle = Mathf.Min(obstacle, visibilityHits[index].distance);
            }

            float closest = playerCamera.nearClipPlane + 0.02f;
            float factor = Mathf.Clamp((obstacle - closest - 0.02f) / inspectSize, 0.08f, 1f);
            float radius = inspectSize * factor * 0.5f;
            float depth = Mathf.Min(distance, Mathf.Max(closest + radius, obstacle - radius - 0.01f));
            heldPivot.SetPositionAndRotation(eye + direction * depth, heldStartRotation);
            heldPivot.localScale = Vector3.one * factor;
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
            else if (worldChoice >= 0) SetPrompt(L("[E] Inspect", "[E] 查看"));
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

        private void OpenClue(int index)
        {
            preview = index;
            previewPitch = previewYaw = 0;
            var clue = clues[index];
            var model = clue.model;
            heldPose = CapturePose(model);
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                if (collider.enabled) { heldColliders.Add(collider); collider.enabled = false; }
            foreach (var body in model.GetComponentsInChildren<Rigidbody>(true))
                if (!body.isKinematic) { heldBodies.Add(body); body.isKinematic = true; }

            heldPivot = new GameObject("Held Clue Pivot").transform;
            SceneManager.MoveGameObjectToScene(heldPivot.gameObject, gameObject.scene);
            heldStartRotation = playerCamera.transform.rotation * inspectAnchor.localRotation;
            Quaternion viewRotation = Quaternion.Inverse(heldStartRotation) * model.rotation;
            Vector3 originalScale = model.lossyScale;
            float diameter = Vector3.Scale(clue.localBounds.size, originalScale).magnitude;
            model.SetParent(heldPivot, false);
            model.localRotation = viewRotation;
            model.localScale = originalScale * (inspectSize / Mathf.Max(0.001f, diameter));
            model.localPosition = -(viewRotation * Vector3.Scale(clue.localBounds.center, model.localScale));
            PlaceHeldClue(clue);
            ClearNearbyOutlines();
            SetPrompt(string.Empty);
            RefreshLabels();
        }

        private void ConfirmClue()
        {
            if (preview < 0) return;
            int item = preview;
            RestoreHeldClue(true);
            inventory.Add(item);
            CloseInspection();
        }

        private void SelectItem(int index)
        {
            if (!Gameplay || preview >= 0 || exiting || !nearTable || !inventory.Contains(index)) return;

            var clue = clues[index];
            selectedTableSlot = Array.FindIndex(displays, position => position.kind == clue.kind);
            var display = displays[selectedTableSlot];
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
            display.itemPivot.localRotation = Quaternion.identity;

            var model = clue.model;
            Vector3 scale = model.lossyScale * display.modelScale;
            model.SetParent(display.itemPivot, false);
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(display.modelTilt));
            model.localScale = scale;
            var bounds = FindMeshBounds(model, display.itemPivot.worldToLocalMatrix);
            model.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            display.disabledColliders = Array.FindAll(model.GetComponentsInChildren<Collider>(true), collider => collider.enabled);
            display.kinematicBodies = Array.FindAll(model.GetComponentsInChildren<Rigidbody>(true), body => !body.isKinematic);
            foreach (var collider in display.disabledColliders) collider.enabled = false;
            foreach (var body in display.kinematicBodies) body.isKinematic = true;
            model.gameObject.SetActive(true);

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

        private void Rotate(int horizontal, int vertical)
        {
            if (preview < 0 || heldPivot == null) return;
            previewPitch = Wrap(previewPitch + vertical, StepsPerTurn);
            previewYaw = Wrap(previewYaw + horizontal, StepsPerTurn);
            heldPivot.rotation = heldStartRotation * Quaternion.Euler(previewPitch * StepDegrees, previewYaw * StepDegrees, 0f);
        }

        private void RotateTableItem(int direction)
        {
            if (!Gameplay || !nearTable || preview >= 0 || exiting || selectedTableSlot < 0) return;
            var display = displays[selectedTableSlot];
            if (display.item < 0) return;

            display.yaw = Wrap(display.yaw + direction, TableStepsPerTurn);
            display.itemPivot.localRotation = Quaternion.Euler(0f, display.yaw * TableStepDegrees, 0f);
            CheckTable();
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
            if (matched != displays.Length) return;

            foreach (var display in displays)
                SetOutline(clues[display.item].outlines, true, solvedOutline);
            StartCoroutine(CompleteChapter());
        }

        private IEnumerator CompleteChapter()
        {
            exiting = true;
            player.enabled = false;
            yield return new WaitForSecondsRealtime(0.8f);
            exitDoor.OpenAndLoadNextScene();
        }

        private void CloseInspection()
        {
            if (preview >= 0) RestoreHeldClue(false);
            heldDirection = KeyControlDirection.None;
            RefreshLabels();
        }

        private void RestoreHeldClue(bool pickedUp)
        {
            if (preview < 0) return;
            Transform model = clues[preview].model;
            preview = -1;
            if (model != null)
            {
                if (pickedUp) model.gameObject.SetActive(false);
                RestorePose(model, heldPose);
            }
            foreach (var collider in heldColliders)
                if (collider != null) collider.enabled = true;
            foreach (var body in heldBodies)
                if (body != null) body.isKinematic = false;
            heldColliders.Clear();
            heldBodies.Clear();
            if (heldPivot != null) Destroy(heldPivot.gameObject);
            heldPivot = null;
        }

        private static HeldPose CapturePose(Transform model) => new HeldPose
        {
            parent = model.parent,
            sibling = model.GetSiblingIndex(),
            position = model.localPosition,
            rotation = model.localRotation,
            scale = model.localScale
        };

        private static void RestorePose(Transform model, HeldPose pose)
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
            RestoreHeldClue(false);
            if (nearbyOutline != null) Destroy(nearbyOutline);
            if (solvedOutline != null) Destroy(solvedOutline);
            if (outlineMask != null) Destroy(outlineMask);
        }
    }
}
