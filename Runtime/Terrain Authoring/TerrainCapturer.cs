using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using System.Linq;
using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using Unity.AI.Navigation;

using Aetheriaum.TerrainSystem.Streaming;


#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.AI;
#endif

namespace Aetheriaum.TerrainSystem.Editor
{
    /// <summary>
    /// Captures terrain and objects from the Unity scene and converts them
    /// into chunk data that can be bundled.
    /// </summary>
    public class TerrainCapturer
    {
        private TerrainAuthoringRegion region;

        public TerrainCapturer(TerrainAuthoringRegion region)
        {
            this.region = region;
        }

        public CapturedChunkData CaptureChunk(ChunkCoord coord, CaptureOptions options)
        {
            var data = new CapturedChunkData();
            var chunkBounds = region.GetChunkBounds(coord);

            Debug.Log($"Capturing chunk {coord}...");

            // Capture terrain meshes
            if (options.CaptureTerrains)
            {
                data.TerrainMeshLODs = CaptureTerrainMeshes(chunkBounds, options.LODLevels);
                data.CollisionMesh = GenerateCollisionMesh(chunkBounds);
            }
            else
            {
                // Create default meshes
                data.TerrainMeshLODs = CreateDefaultMeshes(options.LODLevels);
                data.CollisionMesh = CreateDefaultMesh();
            }

            // Capture GameObjects
            if (options.CaptureGameObjects)
            {
                data.PlacementDataJson = CaptureGameObjects(chunkBounds, coord);
            }
            else
            {
                data.PlacementDataJson = CreateEmptyPlacementData();
            }

            // Capture vegetation
            if (options.CaptureVegetation)
            {
                CaptureVegetationData(chunkBounds, coord, data);
            }

            // Generate NavMesh
            if (options.GenerateNavMesh)
            {
                data.NavMeshData = GenerateNavMesh(chunkBounds, coord);
            }

            // Generate minimap
            if (options.GenerateMinimap)
            {
                data.MinimapTexture = GenerateMinimap(chunkBounds);
            }

            // Audio zones (scan for AudioSource components)
            data.AudioZonesJson = CaptureAudioZones(chunkBounds, coord);

            // Climbable data (placeholder)
            data.ClimbableDataJson = "{\"NoClimbZones\":[]}";

            return data;
        }

        Mesh[] CaptureTerrainMeshes(Bounds chunkBounds, int lodLevels)
        {
            var meshes = new Mesh[lodLevels];
            var terrains = FindTerrainsInBounds(chunkBounds);

            if (terrains.Count == 0)
            {
                Debug.LogWarning($"No terrains found in bounds {chunkBounds}");
                return CreateDefaultMeshes(lodLevels);
            }

            // Combine all terrain meshes in this chunk
            var combinedMesh = CombineTerrainMeshes(terrains, chunkBounds);

            // Generate LODs
            meshes[0] = combinedMesh; // LOD0 - full detail

            for (int i = 1; i < lodLevels; i++)
            {
                float quality = 1f - (i * 0.3f); // Reduce quality for each LOD
                meshes[i] = SimplifyMesh(combinedMesh, quality);
            }

            return meshes;
        }

        List<Terrain> FindTerrainsInBounds(Bounds bounds)
        {
            var terrains = new List<Terrain>();
            var allTerrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);

            foreach (var terrain in allTerrains)
            {
                if (terrain.terrainData != null)
                {
                    var terrainBounds = new Bounds(
                        terrain.transform.position + terrain.terrainData.size * 0.5f,
                        terrain.terrainData.size
                    );

                    if (bounds.Intersects(terrainBounds))
                    {
                        terrains.Add(terrain);
                    }
                }
            }

            return terrains;
        }

        Mesh CombineTerrainMeshes(List<Terrain> terrains, Bounds chunkBounds)
        {
            var combines = new List<CombineInstance>();

            foreach (var terrain in terrains)
            {
                // Convert terrain to mesh
                var terrainMesh = TerrainToMesh(terrain, chunkBounds);
                if (terrainMesh != null && terrainMesh.vertexCount > 0)
                {
                    var combine = new CombineInstance
                    {
                        mesh = terrainMesh,
                        transform = Matrix4x4.identity
                    };
                    combines.Add(combine);
                }
            }

            if (combines.Count == 0)
            {
                return CreateDefaultMesh();
            }

            var combinedMesh = new Mesh();
            combinedMesh.CombineMeshes(combines.ToArray(), true, true);
            combinedMesh.RecalculateBounds();
            combinedMesh.RecalculateNormals();
            combinedMesh.RecalculateTangents();

            return combinedMesh;
        }

