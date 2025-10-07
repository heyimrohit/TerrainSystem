using UnityEngine;
using System.Collections.Generic;
using Aetheriaum.TerrainSystem.Core;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Aetheriaum.TerrainSystem.Editor
{
    /// <summary>
    /// Defines a region in the scene that will be captured and chunked.
    /// Add this component to a GameObject to mark what area should be processed.
    /// </summary>
    [ExecuteInEditMode]
    public class TerrainAuthoringRegion : MonoBehaviour
    {
        [Header("Region Bounds")]
        public Vector3 regionSize = new Vector3(512, 128, 512); // 16x4x16 chunks default

        [Header("Chunk Settings")]
        [Tooltip("Which layers to include when capturing objects")]
        public LayerMask captureLayers = -1; // All layers

        [Tooltip("Tags to include (empty = all)")]
        public List<string> includeTags = new List<string>();

        [Tooltip("Tags to exclude")]
        public List<string> excludeTags = new List<string> { "EditorOnly" };

        [Header("Visualization")]
        public bool VisualizeChunks = true;
        public Color chunkBorderColor = new Color(0, 1, 0, 0.5f);
        public Color regionColor = new Color(1, 1, 0, 0.3f);

        /// <summary>
        /// Get world bounds of this region
        /// </summary>
        public Bounds GetWorldBounds()
        {
            return new Bounds(transform.position, regionSize);
        }

        /// <summary>
        /// Get all chunk coordinates that fall within this region
        /// </summary>
        public List<ChunkCoord> GetChunkCoordinates()
        {
            var chunks = new List<ChunkCoord>();
            var bounds = GetWorldBounds();

            var minPos = bounds.min;
            var maxPos = bounds.max;

            int minX = Mathf.FloorToInt(minPos.x / ChunkCoord.CHUNK_SIZE);
            int minY = Mathf.FloorToInt(minPos.y / ChunkCoord.CHUNK_SIZE);
            int minZ = Mathf.FloorToInt(minPos.z / ChunkCoord.CHUNK_SIZE);

            int maxX = Mathf.FloorToInt(maxPos.x / ChunkCoord.CHUNK_SIZE);
            int maxY = Mathf.FloorToInt(maxPos.y / ChunkCoord.CHUNK_SIZE);
            int maxZ = Mathf.FloorToInt(maxPos.z / ChunkCoord.CHUNK_SIZE);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int z = minZ; z <= maxZ; z++)
                    {
                        var coord = new ChunkCoord(x, y, z);
                        if (coord.IsValid())
                        {
                            chunks.Add(coord);
                        }
                    }
                }
            }

            return chunks;
        }

        /// <summary>
        /// Get chunk count
        /// </summary>
        public int GetChunkCount()
        {
            return GetChunkCoordinates().Count;
        }

        /// <summary>
        /// Check if a world position is inside this region
        /// </summary>
        public bool ContainsPosition(Vector3 worldPos)
        {
            return GetWorldBounds().Contains(worldPos);
        }

        /// <summary>
        /// Get bounds for a specific chunk coordinate
        /// </summary>
        public Bounds GetChunkBounds(ChunkCoord coord)
        {
            var center = coord.ToWorldPosition();
            var size = Vector3.one * ChunkCoord.CHUNK_SIZE;
            return new Bounds(center, size);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (!VisualizeChunks) return;

            // Draw region bounds
            Gizmos.color = regionColor;
            Gizmos.DrawWireCube(transform.position, regionSize);

            // Draw chunk grid
            var chunks = GetChunkCoordinates();
            Gizmos.color = chunkBorderColor;

            foreach (var coord in chunks)
            {
                var bounds = GetChunkBounds(coord);
                Gizmos.DrawWireCube(bounds.center, bounds.size);
            }
        }

        void OnDrawGizmosSelected()
        {
            // Draw more detailed info when selected
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(transform.position, regionSize);

            // Draw chunk count label
            var chunks = GetChunkCoordinates();
            Handles.Label(transform.position + Vector3.up * regionSize.y * 0.5f,
                $"Chunks: {chunks.Count}\nSize: {regionSize}");
        }
#endif
    }
}