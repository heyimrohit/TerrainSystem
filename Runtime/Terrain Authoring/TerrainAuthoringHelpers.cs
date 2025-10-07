using UnityEngine;
using UnityEditor;
using Aetheriaum.TerrainSystem.Core;

#if UNITY_EDITOR
namespace Aetheriaum.TerrainSystem.Editor
{
    /// <summary>
    /// Helper utilities for terrain authoring workflow
    /// </summary>
    public static class TerrainAuthoringHelpers
    {
        [MenuItem("GameObject/Terrain/Create Authoring Region", false, 10)]
        static void CreateAuthoringRegion(MenuCommand menuCommand)
        {
            GameObject regionObj = new GameObject("TerrainAuthoringRegion");
            var region = regionObj.AddComponent<TerrainAuthoringRegion>();

            // Position at scene view center or selected object
            if (SceneView.lastActiveSceneView != null)
            {
                regionObj.transform.position = SceneView.lastActiveSceneView.pivot;
            }

            GameObjectUtility.SetParentAndAlign(regionObj, menuCommand.context as GameObject);
            Undo.RegisterCreatedObjectUndo(regionObj, "Create Authoring Region");
            Selection.activeObject = regionObj;
        }

        [MenuItem("Tools/Terrain/Quick Setup")]
        static void QuickSetup()
        {
            // Create necessary folders
            CreateFolderIfNotExists("Assets/TerrainChunks");
            CreateFolderIfNotExists("Assets/StreamingAssets");
            CreateFolderIfNotExists("Assets/StreamingAssets/Chunks");

            // Create or find terrain authoring region
            var existingRegion = Object.FindFirstObjectByType<TerrainAuthoringRegion>();
            if (existingRegion == null)
            {
                GameObject regionObj = new GameObject("TerrainAuthoringRegion");
                var region = regionObj.AddComponent<TerrainAuthoringRegion>();

                // Center on all terrains if they exist
                var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
                if (terrains.Length > 0)
                {
                    Bounds totalBounds = new Bounds(terrains[0].transform.position, Vector3.zero);
                    foreach (var terrain in terrains)
                    {
                        totalBounds.Encapsulate(new Bounds(
                            terrain.transform.position + terrain.terrainData.size * 0.5f,
                            terrain.terrainData.size
                        ));
                    }

                    region.transform.position = totalBounds.center;
                    region.regionSize = totalBounds.size;
                }

                Selection.activeObject = regionObj;
                EditorUtility.DisplayDialog("Setup Complete",
                    "Created TerrainAuthoringRegion and necessary folders.\n\n" +
                    "Next steps:\n" +
                    "1. Adjust the region size to cover your terrain\n" +
                    "2. Open Tools ? Terrain ? Terrain Authoring System\n" +
                    "3. Click 'Capture & Build Bundles'",
                    "OK");
            }
            else
            {
                Selection.activeObject = existingRegion.gameObject;
                EditorUtility.DisplayDialog("Setup Complete",
                    "Folders created. Found existing TerrainAuthoringRegion.",
                    "OK");
            }
        }

        [MenuItem("Tools/Terrain/Validate Chunk at Position")]
        static void ValidateChunkAtPosition()
        {
            var window = ScriptableObject.CreateInstance<ChunkPositionValidator>();
            window.ShowUtility();
        }

