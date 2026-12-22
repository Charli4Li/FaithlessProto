using System;
using System.Collections.Generic;
using UnityEngine;

namespace Faithless.Progression
{
    public enum RoomNodeType
    {
        Hub,
        Tutorial,
        Combat,
        RestingArea,
        BossArena
    }

    public enum GateAction
    {
        Advance,
        StartRun,
        ExtractToHub,
        FinishRun
    }

    public enum RewardType
    {
        None,
        Witchbrand,
        Ether,
        Event,
        Refill,
        Extract,
        Relic,
        Heal
    }

    public enum RunEndReason
    {
        Victory,
        Extracted,
        Defeated,
        Aborted
    }

    /// <summary>
    /// Defines one exit option leaving a room (e.g. Gate A to V2, Extract to Hub).
    /// Using a list lets rooms have 0 (Boss), 1 (Hub), 2 (Combat/Resting), or more exits.
    /// </summary>
    [Serializable]
    public sealed class GateDefinition
    {
        [Tooltip("Text shown on the gate / debug button.")]
        [SerializeField] private string gateLabel = "Exit";

        [Tooltip("What selecting this gate does. ExtractToHub always returns to Hub regardless of Target Node.")]
        [SerializeField] private GateAction action = GateAction.Advance;

        [Tooltip("Preview reward tag displayed on the gate.")]
        [SerializeField] private RewardType rewardType = RewardType.None;

        [Tooltip("Destination room asset (ignored for ExtractToHub and FinishRun).")]
        [SerializeField] private RoomNodeSO targetNode;

        public string GateLabel => gateLabel;
        public GateAction Action => action;
        public RewardType RewardType => rewardType;
        public RoomNodeSO TargetNode => targetNode;
    }

    /// <summary>
    /// Static, read-only room data asset. Create one asset per room via:
    /// Right-click -> Create -> Faithless -> Progression -> Room Node.
    /// Never mutate this asset at runtime; changing state belongs in RoomVisitRecord.
    /// </summary>
    [CreateAssetMenu(menuName = "Faithless/Progression/Room Node", fileName = "Node_NewRoom")]
    public sealed class RoomNodeSO : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Unique ID for save data, analytics, and visited-room tracking.")]
        [SerializeField] private string roomId;

        [Tooltip("Readable name shown in UI.")]
        [SerializeField] private string displayName;

        [SerializeField] private RoomNodeType nodeType = RoomNodeType.Combat;

        [Header("Prefab Contract")]
        [Tooltip("Prefab MUST have a RoomInstance component on its root GameObject.")]
        [SerializeField] private RoomInstance roomPrefab;

        [Header("Rules")]
        [Tooltip("True for Hub / Resting Area so exits work immediately. False for Combat rooms with enemies.")]
        [SerializeField] private bool startUnlocked;

        [Tooltip("Whether the player is allowed to go back to the previous room from here.")]
        [SerializeField] private bool allowGoBack = true;

        [Header("Exits")]
        [SerializeField] private List<GateDefinition> exits = new();

        public string RoomId => roomId;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public RoomNodeType NodeType => nodeType;
        public RoomInstance RoomPrefab => roomPrefab;
        public bool StartUnlocked => startUnlocked;
        public bool AllowGoBack => allowGoBack;
        public IReadOnlyList<GateDefinition> Exits => exits;

#if UNITY_EDITOR
        private void OnValidate()
        {
            // Keep asset authoring frictionless: auto-fill ID and name when first created.
            if (string.IsNullOrWhiteSpace(roomId))
            {
                roomId = name;
            }
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = name;
            }
        }
#endif
    }
}

