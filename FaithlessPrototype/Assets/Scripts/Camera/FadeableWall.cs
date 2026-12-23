using UnityEngine;
using UnityEngine.Rendering;

namespace Faithless.CameraSystem
{
    /// <summary>
    /// Attach this to ANY custom modeled & textured wall (or a parent object containing
    /// multiple meshes like stones, pillars, trim, vines).
    ///
    /// - Captures your real textured materials ONCE in Awake() and restores them exactly
    ///   when the wall turns back to opaque.
    /// - Supports an optional per-wall faded material override (e.g. a matching transparent
    ///   version of your textured stone shader), otherwise uses RoomWallFadeSystem's shared
    ///   transparent material.
    /// - Zero Update() loops, zero runtime material duplication.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FadeableWall : MonoBehaviour
    {
        [Header("Facing Direction")]
        [Tooltip("Outward normal pointing away from the room center. Leave (0,0,0) to auto-detect from room center.")]
        [SerializeField] private Vector3 localOutwardNormal = Vector3.zero;

        [Header("Optional Custom Visuals")]
        [Tooltip("Optional transparent material tailored to this wall's texture. Leave empty to use the shared fade material.")]
        [SerializeField] private Material fadeMaterialOverride;

        [Tooltip("Optional floor outline object shown only while this wall is transparent.")]
        [SerializeField] private GameObject cutawayOutline;

        private Renderer[] _renderers;
        private Material[][] _originalMaterials;
        private ShadowCastingMode[] _originalShadows;
        private Material[][] _fadeMaterialArrays;
        private bool _isCached;
        private bool _isFaded;

        public bool IsFaded => _isFaded;

        /// <summary>Captures original textured materials and caches renderers once.</summary>
        public void Initialize(Material sharedFadeMaterial)
        {
            if (_isCached) return;

            _renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            int count = _renderers.Length;

            _originalMaterials = new Material[count][];
            _originalShadows = new ShadowCastingMode[count];
            _fadeMaterialArrays = new Material[count][];

            Material targetFadeMat = fadeMaterialOverride != null ? fadeMaterialOverride : sharedFadeMaterial;

            for (int i = 0; i < count; i++)
            {
                Renderer r = _renderers[i];
                Material[] sharedMats = r.sharedMaterials;
                _originalMaterials[i] = sharedMats;
                _originalShadows[i] = r.shadowCastingMode;

                // Pre-build matching-length fade material array once (zero allocations during rotation).
                var fadeMats = new Material[sharedMats.Length];
                for (int m = 0; m < fadeMats.Length; m++)
                {
                    fadeMats[m] = targetFadeMat;
                }
                _fadeMaterialArrays[i] = fadeMats;
            }

            if (cutawayOutline != null)
            {
                cutawayOutline.SetActive(false);
            }

            _isCached = true;
        }

        /// <summary>Returns this wall's outward normal in world space (auto-computed if left zero).</summary>
        public Vector3 GetWorldOutwardNormal(Vector3 roomCenter)
        {
            if (localOutwardNormal.sqrMagnitude > 0.0001f)
            {
                return transform.TransformDirection(localOutwardNormal).normalized;
            }

            Vector3 fromCenter = transform.position - roomCenter;
            fromCenter.y = 0f;
            return fromCenter.sqrMagnitude > 0.0001f ? fromCenter.normalized : Vector3.forward;
        }

        /// <summary>Allows procedural graybox builders to set an explicit normal.</summary>
        public void SetLocalOutwardNormal(Vector3 normal)
        {
            localOutwardNormal = normal;
        }

        /// <summary>Allows procedural graybox builders to attach a generated outline object.</summary>
        public void SetCutawayOutline(GameObject outline)
        {
            cutawayOutline = outline;
        }

        /// <summary>Swaps between your original opaque textured materials and the transparent material.</summary>
        public void SetFaded(bool faded, bool hideShadowsWhenFaded, bool showOutline, bool force = false)
        {
            if (!_isCached) return;
            if (!force && _isFaded == faded) return;

            _isFaded = faded;

            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;

                r.sharedMaterials = faded ? _fadeMaterialArrays[i] : _originalMaterials[i];

                if (hideShadowsWhenFaded)
                {
                    r.shadowCastingMode = faded ? ShadowCastingMode.Off : _originalShadows[i];
                }
            }

            if (cutawayOutline != null)
            {
                cutawayOutline.SetActive(faded && showOutline);
            }
        }
    }
}

