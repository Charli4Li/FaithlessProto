using Faithless.CameraSystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Faithless.Progression
{
    /// <summary>
    /// Visually distinct Extraction Altar / Beacon for Resting Areas (keeps "Extract to Hub"
    /// unmistakable from the forward Boss door so players never click the wrong one).
    ///
    /// - Reuses a single pooled altar instance across the entire session (zero Instantiate/Destroy).
    /// - Zero Update() loops: reacts to OnRoomEntered, OnRoomLoading, OnRoomCleared,
    ///   OnCameraChanged, and New Input System (<Pointer>/press).
    /// - Art-swap ready: replace the altar prefab with your modeled Surface Lift / Shrine /
    ///   Bone Lantern later with zero code changes!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExtractAltar : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RunProgressionManager manager;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private IsometricCameraController cameraController;

        [Header("Placement & Visuals")]
        [Tooltip("Optional custom modeled altar prefab. Leave empty for clean placeholder pedestal & beacon.")]
        [SerializeField] private GameObject customAltarPrefab;
        [SerializeField] private Vector3 localPositionInRoom = new(-2.8f, 0f, 1.8f);
        [SerializeField] private Material pedestalMaterial;
        [SerializeField] private Material beaconMaterial;
        [SerializeField] private LayerMask clickLayerMask = ~0;
        [SerializeField] private float maxRaycastDistance = 120f;

        private GameObject _altarInstance;
        private TextMesh _labelText;
        private Collider _altarCollider;
        private InputAction _clickAction;
        private bool _isActiveInRoom;
        private bool _isUnlocked;

        private void Awake()
        {
            if (manager == null) manager = GetComponent<RunProgressionManager>();
            if (targetCamera == null) targetCamera = Camera.main;
            if (cameraController == null && targetCamera != null)
            {
                cameraController = targetCamera.GetComponent<IsometricCameraController>();
            }

            _clickAction = new InputAction(name: "ExtractAltarClick", type: InputActionType.Button, binding: "<Pointer>/press");
            BuildAltarInstance();
        }

        private void OnEnable()
        {
            if (manager != null)
            {
                manager.OnRoomLoading += HandleRoomLoading;
                manager.OnRoomEntered += HandleRoomEntered;
                manager.OnRoomCleared += HandleRoomCleared;
            }

            if (cameraController != null)
            {
                cameraController.OnCameraChanged += HandleCameraChanged;
            }

            if (_clickAction != null)
            {
                _clickAction.performed += HandlePointerPressed;
                _clickAction.Enable();
            }
        }

        private void OnDisable()
        {
            if (manager != null)
            {
                manager.OnRoomLoading -= HandleRoomLoading;
                manager.OnRoomEntered -= HandleRoomEntered;
                manager.OnRoomCleared -= HandleRoomCleared;
            }

            if (cameraController != null)
            {
                cameraController.OnCameraChanged -= HandleCameraChanged;
            }

            if (_clickAction != null)
            {
                _clickAction.performed -= HandlePointerPressed;
                _clickAction.Disable();
            }
        }

        private void OnDestroy()
        {
            _clickAction?.Dispose();
        }

        private void HandleRoomLoading(RoomNodeSO nextNode)
        {
            SetAltarVisible(false);
        }

        private void HandleRoomEntered(RoomVisitRecord visit, RoomInstance roomInstance)
        {
            if (visit?.Node == null || roomInstance == null || !HasExtractExit(visit.Node))
            {
                SetAltarVisible(false);
                return;
            }

            _altarInstance.transform.position = roomInstance.transform.TransformPoint(localPositionInRoom);
            _altarInstance.transform.rotation = roomInstance.transform.rotation;

            SetAltarVisible(true);
            SetUnlocked(visit.IsCleared);
            FaceCamera(targetCamera != null ? targetCamera : Camera.main);
        }

        private void HandleRoomCleared(RoomVisitRecord visit)
        {
            if (_isActiveInRoom)
            {
                SetUnlocked(true);
            }
        }

        private void HandleCameraChanged(Camera cam)
        {
            if (_isActiveInRoom)
            {
                FaceCamera(cam);
            }
        }

        private void HandlePointerPressed(InputAction.CallbackContext ctx)
        {
            if (!_isActiveInRoom || !_isUnlocked || manager == null || _altarInstance == null) return;

            Pointer pointer = Pointer.current;
            if (pointer == null) return;

            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null) return;

            Ray ray = cam.ScreenPointToRay(pointer.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, maxRaycastDistance, clickLayerMask, QueryTriggerInteraction.Collide))
            {
                if (hit.collider.transform.IsChildOf(_altarInstance.transform) || hit.collider.gameObject == _altarInstance)
                {
                    manager.ExtractToHub();
                }
            }
        }

        private void SetAltarVisible(bool visible)
        {
            _isActiveInRoom = visible;
            if (_altarInstance != null && _altarInstance.activeSelf != visible)
            {
                _altarInstance.SetActive(visible);
            }
        }

        private void SetUnlocked(bool unlocked)
        {
            _isUnlocked = unlocked;
            if (_altarCollider != null) _altarCollider.enabled = unlocked;
            if (_labelText != null)
            {
                _labelText.text = unlocked ? "Extract to Hub\n(Keep Loot)" : "Extract to Hub\n[LOCKED]";
                _labelText.color = unlocked ? new Color(1f, 0.86f, 0.45f, 1f) : new Color(0.75f, 0.45f, 0.45f, 1f);
            }
        }

        private void FaceCamera(Camera cam)
        {
            if (cam == null || _labelText == null) return;
            Vector3 toAway = _labelText.transform.position - cam.transform.position;
            _labelText.transform.rotation = Quaternion.LookRotation(toAway, Vector3.up);
        }

        private static bool HasExtractExit(RoomNodeSO node)
        {
            var exits = node.Exits;
            for (int i = 0; i < exits.Count; i++)
            {
                if (exits[i].Action == GateAction.ExtractToHub) return true;
            }
            return false;
        }

        private void BuildAltarInstance()
        {
            if (customAltarPrefab != null)
            {
                _altarInstance = Instantiate(customAltarPrefab, transform);
                _altarInstance.name = "ExtractAltar_Instance";
                _altarCollider = _altarInstance.GetComponentInChildren<Collider>();
                _labelText = _altarInstance.GetComponentInChildren<TextMesh>();
                _altarInstance.SetActive(false);
                return;
            }

            // Clean graybox placeholder: stone pedestal + amber/rust beacon crystal + floating label.
            _altarInstance = new GameObject("ExtractAltar_Instance");
            _altarInstance.transform.SetParent(transform, worldPositionStays: false);

            GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "Pedestal";
            pedestal.transform.SetParent(_altarInstance.transform, worldPositionStays: false);
            pedestal.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            pedestal.transform.localScale = new Vector3(1.2f, 0.45f, 1.2f);
            if (pedestalMaterial != null) pedestal.GetComponent<Renderer>().sharedMaterial = pedestalMaterial;

            GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crystal.name = "BeaconCrystal";
            crystal.transform.SetParent(_altarInstance.transform, worldPositionStays: false);
            crystal.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            crystal.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            crystal.transform.localScale = new Vector3(0.55f, 0.55f, 0.55f);
            if (beaconMaterial != null) crystal.GetComponent<Renderer>().sharedMaterial = beaconMaterial;
            if (crystal.TryGetComponent(out Collider crystalCol)) Destroy(crystalCol);

            // Single clean BoxCollider covering the whole altar for effortless clicking.
            BoxCollider clickCol = _altarInstance.AddComponent<BoxCollider>();
            clickCol.center = new Vector3(0f, 1.0f, 0f);
            clickCol.size = new Vector3(1.5f, 2.0f, 1.5f);
            _altarCollider = clickCol;
            if (pedestal.TryGetComponent(out Collider pedCol)) Destroy(pedCol);

            GameObject labelGo = new GameObject("Label");
            labelGo.transform.SetParent(_altarInstance.transform, worldPositionStays: false);
            labelGo.transform.localPosition = new Vector3(0f, 2.45f, 0f);
            labelGo.transform.localScale = new Vector3(0.14f, 0.14f, 0.14f);
            _labelText = labelGo.AddComponent<TextMesh>();
            _labelText.anchor = TextAnchor.MiddleCenter;
            _labelText.alignment = TextAlignment.Center;
            _labelText.fontSize = 26;
            _labelText.fontStyle = FontStyle.Bold;
            _labelText.text = "Extract to Hub\n(Keep Loot)";

            _altarInstance.SetActive(false);
        }
    }
}

