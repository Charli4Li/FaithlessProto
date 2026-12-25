using System.Collections.Generic;
using Faithless.CameraSystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Faithless.Progression
{
    public enum SecondDoorSide
    {
        Right,
        Left
    }

    /// <summary>
    /// Modular plug-in that manages clickable 3D doors for the active room's exits.
    ///
    /// Supports 3 ways to author doors with ZERO code changes:
    /// 1. Graybox Default (now): Pools RoomDoor.prefab and places 1 Front (or Front + Right/Left).
    /// 2. Global Custom Door Prefab: Replace 'Door Prefab' with any modeled/textured door prefab.
    /// 3. Per-Room Handcrafted Doors: Place custom RoomDoor objects directly inside a room prefab —
    ///    DoorSystem automatically detects them, binds your exits, and hides the default pooled doors!
    ///
    /// Optimized:
    /// - Zero Update() loops: uses an InputAction (<Pointer>/press) callback (0% CPU when idle).
    /// - Reuses a tiny door pool for default doors (zero Instantiate/Destroy spikes on room swaps).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DoorSystem : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RunProgressionManager manager;
        [SerializeField] private RoomDoor doorPrefab;
        [SerializeField] private Camera targetCamera;
        [Tooltip("Optional — if assigned, door labels rotate smoothly whenever the camera switches angle.")]
        [SerializeField] private IsometricCameraController cameraController;

        [Header("Automatic Placement (used if RoomInstance has no custom doors or Door Spawn Points)")]
        [Tooltip("Used for the single door (1 exit) and the first door (2 exits).")]
        [SerializeField] private Vector3 frontDoorLocalPos = new(0f, 1.4f, 4.4f);
        [SerializeField] private Vector3 frontDoorLocalEuler = Vector3.zero;

        [Tooltip("Which side the second door appears on when a room has 2 exits.")]
        [SerializeField] private SecondDoorSide secondDoorSide = SecondDoorSide.Right;

        [Tooltip("Keep OFF when using ExtractAltar so Resting Area shows only the Boss door (no confusing second door).")]
        [SerializeField] private bool spawnExtractAsDoor = false;

        [SerializeField] private Vector3 rightDoorLocalPos = new(4.4f, 1.4f, 0f);
        [SerializeField] private Vector3 rightDoorLocalEuler = new(0f, 90f, 0f);

        [SerializeField] private Vector3 leftDoorLocalPos = new(-4.4f, 1.4f, 0f);
        [SerializeField] private Vector3 leftDoorLocalEuler = new(0f, -90f, 0f);

        [Header("Click Raycast")]
        [SerializeField] private LayerMask doorLayerMask = ~0;
        [SerializeField] private float maxRaycastDistance = 120f;

        // Tiny reusable pool for default doors (typically 2 objects total for the whole session).
        private readonly List<RoomDoor> _doorPool = new(2);
        // Tracks whichever doors are currently active (either pooled OR handcrafted inside the room).
        private readonly List<RoomDoor> _activeDoors = new(4);
        private readonly List<RoomDoor> _roomCustomDoors = new(4);
        private InputAction _clickAction;

        private void Awake()
        {
            if (manager == null) manager = GetComponent<RunProgressionManager>();
            if (targetCamera == null) targetCamera = Camera.main;
            if (cameraController == null && targetCamera != null)
            {
                cameraController = targetCamera.GetComponent<IsometricCameraController>();
            }

            // Works with both mouse left-click and touch via Unity's New Input System.
            _clickAction = new InputAction(name: "DoorClick", type: InputActionType.Button, binding: "<Pointer>/press");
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
            HidePooledDoors();
            _activeDoors.Clear();
            _roomCustomDoors.Clear();
        }

        private void HandleRoomEntered(RoomVisitRecord visit, RoomInstance roomInstance)
        {
            HidePooledDoors();
            _activeDoors.Clear();
            _roomCustomDoors.Clear();

            if (visit?.Node == null || roomInstance == null) return;

            IReadOnlyList<GateDefinition> exits = visit.Node.Exits;
            int exitCount = exits.Count;
            if (targetCamera == null) targetCamera = Camera.main;

            // Mode 3: Detect handcrafted RoomDoor objects placed directly inside this room prefab.
            roomInstance.GetComponentsInChildren(includeInactive: true, _roomCustomDoors);
            if (_roomCustomDoors.Count > 0)
            {
                BindRoomCustomDoors(exits, visit.IsCleared, visit.Node.DisplayName);
                return;
            }

            // Modes 1 & 2: Use pooled default (or globally swapped custom) doorPrefab.
            if (exitCount == 0) return;
            if (doorPrefab == null)
            {
                Debug.LogError("[DoorSystem] Door Prefab is not assigned in the Inspector.", this);
                return;
            }

            Transform roomTransform = roomInstance.transform;
            int spawnedSlot = 0;

            for (int i = 0; i < exitCount; i++)
            {
                GateDefinition gate = exits[i];
                if (!spawnExtractAsDoor && gate.Action == GateAction.ExtractToHub)
                {
                    continue;
                }
                if (IsDuplicateDestination(exits, i))
                {
                    Debug.LogWarning($"[DoorSystem] Skipping duplicate exit '{gate.GateLabel}' on '{visit.Node.DisplayName}'.", this);
                    continue;
                }

                GetDoorLocalPose(roomInstance, spawnedSlot, out Vector3 localPos, out Quaternion localRot);

                RoomDoor door = GetOrCreatePooledDoor(spawnedSlot);
                door.transform.SetPositionAndRotation(
                    roomTransform.TransformPoint(localPos),
                    roomTransform.rotation * localRot);

                door.gameObject.SetActive(true);
                door.Configure(i, gate, visit.IsCleared, targetCamera);

                _activeDoors.Add(door);
                spawnedSlot++;
            }
        }

        private void BindRoomCustomDoors(IReadOnlyList<GateDefinition> exits, bool isCleared, string roomName)
        {
            int slot = 0;
            for (int i = 0; i < exits.Count && slot < _roomCustomDoors.Count; i++)
            {
                GateDefinition gate = exits[i];
                if (!spawnExtractAsDoor && gate.Action == GateAction.ExtractToHub)
                {
                    continue;
                }
                if (IsDuplicateDestination(exits, i))
                {
                    Debug.LogWarning($"[DoorSystem] Skipping duplicate exit '{gate.GateLabel}' on '{roomName}'.", this);
                    continue;
                }

                RoomDoor customDoor = _roomCustomDoors[slot];
                customDoor.gameObject.SetActive(true);
                customDoor.Configure(i, gate, isCleared, targetCamera);
                _activeDoors.Add(customDoor);
                slot++;
            }

            // Hide any extra handcrafted doors that have no matching exit on this RoomNodeSO.
            for (int extra = slot; extra < _roomCustomDoors.Count; extra++)
            {
                if (_roomCustomDoors[extra] != null)
                {
                    _roomCustomDoors[extra].gameObject.SetActive(false);
                }
            }
        }

        private RoomDoor GetOrCreatePooledDoor(int slot)
        {
            while (_doorPool.Count <= slot)
            {
                RoomDoor created = Instantiate(doorPrefab, transform);
                created.gameObject.SetActive(false);
                _doorPool.Add(created);
            }
            return _doorPool[slot];
        }

        private void HidePooledDoors()
        {
            for (int i = 0; i < _doorPool.Count; i++)
            {
                if (_doorPool[i] != null && _doorPool[i].gameObject.activeSelf)
                {
                    _doorPool[i].gameObject.SetActive(false);
                }
            }
        }

        private static bool IsDuplicateDestination(IReadOnlyList<GateDefinition> exits, int currentIndex)
        {
            GateDefinition current = exits[currentIndex];
            for (int prev = 0; prev < currentIndex; prev++)
            {
                GateDefinition earlier = exits[prev];
                if (earlier.Action == current.Action && earlier.TargetNode == current.TargetNode)
                {
                    return true;
                }
            }
            return false;
        }

        private void HandleRoomCleared(RoomVisitRecord visit)
        {
            for (int i = 0; i < _activeDoors.Count; i++)
            {
                if (_activeDoors[i] != null)
                {
                    _activeDoors[i].SetUnlocked(true);
                }
            }
        }

        private void HandleCameraChanged(Camera cam)
        {
            for (int i = 0; i < _activeDoors.Count; i++)
            {
                if (_activeDoors[i] != null)
                {
                    _activeDoors[i].FaceCamera(cam);
                }
            }
        }

        private void HandlePointerPressed(InputAction.CallbackContext ctx)
        {
            if (manager == null || _activeDoors.Count == 0) return;

            Pointer pointer = Pointer.current;
            if (pointer == null) return;

            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null) return;

            Vector2 screenPos = pointer.position.ReadValue();
            Ray ray = targetCamera.ScreenPointToRay(screenPos);

            if (Physics.Raycast(ray, out RaycastHit hit, maxRaycastDistance, doorLayerMask, QueryTriggerInteraction.Collide))
            {
                // GetComponentInParent supports multi-part custom door models with child colliders.
                RoomDoor door = hit.collider.GetComponentInParent<RoomDoor>();
                if (door != null && door.IsUnlocked)
                {
                    manager.SelectExit(door.ExitIndex);
                }
            }
        }

        private void GetDoorLocalPose(RoomInstance roomInstance, int index, out Vector3 localPos, out Quaternion localRot)
        {
            IReadOnlyList<Transform> custom = roomInstance.DoorSpawnPoints;
            if (custom != null && index < custom.Count && custom[index] != null)
            {
                localPos = roomInstance.transform.InverseTransformPoint(custom[index].position);
                localRot = Quaternion.Inverse(roomInstance.transform.rotation) * custom[index].rotation;
                return;
            }

            if (index == 0)
            {
                localPos = frontDoorLocalPos;
                localRot = Quaternion.Euler(frontDoorLocalEuler);
                return;
            }

            if (index == 1)
            {
                if (secondDoorSide == SecondDoorSide.Right)
                {
                    localPos = rightDoorLocalPos;
                    localRot = Quaternion.Euler(rightDoorLocalEuler);
                }
                else
                {
                    localPos = leftDoorLocalPos;
                    localRot = Quaternion.Euler(leftDoorLocalEuler);
                }
                return;
            }

            float offsetX = (index - 1) * 2.6f;
            localPos = frontDoorLocalPos + new Vector3(offsetX, 0f, 0f);
            localRot = Quaternion.Euler(frontDoorLocalEuler);
        }
    }
}
