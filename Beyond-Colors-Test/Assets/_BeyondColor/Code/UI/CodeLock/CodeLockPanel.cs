using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed class CodeLockPanel : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private CodeLockWheel[] wheels = new CodeLockWheel[3];
        [SerializeField] private string correctCode = "712";
        [SerializeField] private GameObject gameplayGate;
        [SerializeField] private Behaviour[] suspendWhileOpen = Array.Empty<Behaviour>();
        [SerializeField, Min(0f)] private float unlockDisplaySeconds = 0.6f;
        [SerializeField] private UnityEvent onUnlocked = new();

        private readonly List<Behaviour> suspended = new();
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private bool opened;
        private bool solved;
        private Coroutine finishRoutine;
        private MainMenu.Translation[] labels;

        private void Awake()
        {
            if (panelRoot == null)
                return;

            labels = new[]
            {
                CacheLabel("Panel/Title", "输入密码"),
                CacheLabel("Panel/Hint", "上下滑动选择数字"),
                CacheLabel("Panel/Confirm/Text (TMP)", "确认"),
                CacheLabel("Panel/Back/Text (TMP)", "返回")
            };
        }

        internal bool CanOpen => isActiveAndEnabled && !opened && !solved && panelRoot != null &&
            (gameplayGate == null || gameplayGate.activeInHierarchy);

        public void Open()
        {
            if (!CanOpen)
                return;

            if (!ValidSetup())
            {
                Debug.LogWarning("A code lock needs three different wheels and a three-digit code (0-9).", this);
                return;
            }

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            opened = true;
            foreach (Behaviour behaviour in suspendWhileOpen)
            {
                if (behaviour == null || behaviour == this || !behaviour.enabled)
                    continue;
                suspended.Add(behaviour);
                behaviour.enabled = false;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            foreach (CodeLockWheel wheel in wheels)
            {
                wheel.InputEnabled = true;
                wheel.ClearFeedback();
            }
            RefreshLanguage();
            panelRoot.SetActive(true);
        }

        private MainMenu.Translation CacheLabel(string path, string chinese)
        {
            var child = panelRoot.transform.Find(path);
            var label = child != null ? child.GetComponent<TextMeshProUGUI>() : null;
            return new MainMenu.Translation
            {
                text = label,
                english = label != null ? label.text : string.Empty,
                chinese = chinese
            };
        }

        private void RefreshLanguage()
        {
            var languageMenu = FindFirstObjectByType<MainMenu>();
            if (languageMenu == null || labels == null)
                return;

            bool chinese = languageMenu.IsChinese;
            foreach (var label in labels)
                languageMenu.SetText(label.text, chinese ? label.chinese : label.english);
        }

        public void Confirm()
        {
            if (!opened || solved)
                return;

            bool allCorrect = true;
            for (int index = 0; index < wheels.Length; index++)
            {
                CodeLockWheel wheel = wheels[index];
                wheel.FinishDrag();
                bool correct = wheel.Value == correctCode[index] - '0';
                wheel.ShowFeedback(correct);
                allCorrect &= correct;
            }

            if (allCorrect)
            {
                solved = true;
                foreach (CodeLockWheel wheel in wheels)
                    wheel.InputEnabled = false;
                finishRoutine = StartCoroutine(FinishUnlock());
            }
        }

        public void Close()
        {
            if (opened && !solved)
                HideAndRestoreInput();
        }

        private bool ValidSetup()
        {
            if (wheels.Length != 3 || correctCode == null || correctCode.Length != 3)
                return false;

            for (int index = 0; index < wheels.Length; index++)
            {
                if (wheels[index] == null || correctCode[index] < '0' || correctCode[index] > '9')
                    return false;
            }
            return wheels[0] != wheels[1] && wheels[1] != wheels[2] && wheels[0] != wheels[2];
        }

        private IEnumerator FinishUnlock()
        {
            yield return new WaitForSecondsRealtime(unlockDisplaySeconds);
            finishRoutine = null;
            HideAndRestoreInput();
            onUnlocked.Invoke();
        }

        private void HideAndRestoreInput()
        {
            opened = false;
            if (panelRoot != null)
                panelRoot.SetActive(false);

            foreach (Behaviour behaviour in suspended)
            {
                if (behaviour != null)
                    behaviour.enabled = true;
            }
            suspended.Clear();
            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
        }

        private void OnDisable()
        {
            if (finishRoutine != null)
            {
                StopCoroutine(finishRoutine);
                finishRoutine = null;
                solved = false;
            }
            if (opened)
                HideAndRestoreInput();
        }
    }
}
