using System;
using System.Collections.Generic;
using Faithless.Progression;
using UnityEngine;

namespace Faithless.Atmosphere
{
    /// <summary>
    /// Standalone event-driven lighting & mood blender.
    /// Subscribes to RunProgressionManager.OnRoomEntered and smoothly transitions
    /// directional light, ambient fill, fog, and camera background per room type.
    ///
    /// Optimized:
    /// - Update() returns immediately when not actively blending (0% CPU while idle).
    /// - Zero coupling into RoomNodeSO or RunProgressionManager.
    /// - Optional per-node overrides let you give any special room (e.g. secret shrine)
    ///   its own unique atmosphere without editing scripts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomAtmosphereSystem : MonoBehaviour
    {
        [Serializable]
        private struct NodeTypeMood
        {
            public RoomNodeType nodeType;
            public RoomMoodSO mood;
        }

        [Serializable]
        private struct NodeMoodOverride
        {
            public RoomNodeSO roomNode;
            public RoomMoodSO mood;
        }

        [Header("References")]
        [SerializeField] private RunProgressionManager progressionManager;
        [SerializeField] private Light directionalLight;
        [SerializeField] private Camera targetCamera;

        [Header("Default Moods by Room Type")]
        [SerializeField] private List<NodeTypeMood> moodsByType = new();

        [Header("Optional Per-Room Overrides")]
        [SerializeField] private List<NodeMoodOverride> roomOverrides = new();

        private bool _isBlending;
        private float _blendElapsed;
        private float _blendDuration;

        private Color _fromLightColor;
        private float _fromLightIntensity;
        private Color _fromAmbient;
        private Color _fromBg;
        private Color _fromFogColor;
        private float _fromFogDensity;

        private RoomMoodSO _targetMood;

        private void Awake()
        {
            if (progressionManager == null) progressionManager = FindAnyObjectByType<RunProgressionManager>();
            if (targetCamera == null) targetCamera = Camera.main;

            if (directionalLight == null)
            {
                Light[] lights = FindObjectsByType<Light>();
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional)
                    {
                        directionalLight = lights[i];
                        break;
                    }
                }
            }
        }

        private void OnEnable()
        {
            if (progressionManager != null)
            {
                progressionManager.OnRoomEntered += HandleRoomEntered;

                if (progressionManager.CurrentNode != null)
                {
                    ApplyMoodForNode(progressionManager.CurrentNode, instant: true);
                }
            }
        }

        private void OnDisable()
        {
            if (progressionManager != null)
            {
                progressionManager.OnRoomEntered -= HandleRoomEntered;
            }
        }

        private void Update()
        {
            if (!_isBlending || _targetMood == null) return;

            _blendElapsed += Time.unscaledDeltaTime;
            float t = _blendDuration <= 0.001f ? 1f : Mathf.Clamp01(_blendElapsed / _blendDuration);
            float eased = t * t * (3f - 2f * t); // smoothstep

            ApplyInterpolated(eased);

            if (t >= 1f)
            {
                _isBlending = false;
            }
        }

        private void HandleRoomEntered(RoomVisitRecord visit, RoomInstance instance)
        {
            if (visit?.Node == null) return;
            ApplyMoodForNode(visit.Node, instant: false);
        }

        private void ApplyMoodForNode(RoomNodeSO node, bool instant)
        {
            RoomMoodSO mood = ResolveMood(node);
            if (mood == null) return;

            _targetMood = mood;
            RenderSettings.fog = mood.EnableFog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            if (instant || mood.BlendDuration <= 0.001f)
            {
                _isBlending = false;
                ApplyExact(mood);
                return;
            }

            _fromLightColor = directionalLight != null ? directionalLight.color : mood.LightColor;
            _fromLightIntensity = directionalLight != null ? directionalLight.intensity : mood.LightIntensity;
            _fromAmbient = RenderSettings.ambientLight;
            _fromBg = targetCamera != null ? targetCamera.backgroundColor : mood.BackgroundColor;
            _fromFogColor = RenderSettings.fogColor;
            _fromFogDensity = RenderSettings.fogDensity;

            _blendElapsed = 0f;
            _blendDuration = mood.BlendDuration;
            _isBlending = true;
        }

        private RoomMoodSO ResolveMood(RoomNodeSO node)
        {
            for (int i = 0; i < roomOverrides.Count; i++)
            {
                if (roomOverrides[i].roomNode == node && roomOverrides[i].mood != null)
                {
                    return roomOverrides[i].mood;
                }
            }

            for (int i = 0; i < moodsByType.Count; i++)
            {
                if (moodsByType[i].nodeType == node.NodeType && moodsByType[i].mood != null)
                {
                    return moodsByType[i].mood;
                }
            }

            return null;
        }

        private void ApplyInterpolated(float t)
        {
            if (directionalLight != null)
            {
                directionalLight.color = Color.Lerp(_fromLightColor, _targetMood.LightColor, t);
                directionalLight.intensity = Mathf.Lerp(_fromLightIntensity, _targetMood.LightIntensity, t);
            }

            RenderSettings.ambientLight = Color.Lerp(_fromAmbient, _targetMood.AmbientColor, t);

            if (targetCamera != null)
            {
                targetCamera.backgroundColor = Color.Lerp(_fromBg, _targetMood.BackgroundColor, t);
            }

            if (_targetMood.EnableFog)
            {
                RenderSettings.fogColor = Color.Lerp(_fromFogColor, _targetMood.FogColor, t);
                RenderSettings.fogDensity = Mathf.Lerp(_fromFogDensity, _targetMood.FogDensity, t);
            }
        }

        private void ApplyExact(RoomMoodSO mood)
        {
            if (directionalLight != null)
            {
                directionalLight.color = mood.LightColor;
                directionalLight.intensity = mood.LightIntensity;
            }

            RenderSettings.ambientLight = mood.AmbientColor;

            if (targetCamera != null)
            {
                targetCamera.backgroundColor = mood.BackgroundColor;
            }

            RenderSettings.fogColor = mood.FogColor;
            RenderSettings.fogDensity = mood.FogDensity;
        }
    }
}

