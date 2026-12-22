using UnityEngine;

namespace Faithless.Progression
{
    /// <summary>
    /// Temporary plug-in listener for testing progression without building Canvas UI,
    /// characters, combat, or 3D doors first.
    ///
    /// Optimized so it does zero string building per frame (labels are rebuilt ONLY
    /// when progression events fire) and is stripped completely from release builds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProgressionDebugUI : MonoBehaviour
    {
        [SerializeField] private RunProgressionManager manager;
        [SerializeField] private bool showDebugPanel = true;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly Rect PanelRect = new(16f, 16f, 340f, 500f);
        private static readonly GUILayoutOption BtnHeight28 = GUILayout.Height(28f);
        private static readonly GUILayoutOption BtnHeight26 = GUILayout.Height(26f);
        private static readonly GUILayoutOption BtnHeight24 = GUILayout.Height(24f);
        private static readonly GUILayoutOption BtnHeight22 = GUILayout.Height(22f);

        private string _lastEventMessage = "Waiting for run start...";
        private string _roomHeaderLabel = string.Empty;
        private string _progressLabel = string.Empty;
        private string _statusLabel = string.Empty;
        private string _pickupsLabel = string.Empty;
        private string _anchorsLabel = string.Empty;
        private string _sampleLootId = string.Empty;
        private string[] _exitLabels = System.Array.Empty<string>();
        private bool _sampleLootCollected;

        private void Awake()
        {
            if (manager == null)
            {
                manager = GetComponent<RunProgressionManager>();
            }
        }

        private void OnEnable()
        {
            if (manager == null) return;

            manager.OnRoomEntered += HandleRoomEntered;
            manager.OnRoomCleared += HandleRoomCleared;
            manager.OnPickupCollected += HandlePickupCollected;
            manager.OnExtractToHub += HandleExtractToHub;
            manager.OnRunEnded += HandleRunEnded;
            manager.OnTutorialCompleted += HandleTutorialCompleted;

            RebuildCachedLabels();
        }

        private void OnDisable()
        {
            if (manager == null) return;

            manager.OnRoomEntered -= HandleRoomEntered;
            manager.OnRoomCleared -= HandleRoomCleared;
            manager.OnPickupCollected -= HandlePickupCollected;
            manager.OnExtractToHub -= HandleExtractToHub;
            manager.OnRunEnded -= HandleRunEnded;
            manager.OnTutorialCompleted -= HandleTutorialCompleted;
        }

        private void HandleRoomEntered(RoomVisitRecord visit, RoomInstance instance)
        {
            _lastEventMessage = $"Entered {visit.Node.DisplayName} (Cleared: {visit.IsCleared})";
            RebuildCachedLabels();
        }

        private void HandleRoomCleared(RoomVisitRecord visit)
        {
            _lastEventMessage = $"Cleared {visit.Node.DisplayName} — exits unlocked!";
            RebuildCachedLabels();
        }

        private void HandlePickupCollected(RoomVisitRecord visit, string pickupId)
        {
            _lastEventMessage = $"Collected '{pickupId}' in {visit.Node.DisplayName}";
            RebuildCachedLabels();
        }

        private void HandleExtractToHub(RoomVisitRecord visit)
        {
            _lastEventMessage = $"Extracted from {visit?.Node?.DisplayName ?? "Run"} — bank loot here!";
        }

        private void HandleRunEnded(RunEndReason reason)
        {
            _lastEventMessage = $"Run ended: {reason}";
        }

        private void HandleTutorialCompleted()
        {
            _lastEventMessage = "Tutorial completed! Future runs skip directly to a random branch.";
            RebuildCachedLabels();
        }

        private void RebuildCachedLabels()
        {
            if (manager == null || manager.CurrentNode == null) return;

            RoomNodeSO node = manager.CurrentNode;
            RoomVisitRecord visit = manager.CurrentVisit;
            RoomInstance instance = manager.ActiveRoomInstance;

            _roomHeaderLabel = $"<b>Room:</b> {node.DisplayName}  ({node.NodeType})";
            _progressLabel = $"Depth: {manager.Depth}  |  Tutorial Done: {(manager.HasCompletedTutorial ? "YES" : "NO")}";
            _statusLabel = visit.IsCleared ? "Status: CLEARED (Exits Open)" : "Status: LOCKED (Combat Active)";
            _pickupsLabel = $"Collected Pickups (this room): {visit.CollectedPickupIds.Count}";

            if (instance != null)
            {
                int p = instance.PlayerSpawnPoints != null ? instance.PlayerSpawnPoints.Count : 0;
                int e = instance.EnemySpawnPoints != null ? instance.EnemySpawnPoints.Count : 0;
                int l = instance.LootSpawnPoints != null ? instance.LootSpawnPoints.Count : 0;
                _anchorsLabel = $"Spawn Anchors  —  Party: {p}  |  Enemies: {e}  |  Loot: {l}";
            }
            else
            {
                _anchorsLabel = "Spawn Anchors  —  Party: 0  |  Enemies: 0  |  Loot: 0";
            }

            _sampleLootId = $"{node.RoomId}_chest_01";
            _sampleLootCollected = manager.HasCollectedPickup(_sampleLootId);

            int exitCount = node.Exits.Count;
            if (_exitLabels.Length != exitCount)
            {
                _exitLabels = new string[exitCount];
            }

            for (int i = 0; i < exitCount; i++)
            {
                GateDefinition gate = node.Exits[i];
                string rewardTag = gate.RewardType == RewardType.None ? string.Empty : $" [{gate.RewardType}]";
                _exitLabels[i] = $"{gate.GateLabel}{rewardTag}  ({gate.Action})";
            }
        }

        private void OnGUI()
        {
            if (!showDebugPanel || manager == null || manager.CurrentNode == null) return;

            RoomVisitRecord visit = manager.CurrentVisit;

            GUILayout.BeginArea(PanelRect, GUI.skin.box);

            GUILayout.Label(_roomHeaderLabel);
            GUILayout.Label(_progressLabel);
            GUILayout.Label(_statusLabel);
            GUILayout.Label(_pickupsLabel);
            GUILayout.Label(_anchorsLabel);

            GUILayout.Space(6f);
            GUILayout.Label(_lastEventMessage);
            GUILayout.Space(8f);

            GUI.enabled = !visit.IsCleared;
            if (GUILayout.Button("Simulate: Defeat Enemies (Clear Room)", BtnHeight26))
            {
                manager.NotifyRoomCleared();
            }

            GUI.enabled = !_sampleLootCollected;
            if (GUILayout.Button(_sampleLootCollected ? "Sample Loot Already Collected" : "Simulate: Collect Loot / Heal", BtnHeight24))
            {
                manager.MarkPickupCollected(_sampleLootId);
            }

            GUILayout.Space(8f);
            GUILayout.Label("<b>Exits:</b>");

            GUI.enabled = visit.IsCleared;
            if (_exitLabels.Length == 0)
            {
                GUILayout.Label("  (No exits configured on this RoomNodeSO)");
            }
            else
            {
                for (int i = 0; i < _exitLabels.Length; i++)
                {
                    if (GUILayout.Button(_exitLabels[i], BtnHeight28))
                    {
                        manager.SelectExit(i);
                    }
                }
            }

            GUILayout.Space(8f);
            GUI.enabled = manager.CanGoBack;
            if (GUILayout.Button("<- Go Back (Preserve State)", BtnHeight26))
            {
                manager.GoBack();
            }

            GUI.enabled = true;
            if (GUILayout.Button("Reset to Hub", BtnHeight24))
            {
                manager.EnterHub(resetHistory: true);
            }

            GUI.enabled = manager.HasCompletedTutorial;
            if (GUILayout.Button("Reset Tutorial Flag (Test 1st Run)", BtnHeight22))
            {
                manager.ResetTutorialFlag();
                _lastEventMessage = "Tutorial flag reset — next run from Hub enters Tutorial.";
                RebuildCachedLabels();
            }

            GUILayout.EndArea();
        }
#endif
    }
}
