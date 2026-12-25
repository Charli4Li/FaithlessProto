using System;
using System.Collections.Generic;
using UnityEngine;

namespace Faithless.Progression
{
    /// <summary>
    /// Mutable runtime record for one room visit.
    /// Lives only in memory (never inside a ScriptableObject) so going back
    /// preserves whether enemies were defeated and which loot/healing items were taken.
    /// </summary>
    public sealed class RoomVisitRecord
    {
        private readonly HashSet<string> _collectedPickupIds = new();

        public RoomNodeSO Node { get; }
        public bool IsCleared { get; set; }
        public IReadOnlyCollection<string> CollectedPickupIds => _collectedPickupIds;

        public RoomVisitRecord(RoomNodeSO node)
        {
            Node = node;
            IsCleared = node.StartUnlocked;
        }

        public bool HasCollected(string pickupId) =>
            !string.IsNullOrEmpty(pickupId) && _collectedPickupIds.Contains(pickupId);

        public bool MarkCollected(string pickupId) =>
            !string.IsNullOrEmpty(pickupId) && _collectedPickupIds.Add(pickupId);
    }

    /// <summary>
    /// Optional plug-in seam for room transitions (fade to black, iris wipe, dissolve, etc.).
    /// No transition is implemented yet — when you decide on one later, implement this interface
    /// and call RunProgressionManager.SetTransition(this). Call swapRoom() while hidden and
    /// onComplete() when the transition finishes.
    /// </summary>
    public interface IRoomTransition
    {
        void Execute(Action swapRoom, Action onComplete);
    }

