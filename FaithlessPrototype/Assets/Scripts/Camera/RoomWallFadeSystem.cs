using System.Collections.Generic;
using Faithless.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace Faithless.CameraSystem
{
    /// <summary>
    /// Modular isometric cutaway wall system.
    ///
    /// Supports 3 ways to author walls with ZERO code changes:
    /// 1. Graybox Default (now): Leave everything empty — spawns 4 reusable cube walls.
    /// 2. Global Custom Wall Prefab: Drop your modeled wall prefab into 'customWallPrefab'.
    /// 3. Per-Room Handcrafted Walls: Put FadeableWall components on ANY modeled/textured
    ///    walls inside a room prefab — this system automatically detects them, hides the
    ///    default walls, and restores each wall's exact original textured materials!
    ///
    /// Optimized:
    /// - Zero Update() loops and zero raycasts.
    /// - Runs 1 dot product per wall ONLY when the camera rotates or room changes.
    /// - Swaps sharedMaterials (SRP Batcher friendly, zero material instances created).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomWallFadeSystem : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2;

        [Header("References")]
        [SerializeField] private IsometricCameraController cameraController;
        [Tooltip("Optional — assign so custom FadeableWall objects inside each room prefab are detected automatically.")]
        [SerializeField] private RunProgressionManager progressionManager;

        [Header("Materials")]
        [SerializeField] private Material opaqueMaterial;
        [SerializeField] private Material transparentMaterial;
        [Tooltip("Optional floor-edge outline shown only while a wall is transparent.")]
        [SerializeField] private Material cutawayOutlineMaterial;

        [Header("Optional Custom Wall Prefab (for default 4-wall layout)")]
        [Tooltip("Leave empty for graybox cubes. Drop your own modeled wall prefab here later to replace all 4 default walls.")]
        [SerializeField] private GameObject customWallPrefab;

        [Header("Room Dimensions (matches default 10x10 plane)")]
        [SerializeField] private Vector3 roomCenter = Vector3.zero;
        [SerializeField] private float roomWidth = 10f;
        [SerializeField] private float roomDepth = 10f;
        [SerializeField] private float wallHeight = 3f;
        [SerializeField] private float wallThickness = 0.25f;

        [Header("Fade Behavior")]
        [Tooltip("Lower value (e.g. -0.35) swaps to the fade shader well before the wall enters the fade zone so there is zero pop.")]
        [Range(-0.8f, 0.5f)]
        [SerializeField] private float fadeDotThreshold = -0.35f;

        [SerializeField] private bool hideShadowsWhenFaded = false;
        [SerializeField] private bool showCutawayOutline = false;

        private readonly List<FadeableWall> _defaultWalls = new(4);
        private readonly List<FadeableWall> _activeWalls = new(8);
        private GameObject _defaultWallsRoot;
        private Mesh _northSouthWallMesh;
        private Mesh _eastWestWallMesh;
        private bool _usingRoomCustomWalls;

        private void Awake()
        {
            if (cameraController == null)
            {
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    cameraController = mainCam.GetComponent<IsometricCameraController>();
                }
            }

            if (progressionManager == null)
            {
                progressionManager = FindAnyObjectByType<RunProgressionManager>();
            }

            BuildDefaultWalls();
            UseDefaultWalls();
        }

        private void OnEnable()
        {
            if (cameraController != null)
            {
                cameraController.OnCameraChanged += HandleCameraChanged;
            }

            if (progressionManager != null)
            {
                progressionManager.OnRoomEntered += HandleRoomEntered;
            }

            RefreshCurrentCamera(force: true);
        }

        private void OnDisable()
        {
            if (cameraController != null)
            {
                cameraController.OnCameraChanged -= HandleCameraChanged;
            }

            if (progressionManager != null)
            {
                progressionManager.OnRoomEntered -= HandleRoomEntered;
            }
        }

        private void OnDestroy()
        {
            if (_northSouthWallMesh != null) Destroy(_northSouthWallMesh);
            if (_eastWestWallMesh != null) Destroy(_eastWestWallMesh);
        }

        private void HandleRoomEntered(RoomVisitRecord visit, RoomInstance roomInstance)
        {
            _activeWalls.Clear();

            // Check if this room prefab already contains its own custom modeled FadeableWall(s).
            if (roomInstance != null)
            {
                roomInstance.GetComponentsInChildren(includeInactive: false, _activeWalls);
            }

            if (_activeWalls.Count > 0)
            {
                _usingRoomCustomWalls = true;
                if (_defaultWallsRoot != null) _defaultWallsRoot.SetActive(false);

                for (int i = 0; i < _activeWalls.Count; i++)
                {
                    _activeWalls[i].Initialize(transparentMaterial);
                }
            }
            else
            {
                UseDefaultWalls();
            }

            RefreshCurrentCamera(force: true);
        }

        private void UseDefaultWalls()
        {
            _usingRoomCustomWalls = false;
            _activeWalls.Clear();

            if (_defaultWallsRoot != null) _defaultWallsRoot.SetActive(true);

            for (int i = 0; i < _defaultWalls.Count; i++)
            {
                _activeWalls.Add(_defaultWalls[i]);
            }
        }

        private void HandleCameraChanged(Camera cam)
        {
            UpdateWallVisibility(cam, force: false);
        }

        private void RefreshCurrentCamera(bool force)
        {
            Camera cam = cameraController != null && cameraController.ControlledCamera != null
                ? cameraController.ControlledCamera
                : Camera.main;

            UpdateWallVisibility(cam, force);
        }

        private void BuildDefaultWalls()
        {
            _defaultWallsRoot = new GameObject("DefaultWalls");
            _defaultWallsRoot.transform.SetParent(transform, worldPositionStays: false);

            float halfW = roomWidth * 0.5f;
            float halfD = roomDepth * 0.5f;
            float halfT = wallThickness * 0.5f;
            float midY = roomCenter.y + wallHeight * 0.5f;

            // Exact 45° mitered meshes so adjacent walls meet flush with ZERO overlap, stubs, or corner seams.
            _northSouthWallMesh = CreateMiteredWallMesh("MiteredWall_NS", roomWidth, wallHeight, wallThickness);
            _eastWestWallMesh = Mathf.Approximately(roomWidth, roomDepth)
                ? _northSouthWallMesh
                : CreateMiteredWallMesh("MiteredWall_EW", roomDepth, wallHeight, wallThickness);

            _defaultWalls.Add(CreateDefaultWall(
                "Wall_North",
                new Vector3(roomCenter.x, midY, roomCenter.z + halfD + halfT),
                _northSouthWallMesh,
                Quaternion.identity,
                Vector3.forward));

            _defaultWalls.Add(CreateDefaultWall(
                "Wall_South",
                new Vector3(roomCenter.x, midY, roomCenter.z - halfD - halfT),
                _northSouthWallMesh,
                Quaternion.Euler(0f, 180f, 0f),
                Vector3.forward));

            _defaultWalls.Add(CreateDefaultWall(
                "Wall_East",
                new Vector3(roomCenter.x + halfW + halfT, midY, roomCenter.z),
                _eastWestWallMesh,
                Quaternion.Euler(0f, 90f, 0f),
                Vector3.forward));

            _defaultWalls.Add(CreateDefaultWall(
                "Wall_West",
                new Vector3(roomCenter.x - halfW - halfT, midY, roomCenter.z),
                _eastWestWallMesh,
                Quaternion.Euler(0f, -90f, 0f),
                Vector3.forward));
        }

        private FadeableWall CreateDefaultWall(
            string wallName,
            Vector3 worldPos,
            Mesh miteredMesh,
            Quaternion worldRot,
            Vector3 localOutwardNormal)
        {
            GameObject wallGo;
            if (customWallPrefab != null)
            {
                wallGo = Instantiate(customWallPrefab, _defaultWallsRoot.transform);
                wallGo.name = wallName;
                wallGo.transform.SetPositionAndRotation(worldPos, worldRot);
            }
            else
            {
                wallGo = new GameObject(wallName);
                wallGo.transform.SetParent(_defaultWallsRoot.transform, worldPositionStays: false);
                wallGo.transform.SetPositionAndRotation(worldPos, worldRot);

                MeshFilter mf = wallGo.AddComponent<MeshFilter>();
                mf.sharedMesh = miteredMesh;

                MeshRenderer r = wallGo.AddComponent<MeshRenderer>();
                if (opaqueMaterial != null)
                {
                    r.sharedMaterial = opaqueMaterial;
                }
            }

            SetLayerRecursively(wallGo, IgnoreRaycastLayer);

            if (!wallGo.TryGetComponent(out FadeableWall fadeable))
            {
                fadeable = wallGo.AddComponent<FadeableWall>();
            }
            fadeable.SetLocalOutwardNormal(localOutwardNormal);

            fadeable.Initialize(transparentMaterial);
            return fadeable;
        }

        /// <summary>
        /// Builds a flat-shaded trapezoidal prism with 45° mitered ends so all 4 walls
        /// meet cleanly edge-to-edge with zero overlapping corner stubs or gaps.
        /// Local +Z faces outward from the room center.
        /// </summary>
        private static Mesh CreateMiteredWallMesh(string meshName, float innerLength, float height, float thickness)
        {
            float hi = innerLength * 0.5f;
            float ho = hi + thickness;
            float hy = height * 0.5f;
            float hz = thickness * 0.5f;

            // Inner face (z = -hz) spans [-hi, +hi]; Outer face (z = +hz) spans [-ho, +ho]
            Vector3 ilb = new(-hi, -hy, -hz);
            Vector3 irb = new( hi, -hy, -hz);
            Vector3 irt = new( hi,  hy, -hz);
            Vector3 ilt = new(-hi,  hy, -hz);

            Vector3 olb = new(-ho, -hy,  hz);
            Vector3 orb = new( ho, -hy,  hz);
            Vector3 ort = new( ho,  hy,  hz);
            Vector3 olt = new(-ho,  hy,  hz);

            // 24 vertices (4 per face) for crisp flat normals
            Vector3[] verts =
            {
                // Inner face (-Z)
                ilb, ilt, irt, irb,
                // Outer face (+Z)
                orb, ort, olt, olb,
                // Top face (+Y)
                ilt, olt, ort, irt,
                // Bottom face (-Y)
                olb, ilb, irb, orb,
                // Left miter face (-X, -Z outward)
                olb, olt, ilt, ilb,
                // Right miter face (+X, -Z outward)
                irb, irt, ort, orb
            };

            Vector2[] uvs = new Vector2[24];
            for (int f = 0; f < 6; f++)
            {
                int b = f * 4;
                uvs[b + 0] = new Vector2(0f, 0f);
                uvs[b + 1] = new Vector2(0f, 1f);
                uvs[b + 2] = new Vector2(1f, 1f);
                uvs[b + 3] = new Vector2(1f, 0f);
            }

            int[] tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int b = f * 4;
                int t = f * 6;
                tris[t + 0] = b + 0;
                tris[t + 1] = b + 1;
                tris[t + 2] = b + 2;
                tris[t + 3] = b + 0;
                tris[t + 4] = b + 2;
                tris[t + 5] = b + 3;
            }

            Mesh mesh = new Mesh { name = meshName };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void UpdateWallVisibility(Camera cam, bool force)
        {
            if (cam == null || _activeWalls.Count == 0) return;

            Vector3 pivot = _usingRoomCustomWalls && progressionManager != null && progressionManager.ActiveRoomInstance != null
                ? progressionManager.ActiveRoomInstance.transform.position
                : roomCenter;

            Vector3 toCam = cam.transform.position - pivot;
            toCam.y = 0f;
            float sqrMag = toCam.sqrMagnitude;
            if (sqrMag < 0.0001f) return;
            toCam /= Mathf.Sqrt(sqrMag);

            for (int i = 0; i < _activeWalls.Count; i++)
            {
                FadeableWall wall = _activeWalls[i];
                if (wall == null) continue;

                bool shouldFade = Vector3.Dot(wall.GetWorldOutwardNormal(pivot), toCam) > fadeDotThreshold;
                wall.SetFaded(shouldFade, hideShadowsWhenFaded, showCutawayOutline, force);
            }
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            Transform t = obj.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursively(t.GetChild(i).gameObject, layer);
            }
        }
    }
}
