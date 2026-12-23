using System;
using UnityEngine;

namespace Faithless.Progression
{
    /// <summary>
    /// Reusable clickable 3D doorway representing one exit on a RoomNodeSO.
    /// Works identically with graybox cubes OR custom modeled & textured door prefabs:
    /// - Uncheck 'Tint Door By Reward' to keep your custom door textures completely untouched.
    /// - Optionally assign 'Locked Visual' / 'Unlocked Visual' (chains, bars, glowing runes).
    /// - Optionally assign 'Reward Indicator Renderer' (a separate gem/banner tinted by RewardType).
    /// - Zero Update() cost, zero material duplication (uses MaterialPropertyBlock).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomDoor : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color LockedColor = new(0.32f, 0.32f, 0.35f, 1f);

        [Header("Door Visuals")]
        [Tooltip("Main door renderer (optional if using custom multi-mesh door with Tint Door By Reward OFF).")]
        [SerializeField] private Renderer doorRenderer;

        [Tooltip("Turn ON for graybox cube tinting. Turn OFF for textured 3D door models so textures stay pure.")]
        [SerializeField] private bool tintDoorByReward = true;

        [Tooltip("Optional separate sign/gem/banner tinted by RewardType while keeping the door texture intact.")]
        [SerializeField] private Renderer rewardIndicatorRenderer;

        [Header("Optional Lock / Unlock Visuals")]
        [SerializeField] private GameObject lockedVisual;
        [SerializeField] private GameObject unlockedVisual;

        [Header("Interaction & Label")]
        [SerializeField] private Collider doorCollider;
        [SerializeField] private TextMesh labelText;

        private MaterialPropertyBlock _propertyBlock;
        private GateDefinition _gate;
        private int _exitIndex;
        private bool _isUnlocked;

        public int ExitIndex => _exitIndex;
        public bool IsUnlocked => _isUnlocked;

        /// <summary>Fired when the door locks/unlocks (hook animations, VFX, or audio here later).</summary>
        public event Action<bool> OnLockStateChanged;

        private void Awake()
        {
            if (doorRenderer == null) doorRenderer = GetComponentInChildren<Renderer>();
            if (doorCollider == null) doorCollider = GetComponentInChildren<Collider>();
            if (labelText == null) labelText = GetComponentInChildren<TextMesh>();
        }

        /// <summary>Binds this door to an exit index and gate definition.</summary>
        public void Configure(int exitIndex, GateDefinition gate, bool isUnlocked, Camera labelFaceCamera)
        {
            _exitIndex = exitIndex;
            _gate = gate;

            FaceCamera(labelFaceCamera);
            SetUnlocked(isUnlocked);
        }

        /// <summary>Orients the overhead label toward the camera (called only on enter or camera rotate).</summary>
        public void FaceCamera(Camera labelFaceCamera)
        {
            if (labelFaceCamera == null || labelText == null) return;

            Vector3 toAway = labelText.transform.position - labelFaceCamera.transform.position;
            labelText.transform.rotation = Quaternion.LookRotation(toAway, Vector3.up);
        }

        /// <summary>Locks or unlocks the door, updating collider, visuals, and overhead text.</summary>
        public void SetUnlocked(bool isUnlocked)
        {
            _isUnlocked = isUnlocked;

            if (doorCollider != null)
            {
                doorCollider.enabled = isUnlocked;
            }

            if (lockedVisual != null) lockedVisual.SetActive(!isUnlocked);
            if (unlockedVisual != null) unlockedVisual.SetActive(isUnlocked);

            Color targetColor = isUnlocked ? GetRewardColor(_gate) : LockedColor;

            if (tintDoorByReward && doorRenderer != null)
            {
                ApplyColor(doorRenderer, targetColor);
            }

            if (rewardIndicatorRenderer != null)
            {
                ApplyColor(rewardIndicatorRenderer, targetColor);
            }

            if (labelText != null && _gate != null)
            {
                labelText.text = isUnlocked ? _gate.GateLabel : $"{_gate.GateLabel}\n[LOCKED]";
                labelText.color = isUnlocked ? Color.white : new Color(0.8f, 0.45f, 0.45f, 1f);
            }

            OnLockStateChanged?.Invoke(isUnlocked);
        }

        private void ApplyColor(Renderer target, Color color)
        {
            _propertyBlock ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, color); // URP Lit shader
            _propertyBlock.SetColor(ColorId, color);     // Built-in fallback
            target.SetPropertyBlock(_propertyBlock);
        }

        private static Color GetRewardColor(GateDefinition gate)
        {
            if (gate == null) return Color.white;

            return gate.RewardType switch
            {
                RewardType.Witchbrand => new Color(0.92f, 0.42f, 0.14f, 1f), // Amber (Greedy)
                RewardType.Relic      => new Color(0.95f, 0.62f, 0.15f, 1f), // Gold (Bonus)
                RewardType.Ether      => new Color(0.18f, 0.58f, 0.90f, 1f), // Blue (Safe)
                RewardType.Heal       => new Color(0.20f, 0.72f, 0.92f, 1f), // Cyan (Heal)
                RewardType.Refill     => new Color(0.22f, 0.70f, 0.34f, 1f), // Green (Rest / Stock Up)
                RewardType.Extract    => new Color(0.68f, 0.32f, 0.15f, 1f), // Rust (Extract to Hub)
                _ => gate.Action == GateAction.FinishRun
                    ? new Color(0.85f, 0.24f, 0.24f, 1f)                     // Red (Finish)
                    : new Color(0.85f, 0.85f, 0.85f, 1f)
            };
        }
    }
}
