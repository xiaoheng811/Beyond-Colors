using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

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
            [Tooltip("Optional Box Collider on the object's support, such as an easel. It still blocks the player but does not hide this clue.")]
            public Collider supportCollider;
            [NonSerialized] public OutlineMesh[] outlines;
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
            [NonSerialized] public OutlineMesh[] outlines;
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

        [Header("Nine clues and three displays")]
        [SerializeField] private Clue[] clues = new Clue[9];
        [SerializeField] private Transform tableApproach;
        [SerializeField] private Display[] displays =
        {
            new Display { targetYawSteps = 2 },
            new Display { targetYawSteps = 3 },
            new Display { targetPitchSteps = 1, targetYawSteps = 2 }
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
        private static readonly Vector3[] BoundsSamples =
        {
            Vector3.zero, Vector3.left, Vector3.right, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };
        private readonly List<int> inventory = new List<int>(9);
        private readonly RaycastHit[] visibilityHits = new RaycastHit[32];
        private OutlineMesh[] lockerOutline;
        private Material nearbyOutline, solvedOutline, outlineMask;
        private Bounds lockerBounds;
        private MainMenu languageMenu;
        private int worldChoice = -1, selected = -1, preview = -1, adjusting = -1;
        private int previewPitch, previewYaw, solvedCount, chosenDisplay = -1;
        private bool lockerOpen, lockerOpening, nearTable, exiting, ready;
        private bool chinese, languageSet;
        private Transform heldPivot;
        private Quaternion heldStartRotation;
        private HeldPose heldPose;
        private readonly List<Collider> heldColliders = new();
        private readonly List<Rigidbody> heldBodies = new();
        private KeyControlDirection heldDirection;
        private float repeatAt;

        private bool InspectingOrRotating => preview >= 0 || adjusting >= 0;
        private bool Gameplay => gameplayHud == null || gameplayHud.activeInHierarchy;

        private void Start()
        {
            if (!SetupIsValid())
            {
                Debug.LogError("Level Two Still Life needs the player, camera, HUD, 9 mesh clues, 3 displays with different correct items, locker door/hinge, exit door and outline shader.", this);
                enabled = false;
                return;
            }

            if (!BindCanvas())
            {
                enabled = false;
                return;
            }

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
                clue.outlines = CreateOutlineMeshes(clue.model);
            }
            foreach (var display in displays)
                display.outlines = CreateOutlineMeshes(display.cylinder);
            lockerBounds = FindLocalBounds(lockerDoor);
            lockerOutline = CreateOutlineMeshes(lockerDoor);
            ready = true;
            if (chapterUI != null)
                chapterUI.SetClueCount(0);
        }

        private bool SetupIsValid()
        {
            if (player == null || playerCamera == null || gameplayHud == null || tableApproach == null ||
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
            if (!ready) return;
            if (!Gameplay || exiting)
            {
                if (InspectingOrRotating) CloseInspection();
                chosenDisplay = -1;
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

            nearTable = Vector3.Distance(player.transform.position, tableApproach.position) <= tableDistance;
            if (!nearTable && chosenDisplay >= 0)
            {
                CloseDisplaySelection();
            }
            if (!nearTable && adjusting >= 0) CloseInspection();

            if (InspectingOrRotating)
            {
                ClearNearbyOutlines();
                SetPrompt(string.Empty);
                UpdateKeyboardRotation();
                return;
            }

            if (chosenDisplay >= 0)
            {
                ClearNearbyOutlines();
                SetPrompt(string.Empty);
            }
            else
            {
                UpdateNearbyChoice();
                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                {
                    if (worldChoice == -2) StartCoroutine(OpenLocker());
                    else if (worldChoice >= 0) OpenClue(worldChoice);
                }
            }
        }

        private void LateUpdate()
        {
            if (!ready || !Gameplay || exiting) return;
            if (!InspectingOrRotating && nearTable && Cursor.lockState != CursorLockMode.Locked &&
                Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                TryClickCylinder(Mouse.current.position.ReadValue());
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
            preview = index;
            previewPitch = previewYaw = 0;
            var clue = clues[index];
            var model = clue.model;
            heldPose = new HeldPose { parent = model.parent, sibling = model.GetSiblingIndex(),
                position = model.localPosition, rotation = model.localRotation, scale = model.localScale };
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
            if (!Gameplay || InspectingOrRotating || exiting || !inventory.Contains(index)) return;
            selected = selected == index ? -1 : index;
            displayError = false;
            RefreshLabels();
        }

        private void SelectDisplay(int index)
        {
            if (!Gameplay || !nearTable || InspectingOrRotating || exiting) return;
            var display = displays[index];
            if (display.item >= 0)
            {
                chosenDisplay = -1;
                adjusting = index;
                RefreshLabels();
                return;
            }
            chosenDisplay = index;
            displayError = false;
            RefreshLabels();
        }

        private void PlaceSelectedItem()
        {
            if (!Gameplay || exiting || !nearTable || chosenDisplay < 0 || selected < 0 || !inventory.Contains(selected)) return;
            int index = chosenDisplay;
            var display = displays[index];
            if (display.item >= 0) return;
            var model = clues[selected].model;
            if (model != display.correctItem)
            {
                displayError = true;
                RefreshLabels();
                return;
            }

            display.item = selected;
            inventory.Remove(selected);
            selected = -1;
            chosenDisplay = -1;
            display.itemPivot = new GameObject("Placed Item Pivot").transform;
            display.itemPivot.SetParent(display.anchor, false);
            model.SetParent(display.itemPivot, true);
            model.localRotation = Quaternion.identity;
            Bounds bounds = clues[display.item].localBounds;
            Vector3 baseCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            model.localPosition = -Vector3.Scale(baseCenter, model.localScale);
            model.gameObject.SetActive(true);
            adjusting = index;
            SetPrompt(string.Empty);
            RefreshLabels();
            CheckDisplay(index);
        }

        private void Rotate(int horizontal, int vertical)
        {
            if (preview >= 0)
            {
                previewPitch = Wrap(previewPitch + vertical);
                previewYaw = Wrap(previewYaw + horizontal);
                heldPivot.rotation = heldStartRotation * Rotation(previewPitch, previewYaw);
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
            bool matched = Quaternion.Angle(Rotation(display.pitch, display.yaw), target) <= 0.5f;
            if (display.solved == matched) return;

            display.solved = matched;
            solvedCount += matched ? 1 : -1;
            SetOutline(display.outlines, matched, solvedOutline);
            SetOutline(clues[display.item].outlines, matched, solvedOutline);
            if (chapterUI != null) chapterUI.SetClueCount(solvedCount);
            RefreshLabels();
            if (solvedCount == displays.Length)
            {
                CloseInspection();
                StartCoroutine(CompleteChapter());
            }
        }

        private IEnumerator CompleteChapter()
        {
            exiting = true;
            player.enabled = false;
            yield return new WaitForSecondsRealtime(0.8f);
            exitDoor.OpenAndLoadNextScene();
        }

        private void CloseDisplaySelection()
        {
            chosenDisplay = -1;
            displayError = false;
            RefreshLabels();
        }

        private void CloseInspection()
        {
            if (preview >= 0) RestoreHeldClue(false);
            adjusting = -1;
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
                model.SetParent(heldPose.parent, false);
                model.SetLocalPositionAndRotation(heldPose.position, heldPose.rotation);
                model.localScale = heldPose.scale;
                model.SetSiblingIndex(heldPose.sibling);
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
            RestoreHeldClue(false);
            if (nearbyOutline != null) Destroy(nearbyOutline);
            if (solvedOutline != null) Destroy(solvedOutline);
            if (outlineMask != null) Destroy(outlineMask);
        }
    }
}