    /// <summary>
    /// Core room progression orchestrator.
    /// Intentionally knows nothing about player stats, enemy AI, loot effects, or UI.
    /// Those systems subscribe to the events below (PartySpawner, CombatManager,
    /// LootSystem, AudioManager, FadeTransition, SaveSystem, etc.).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RunProgressionManager : MonoBehaviour
    {
        [Header("Graph Entry")]
        [Tooltip("Starting Hub asset (e.g. Node_Hub).")]
        [SerializeField] private RoomNodeSO hubNode;

        [Header("Run Entry Rules")]
        [Tooltip("Entered ONCE on the player's very first run from Hub. Leave empty to skip tutorial.")]
        [SerializeField] private RoomNodeSO tutorialNode;

        [Tooltip("Randomly chosen starting room after Tutorial (first run) or directly from Hub (subsequent runs).")]
        [SerializeField] private List<RoomNodeSO> startingBranchPool = new();

        [Header("Scene Wiring")]
        [Tooltip("Empty transform under which room prefabs are spawned and destroyed.")]
        [SerializeField] private Transform roomContainer;

        [SerializeField] private bool startInHubOnPlay = true;

        private readonly Stack<RoomVisitRecord> _history = new();
        private readonly List<int> _branchShuffleBag = new(3);
        private int _lastStartBranchIndex = -1;
        private RoomInstance _activeRoomInstance;
        private IRoomTransition _transition;
        private bool _isTransitioning;

        public RoomVisitRecord CurrentVisit { get; private set; }
        public RoomNodeSO CurrentNode => CurrentVisit?.Node;
        public RoomInstance ActiveRoomInstance => _activeRoomInstance;
        public bool IsCurrentRoomCleared => CurrentVisit != null && CurrentVisit.IsCleared;
        public bool HasCompletedTutorial { get; private set; }
        public int Depth => _history.Count;

        public bool CanGoBack =>
            !_isTransitioning &&
            _history.Count > 0 &&
            CurrentNode != null &&
            CurrentNode.AllowGoBack;

        // --- Plug-in Events (Future systems subscribe here) ---
        /// <summary>Fired right before the previous room is destroyed.</summary>
        public event Action<RoomNodeSO> OnRoomLoading;

        /// <summary>Fired after the new room prefab is spawned. Spawn party/enemies/loot here.</summary>
        public event Action<RoomVisitRecord, RoomInstance> OnRoomEntered;

        /// <summary>Fired when the current room becomes cleared and exits unlock.</summary>
        public event Action<RoomVisitRecord> OnRoomCleared;

        /// <summary>Fired when a loot chest or healing item ID is marked collected in this room.</summary>
        public event Action<RoomVisitRecord, string> OnPickupCollected;

        /// <summary>Fired before history resets on extraction so loot/Codex/Ether can be banked.</summary>
        public event Action<RoomVisitRecord> OnExtractToHub;

        /// <summary>Fired when a run ends (Victory, Extracted, Defeated, Aborted).</summary>
        public event Action<RunEndReason> OnRunEnded;

        /// <summary>Fired once when the player finishes the Tutorial and unlocks random branch entry.</summary>
        public event Action OnTutorialCompleted;

        private void Start()
        {
            if (startInHubOnPlay && hubNode != null)
            {
                ReturnToHub();
            }
            else if (startInHubOnPlay)
            {
                Debug.LogError("[RunProgressionManager] Hub Node is not assigned in the Inspector.", this);
            }
        }

        private void ReturnToHub()
        {
            if (hubNode == null)
            {
                Debug.LogError("[RunProgressionManager] Cannot enter Hub: hubNode is null.", this);
                return;
            }

            _history.Clear();
            LoadVisit(new RoomVisitRecord(hubNode), pushCurrentToHistory: false);
        }

        /// <summary>
        /// Attempts to leave the current room through exits[exitIndex].
        /// Locked rooms cannot be exited until NotifyRoomCleared() is called.
        /// </summary>
        public bool SelectExit(int exitIndex)
        {
            if (_isTransitioning || CurrentVisit == null) return false;

            if (!CurrentVisit.IsCleared)
            {
                Debug.LogWarning($"[RunProgressionManager] '{CurrentNode.DisplayName}' is not cleared yet. Exits are locked.", this);
                return false;
            }

            IReadOnlyList<GateDefinition> exits = CurrentNode.Exits;
            if (exitIndex < 0 || exitIndex >= exits.Count)
            {
                Debug.LogError($"[RunProgressionManager] Invalid exit index {exitIndex} on '{CurrentNode.DisplayName}'.", this);
                return false;
            }

            GateDefinition gate = exits[exitIndex];
            switch (gate.Action)
            {
                case GateAction.ExtractToHub:
                    ExtractToHub();
                    return true;

                case GateAction.FinishRun:
                    OnRunEnded?.Invoke(RunEndReason.Victory);
                    ReturnToHub();
                    return true;

                case GateAction.StartRun:
                    return HandleStartRunGate(gate);

                case GateAction.Advance:
                    if (gate.TargetNode == null)
                    {
                        Debug.LogError($"[RunProgressionManager] Gate '{gate.GateLabel}' on '{CurrentNode.DisplayName}' has no Target Node assigned.", this);
                        return false;
                    }
                    LoadVisit(new RoomVisitRecord(gate.TargetNode), pushCurrentToHistory: true);
                    return true;

                default:
                    Debug.LogError($"[RunProgressionManager] Unhandled GateAction: {gate.Action}", this);
                    return false;
            }
        }

        /// <summary>Call when the room's encounter/objective finishes (e.g. all enemies defeated).</summary>
        public void NotifyRoomCleared()
        {
            if (CurrentVisit == null || CurrentVisit.IsCleared) return;

            CurrentVisit.IsCleared = true;
            OnRoomCleared?.Invoke(CurrentVisit);
        }

        /// <summary>Records that a loot chest or healing item in the current room was collected.</summary>
        public bool MarkPickupCollected(string pickupId)
        {
            if (CurrentVisit == null) return false;
            if (!CurrentVisit.MarkCollected(pickupId)) return false;

            OnPickupCollected?.Invoke(CurrentVisit, pickupId);
            return true;
        }

        public bool HasCollectedPickup(string pickupId) =>
            CurrentVisit != null && CurrentVisit.HasCollected(pickupId);

        /// <summary>Pops the previous room visit from history, preserving cleared & loot state.</summary>
        public bool GoBack()
        {
            if (!CanGoBack) return false;

            RoomVisitRecord previous = _history.Pop();
            LoadVisit(previous, pushCurrentToHistory: false);
            return true;
        }

        /// <summary>Banks loot via OnExtractToHub, clears run history, and returns directly to Hub.</summary>
        public void ExtractToHub()
        {
            if (_isTransitioning) return;

            OnExtractToHub?.Invoke(CurrentVisit);
            OnRunEnded?.Invoke(RunEndReason.Extracted);
            ReturnToHub();
        }

        /// <summary>Resets the tutorial completion flag (useful for testing first-time onboarding).</summary>
        public void ResetTutorialFlag()
        {
            HasCompletedTutorial = false;
        }

        private bool HandleStartRunGate(GateDefinition gate)
        {
            // First time leaving Hub: route to Tutorial if assigned.
            if (CurrentNode == hubNode && !HasCompletedTutorial && tutorialNode != null)
            {
                LoadVisit(new RoomVisitRecord(tutorialNode), pushCurrentToHistory: false);
                return true;
            }

            // Finishing Tutorial marks it complete so future Hub runs skip straight to a random branch.
            if (tutorialNode != null && CurrentNode == tutorialNode && !HasCompletedTutorial)
            {
                HasCompletedTutorial = true;
                OnTutorialCompleted?.Invoke();
            }

            RoomNodeSO nextStart = PickRandomStartBranch() ?? gate.TargetNode;
            if (nextStart == null)
            {
                Debug.LogError("[RunProgressionManager] Starting Branch Pool is empty and gate has no Target Node fallback.", this);
                return false;
            }

            LoadVisit(new RoomVisitRecord(nextStart), pushCurrentToHistory: false);
            return true;
        }

        /// <summary>
        /// Copies visited history in chronological order (oldest -> most recent) with zero heap allocations.
        /// Used by RunProgressMapUI and future minimap/breadcrumb displays.
        /// </summary>
        public void CopyHistoryNodes(List<RoomNodeSO> destination)
        {
            if (destination == null) return;
            destination.Clear();

            foreach (RoomVisitRecord record in _history)
            {
                if (record?.Node != null)
                {
                    destination.Add(record.Node);
                }
            }

            // Stack enumerates top-to-bottom (newest -> oldest), so reverse in place.
            destination.Reverse();
        }

        private RoomNodeSO PickRandomStartBranch()
        {
            if (startingBranchPool == null || startingBranchPool.Count == 0) return null;

            // Shuffle-bag pick: visits every valid branch once before repeating, and avoids
            // immediate back-to-back repeats across bag refills. Zero heap allocations.
            if (_branchShuffleBag.Count == 0)
            {
                for (int i = 0; i < startingBranchPool.Count; i++)
                {
                    if (startingBranchPool[i] != null)
                    {
                        _branchShuffleBag.Add(i);
                    }
                }

                if (_branchShuffleBag.Count == 0) return null;
            }

            int bagPick = UnityEngine.Random.Range(0, _branchShuffleBag.Count);
            int poolIndex = _branchShuffleBag[bagPick];

            // If a freshly refilled bag picked the exact same branch as last run, shift by 1.
            if (_branchShuffleBag.Count > 1 && poolIndex == _lastStartBranchIndex)
            {
                bagPick = (bagPick + 1) % _branchShuffleBag.Count;
                poolIndex = _branchShuffleBag[bagPick];
            }

            // O(1) swap-remove from the bag
            int lastBagIndex = _branchShuffleBag.Count - 1;
            _branchShuffleBag[bagPick] = _branchShuffleBag[lastBagIndex];
            _branchShuffleBag.RemoveAt(lastBagIndex);

            _lastStartBranchIndex = poolIndex;
            return startingBranchPool[poolIndex];
        }

        /// <summary>
        /// Plugs in (or clears with null) a custom room transition without modifying this manager.
        /// When null, rooms swap instantaneously with zero overhead.
        /// </summary>
        public void SetTransition(IRoomTransition transition)
        {
            _transition = transition;
        }

        private void LoadVisit(RoomVisitRecord nextVisit, bool pushCurrentToHistory)
        {
            if (nextVisit?.Node == null || nextVisit.Node.RoomPrefab == null)
            {
                Debug.LogError("[RunProgressionManager] Target room node or its Room Prefab is missing.", this);
                return;
            }

            _isTransitioning = true;
            OnRoomLoading?.Invoke(nextVisit.Node);

            if (_transition == null)
            {
                // Instant zero-overhead swap when no transition system is plugged in.
                try
                {
                    PerformRoomSwap(nextVisit, pushCurrentToHistory);
                }
                finally
                {
                    _isTransitioning = false;
                }
                return;
            }

            _transition.Execute(
                swapRoom: () => PerformRoomSwap(nextVisit, pushCurrentToHistory),
                onComplete: () => _isTransitioning = false);
        }

        private void PerformRoomSwap(RoomVisitRecord nextVisit, bool pushCurrentToHistory)
        {
            if (pushCurrentToHistory && CurrentVisit != null)
            {
                _history.Push(CurrentVisit);
            }

            if (_activeRoomInstance != null)
            {
                Destroy(_activeRoomInstance.gameObject);
                _activeRoomInstance = null;
            }

            Transform parent = roomContainer != null ? roomContainer : transform;
            _activeRoomInstance = Instantiate(nextVisit.Node.RoomPrefab, parent);
            _activeRoomInstance.transform.localPosition = Vector3.zero;
            _activeRoomInstance.transform.localRotation = Quaternion.identity;

            CurrentVisit = nextVisit;
            OnRoomEntered?.Invoke(CurrentVisit, _activeRoomInstance);
        }
    }
}

