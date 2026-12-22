using UnityEngine;

namespace Faithless.Progression
{
    /// <summary>
    /// Temporary plug-in listener for testing progression without building Canvas UI,
    /// characters, combat, or 3D doors first.
    ///
    /// Notice it ONLY talks to RunProgressionManager through its public API and events.
    /// Remove this single component once your real HUD, party, and doors are in place.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProgressionDebugUI : MonoBehaviour
    {
        [SerializeField] private RunProgressionManager manager;
        [SerializeField] private bool showDebugPanel = true;

        private string _lastEventMessage = "Waiting for run start...";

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
        }

        private void HandleRoomCleared(RoomVisitRecord visit)
        {
            _lastEventMessage = $"Cleared {visit.Node.DisplayName} — exits unlocked!";
        }

        private void HandlePickupCollected(RoomVisitRecord visit, string pickupId)
        {
            _lastEventMessage = $"Collected '{pickupId}' in {visit.Node.DisplayName}";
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
        }

        private void OnGUI()
        {
            if (!showDebugPanel || manager == null || manager.CurrentNode == null) return;

            RoomNodeSO node = manager.CurrentNode;
            RoomVisitRecord visit = manager.CurrentVisit;
            RoomInstance instance = manager.ActiveRoomInstance;

            const float width = 340f;
            GUILayout.BeginArea(new Rect(16, 16, width, 500), GUI.skin.box);

            GUILayout.Label($"<b>Room:</b> {node.DisplayName}  ({node.NodeType})");
            GUILayout.Label($"Depth: {manager.Depth}  |  Tutorial Done: {(manager.HasCompletedTutorial ? "YES" : "NO")}");
            GUILayout.Label($"Status: {(visit.IsCleared ? "CLEARED (Exits Open)" : "LOCKED (Combat Active)")}");
            GUILayout.Label($"Collected Pickups (this room): {visit.CollectedPickupIds.Count}");

            if (instance != null)
            {
                int p = instance.PlayerSpawnPoints != null ? instance.PlayerSpawnPoints.Count : 0;
                int e = instance.EnemySpawnPoints != null ? instance.EnemySpawnPoints.Count : 0;
                int l = instance.LootSpawnPoints != null ? instance.LootSpawnPoints.Count : 0;
                GUILayout.Label($"Spawn Anchors  —  Party: {p}  |  Enemies: {e}  |  Loot: {l}");
            }

            GUILayout.Space(6);
            GUILayout.Label($"<i>{_lastEventMessage}</i>");
            GUILayout.Space(8);

            // Simulate combat clear
            GUI.enabled = !visit.IsCleared;
            if (GUILayout.Button("Simulate: Defeat Enemies (Clear Room)", GUILayout.Height(26)))
            {
                manager.NotifyRoomCleared();
            }

            // Simulate collecting a loot chest / healing item
            GUI.enabled = true;
            string sampleLootId = $"{node.RoomId}_chest_01";
            bool alreadyLooted = manager.HasCollectedPickup(sampleLootId);
            GUI.enabled = !alreadyLooted;
            if (GUILayout.Button(alreadyLooted ? "Sample Loot Already Collected" : "Simulate: Collect Loot / Heal", GUILayout.Height(24)))
            {
                manager.MarkPickupCollected(sampleLootId);
            }

            GUILayout.Space(8);
            GUILayout.Label("<b>Exits:</b>");

            GUI.enabled = visit.IsCleared;
            if (node.Exits.Count == 0)
            {
                GUILayout.Label("  (No exits configured on this RoomNodeSO)");
            }
            else
            {
                for (int i = 0; i < node.Exits.Count; i++)
                {
                    GateDefinition gate = node.Exits[i];
                    string rewardTag = gate.RewardType == RewardType.None ? "" : $" [{gate.RewardType}]";
                    string label = $"{gate.GateLabel}{rewardTag}  ({gate.Action})";
                    if (GUILayout.Button(label, GUILayout.Height(28)))
                    {
                        manager.SelectExit(i);
                    }
                }
            }

            GUILayout.Space(8);
            GUI.enabled = manager.CanGoBack;
            if (GUILayout.Button("<- Go Back (Preserve State)", GUILayout.Height(26)))
            {
                manager.GoBack();
            }

            GUI.enabled = true;
            if (GUILayout.Button("Reset to Hub", GUILayout.Height(24)))
            {
                manager.EnterHub(resetHistory: true);
            }

            GUI.enabled = manager.HasCompletedTutorial;
            if (GUILayout.Button("Reset Tutorial Flag (Test 1st Run)", GUILayout.Height(22)))
            {
                manager.ResetTutorialFlag();
                _lastEventMessage = "Tutorial flag reset — next run from Hub enters Tutorial.";
            }

            GUILayout.EndArea();
        }
    }
}

