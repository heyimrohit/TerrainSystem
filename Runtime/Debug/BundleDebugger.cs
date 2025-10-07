using UnityEngine;
using UnityEditor;
using System.IO;

#if UNITY_EDITOR
namespace Aetheriaum.TerrainSystem.Editor
{
    /// <summary>
    /// Debug utility to inspect bundle contents
    /// </summary>
    public class BundleDebugger : EditorWindow
    {
        private string bundlePath = "";
        private Vector2 scrollPos;
        private string[] assetNames;
        private UnityEngine.Object[] loadedAssets;

        [MenuItem("Tools/Terrain/Debug Bundle Contents")]
        static void ShowWindow()
        {
            var window = GetWindow<BundleDebugger>("Bundle Debugger");
            window.minSize = new Vector2(500, 400);
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Bundle Content Inspector", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            EditorGUILayout.BeginHorizontal();
            bundlePath = EditorGUILayout.TextField("Bundle Path", bundlePath);
            if (GUILayout.Button("Browse", GUILayout.Width(60)))
            {
                string path = EditorUtility.OpenFilePanel(
                    "Select Bundle",
                    Path.Combine(Application.streamingAssetsPath, "Chunks"),
                    "bundle"
                );
                if (!string.IsNullOrEmpty(path))
                {
                    bundlePath = path;
                }
            }
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("Load Bundle", GUILayout.Height(30)))
            {
                LoadBundle();
            }

            EditorGUILayout.Space();

            if (assetNames != null && assetNames.Length > 0)
            {
                EditorGUILayout.LabelField($"Found {assetNames.Length} asset names:", EditorStyles.boldLabel);

                scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

                foreach (string name in assetNames)
                {
                    EditorGUILayout.LabelField($"  • {name}");
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField($"Loaded {loadedAssets?.Length ?? 0} assets:", EditorStyles.boldLabel);

                if (loadedAssets != null)
                {
                    foreach (var asset in loadedAssets)
                    {
                        if (asset != null)
                        {
                            EditorGUILayout.BeginHorizontal();
                            EditorGUILayout.LabelField($"  • {asset.name}", GUILayout.Width(200));
                            EditorGUILayout.LabelField($"({asset.GetType().Name})", GUILayout.Width(150));

                            // Show details for specific types
                            if (asset is Mesh mesh)
                            {
                                EditorGUILayout.LabelField($"Verts: {mesh.vertexCount}", GUILayout.Width(100));
                            }
                            else if (asset is TextAsset textAsset)
                            {
                                EditorGUILayout.LabelField($"Size: {textAsset.text.Length} chars", GUILayout.Width(150));
                                if (GUILayout.Button("Show Content", GUILayout.Width(100)))
                                {
                                    Debug.Log($"Content of {asset.name}:\n{textAsset.text}");
                                }
                            }
                            else if (asset is Texture2D tex)
                            {
                                EditorGUILayout.LabelField($"{tex.width}x{tex.height}", GUILayout.Width(100));
                            }

                            EditorGUILayout.EndHorizontal();
                        }
                    }
                }

                EditorGUILayout.EndScrollView();
            }
            else if (assetNames != null)
            {
                EditorGUILayout.HelpBox("Bundle loaded but contains no assets!", MessageType.Warning);
            }
        }

        void LoadBundle()
        {
            if (string.IsNullOrEmpty(bundlePath))
            {
                EditorUtility.DisplayDialog("Error", "Please select a bundle file", "OK");
                return;
            }

            if (!File.Exists(bundlePath))
            {
                EditorUtility.DisplayDialog("Error", "Bundle file not found", "OK");
                return;
            }

            try
            {
                var bundle = AssetBundle.LoadFromFile(bundlePath);

                if (bundle == null)
                {
                    EditorUtility.DisplayDialog("Error", "Failed to load bundle", "OK");
                    return;
                }

                // Get all asset names
                assetNames = bundle.GetAllAssetNames();

                // Load all assets
                loadedAssets = bundle.LoadAllAssets();

                Debug.Log($"Loaded bundle: {Path.GetFileName(bundlePath)}");
                Debug.Log($"Asset names: {assetNames.Length}");
                Debug.Log($"Loaded assets: {loadedAssets.Length}");

                // Log detailed info
                foreach (var asset in loadedAssets)
                {
                    if (asset != null)
                    {
                        Debug.Log($"  - {asset.name} ({asset.GetType().Name})");
                    }
                }

                // Unload bundle (keep assets in memory for inspection)
                bundle.Unload(false);
            }
            catch (System.Exception ex)
            {
                EditorUtility.DisplayDialog("Error", $"Failed to load bundle:\n{ex.Message}", "OK");
                Debug.LogError(ex);
            }
        }
    }
}
#endif