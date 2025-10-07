using System;
using UnityEngine;
using Aetheriaum.CoreSystem.Pooling.Interface;

namespace Aetheriaum.TerrainSystem.Objects
{
    /// <summary>
    /// Makes GameObjects compatible with the IPoolable interface.
    /// Attach this component to any GameObject that should be pooled.
    /// </summary>
    public class PoolableGameObject : MonoBehaviour, IPoolable
    {
        private string _poolableId;
        private bool _isActive;
        private string _prefabName;
        private Vector3 _originalScale;

        // Cached components for reset
        private Transform _cachedTransform;

        public string PoolableId => _poolableId;
        public bool IsActive
        {
            get => _isActive;
            set => _isActive = value;
        }

        public string PrefabName => _prefabName;

        private void Awake()
        {
            _poolableId = $"PoolableGO_{GetInstanceID()}_{Guid.NewGuid().ToString().Substring(0, 8)}";
            _cachedTransform = transform;
            _originalScale = _cachedTransform.localScale;
        }

        /// <summary>
        /// Initialize this poolable GameObject
        /// </summary>
        public void Initialize(string prefabName)
        {
            _prefabName = prefabName;
            if (string.IsNullOrEmpty(_poolableId))
            {
                _poolableId = $"PoolableGO_{GetInstanceID()}_{Guid.NewGuid().ToString().Substring(0, 8)}";
            }
            _cachedTransform = transform;
            _originalScale = _cachedTransform.localScale;
        }

        /// <summary>
        /// Called when object is retrieved from pool
        /// </summary>
        public void OnGet()
        {
            _isActive = true;
            gameObject.SetActive(true);

            // Don't reset transform here - let the placer set position/rotation
            // Just ensure the object is in a clean state
        }

        /// <summary>
        /// Called when object is returned to pool
        /// </summary>
        public void OnReturn()
        {
            _isActive = false;

            // Clean up state
            ResetToPoolState();

            // Deactivate
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Reset GameObject to a clean pool state
        /// </summary>
        private void ResetToPoolState()
        {
            if (_cachedTransform == null)
                _cachedTransform = transform;

            // Clear parent
            _cachedTransform.SetParent(null);

            // Reset transform (but keep original scale)
            _cachedTransform.localPosition = Vector3.zero;
            _cachedTransform.localRotation = Quaternion.identity;
            _cachedTransform.localScale = _originalScale;

            // Reset physics if present
            var rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            // Disable any particle systems
            var particles = GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in particles)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            // Stop any audio sources
            var audioSources = GetComponentsInChildren<AudioSource>(true);
            foreach (var audio in audioSources)
            {
                audio.Stop();
            }
        }

        /// <summary>
        /// Setup this GameObject for use in the world
        /// </summary>
        public void SetupInWorld(Vector3 position, Quaternion rotation, Vector3 scale, Transform parent = null)
        {
            if (_cachedTransform == null)
                _cachedTransform = transform;

            _cachedTransform.SetParent(parent);
            _cachedTransform.position = position;
            _cachedTransform.rotation = rotation;
            _cachedTransform.localScale = scale;
        }

        /// <summary>
        /// Check if this GameObject is ready to be used
        /// </summary>
        public bool IsReadyForUse()
        {
            return gameObject != null && !_isActive;
        }

        private void OnDestroy()
        {
            // If being destroyed while active, mark as inactive
            if (_isActive)
            {
                _isActive = false;
            }
        }
    }
}