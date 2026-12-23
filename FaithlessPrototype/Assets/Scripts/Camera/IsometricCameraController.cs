using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Faithless.CameraSystem
{
    /// <summary>
    /// Modular 4-angle isometric camera controller.
    /// Orbiting is strictly math-driven around a focus point/target using the 4
    /// classic isometric yaw angles (45, 135, 225, 315 degrees).
    ///
    /// Optimized:
    /// - Uses New Input System callbacks (Q / E) instead of polling Update().
    /// - LateUpdate() returns immediately when idle (no trig, no Transform writes).
    /// - Works with both Perspective and Orthographic cameras.
    /// - Exposes RotateLeft(), RotateRight(), SetAngleIndex(int), and OnCameraChanged
    ///   so UI buttons or world labels can plug in with zero coupling.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class IsometricCameraController : MonoBehaviour
    {
        private static readonly float[] IsometricYaws = { 45f, 135f, 225f, 315f };

        [Header("Focus Target")]
        [Tooltip("Optional moving target (e.g. active character). Leave empty to orbit Focus Point.")]
        [SerializeField] private Transform focusTarget;

        [Tooltip("World point orbited when Focus Target is empty (room center is usually 0, 0, 0).")]
        [SerializeField] private Vector3 focusPoint = Vector3.zero;

        [Header("Isometric Framing")]
        [Tooltip("35.264 = true mathematical isometric. 40-45 = classic tactical 3/4 view.")]
        [Range(20f, 65f)]
        [SerializeField] private float pitch = 42f;

        [Tooltip("Distance from the focus point along the isometric view ray.")]
        [Min(4f)]
        [SerializeField] private float distance = 14f;

        [Tooltip("Starting angle index: 0=45° (NE), 1=135° (SE), 2=225° (SW), 3=315° (NW).")]
        [Range(0, 3)]
        [SerializeField] private int startingAngleIndex = 0;

        [Header("Rotation Feel")]
        [Tooltip("Duration (seconds) for one smooth 90-degree eased rotation.")]
        [Range(0.2f, 2f)]
        [SerializeField] private float rotationDuration = 0.75f;

        [Tooltip("Extra wait time (seconds) after a rotation finishes before another rotation is allowed.")]
        [Range(0f, 1.5f)]
        [SerializeField] private float rotationCooldown = 0.15f;

        [Header("Input")]
        [SerializeField] private bool enableKeyboardRotation = true;

        private Camera _camera;
        private InputAction _rotateLeftAction;
        private InputAction _rotateRightAction;

        private int _angleIndex;
        private float _currentYaw;
        private float _startYaw;
        private float _targetYaw;
        private float _rotateElapsed;
        private bool _isRotating;
        private float _nextAllowedRotateTime;

        public Camera ControlledCamera => _camera;
        public int CurrentAngleIndex => _angleIndex;
        public float CurrentYaw => _currentYaw;
        public bool IsRotating => _isRotating;

        /// <summary>Fired whenever the camera rotates or snaps to a new angle.</summary>
        public event Action<Camera> OnCameraChanged;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _angleIndex = Mathf.Clamp(startingAngleIndex, 0, IsometricYaws.Length - 1);
            _currentYaw = IsometricYaws[_angleIndex];
            _targetYaw = _currentYaw;

            _rotateLeftAction = new InputAction(name: "CameraRotateLeft", type: InputActionType.Button, binding: "<Keyboard>/q");
            _rotateRightAction = new InputAction(name: "CameraRotateRight", type: InputActionType.Button, binding: "<Keyboard>/e");
        }

        private void OnEnable()
        {
            if (enableKeyboardRotation)
            {
                _rotateLeftAction.performed += HandleRotateLeftInput;
                _rotateRightAction.performed += HandleRotateRightInput;
                _rotateLeftAction.Enable();
                _rotateRightAction.Enable();
            }

            ApplyTransform();
        }

        private void OnDisable()
        {
            if (_rotateLeftAction != null)
            {
                _rotateLeftAction.performed -= HandleRotateLeftInput;
                _rotateLeftAction.Disable();
            }

            if (_rotateRightAction != null)
            {
                _rotateRightAction.performed -= HandleRotateRightInput;
                _rotateRightAction.Disable();
            }
        }

        private void OnDestroy()
        {
            _rotateLeftAction?.Dispose();
            _rotateRightAction?.Dispose();
        }

        private void LateUpdate()
        {
            if (!_isRotating) return;

            _rotateElapsed += Time.unscaledDeltaTime;
            float duration = Mathf.Max(0.05f, rotationDuration);
            float t = Mathf.Clamp01(_rotateElapsed / duration);

            // Quintic smootherstep: ultra-gentle start, smooth cruise, whisper-soft stop.
            float eased = t * t * t * (t * (t * 6f - 15f) + 10f);
            _currentYaw = Mathf.LerpAngle(_startYaw, _targetYaw, eased);

            if (t >= 1f)
            {
                _currentYaw = _targetYaw;
                _isRotating = false;
                _nextAllowedRotateTime = Time.unscaledTime + rotationCooldown;
            }

            ApplyTransform();
        }

        /// <summary>Rotates counter-clockwise by 90 degrees (Q key).</summary>
        public void RotateLeft()
        {
            SetAngleIndex((_angleIndex + 1) % IsometricYaws.Length);
        }

        /// <summary>Rotates clockwise by 90 degrees (E key).</summary>
        public void RotateRight()
        {
            SetAngleIndex((_angleIndex + IsometricYaws.Length - 1) % IsometricYaws.Length);
        }

        /// <summary>Smoothly turns to one of the 4 isometric angles (0, 1, 2, or 3).</summary>
        public void SetAngleIndex(int index, bool instant = false)
        {
            // Ignore repeated inputs until the current rotation finishes AND cooldown elapses.
            if (!instant && (_isRotating || Time.unscaledTime < _nextAllowedRotateTime))
            {
                return;
            }

            _angleIndex = ((index % IsometricYaws.Length) + IsometricYaws.Length) % IsometricYaws.Length;
            _targetYaw = IsometricYaws[_angleIndex];

            if (instant)
            {
                _currentYaw = _targetYaw;
                _startYaw = _targetYaw;
                _rotateElapsed = 0f;
                _isRotating = false;
                _nextAllowedRotateTime = Time.unscaledTime;
                ApplyTransform();
            }
            else
            {
                _startYaw = _currentYaw;
                _rotateElapsed = 0f;
                _isRotating = true;
            }
        }

        /// <summary>Updates the focus point dynamically (e.g. when a new room or unit is selected).</summary>
        public void SetFocusPoint(Vector3 worldPoint)
        {
            focusTarget = null;
            focusPoint = worldPoint;
            ApplyTransform();
        }

        /// <summary>Follows a moving Transform (or pass null to return to static Focus Point).</summary>
        public void SetFocusTarget(Transform target)
        {
            focusTarget = target;
            ApplyTransform();
        }

        private void HandleRotateLeftInput(InputAction.CallbackContext ctx) => RotateLeft();
        private void HandleRotateRightInput(InputAction.CallbackContext ctx) => RotateRight();

        private void ApplyTransform()
        {
            Vector3 pivot = focusTarget != null ? focusTarget.position : focusPoint;
            Quaternion rot = Quaternion.Euler(pitch, _currentYaw, 0f);
            Vector3 pos = pivot - (rot * Vector3.forward) * distance;

            transform.SetPositionAndRotation(pos, rot);
            OnCameraChanged?.Invoke(_camera);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (!Application.isPlaying)
            {
                int idx = Mathf.Clamp(startingAngleIndex, 0, IsometricYaws.Length - 1);
                Vector3 pivot = focusTarget != null ? focusTarget.position : focusPoint;
                Quaternion rot = Quaternion.Euler(pitch, IsometricYaws[idx], 0f);
                transform.SetPositionAndRotation(pivot - (rot * Vector3.forward) * distance, rot);
            }
        }
#endif
    }
}

