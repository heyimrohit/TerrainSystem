using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;

#if UNITY_EDITOR
namespace Aetheriaum.TerrainSystem.Editor
{
    /// <summary>
    /// In-editor terrain authoring system that captures Unity terrain/objects
    /// and automatically chunks them into AssetBundles.
    /// 
    /// Usage:
    /// 1. Create terrain/place objects in Unity normally
    /// 2. Add TerrainAuthoringRegion component to define capture area
    /// 3. Click "Capture & Build Bundles" to generate chunk bundles
    /// </summary>
    public class TerrainAuthoringSystem : EditorWindow
    {
        [MenuItem("Tools/Terrain/Terrain Authoring System")]
        static void ShowWindow()
        {
            var window = GetWindow<TerrainAuthoringSystem>("Terrain Authoring");
            window.minSize = new Vector2(400, 600);
        }

        private TerrainAuthoringRegion selectedRegion;
        private Vector2 scrollPosition;
        private bool showDebugInfo = false;
        private bool captureTerrains = true;
        private bool captureGameObjects = true;
        private bool captureVegetation = true;
        private bool generateNavMesh = true;
        private bool generateMinimap = true;
        private int lodLevels = 3;
        private string outputPath = "Assets/StreamingAssets/Chunks";

        void OnGUI()
        {
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

            DrawHeader();
            DrawRegionSelection();
            DrawCaptureOptions();
            DrawOutputSettings();
            DrawActions();

            if (showDebugInfo && selectedRegion != null)
            {
                DrawDebugInfo();
            }

            EditorGUILayout.EndScrollView();
        }

