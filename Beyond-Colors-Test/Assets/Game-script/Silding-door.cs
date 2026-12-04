using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine.Events;
#endif

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed class LevelExitSlidingDoor : MonoBehaviour
    {
        [SerializeField] private Transform doorLeaf;
        [SerializeField] private Vector3 openOffset = new Vector3(-0.9f, 0f, 0f);
        [SerializeField, Min(0.01f)] private float slideSeconds = 1.0f;
        [SerializeField, Min(0f)] private float holdOpenSeconds = 0.5f;
        [SerializeField] private string nextScene = "Assets/scence-2.unity";

        private bool opening;

        public void OpenAndLoadNextScene() => StartOpening(nextScene, useChapterLoading: true);

        public bool TryOpenAndLoadSceneDirectly(string destination)
        {
            if (!Application.CanStreamedLevelBeLoaded(destination))
            {
                Debug.LogError($"Enable {destination} in the active Build Profile Scene List.", this);
                return false;
            }
            return StartOpening(destination, useChapterLoading: false);
        }

        private bool StartOpening(string destination, bool useChapterLoading)
        {
            if (opening || doorLeaf == null || !isActiveAndEnabled) return false;

            opening = true;
            StartCoroutine(OpenThenLoad(destination, useChapterLoading));
            return true;
        }

        private IEnumerator OpenThenLoad(string destination, bool useChapterLoading)
        {
            Vector3 closedPosition = doorLeaf.localPosition;
            Vector3 openPosition = closedPosition + openOffset;
            float duration = Mathf.Max(0.01f, slideSeconds);

            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float blend = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                doorLeaf.localPosition = Vector3.Lerp(closedPosition, openPosition, blend);
                yield return null;
            }

            doorLeaf.localPosition = openPosition;
            yield return new WaitForSecondsRealtime(holdOpenSeconds);

            if (useChapterLoading && TryGetComponent(out ChapterLoading chapterLoading) &&
                chapterLoading.isActiveAndEnabled)
            {
                chapterLoading.Play();
                yield break;
            }

            if (Application.CanStreamedLevelBeLoaded(destination))
                SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
            else
                Debug.LogError($"Enable {destination} in the active Build Profile Scene List.", this);
        }
    }

#if UNITY_EDITOR
    internal static class LevelExitSlidingDoorSetup
    {
        private const string FirstScene = "Assets/Level-1.unity";
        private const string SecondScene = "Assets/scence-2.unity";

        [MenuItem("Beyond Colors/Connect selected door to Chapter 2")]
        private static void ConnectSelectedDoor()
        {
            Scene scene = SceneManager.GetActiveScene();
            Transform leaf = Selection.activeTransform;
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != FirstScene || leaf == null ||
                leaf.gameObject.scene != scene || leaf.name != "door01_1" || leaf.parent == null || leaf.parent.name != "door01_A")
            {
                EditorUtility.DisplayDialog("Connect Chapter 2", "Exit Play Mode, open Level-1, and select door01_A > door01_1.", "OK");
                return;
            }

            CodeLockPanel[] panels = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<CodeLockPanel>(true)).ToArray();
            SceneAsset chapterTwo = AssetDatabase.LoadAssetAtPath<SceneAsset>(SecondScene);
            if (panels.Length != 1 || chapterTwo == null)
            {
                EditorUtility.DisplayDialog("Connect Chapter 2", "Level-1 needs one Code Lock Panel and Assets/scence-2.unity must exist.", "OK");
                return;
            }

            CodeLockPanel panel = panels[0];
            FieldInfo unlockedField = typeof(CodeLockPanel).GetField("onUnlocked", BindingFlags.Instance | BindingFlags.NonPublic);
            UnityEvent unlocked = unlockedField?.GetValue(panel) as UnityEvent;
            if (unlocked == null)
            {
                EditorUtility.DisplayDialog("Connect Chapter 2", "The Code Lock Panel's On Unlocked event could not be found.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Connect sliding door to Chapter 2");
            LevelExitSlidingDoor door = panel.GetComponent<LevelExitSlidingDoor>();
            if (door == null)
                door = Undo.AddComponent<LevelExitSlidingDoor>(panel.gameObject);

            SerializedObject doorSettings = new SerializedObject(door);
            doorSettings.FindProperty("doorLeaf").objectReferenceValue = leaf;
            doorSettings.FindProperty("nextScene").stringValue = SecondScene;
            doorSettings.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(door);

            if (GameObjectUtility.GetStaticEditorFlags(leaf.gameObject) != 0)
            {
                Undo.RecordObject(leaf.gameObject, "Allow the door leaf to move");
                GameObjectUtility.SetStaticEditorFlags(leaf.gameObject, 0);
                PrefabUtility.RecordPrefabInstancePropertyModifications(leaf.gameObject);
            }

            ConnectUnlockEvent(panel, door, unlocked);
            EnableChapterTwo();
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = panel.gameObject;
            EditorUtility.DisplayDialog("Chapter 2 connected", "Save Level-1, then enter the correct code to test the sliding door and scene transition.", "OK");
        }

        private static void ConnectUnlockEvent(CodeLockPanel panel, LevelExitSlidingDoor door, UnityEvent unlocked)
        {
            for (int index = 0; index < unlocked.GetPersistentEventCount(); index++)
            {
                if (unlocked.GetPersistentTarget(index) != door ||
                    unlocked.GetPersistentMethodName(index) != nameof(LevelExitSlidingDoor.OpenAndLoadNextScene))
                    continue;

                if (unlocked.GetPersistentListenerState(index) == UnityEventCallState.Off)
                {
                    Undo.RecordObject(panel, "Enable sliding door callback");
                    unlocked.SetPersistentListenerState(index, UnityEventCallState.RuntimeOnly);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
                }
                return;
            }

            Undo.RecordObject(panel, "Bind sliding door callback");
            UnityEventTools.AddPersistentListener(unlocked, door.OpenAndLoadNextScene);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
        }

        private static void EnableChapterTwo()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            int existing = Array.FindIndex(scenes, entry => entry.path == SecondScene);
            if (existing < 0)
                EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(SecondScene, true)).ToArray();
            else if (!scenes[existing].enabled)
            {
                scenes[existing].enabled = true;
                EditorBuildSettings.scenes = scenes;
            }
        }
    }
#endif
}
