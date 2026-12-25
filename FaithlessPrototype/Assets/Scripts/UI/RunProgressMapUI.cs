using System.Collections.Generic;
using Faithless.Progression;
using UnityEngine;

namespace Faithless.UI
{
    /// <summary>
    /// Minimal top-center Run Progress breadcrumb bar (e.g. [V1 ✓] -> [V3 ●] -> [Rest] -> [Boss]).
    /// Zero extra packages needed, zero per-frame allocations: rebuilds the display string ONLY
    /// when progression events fire (OnRoomEntered, OnRoomCleared, OnRunEnded).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RunProgressMapUI : MonoBehaviour
    {
        [SerializeField] private RunProgressionManager manager;
        [SerializeField] private bool showMap = true;

        private readonly List<RoomNodeSO> _historyBuffer = new(8);
        private string _cachedTrail = string.Empty;
        private GUIStyle _barStyle;
        private Rect _barRect;
        private float _lastScreenWidth = -1f;

        private void Awake()
        {
            if (manager == null) manager = FindAnyObjectByType<RunProgressionManager>();
        }

        private void OnEnable()
        {
            if (manager == null) return;

            manager.OnRoomEntered += HandleRoomEntered;
            manager.OnRoomCleared += HandleRoomCleared;
            manager.OnRunEnded += HandleRunEnded;

            RebuildTrail();
        }

        private void OnDisable()
        {
            if (manager == null) return;

            manager.OnRoomEntered -= HandleRoomEntered;
            manager.OnRoomCleared -= HandleRoomCleared;
            manager.OnRunEnded -= HandleRunEnded;
        }

        private void HandleRoomEntered(RoomVisitRecord visit, RoomInstance instance) => RebuildTrail();
        private void HandleRoomCleared(RoomVisitRecord visit) => RebuildTrail();
        private void HandleRunEnded(RunEndReason reason) => RebuildTrail();

        private void RebuildTrail()
        {
            if (manager == null || manager.CurrentNode == null)
            {
                _cachedTrail = string.Empty;
                return;
            }

            RoomNodeSO current = manager.CurrentNode;
            manager.CopyHistoryNodes(_historyBuffer);

            var sb = new System.Text.StringBuilder(96);

            // Visited rooms from this run
            for (int i = 0; i < _historyBuffer.Count; i++)
            {
                sb.Append("<color=#7be495>[");
                sb.Append(ShortLabel(_historyBuffer[i]));
                sb.Append(" ✓]</color>  →  ");
            }

            // Current room (no preview of upcoming rooms — keeps tension & lets doors tease rewards later).
            bool cleared = manager.IsCurrentRoomCleared;
            string currentColor = cleared ? "#b2f2bb" : "#ffd43b";
            sb.Append($"<color={currentColor}><b>[");
            sb.Append(ShortLabel(current));
            sb.Append(cleared ? " ✓]" : " !]");
            sb.Append("</b></color>");

            _cachedTrail = sb.ToString();
        }

        private static string ShortLabel(RoomNodeSO node)
        {
            if (node == null) return "?";
            return node.NodeType switch
            {
                RoomNodeType.Hub => "Hub",
                RoomNodeType.Tutorial => "Tutorial",
                RoomNodeType.RestingArea => "Resting",
                RoomNodeType.BossArena => "Boss",
                _ => node.RoomId
            };
        }

        private void OnGUI()
        {
            if (!showMap || string.IsNullOrEmpty(_cachedTrail)) return;

            if (_barStyle == null)
            {
                _barStyle = new GUIStyle(GUI.skin.box)
                {
                    richText = true,
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(14, 14, 6, 6)
                };
            }

            if (!Mathf.Approximately(_lastScreenWidth, Screen.width))
            {
                _lastScreenWidth = Screen.width;
                float barWidth = Mathf.Min(640f, Screen.width - 40f);
                _barRect = new Rect((Screen.width - barWidth) * 0.5f, 12f, barWidth, 34f);
            }

            GUI.Box(_barRect, _cachedTrail, _barStyle);
        }
    }
}
