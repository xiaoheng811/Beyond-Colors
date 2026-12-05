using UnityEngine;
using UnityEngine.InputSystem;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed class ClassroomPlayerController : MonoBehaviour
    {
        [SerializeField] private Transform cameraView;
        [SerializeField, Tooltip("Only rotate the camera. Keep movement under the scene's own controls.")]
        private bool lookOnly;
        [SerializeField, Min(0f)] private float moveSpeed = 3.2f;
        [SerializeField, Min(0f)] private float mouseSensitivity = 0.14f;
        [SerializeField, Range(5f, 89f)] private float lookLimit = 80f;
        [SerializeField, Min(0f)] private float gravity = 18f;

        private CharacterController motor;
        private float pitch;
        private float verticalSpeed;
        private bool looking;

        private void Awake()
        {
            motor = GetComponent<CharacterController>();
            if (cameraView == null && GetComponentInChildren<Camera>(true) is Camera childCamera)
                cameraView = childCamera.transform;
        }

        private void OnEnable()
        {
            if (cameraView == null) return;

            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, cameraView.localEulerAngles.x), -lookLimit, lookLimit);
            verticalSpeed = 0f;
            ReleaseCursor();
        }

        private void OnDisable()
        {
            if (cameraView != null) ReleaseCursor();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && looking) ReleaseCursor();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (cameraView == null || deltaTime <= 0f || !Application.isFocused)
            {
                if (looking) ReleaseCursor();
                return;
            }

            UpdateLook();
            if (lookOnly || motor == null) return;

            Keyboard keyboard = Keyboard.current;
            Vector2 input = Vector2.zero;
            if (keyboard != null)
            {
                input.x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
                input.y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
                input = Vector2.ClampMagnitude(input, 1f);
            }

            Vector3 planarVelocity = (transform.right * input.x + transform.forward * input.y) * moveSpeed;
            verticalSpeed = motor.isGrounded && verticalSpeed <= 0f
                ? -2f
                : verticalSpeed - gravity * deltaTime;
            motor.Move((planarVelocity + Vector3.up * verticalSpeed) * deltaTime);
        }

        private void UpdateLook()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.rightButton.isPressed)
            {
                if (looking || Cursor.lockState == CursorLockMode.Locked) ReleaseCursor();
                return;
            }

            if (!looking || Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                looking = true;
                return;
            }

            Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
            if (delta == Vector2.zero) return;

            pitch = Mathf.Clamp(pitch - delta.y, -lookLimit, lookLimit);
            if (cameraView == transform || lookOnly)
            {
                Vector3 rotation = cameraView.localEulerAngles;
                cameraView.localRotation = Quaternion.Euler(pitch, rotation.y + delta.x, rotation.z);
            }
            else
            {
                transform.Rotate(0f, delta.x, 0f, Space.Self);
                cameraView.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        private void ReleaseCursor()
        {
            looking = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