        static void CreateFolderIfNotExists(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string parentFolder = System.IO.Path.GetDirectoryName(path).Replace("\\", "/");
                string newFolderName = System.IO.Path.GetFileName(path);
                AssetDatabase.CreateFolder(parentFolder, newFolderName);
            }
        }
    }

    /// <summary>
    /// Small utility window to check what chunk a position belongs to
    /// </summary>
    public class ChunkPositionValidator : EditorWindow
    {
        private Vector3 testPosition = Vector3.zero;
        private ChunkCoord resultCoord;

        void OnGUI()
        {
            titleContent = new GUIContent("Chunk Position Validator");

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Check which chunk contains a position", EditorStyles.boldLabel);

            testPosition = EditorGUILayout.Vector3Field("Test Position", testPosition);

            if (GUILayout.Button("Calculate Chunk"))
            {
                resultCoord = ChunkCoord.FromWorldPosition(testPosition);
            }

            EditorGUILayout.Space(10);

            if (resultCoord.IsValid())
            {
                EditorGUILayout.LabelField("Result:", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Chunk Coordinate: {resultCoord}");
                EditorGUILayout.LabelField($"Chunk ID: {resultCoord.GetChunkId()}");
                EditorGUILayout.LabelField($"Bundle Name: {resultCoord.GetBundleName()}");
                EditorGUILayout.LabelField($"World Center: {resultCoord.ToWorldPosition()}");
                EditorGUILayout.LabelField($"World Corner: {resultCoord.ToWorldCorner()}");
                EditorGUILayout.LabelField($"Valid: {resultCoord.IsValid()}");

                EditorGUILayout.Space(10);

                if (GUILayout.Button("Create Gizmo at Chunk"))
                {
                    CreateChunkGizmo(resultCoord);
                }
            }
            else
            {
                EditorGUILayout.HelpBox("Invalid chunk coordinate", MessageType.Warning);
            }
        }

        void CreateChunkGizmo(ChunkCoord coord)
        {
            GameObject gizmoObj = new GameObject($"ChunkGizmo_{coord.GetChunkId()}");
            gizmoObj.transform.position = coord.ToWorldPosition();

            var gizmo = gizmoObj.AddComponent<ChunkGizmo>();
            gizmo.chunkCoord = coord;

            Selection.activeGameObject = gizmoObj;
        }
    }

    /// <summary>
    /// Visual gizmo for a chunk
    /// </summary>
    public class ChunkGizmo : MonoBehaviour
    {
        public ChunkCoord chunkCoord;
        public Color gizmoColor = Color.cyan;

        void OnDrawGizmos()
        {
            Gizmos.color = gizmoColor;
            var center = chunkCoord.ToWorldPosition();
            var size = Vector3.one * ChunkCoord.CHUNK_SIZE;

            Gizmos.DrawWireCube(center, size);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            var center = chunkCoord.ToWorldPosition();
            var size = Vector3.one * ChunkCoord.CHUNK_SIZE;

            Gizmos.DrawWireCube(center, size);

            UnityEditor.Handles.Label(center,
                $"Chunk: {chunkCoord}\n" +
                $"ID: {chunkCoord.GetChunkId()}\n" +
                $"Size: {ChunkCoord.CHUNK_SIZE}m");
        }
    }

    /// <summary>
    /// Custom inspector for TerrainAuthoringRegion
    /// </summary>
    [CustomEditor(typeof(TerrainAuthoringRegion))]
    public class TerrainAuthoringRegionEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var region = (TerrainAuthoringRegion)target;

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Quick Actions", EditorStyles.boldLabel);

            if (GUILayout.Button("Fit to Scene Terrains"))
            {
                FitToTerrains(region);
            }

            if (GUILayout.Button("Snap to Chunk Grid"))
            {
                SnapToChunkGrid(region);
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Info", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Chunks: {region.GetChunkCount()}");
            EditorGUILayout.LabelField($"World Bounds: {region.GetWorldBounds()}");

            var firstChunk = region.GetChunkCoordinates().Count > 0 ?
                region.GetChunkCoordinates()[0] : ChunkCoord.Invalid;
            EditorGUILayout.LabelField($"First Chunk: {firstChunk}");
        }

        void FitToTerrains(TerrainAuthoringRegion region)
        {
            var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
            if (terrains.Length == 0)
            {
                EditorUtility.DisplayDialog("No Terrains", "No terrains found in scene", "OK");
                return;
            }

            Bounds totalBounds = new Bounds(terrains[0].transform.position, Vector3.zero);
            foreach (var terrain in terrains)
            {
                totalBounds.Encapsulate(new Bounds(
                    terrain.transform.position + terrain.terrainData.size * 0.5f,
                    terrain.terrainData.size
                ));
            }

            Undo.RecordObject(region.transform, "Fit to Terrains");
            Undo.RecordObject(region, "Fit to Terrains");

            region.transform.position = totalBounds.center;
            region.regionSize = totalBounds.size;

            EditorUtility.SetDirty(region);
        }

        void SnapToChunkGrid(TerrainAuthoringRegion region)
        {
            Undo.RecordObject(region.transform, "Snap to Grid");
            Undo.RecordObject(region, "Snap to Grid");

            var pos = region.transform.position;
            var size = region.regionSize;

            // Snap position to chunk boundaries
            pos.x = Mathf.Round(pos.x / ChunkCoord.CHUNK_SIZE) * ChunkCoord.CHUNK_SIZE;
            pos.y = Mathf.Round(pos.y / ChunkCoord.CHUNK_SIZE) * ChunkCoord.CHUNK_SIZE;
            pos.z = Mathf.Round(pos.z / ChunkCoord.CHUNK_SIZE) * ChunkCoord.CHUNK_SIZE;

            // Snap size to chunk boundaries
            size.x = Mathf.Round(size.x / ChunkCoord.CHUNK_SIZE) * ChunkCoord.CHUNK_SIZE;
            size.y = Mathf.Round(size.y / ChunkCoord.CHUNK_SIZE) * ChunkCoord.CHUNK_SIZE;
            size.z = Mathf.Round(size.z / ChunkCoord.CHUNK_SIZE) * ChunkCoord.CHUNK_SIZE;

            region.transform.position = pos;
            region.regionSize = size;

            EditorUtility.SetDirty(region);
        }
    }
}
#endif