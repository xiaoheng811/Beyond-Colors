using UnityEngine;
using UnityEngine.EventSystems;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed class CodeLockTrigger : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private CodeLockPanel codePanel;
        [SerializeField, Min(0.1f)] private float interactionDistance = 3f;
        [SerializeField] private Camera playerView;
        [SerializeField] private GameObject nearbyPrompt;

        private Collider lockCollider;

        private void Awake()
        {
            lockCollider = GetComponent<Collider>();
            SetPromptVisible(false);
        }

        private void LateUpdate()
        {
            if (nearbyPrompt == null) return;

            bool show = false;
            if (playerView != null && codePanel != null && codePanel.CanOpen)
            {
                Vector3 eye = playerView.transform.position;
                Vector3 lockPoint = lockCollider != null && lockCollider.enabled
                    ? lockCollider.ClosestPoint(eye)
                    : transform.position;
                show = (eye - lockPoint).sqrMagnitude <= interactionDistance * interactionDistance;
            }

            SetPromptVisible(show);
        }

        private void OnDisable() => SetPromptVisible(false);

        private void SetPromptVisible(bool visible)
        {
            if (nearbyPrompt != null && nearbyPrompt.activeSelf != visible)
                nearbyPrompt.SetActive(visible);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || codePanel == null)
                return;

            RaycastResult hit = eventData.pointerCurrentRaycast;
            if (hit.module is PhysicsRaycaster && hit.distance <= interactionDistance)
                codePanel.Open();
        }
    }
}