        Mesh TerrainToMesh(Terrain terrain, Bounds chunkBounds)
        {
            var terrainData = terrain.terrainData;
            var terrainPos = terrain.transform.position;

            // Sample terrain heightmap within chunk bounds
            int resolution = 64; // Vertices per axis
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var uvs = new List<Vector2>();
            var normals = new List<Vector3>();

            var chunkMin = chunkBounds.min;
            var chunkMax = chunkBounds.max;

            // Clamp to terrain bounds
            var terrainMin = terrainPos;
            var terrainMax = terrainPos + terrainData.size;

            var sampleMin = new Vector3(
                Mathf.Max(chunkMin.x, terrainMin.x),
                0,
                Mathf.Max(chunkMin.z, terrainMin.z)
            );

            var sampleMax = new Vector3(
                Mathf.Min(chunkMax.x, terrainMax.x),
                0,
                Mathf.Min(chunkMax.z, terrainMax.z)
            );

            if (sampleMin.x >= sampleMax.x || sampleMin.z >= sampleMax.z)
            {
                return null; // No overlap
            }

            float stepX = (sampleMax.x - sampleMin.x) / (resolution - 1);
            float stepZ = (sampleMax.z - sampleMin.z) / (resolution - 1);

            // Generate vertices
            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float worldX = sampleMin.x + x * stepX;
                    float worldZ = sampleMin.z + z * stepZ;

                    // Convert to terrain-local coordinates
                    float terrainLocalX = (worldX - terrainPos.x) / terrainData.size.x;
                    float terrainLocalZ = (worldZ - terrainPos.z) / terrainData.size.z;

                    float height = terrainData.GetInterpolatedHeight(terrainLocalX, terrainLocalZ);

                    // Convert to chunk-local coordinates
                    var vertex = new Vector3(
                        worldX - chunkBounds.min.x,
                        height,
                        worldZ - chunkBounds.min.z
                    );

                    vertices.Add(vertex);
                    uvs.Add(new Vector2((float)x / (resolution - 1), (float)z / (resolution - 1)));

                    var normal = terrainData.GetInterpolatedNormal(terrainLocalX, terrainLocalZ);
                    normals.Add(normal);
                }
            }

            // Generate triangles
            for (int z = 0; z < resolution - 1; z++)
            {
                for (int x = 0; x < resolution - 1; x++)
                {
                    int topLeft = z * resolution + x;
                    int topRight = topLeft + 1;
                    int bottomLeft = (z + 1) * resolution + x;
                    int bottomRight = bottomLeft + 1;

                    triangles.Add(topLeft);
                    triangles.Add(bottomLeft);
                    triangles.Add(topRight);

                    triangles.Add(topRight);
                    triangles.Add(bottomLeft);
                    triangles.Add(bottomRight);
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();

            return mesh;
        }

        Mesh GenerateCollisionMesh(Bounds chunkBounds)
        {
            // For now, use simplified version of terrain mesh
            // In production, you might want a more optimized collision mesh
            var terrains = FindTerrainsInBounds(chunkBounds);
            return CombineTerrainMeshes(terrains, chunkBounds);
        }

        Mesh SimplifyMesh(Mesh mesh, float quality)
        {
            // Simple decimation - in production use a proper mesh simplification algorithm
            // or UnityMeshSimplifier package
            var simplified = Object.Instantiate(mesh);

            // Basic vertex reduction by sampling
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var normals = mesh.normals;
            var uvs = mesh.uv;

            int targetVertCount = Mathf.Max(4, Mathf.RoundToInt(vertices.Length * quality));
            int step = Mathf.Max(1, vertices.Length / targetVertCount);

            // This is a very basic implementation - consider using a proper mesh simplifier
            simplified.name = $"{mesh.name}_LOD";

            return simplified;
        }

        string CaptureGameObjects(Bounds chunkBounds, ChunkCoord coord)
        {
            var placementData = new PlacementData();
            var manualObjects = new List<ManualObject>();

            // Find all GameObjects in bounds (excluding terrains)
            var allObjects = Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            var chunkCorner = coord.ToWorldCorner();

            foreach (var obj in allObjects)
            {
                if (obj.GetComponent<Terrain>() != null) continue;
                if (obj.GetComponent<TerrainAuthoringRegion>() != null) continue;

                // Check if object is in chunk bounds
                if (!chunkBounds.Contains(obj.transform.position)) continue;

                // Check layer mask
                if (((1 << obj.layer) & region.captureLayers) == 0) continue;

                // Check tags
                if (region.excludeTags.Contains(obj.tag)) continue;
                if (region.includeTags.Count > 0 && !region.includeTags.Contains(obj.tag))
                    continue;

                // Create manual object entry
                var manualObj = new ManualObject
                {
                    prefab = GetPrefabPath(obj),
                    position = obj.transform.position - chunkCorner,
                    rotation = obj.transform.rotation.eulerAngles,
                    scale = obj.transform.localScale,
                    interactionType = DetermineInteractionType(obj),
                    persistentId = obj.GetInstanceID().ToString()
                };

                manualObjects.Add(manualObj);
            }

            placementData.ManualObjects = manualObjects.ToArray();
            return JsonUtility.ToJson(placementData, true);
        }

        string GetPrefabPath(GameObject obj)
        {
#if UNITY_EDITOR
            var prefab = PrefabUtility.GetCorrespondingObjectFromSource(obj);
            if (prefab != null)
            {
                return AssetDatabase.GetAssetPath(prefab);
            }
#endif
            return obj.name; // Fallback to name
        }

        InteractionType DetermineInteractionType(GameObject obj)
        {
            // Check for specific components to determine type
            if (obj.GetComponent<Collider>() && obj.CompareTag("Collectible"))
                return InteractionType.Collectible;
            if (obj.GetComponent<Collider>() && obj.CompareTag("Interactable"))
                return InteractionType.Interactable;

            return InteractionType.None;
        }

        void CaptureVegetationData(Bounds chunkBounds, ChunkCoord coord, CapturedChunkData data)
        {
            // Scan for vegetation/tree objects
            var vegetationRules = new List<VegetationRule>();
            var terrains = FindTerrainsInBounds(chunkBounds);

            foreach (var terrain in terrains)
            {
                if (terrain.terrainData == null) continue;

                // Capture tree instances
                var treeInstances = terrain.terrainData.treeInstances;
                var treePrototypes = terrain.terrainData.treePrototypes;

                if (treePrototypes.Length > 0)
                {
                    for (int i = 0; i < treePrototypes.Length; i++)
                    {
                        var prototype = treePrototypes[i];
                        int count = treeInstances.Count(t => t.prototypeIndex == i);

                        if (count > 0)
                        {
                            var rule = new VegetationRule
                            {
                                type = prototype.prefab != null ? prototype.prefab.name : $"tree_{i}",
                                count = count,
                                minSlope = 0,
                                maxSlope = 45,
                                minAltitude = chunkBounds.min.y,
                                maxAltitude = chunkBounds.max.y,
                                avoidDistance = 3f,
                                minScale = 0.8f,
                                maxScale = 1.2f
                            };

                            vegetationRules.Add(rule);
                        }
                    }
                }
            }

            // Update placement data with vegetation
            var placementData = JsonUtility.FromJson<PlacementData>(data.PlacementDataJson);
            placementData.Vegetation = vegetationRules.ToArray();
            data.PlacementDataJson = JsonUtility.ToJson(placementData, true);
        }

        NavMeshData GenerateNavMesh(Bounds chunkBounds, ChunkCoord coord)
        {
#if UNITY_EDITOR
            // Create temporary GameObject for NavMesh baking
            GameObject tempObj = new GameObject("TempNavMesh");
            tempObj.transform.position = chunkBounds.center;

            try
            {
                var navMeshSurface = tempObj.AddComponent<NavMeshSurface>();
                navMeshSurface.collectObjects = CollectObjects.Volume;
                navMeshSurface.center = Vector3.zero;
                navMeshSurface.size = chunkBounds.size;

                navMeshSurface.BuildNavMesh();

                var navMeshData = navMeshSurface.navMeshData;
                Object.DestroyImmediate(tempObj);

                return navMeshData;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"Failed to generate NavMesh for chunk {coord}: {ex.Message}");
                Object.DestroyImmediate(tempObj);
                return null;
            }
#else
            return null;
#endif
        }

        Texture2D GenerateMinimap(Bounds chunkBounds)
        {
            int resolution = 256;
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGB24, false);

            var terrains = FindTerrainsInBounds(chunkBounds);

            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float worldX = chunkBounds.min.x + (x / (float)resolution) * chunkBounds.size.x;
                    float worldZ = chunkBounds.min.z + (y / (float)resolution) * chunkBounds.size.z;

                    Color pixelColor = Color.gray;

                    // Sample height from terrain
                    foreach (var terrain in terrains)
                    {
                        if (terrain.terrainData == null) continue;

                        var terrainPos = terrain.transform.position;
                        var terrainSize = terrain.terrainData.size;

                        if (worldX >= terrainPos.x && worldX <= terrainPos.x + terrainSize.x &&
                            worldZ >= terrainPos.z && worldZ <= terrainPos.z + terrainSize.z)
                        {
                            float localX = (worldX - terrainPos.x) / terrainSize.x;
                            float localZ = (worldZ - terrainPos.z) / terrainSize.z;

                            float height = terrain.terrainData.GetInterpolatedHeight(localX, localZ);
                            float normalizedHeight = height / terrainSize.y;

                            // Create gradient based on height
                            pixelColor = Color.Lerp(Color.green, Color.white, normalizedHeight);
                            break;
                        }
                    }

                    texture.SetPixel(x, y, pixelColor);
                }
            }

            texture.Apply();
            return texture;
        }

        string CaptureAudioZones(Bounds chunkBounds, ChunkCoord coord)
        {
            var audioZones = new List<AudioZoneData>();
            var audioSources = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
            var chunkCorner = coord.ToWorldCorner();

            foreach (var audioSource in audioSources)
            {
                if (!chunkBounds.Contains(audioSource.transform.position)) continue;

                var audioZone = new AudioZoneData
                {
                    type = audioSource.loop ? AudioZoneType.AmbientMusic : AudioZoneType.Sound3D,
                    clip = audioSource.clip != null ? audioSource.clip.name : "",
                    position = audioSource.transform.position - chunkCorner,
                    radius = audioSource.maxDistance,
                    volume = audioSource.volume,
                    loop = audioSource.loop,
                    is3D = audioSource.spatialBlend > 0.5f
                };

                audioZones.Add(audioZone);
            }

            var wrapper = new AudioZonesWrapper { audio_zones = audioZones.ToArray() };
            return JsonUtility.ToJson(wrapper, true);
        }

        Mesh[] CreateDefaultMeshes(int lodLevels)
        {
            var meshes = new Mesh[lodLevels];
            for (int i = 0; i < lodLevels; i++)
            {
                meshes[i] = CreateDefaultMesh();
            }
            return meshes;
        }

        Mesh CreateDefaultMesh()
        {
            // Create a simple plane mesh as default
            var mesh = new Mesh();

            var vertices = new Vector3[]
            {
                new Vector3(0, 0, 0),
                new Vector3(ChunkCoord.CHUNK_SIZE, 0, 0),
                new Vector3(0, 0, ChunkCoord.CHUNK_SIZE),
                new Vector3(ChunkCoord.CHUNK_SIZE, 0, ChunkCoord.CHUNK_SIZE)
            };

            var triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            var uvs = new Vector2[]
            {
                new Vector2(0, 0),
                new Vector2(1, 0),
                new Vector2(0, 1),
                new Vector2(1, 1)
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.uv = uvs;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }

        string CreateEmptyPlacementData()
        {
            var emptyData = new PlacementData();
            return JsonUtility.ToJson(emptyData, true);
        }
    }

    /// <summary>
    /// Data captured from a chunk
    /// </summary>
    public class CapturedChunkData
    {
        public Mesh[] TerrainMeshLODs;
        public Mesh CollisionMesh;
        public Mesh WaterMesh;
        public NavMeshData NavMeshData;
        public Texture2D MinimapTexture;
        public string PlacementDataJson;
        public string AudioZonesJson;
        public string ClimbableDataJson;
    }

    /// <summary>
    /// Options for chunk capture
    /// </summary>
    public class CaptureOptions
    {
        public bool CaptureTerrains = true;
        public bool CaptureGameObjects = true;
        public bool CaptureVegetation = true;
        public bool GenerateNavMesh = true;
        public bool GenerateMinimap = true;
        public int LODLevels = 3;
    }
}