        void DrawHeader()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Terrain Authoring System", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Create terrain in Unity normally, then capture and chunk it into AssetBundles.\n\n" +
                "1. Add 'TerrainAuthoringRegion' component to define capture area\n" +
                "2. Configure capture options below\n" +
                "3. Click 'Capture & Build Bundles'",
                MessageType.Info
            );
            EditorGUILayout.Space(10);
        }

        void DrawRegionSelection()
        {
            EditorGUILayout.LabelField("Region Selection", EditorStyles.boldLabel);

            selectedRegion = (TerrainAuthoringRegion)EditorGUILayout.ObjectField(
                "Authoring Region",
                selectedRegion,
                typeof(TerrainAuthoringRegion),
                true
            );

            if (selectedRegion == null)
            {
                EditorGUILayout.HelpBox("No region selected. Select or create a TerrainAuthoringRegion.", MessageType.Warning);

                if (GUILayout.Button("Create New Region"))
                {
                    CreateNewRegion();
                }
            }
            else
            {
                EditorGUILayout.HelpBox($"Region: {selectedRegion.name}\nChunks: {selectedRegion.GetChunkCount()}", MessageType.Info);

                if (GUILayout.Button("Visualize Region"))
                {
                    Selection.activeGameObject = selectedRegion.gameObject;
                    SceneView.lastActiveSceneView.FrameSelected();
                }
            }

            EditorGUILayout.Space(10);
        }

        void DrawCaptureOptions()
        {
            EditorGUILayout.LabelField("Capture Options", EditorStyles.boldLabel);

            captureTerrains = EditorGUILayout.Toggle("Capture Terrains", captureTerrains);
            captureGameObjects = EditorGUILayout.Toggle("Capture GameObjects", captureGameObjects);
            captureVegetation = EditorGUILayout.Toggle("Capture Vegetation", captureVegetation);
            generateNavMesh = EditorGUILayout.Toggle("Generate NavMesh", generateNavMesh);
            generateMinimap = EditorGUILayout.Toggle("Generate Minimap", generateMinimap);

            lodLevels = EditorGUILayout.IntSlider("LOD Levels", lodLevels, 1, 5);

            EditorGUILayout.Space(10);
        }

        void DrawOutputSettings()
        {
            EditorGUILayout.LabelField("Output Settings", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            outputPath = EditorGUILayout.TextField("Output Path", outputPath);
            if (GUILayout.Button("Browse", GUILayout.Width(60)))
            {
                string path = EditorUtility.OpenFolderPanel("Select Output Folder", "Assets", "");
                if (!string.IsNullOrEmpty(path))
                {
                    outputPath = FileUtil.GetProjectRelativePath(path);
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);
        }

        void DrawActions()
        {
            EditorGUILayout.LabelField("Actions", EditorStyles.boldLabel);

            GUI.enabled = selectedRegion != null;

            if (GUILayout.Button("Capture & Build Bundles", GUILayout.Height(40)))
            {
                CaptureAndBuildBundles();
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Preview Chunks"))
            {
                PreviewChunks();
            }
            if (GUILayout.Button("Clear Cache"))
            {
                ClearCache();
            }
            EditorGUILayout.EndHorizontal();

            showDebugInfo = EditorGUILayout.Toggle("Show Debug Info", showDebugInfo);

            GUI.enabled = true;
            EditorGUILayout.Space(10);
        }

        void DrawDebugInfo()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Debug Information", EditorStyles.boldLabel);

            var chunks = selectedRegion.GetChunkCoordinates();
            EditorGUILayout.LabelField($"Total Chunks: {chunks.Count}");
            EditorGUILayout.LabelField($"World Bounds: {selectedRegion.GetWorldBounds()}");

            if (chunks.Count > 0)
            {
                EditorGUILayout.LabelField("Chunk Coordinates:");
                foreach (var coord in chunks.Take(10))
                {
                    EditorGUILayout.LabelField($"  {coord}");
                }
                if (chunks.Count > 10)
                {
                    EditorGUILayout.LabelField($"  ... and {chunks.Count - 10} more");
                }
            }
        }

        void CreateNewRegion()
        {
            GameObject regionObj = new GameObject("TerrainAuthoringRegion");
            selectedRegion = regionObj.AddComponent<TerrainAuthoringRegion>();

            // Position at scene view center
            if (SceneView.lastActiveSceneView != null)
            {
                regionObj.transform.position = SceneView.lastActiveSceneView.pivot;
            }

            Selection.activeGameObject = regionObj;
            EditorGUIUtility.PingObject(regionObj);
        }

        void CaptureAndBuildBundles()
        {
            if (selectedRegion == null) return;

            EditorUtility.DisplayProgressBar("Capturing Terrain", "Initializing...", 0f);

            try
            {
                var capturer = new TerrainCapturer(selectedRegion);
                var chunks = selectedRegion.GetChunkCoordinates();

                for (int i = 0; i < chunks.Count; i++)
                {
                    var coord = chunks[i];
                    float progress = (float)i / chunks.Count;

                    EditorUtility.DisplayProgressBar(
                        "Capturing Terrain",
                        $"Processing chunk {coord}... ({i + 1}/{chunks.Count})",
                        progress
                    );

                    var chunkData = capturer.CaptureChunk(coord, new CaptureOptions
                    {
                        CaptureTerrains = captureTerrains,
                        CaptureGameObjects = captureGameObjects,
                        CaptureVegetation = captureVegetation,
                        GenerateNavMesh = generateNavMesh,
                        GenerateMinimap = generateMinimap,
                        LODLevels = lodLevels
                    });

                    SaveChunkAssets(coord, chunkData);
                    BuildChunkBundle(coord);
                }

                AssetDatabase.Refresh();
                EditorUtility.DisplayDialog("Success", $"Built {chunks.Count} chunk bundles!", "OK");
            }
            catch (System.Exception ex)
            {
                EditorUtility.DisplayDialog("Error", $"Failed to build bundles:\n{ex.Message}", "OK");
                Debug.LogError(ex);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        //void SaveChunkAssets(ChunkCoord coord, CapturedChunkData data)
        //{
        //    string chunkFolder = $"Assets/TerrainChunks/Chunk_{coord.x}_{coord.y}_{coord.z}";
        //    Directory.CreateDirectory(chunkFolder);

        //    // Save meshes
        //    for (int i = 0; i < data.TerrainMeshLODs.Length; i++)
        //    {
        //        AssetDatabase.CreateAsset(data.TerrainMeshLODs[i], $"{chunkFolder}/terrain_mesh_LOD{i}.asset");
        //    }
        //    AssetDatabase.CreateAsset(data.CollisionMesh, $"{chunkFolder}/collision_mesh.asset");

        //    if (data.WaterMesh != null)
        //        AssetDatabase.CreateAsset(data.WaterMesh, $"{chunkFolder}/water_mesh.asset");

        //    if (data.NavMeshData != null)
        //        AssetDatabase.CreateAsset(data.NavMeshData, $"{chunkFolder}/navmesh_data.asset");

        //    // Save JSON data
        //    File.WriteAllText($"{chunkFolder}/placement_data.json", data.PlacementDataJson);
        //    File.WriteAllText($"{chunkFolder}/audio_zones.json", data.AudioZonesJson);
        //    File.WriteAllText($"{chunkFolder}/climbable_data.json", data.ClimbableDataJson);

        //    // Save textures
        //    if (data.MinimapTexture != null)
        //    {
        //        byte[] bytes = data.MinimapTexture.EncodeToPNG();
        //        File.WriteAllBytes($"{chunkFolder}/minimap_texture.png", bytes);
        //    }

        //    AssetDatabase.Refresh();
        //}

        void SaveChunkAssets(ChunkCoord coord, CapturedChunkData data)
        {
            string chunkFolder = $"Assets/TerrainChunks/Chunk_{coord.x}_{coord.y}_{coord.z}";
            Directory.CreateDirectory(chunkFolder);

            // Save meshes
            for (int i = 0; i < data.TerrainMeshLODs.Length; i++)
            {
                AssetDatabase.CreateAsset(data.TerrainMeshLODs[i], $"{chunkFolder}/terrain_mesh_LOD{i}.asset");
            }
            AssetDatabase.CreateAsset(data.CollisionMesh, $"{chunkFolder}/collision_mesh.asset");

            if (data.WaterMesh != null)
                AssetDatabase.CreateAsset(data.WaterMesh, $"{chunkFolder}/water_mesh.asset");

            if (data.NavMeshData != null)
                AssetDatabase.CreateAsset(data.NavMeshData, $"{chunkFolder}/navmesh_data.asset");

            // FIXED: Save JSON as TextAsset so they can be bundled
            // Create TextAssets for JSON data
            var placementAsset = new TextAsset(data.PlacementDataJson);
            AssetDatabase.CreateAsset(placementAsset, $"{chunkFolder}/placement_data.asset");

            var audioAsset = new TextAsset(data.AudioZonesJson);
            AssetDatabase.CreateAsset(audioAsset, $"{chunkFolder}/audio_zones.asset");

            var climbableAsset = new TextAsset(data.ClimbableDataJson);
            AssetDatabase.CreateAsset(climbableAsset, $"{chunkFolder}/climbable_data.asset");

            // Save textures
            if (data.MinimapTexture != null)
            {
                byte[] bytes = data.MinimapTexture.EncodeToPNG();
                File.WriteAllBytes($"{chunkFolder}/minimap_texture.png", bytes);
                AssetDatabase.ImportAsset($"{chunkFolder}/minimap_texture.png");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }


        void BuildChunkBundle(ChunkCoord coord)
        {
            string chunkFolder = $"Assets/TerrainChunks/Chunk_{coord.x}_{coord.y}_{coord.z}";
            string bundleName = coord.GetBundleName();

            if (!Directory.Exists(outputPath))
                Directory.CreateDirectory(outputPath);

            var build = new AssetBundleBuild
            {
                assetBundleName = bundleName,
                assetNames = GetAllAssetPaths(chunkFolder)
            };

            BuildPipeline.BuildAssetBundles(
                outputPath,
                new[] { build },
                BuildAssetBundleOptions.None,
                EditorUserBuildSettings.activeBuildTarget
            );
        }

        string[] GetAllAssetPaths(string folder)
        {
            string[] guids = AssetDatabase.FindAssets("", new[] { folder });
            return guids.Select(g => AssetDatabase.GUIDToAssetPath(g)).ToArray();
        }

        void PreviewChunks()
        {
            if (selectedRegion != null)
            {
                selectedRegion.VisualizeChunks = !selectedRegion.VisualizeChunks;
                SceneView.RepaintAll();
            }
        }

        void ClearCache()
        {
            if (Directory.Exists("Assets/TerrainChunks"))
            {
                Directory.Delete("Assets/TerrainChunks", true);
            }
            AssetDatabase.Refresh();
        }
    }
}
#endif