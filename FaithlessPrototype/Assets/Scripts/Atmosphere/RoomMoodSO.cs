using UnityEngine;

namespace Faithless.Atmosphere
{
    /// <summary>
    /// Designer-editable lighting & mood preset for a room type (or a specific room override).
    /// Lets players recognize Hub, Combat, Resting Area, and Boss Arena in under 1 second
    /// purely from lighting, color, fog, and backdrop — before reading any UI text.
    /// </summary>
    [CreateAssetMenu(menuName = "Faithless/Atmosphere/Room Mood", fileName = "Mood_NewRoom")]
    public sealed class RoomMoodSO : ScriptableObject
    {
        [Header("Directional Light")]
        [SerializeField] private Color lightColor = Color.white;
        [Range(0f, 3f)]
        [SerializeField] private float lightIntensity = 1.2f;

        [Header("Ambient Fill")]
        [SerializeField] private Color ambientColor = new(0.28f, 0.30f, 0.35f, 1f);

        [Header("Camera Backdrop")]
        [SerializeField] private Color backgroundColor = new(0.14f, 0.16f, 0.20f, 1f);

        [Header("Fog")]
        [SerializeField] private bool enableFog = true;
        [SerializeField] private Color fogColor = new(0.14f, 0.16f, 0.20f, 1f);
        [Range(0f, 0.08f)]
        [SerializeField] private float fogDensity = 0.015f;

        [Header("Transition Feel")]
        [Range(0f, 2f)]
        [SerializeField] private float blendDuration = 0.55f;

        public Color LightColor => lightColor;
        public float LightIntensity => lightIntensity;
        public Color AmbientColor => ambientColor;
        public Color BackgroundColor => backgroundColor;
        public bool EnableFog => enableFog;
        public Color FogColor => fogColor;
        public float FogDensity => fogDensity;
        public float BlendDuration => blendDuration;
    }
}

