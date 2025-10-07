using Aetheriaum.CoreSystem.Pooling.Interface;
using Aetheriaum.TerrainSystem.Objects;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Objects
{
    /// <summary>
    /// Manages object pooling specifically for terrain objects.
    /// Wraps the core ObjectPoolSystem to handle GameObject pooling.
    /// </summary>
    public class TerrainObjectPool
    {
        // Prefab registry: name -> prefab
        private readonly Dictionary<string, GameObject> _prefabRegistry;

        // Active objects: GameObject -> PoolableGameObject component
        private readonly Dictionary<GameObject, PoolableGameObject> _activeObjects;

        // Pool system reference
        private IObjectPoolSystem _poolSystem;

        // Statistics per prefab
        private readonly Dictionary<string, PoolStats> _prefabStats;

        // Configuration
        private readonly Transform _poolRoot;
        private readonly bool _debugMode;

        public TerrainObjectPool(IObjectPoolSystem poolSystem, Transform poolRoot = null, bool debugMode = false)
        {
            _poolSystem = poolSystem ?? throw new ArgumentNullException(nameof(poolSystem));
            _poolRoot = poolRoot;
            _debugMode = debugMode;

            _prefabRegistry = new Dictionary<string, GameObject>();
            _activeObjects = new Dictionary<GameObject, PoolableGameObject>();
            _prefabStats = new Dictionary<string, PoolStats>();

            LogDebug("TerrainObjectPool initialized");
        }

        #region Prefab Registration

        public void RegisterPrefab(string prefabName, GameObject prefab)
        {
            if (string.IsNullOrEmpty(prefabName))
            {
                Debug.LogError("Cannot register prefab with null/empty name");
                return;
            }

            if (prefab == null)
            {
                Debug.LogError($"Cannot register null prefab: {prefabName}");
                return;
            }

            if (_prefabRegistry.ContainsKey(prefabName))
            {
                Debug.LogWarning($"Prefab already registered: {prefabName}. Replacing.");
            }

            _prefabRegistry[prefabName] = prefab;
            _prefabStats[prefabName] = new PoolStats { PrefabName = prefabName };

            LogDebug($"Registered prefab: {prefabName}");
        }

        public void RegisterPrefabs(Dictionary<string, GameObject> prefabs)
        {
            foreach (var kvp in prefabs)
            {
                RegisterPrefab(kvp.Key, kvp.Value);
            }
        }

        public bool HasPrefab(string prefabName)
        {
            return _prefabRegistry.ContainsKey(prefabName);
        }

        #endregion

        #region Get/Return

        public GameObject Get(string prefabName)
        {
            if (!_prefabRegistry.TryGetValue(prefabName, out var prefab))
            {
                Debug.LogError($"Prefab not registered: {prefabName}");
                return null;
            }

            var instance = UnityEngine.Object.Instantiate(prefab, _poolRoot);

            var poolable = instance.GetComponent<PoolableGameObject>();
            if (poolable == null)
            {
                poolable = instance.AddComponent<PoolableGameObject>();
            }
            poolable.Initialize(prefabName);

            poolable.OnGet();
            _activeObjects[instance] = poolable;

            if (_prefabStats.ContainsKey(prefabName))
            {
                var stats = _prefabStats[prefabName];
                stats.TotalGets++;
                stats.CurrentActive++;
                _prefabStats[prefabName] = stats;
            }

            LogDebug($"Got object: {prefabName} (Active: {_activeObjects.Count})");

            return instance;
        }

        public void Return(GameObject obj)
        {
            if (obj == null)
            {
                Debug.LogWarning("Attempted to return null object to pool");
                return;
            }

            if (!_activeObjects.TryGetValue(obj, out var poolable))
            {
                Debug.LogWarning($"Object {obj.name} was not tracked by pool. Destroying instead.");
                UnityEngine.Object.Destroy(obj);
                return;
            }

            var prefabName = poolable.PrefabName;
            if (_prefabStats.ContainsKey(prefabName))
            {
                var stats = _prefabStats[prefabName];
                stats.TotalReturns++;
                stats.CurrentActive--;
                _prefabStats[prefabName] = stats;
            }

            poolable.OnReturn();
            _activeObjects.Remove(obj);

            UnityEngine.Object.Destroy(obj);

            LogDebug($"Returned object: {prefabName} (Active: {_activeObjects.Count})");
        }

        public void ReturnAll(List<GameObject> objects)
        {
            if (objects == null) return;

            var objectsCopy = new List<GameObject>(objects);
            foreach (var obj in objectsCopy)
            {
                Return(obj);
            }
        }

        #endregion

        #region Statistics

        public PoolStats GetPrefabStats(string prefabName)
        {
            return _prefabStats.TryGetValue(prefabName, out var stats) ? stats : default;
        }

        public Dictionary<string, PoolStats> GetAllStats()
        {
            return new Dictionary<string, PoolStats>(_prefabStats);
        }

        public TerrainPoolStats GetTotalStats()
        {
            var stats = new TerrainPoolStats
            {
                TotalRegisteredPrefabs = _prefabRegistry.Count,
                TotalActiveObjects = _activeObjects.Count
            };

            foreach (var prefabStat in _prefabStats.Values)
            {
                stats.TotalGets += prefabStat.TotalGets;
                stats.TotalReturns += prefabStat.TotalReturns;
            }

            return stats;
        }

        #endregion

        #region Cleanup

        public void ClearAll()
        {
            LogDebug($"Clearing all pools ({_activeObjects.Count} active objects)");

            var activeList = new List<GameObject>(_activeObjects.Keys);
            foreach (var obj in activeList)
            {
                if (obj != null)
                {
                    UnityEngine.Object.Destroy(obj);
                }
            }

            _activeObjects.Clear();

            foreach (var key in new List<string>(_prefabStats.Keys))
            {
                var stats = _prefabStats[key];
                stats.CurrentActive = 0;
                _prefabStats[key] = stats;
            }

            LogDebug("All pools cleared");
        }

        #endregion

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[TerrainObjectPool] {message}");
            }
        }
    }

    [System.Serializable]
    public struct PoolStats
    {
        public string PrefabName;
        public int TotalGets;
        public int TotalReturns;
        public int CurrentActive;

        public override string ToString()
        {
            return $"{PrefabName}: Gets={TotalGets}, Returns={TotalReturns}, Active={CurrentActive}";
        }
    }

    [System.Serializable]
    public struct TerrainPoolStats
    {
        public int TotalRegisteredPrefabs;
        public int TotalActiveObjects;
        public int TotalGets;
        public int TotalReturns;

        public override string ToString()
        {
            return $"Terrain Pool Stats:\n" +
                   $"  Registered Prefabs: {TotalRegisteredPrefabs}\n" +
                   $"  Active Objects: {TotalActiveObjects}\n" +
                   $"  Total Gets: {TotalGets}\n" +
                   $"  Total Returns: {TotalReturns}";
        }
    }
}