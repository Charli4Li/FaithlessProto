using System.Collections.Generic;
using UnityEngine;

namespace Faithless.Progression
{
    /// <summary>
    /// Prefab contract attached to the root GameObject of every room prefab
    /// (Hub, Combat v1/v2/v3, Resting Area, Boss Arena).
    ///
    /// Keeps RunProgressionManager decoupled from characters, enemies, and loot:
    /// future systems (PartySpawner, EncounterManager, LootSpawner) read these
    /// spawn anchors when OnRoomEntered fires.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomInstance : MonoBehaviour
    {
        [Header("Spawn Anchors (Optional — leave empty while grayboxing)")]
        [Tooltip("Deployment spots for controllable party characters (3-4 hexes on SW side).")]
        [SerializeField] private Transform[] playerSpawnPoints;

        [Tooltip("Spawn spots for enemies in this encounter.")]
        [SerializeField] private Transform[] enemySpawnPoints;

        [Tooltip("Spawn spots for loot chests, Ether pickups, or healing items.")]
        [SerializeField] private Transform[] lootSpawnPoints;

        [Tooltip("Optional custom doorway positions. Leave empty to use DoorSystem's automatic Front / Right placement.")]
        [SerializeField] private Transform[] doorSpawnPoints;

        public IReadOnlyList<Transform> PlayerSpawnPoints => playerSpawnPoints;
        public IReadOnlyList<Transform> EnemySpawnPoints => enemySpawnPoints;
        public IReadOnlyList<Transform> LootSpawnPoints => lootSpawnPoints;
        public IReadOnlyList<Transform> DoorSpawnPoints => doorSpawnPoints;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            DrawAnchorGizmos(playerSpawnPoints, new Color(0.15f, 0.85f, 1f, 0.9f), 0.35f); // Cyan = Party
            DrawAnchorGizmos(enemySpawnPoints, new Color(1f, 0.25f, 0.25f, 0.9f), 0.35f);  // Red = Enemies
            DrawAnchorGizmos(lootSpawnPoints, new Color(1f, 0.85f, 0.15f, 0.9f), 0.28f);   // Yellow = Loot/Heal
            DrawAnchorGizmos(doorSpawnPoints, new Color(0.25f, 1f, 0.45f, 0.9f), 0.45f);   // Green = Custom Doors
        }

        private static void DrawAnchorGizmos(Transform[] points, Color color, float radius)
        {
            if (points == null) return;

            Gizmos.color = color;
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i] == null) continue;
                Gizmos.DrawWireSphere(points[i].position, radius);
                Gizmos.DrawLine(points[i].position, points[i].position + points[i].forward * (radius * 1.6f));
            }
        }
#endif
    }
}

