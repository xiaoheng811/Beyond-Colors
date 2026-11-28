using UnityEngine;
using UnityEngine.EventSystems;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed class CodeLockTrigger : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private CodeLockPanel codePanel;
        [SerializeField, Min(0.1f)] private float interactionDistance = 3f;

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
