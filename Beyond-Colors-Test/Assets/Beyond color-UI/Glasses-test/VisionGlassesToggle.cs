using UnityEngine;

namespace BeyondColors
{
    [DisallowMultipleComponent]
    public sealed class VisionGlassesToggle : MonoBehaviour
    {
        [SerializeField] private bool colorBlindWithoutGlasses;

        private static readonly int EffectEnabled = Shader.PropertyToID("_BeyondColorsVisionGlasses");
        private static readonly int ColorBlindWorld = Shader.PropertyToID("_BeyondColorsColorBlindWorld");
        private static VisionGlassesToggle activeToggle;

        private void OnEnable()
        {
            activeToggle = this;
            Shader.SetGlobalFloat(ColorBlindWorld, colorBlindWithoutGlasses ? 1f : 0f);
            SetGlasses(false);
        }

        private void OnDisable()
        {
            if (activeToggle != this) return;

            activeToggle = null;
            Shader.SetGlobalFloat(EffectEnabled, 0f);
            Shader.SetGlobalFloat(ColorBlindWorld, 0f);
        }

        public void SetGlasses(bool equipped)
        {
            if (activeToggle == this)
                Shader.SetGlobalFloat(EffectEnabled, equipped ? 1f : 0f);
        }
    }
}
