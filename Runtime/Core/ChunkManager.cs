using Aetheriaum.TerrainSystem.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Core
{
    /// <summary>
    /// Central manager for all terrain chunks.
    /// Responsibilities:
    /// - Track all chunks in world bounds
    /// - Create/destroy chunk GameObjects
    /// - Manage chunk lifecycle states
    /// - Maintain spatial hash for O(1) chunk lookup
    /// - Handle neighbor references
    /// </summary>
    public class ChunkManager : IChunkManager
    {
        // Spatial hash: O(1) lookup by coordinate
        private readonly Dictionary<ChunkCoord, Chunk> _chunks;

        // State tracking
        private readonly Dictionary<ChunkState, HashSet<Chunk>> _chunksByState;

        // Hierarchy
        private Transform _chunkParent;

        // Configuration
        private bool _debugMode;

        // Stats
        private int _totalChunksCreated;
        private int _totalChunksDestroyed;

        // Events
        public event Action<Chunk> ChunkCreated;
        public event Action<Chunk> ChunkDestroyed;
        public event Action<Chunk, ChunkState, ChunkState> ChunkStateChanged;

        public ChunkManager(Transform chunkParent = null, bool debugMode = false)
        {
            _chunks = new Dictionary<ChunkCoord, Chunk>();
            _chunksByState = new Dictionary<ChunkState, HashSet<Chunk>>();

            // Initialize state tracking
            foreach (ChunkState state in Enum.GetValues(typeof(ChunkState)))
            {
                _chunksByState[state] = new HashSet<Chunk>();
            }

            _chunkParent = chunkParent;
            _debugMode = debugMode;

            LogDebug("ChunkManager initialized");
        }

        #region Chunk Creation/Destruction

        /// <summary>
        /// Get existing chunk or create new one
        /// </summary>
        public Chunk GetOrCreateChunk(ChunkCoord coord)
        {
            if (!coord.IsValid())
            {
                Debug.LogError($"Invalid chunk coordinate: {coord}");
                return null;
            }

            // Return existing chunk
            if (_chunks.TryGetValue(coord, out var existingChunk))
            {
                return existingChunk;
            }

            // Create new chunk
            var chunk = new Chunk(coord);
            chunk.CreateRootObject(_chunkParent);

            // Subscribe to events
            chunk.StateChanged += OnChunkStateChanged;

            // Register chunk
            _chunks[coord] = chunk;
            _chunksByState[ChunkState.Unloaded].Add(chunk);

            // Register neighbors
            RegisterChunkNeighbors(chunk);

            _totalChunksCreated++;
            ChunkCreated?.Invoke(chunk);

            LogDebug($"Created chunk {coord}");
            return chunk;
        }

        /// <summary>
        /// Unload and destroy a chunk
        /// </summary>
        public void UnloadChunk(ChunkCoord coord)
        {
            if (!_chunks.TryGetValue(coord, out var chunk))
            {
                LogDebug($"Attempted to unload non-existent chunk: {coord}");
                return;
            }

            // Transition to unloading state
            if (chunk.State != ChunkState.Unloaded && chunk.State != ChunkState.Unloading)
            {
                chunk.SetState(ChunkState.Unloading);
            }

            // Cleanup
            chunk.Cleanup();

            // Unregister neighbors
            UnregisterChunkNeighbors(chunk);

            // Remove from tracking
            _chunksByState[chunk.State].Remove(chunk);
            _chunks.Remove(coord);

            // Unsubscribe from events
            chunk.StateChanged -= OnChunkStateChanged;

            _totalChunksDestroyed++;
            ChunkDestroyed?.Invoke(chunk);

            LogDebug($"Unloaded chunk {coord}");
        }

        #endregion

        #region Chunk Lookup

        /// <summary>
        /// Get chunk by coordinate (null if doesn't exist)
        /// </summary>
        public Chunk GetChunk(ChunkCoord coord)
        {
            return _chunks.TryGetValue(coord, out var chunk) ? chunk : null;
        }

        /// <summary>
        /// Get chunk at world position
        /// </summary>
        public Chunk GetChunkAtWorldPosition(Vector3 worldPos)
        {
            var coord = ChunkCoord.FromWorldPosition(worldPos);
            return GetChunk(coord);
        }

        /// <summary>
        /// Check if chunk exists and is loaded
        /// </summary>
        public bool IsChunkLoaded(ChunkCoord coord)
        {
            if (!_chunks.TryGetValue(coord, out var chunk))
                return false;

            return chunk.State.HasDataLoaded();
        }

        /// <summary>
        /// Check if chunk is in specific state
        /// </summary>
        public bool IsChunkInState(ChunkCoord coord, ChunkState state)
        {
            if (!_chunks.TryGetValue(coord, out var chunk))
                return state == ChunkState.Unloaded;

            return chunk.State == state;
        }

        #endregion

        #region Neighbor Management

        /// <summary>
        /// Get all neighbor chunks (6 directions: ±X, ±Y, ±Z)
        /// </summary>
        public List<Chunk> GetNeighborChunks(ChunkCoord coord)
        {
            var neighbors = new List<Chunk>();
            var neighborCoords = coord.GetNeighbors();

            foreach (var neighborCoord in neighborCoords)
            {
                if (neighborCoord.IsValid() && _chunks.TryGetValue(neighborCoord, out var neighbor))
                {
                    neighbors.Add(neighbor);
                }
            }

            return neighbors;
        }

        /// <summary>
        /// Get horizontal neighbors only (ground level connections)
        /// </summary>
        public List<Chunk> GetHorizontalNeighbors(ChunkCoord coord)
        {
            var neighbors = new List<Chunk>();
            var neighborCoords = coord.GetHorizontalNeighbors();

            foreach (var neighborCoord in neighborCoords)
            {
                if (neighborCoord.IsValid() && _chunks.TryGetValue(neighborCoord, out var neighbor))
                {
                    neighbors.Add(neighbor);
                }
            }

            return neighbors;
        }

        private void RegisterChunkNeighbors(Chunk chunk)
        {
            var neighborCoords = chunk.Coordinate.GetNeighbors();

            foreach (var neighborCoord in neighborCoords)
            {
                if (!neighborCoord.IsValid()) continue;

                if (_chunks.TryGetValue(neighborCoord, out var neighbor))
                {
                    // Bidirectional registration
                    chunk.RegisterNeighbor(neighbor);
                    neighbor.RegisterNeighbor(chunk);
                }
            }
        }

        private void UnregisterChunkNeighbors(Chunk chunk)
        {
            var neighbors = chunk.GetAllNeighbors();

            foreach (var neighbor in neighbors)
            {
                neighbor.UnregisterNeighbor(chunk.Coordinate);
                chunk.UnregisterNeighbor(neighbor.Coordinate);
            }
        }

        #endregion

        #region Queries

        /// <summary>
        /// Get all chunks in specific state
        /// </summary>
        public List<Chunk> GetChunksByState(ChunkState state)
        {
            return new List<Chunk>(_chunksByState[state]);
        }

        /// <summary>
        /// Get all chunks within distance from a point
        /// </summary>
        public List<Chunk> GetChunksInRadius(Vector3 centerPos, float radiusInChunks)
        {
            var centerCoord = ChunkCoord.FromWorldPosition(centerPos);
            var chunks = new List<Chunk>();
            var radiusSquared = radiusInChunks * radiusInChunks;

            foreach (var kvp in _chunks)
            {
                var distance = kvp.Key.HorizontalDistanceTo(centerCoord);
                if (distance <= radiusInChunks)
                {
                    chunks.Add(kvp.Value);
                }
            }

            return chunks;
        }

        /// <summary>
        /// Get all loaded chunks sorted by distance from position
        /// </summary>
        public List<Chunk> GetChunksSortedByDistance(Vector3 position)
        {
            return _chunks.Values
                .Where(c => c.State.HasDataLoaded())
                .OrderBy(c => c.DistanceFromPosition(position))
                .ToList();
        }

        /// <summary>
        /// Get chunks in rectangular area
        /// </summary>
        public List<Chunk> GetChunksInArea(ChunkCoord min, ChunkCoord max)
        {
            var chunks = new List<Chunk>();

            for (int x = min.x; x <= max.x; x++)
            {
                for (int y = min.y; y <= max.y; y++)
                {
                    for (int z = min.z; z <= max.z; z++)
                    {
                        var coord = new ChunkCoord(x, y, z);
                        if (coord.IsValid() && _chunks.TryGetValue(coord, out var chunk))
                        {
                            chunks.Add(chunk);
                        }
                    }
                }
            }

            return chunks;
        }

        /// <summary>
        /// Get all existing chunks
        /// </summary>
        public List<Chunk> GetAllChunks()
        {
            return new List<Chunk>(_chunks.Values);
        }

        /// <summary>
        /// Get count of chunks in each state
        /// </summary>
        public Dictionary<ChunkState, int> GetStateCounts()
        {
            var counts = new Dictionary<ChunkState, int>();
            foreach (var state in _chunksByState.Keys)
            {
                counts[state] = _chunksByState[state].Count;
            }
            return counts;
        }

        #endregion

        #region State Management

        private void OnChunkStateChanged(Chunk chunk, ChunkState oldState, ChunkState newState)
        {
            // Update state tracking
            _chunksByState[oldState].Remove(chunk);
            _chunksByState[newState].Add(chunk);

            ChunkStateChanged?.Invoke(chunk, oldState, newState);

            LogDebug($"Chunk {chunk.ChunkId} state: {oldState} -> {newState}");
        }

        #endregion

        #region Statistics

        /// <summary>
        /// Get comprehensive chunk manager statistics
        /// </summary>
        public ChunkManagerStats GetStats()
        {
            var stats = new ChunkManagerStats
            {
                TotalChunks = _chunks.Count,
                TotalChunksCreated = _totalChunksCreated,
                TotalChunksDestroyed = _totalChunksDestroyed,
                StateDistribution = GetStateCounts()
            };

            // Calculate memory usage
            float totalMemoryMB = 0;
            foreach (var chunk in _chunks.Values)
            {
                if (chunk.State.HasDataLoaded())
                {
                    totalMemoryMB += chunk.GetMemoryUsageMB();
                }
            }
            stats.EstimatedMemoryMB = totalMemoryMB;

            return stats;
        }

        #endregion

        #region Cleanup

        /// <summary>
        /// Unload all chunks and cleanup
        /// </summary>
        public void UnloadAll()
        {
            LogDebug($"Unloading all {_chunks.Count} chunks...");

            var allCoords = _chunks.Keys.ToList();
            foreach (var coord in allCoords)
            {
                UnloadChunk(coord);
            }

            _chunks.Clear();
            foreach (var stateSet in _chunksByState.Values)
            {
                stateSet.Clear();
            }

            LogDebug("All chunks unloaded");
        }

        #endregion

        #region Validation

        /// <summary>
        /// Validate chunk manager integrity (for debugging)
        /// </summary>
        public bool ValidateIntegrity()
        {
            bool isValid = true;

            // Check all chunks are in exactly one state set
            foreach (var chunk in _chunks.Values)
            {
                int stateCount = 0;
                foreach (var stateSet in _chunksByState.Values)
                {
                    if (stateSet.Contains(chunk)) stateCount++;
                }

                if (stateCount != 1)
                {
                    Debug.LogError($"Chunk {chunk.ChunkId} is in {stateCount} state sets (should be 1)");
                    isValid = false;
                }
            }

            // Check neighbor relationships are bidirectional
            foreach (var chunk in _chunks.Values)
            {
                var neighbors = chunk.GetAllNeighbors();
                foreach (var neighbor in neighbors)
                {
                    var reverseNeighbor = neighbor.GetNeighbor(chunk.Coordinate);
                    if (reverseNeighbor != chunk)
                    {
                        Debug.LogError($"Neighbor relationship broken between {chunk.ChunkId} and {neighbor.ChunkId}");
                        isValid = false;
                    }
                }
            }

            return isValid;
        }

        #endregion

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[ChunkManager] {message}");
            }
        }
    }

    /// <summary>
    /// Statistics about the chunk manager
    /// </summary>
    [System.Serializable]
    public struct ChunkManagerStats
    {
        public int TotalChunks;
        public int TotalChunksCreated;
        public int TotalChunksDestroyed;
        public Dictionary<ChunkState, int> StateDistribution;
        public float EstimatedMemoryMB;

        public override string ToString()
        {
            var stateInfo = string.Join(", ", StateDistribution.Select(kvp => $"{kvp.Key}: {kvp.Value}"));
            return $"ChunkManager Stats:\n" +
                   $"  Total Chunks: {TotalChunks}\n" +
                   $"  Created: {TotalChunksCreated}\n" +
                   $"  Destroyed: {TotalChunksDestroyed}\n" +
                   $"  States: {stateInfo}\n" +
                   $"  Memory: {EstimatedMemoryMB:F2} MB";
        }
    }
}