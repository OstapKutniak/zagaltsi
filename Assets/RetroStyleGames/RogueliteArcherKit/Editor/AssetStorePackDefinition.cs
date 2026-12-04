using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using System.Reflection;
using UnityEditor.Search;
using Object = UnityEngine.Object;

namespace Editor.AssetStorePackExporter
{
    [CreateAssetMenu(fileName = "NewAssetStorePack", menuName = "RetroStyleGames/Asset Store Pack")]
    public class AssetStorePackDefinition : ScriptableObject
    {
        [Header("Package")]
        [Tooltip("Root folder of package files.")]
        [SerializeField] private DefaultAsset packageRootFolder;
        
        [Header("Content")]
        [Tooltip("The pack's documentation (.md) file.")]
        [SerializeField] private TextAsset documentation;

        [Tooltip("Assets and folders that ship with this pack")]
        [SerializeField] private List<Object> assets;
        
        [Tooltip("Open output folder after exporting.")]
        [SerializeField] private bool openOutputFolderAfterExport;

        private const string OutputFolder = "Exports";
        
        public void ExportPackage()
        {
            string packageFolder = ValidateOutputPath(OutputFolder, packageRootFolder.name);
            
            string packageName = packageRootFolder.name + "_" + name;
            string outputFilePath = GetPackageOutputPath(packageFolder, packageName);
            string[] exportedPackageAssetList = GetExportedPackageAssetList(assets, documentation);
            
            HashSet<string> finalAssetPaths = new();
            foreach (string assetPath in exportedPackageAssetList)
            {
                foreach (string contentPath in ExpandFolder(assetPath))
                {
                    string[] dependencies = AssetDatabase.GetDependencies(contentPath, true);
                    foreach (string depPath in dependencies)
                    {
                        if (depPath.StartsWith("Packages/"))
                        {
                            continue;
                        }
                        finalAssetPaths.Add(depPath);
                    }
                }
            }
            
            string[] filteredPackageAssetList = new string[finalAssetPaths.Count];
            finalAssetPaths.CopyTo(filteredPackageAssetList);
            
            if (openOutputFolderAfterExport)
            {
                AssetDatabase.ExportPackage(filteredPackageAssetList, outputFilePath, ExportPackageOptions.Recurse | ExportPackageOptions.Interactive);
            }
            else
            {
                AssetDatabase.ExportPackage(filteredPackageAssetList, outputFilePath, ExportPackageOptions.Recurse);
            }
            
            Debug.Log($"[AssetStorePack] Exported '{packageName}.unitypackage' ({exportedPackageAssetList.Length} entries) to '{outputFilePath}'.", this);
        }
        
        public void OpenExportPackageWindow()
        {
            Object[] selectedObjects = Selection.objects;

            Selection.objects = assets.ToArray();
            Selection.objects = Selection.objects.Append(documentation).ToArray();

            Type type = typeof(EditorWindow).Assembly.GetType("UnityEditor.PackageExport");
            EditorWindow window = EditorWindow.GetWindow(type);
            
            FieldInfo field = type.GetField("m_IncludeScripts", BindingFlags.Instance | BindingFlags.NonPublic);
            field?.SetValue(window, false);
            
            MethodInfo buildAssetList = type.GetMethod("BuildAssetList", BindingFlags.Instance | BindingFlags.NonPublic);
            buildAssetList?.Invoke(window, null);

            window.Repaint();

            Selection.objects = selectedObjects;
        }
        
        private static string ValidateOutputPath(string mainFolderName, string subFolderName)
        {
            string subFolderPath = Path.Combine(mainFolderName, subFolderName);
            if (!Directory.Exists(subFolderPath))
            {
                Directory.CreateDirectory(subFolderPath);
            }
            return subFolderPath.Replace('\\', '/');
        }

        /// <summary>
        /// A folder has no dependencies of its own, so its contents are enumerated to pull in what they
        /// reference outside the folder (e.g. the shared RSG shaders). The folder path itself is kept.
        /// </summary>
        private static IEnumerable<string> ExpandFolder(string assetPath)
        {
            if (!AssetDatabase.IsValidFolder(assetPath))
            {
                return new[] { assetPath };
            }

            return AssetDatabase.FindAssets("", new[] { assetPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .Prepend(assetPath);
        }

        private static string GetPackageOutputPath(string folderName, string packageName)
        {
            string fileName = packageName + ".unitypackage";
            string fullPath = Path.Combine(folderName, fileName);
            return fullPath.Replace('\\', '/');
        }

        private static string[] GetExportedPackageAssetList(IReadOnlyList<Object> objects, TextAsset doc)
        {
            IEnumerable<string> objectsForExport = objects.Select(AssetDatabase.GetAssetPath).Append(AssetDatabase.GetAssetPath(doc));

            return objectsForExport.ToArray();
        }
    }
    
    [CustomEditor(typeof(AssetStorePackDefinition))]
    public class AssetStorePackDefinitionEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var pack = (AssetStorePackDefinition)target;

            using (new EditorGUI.DisabledScope())
            {
                if (GUILayout.Button("Preview Export Files", GUILayout.Height(30f)))
                    pack.OpenExportPackageWindow();
                
                if (GUILayout.Button("Export Package", GUILayout.Height(30f)))
                    pack.ExportPackage();
            }
        }
    }
}
