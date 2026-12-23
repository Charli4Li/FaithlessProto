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
        [Tooltip("Optional override. Leave BLANK to auto-generate from Action + Reward + Target Node!")]
        [SerializeField] private string gateLabel;

        [Tooltip("What selecting this gate does. ExtractToHub always returns to Hub regardless of Target Node.")]
        [SerializeField] private GateAction action = GateAction.Advance;

        [Tooltip("Preview reward tag displayed on the gate.")]
        [SerializeField] private RewardType rewardType = RewardType.None;

        [Tooltip("Destination room asset (ignored for ExtractToHub and FinishRun).")]
        [SerializeField] private RoomNodeSO targetNode;

        public string GateLabel => string.IsNullOrWhiteSpace(gateLabel) ? BuildAutoLabel() : gateLabel;
        public string RawLabel => gateLabel;
        public GateAction Action => action;
        public RewardType RewardType => rewardType;
        public RoomNodeSO TargetNode => targetNode;

        /// <summary>
        /// Builds a clean label automatically from Action, RewardType, and TargetNode
        /// so designers never have to type labels manually.
        /// </summary>
        public string BuildAutoLabel()
        {
            switch (action)
            {
                case GateAction.ExtractToHub:
                    return "Extract to Hub";

                case GateAction.FinishRun:
                    return "Finish Run";

                case GateAction.StartRun:
                    return targetNode != null ? $"Start: {targetNode.DisplayName}" : "Start Run";

                case GateAction.Advance:
                default:
                    string dest = targetNode != null ? targetNode.DisplayName : "Unassigned";
                    return rewardType != RewardType.None
                        ? $"{rewardType} -> {dest}"
                        : $"To {dest}";
            }
        }

#if UNITY_EDITOR
        public void ClearLabelOverride() => gateLabel = string.Empty;
#endif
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

        [Header("Rules (Auto-set when Node Type changes — override freely)")]
        [Tooltip("True for Hub / Resting Area so exits work immediately. False for Combat/Tutorial/Boss rooms.")]
        [SerializeField] private bool startUnlocked;

        [Tooltip("Whether the player is allowed to go back to the previous room from here.")]
        [SerializeField] private bool allowGoBack = true;

        [SerializeField, HideInInspector] private RoomNodeType lastNodeType = RoomNodeType.Combat;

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
        /// <summary>Clears manual exit label overrides so every door updates automatically.</summary>
        [ContextMenu("Auto-Generate Exit Labels")]
        private void AutoGenerateExitLabels()
        {
            for (int i = 0; i < exits.Count; i++)
            {
                exits[i]?.ClearLabelOverride();
            }
            UnityEditor.EditorUtility.SetDirty(this);
        }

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

            // Auto-apply sensible room rules ONLY when nodeType changes (manual overrides stay intact).
            if (lastNodeType != nodeType)
            {
                ApplyDefaultRulesForType(nodeType);
                lastNodeType = nodeType;
            }

            // Warn in Editor if two exits accidentally point to the exact same destination.
            for (int i = 0; i < exits.Count; i++)
            {
                GateDefinition current = exits[i];
                if (current == null) continue;

                for (int prev = 0; prev < i; prev++)
                {
                    GateDefinition earlier = exits[prev];
                    if (earlier == null) continue;

                    if (earlier.Action == current.Action && earlier.TargetNode == current.TargetNode)
                    {
                        Debug.LogWarning($"[RoomNodeSO] '{name}' has duplicate exits '{earlier.GateLabel}' and '{current.GateLabel}' pointing to the same destination.", this);
                        break;
                    }
                }
            }
        }

        private void ApplyDefaultRulesForType(RoomNodeType type)
        {
            switch (type)
            {
                case RoomNodeType.Hub:
                    startUnlocked = true;
                    allowGoBack = false;
                    break;
                case RoomNodeType.RestingArea:
                    startUnlocked = true;
                    allowGoBack = true;
                    break;
                case RoomNodeType.Tutorial:
                case RoomNodeType.BossArena:
                    startUnlocked = false;
                    allowGoBack = false;
                    break;
                case RoomNodeType.Combat:
                default:
                    startUnlocked = false;
                    allowGoBack = true;
                    break;
            }
        }
#endif
    }
}

