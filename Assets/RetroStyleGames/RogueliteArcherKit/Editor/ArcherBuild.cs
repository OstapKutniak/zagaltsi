using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;

namespace RSG.Archer.Editor {
[Serializable] public class SourceRow { public string source,key,group,variant,modelPath,materialSlot; public bool floor; public int sourceTriangles,sourceVertices; public float[] dimensions,expectedMin; }
[Serializable] public class SourceManifest { public SourceRow[] objects; }
[Serializable] public class ModelReport { public string key,prefab,model,guid,material; public int triangles,vertices; public Vector3 size,min,max; public string[] transforms; }
[Serializable] public class BuildReport { public string unity; public int totalTriangles; public ModelReport[] modules; public string[] failures; }

public static class ArcherBuild {
 public const string Root="Assets/RetroStyleGames/RogueliteArcherKit";
 public const string Prefabs=Root+"/URP/Prefabs";
 public static string Output => Environment.GetEnvironmentVariable("ARCHER_REPORT_DIR") ?? Path.GetFullPath("../Context/Unity_URP");
 public static SourceRow[] Rows => JsonUtility.FromJson<SourceManifest>(File.ReadAllText(Root+"/Editor/ArcherSourceManifest.json")).objects;
 public static string PrefabPath(string key)=>Prefabs+"/P_RSG_Archer_"+key+".prefab";
 public static Bounds BoundsOf(GameObject go){var rs=go.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;foreach(var r in rs.Skip(1)) b.Encapsulate(r.bounds);return b;}
 public static void Initialize(){
  Directory.CreateDirectory(Output);
  PlayerSettings.companyName="RetroStyleGames";PlayerSettings.productName="Roguelite Archer Kit";PlayerSettings.colorSpace=ColorSpace.Linear;
  ConfigurePipeline();
  foreach(string path in AssetDatabase.FindAssets("t:Texture2D",new[]{Root+"/Base/Textures"}).Select(AssetDatabase.GUIDToAssetPath)){
   var ti=(TextureImporter)AssetImporter.GetAtPath(path);bool normal=path.EndsWith("_N.png");ti.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;ti.sRGBTexture=!normal;ti.convertToNormalmap=false;ti.flipGreenChannel=false;ti.alphaSource=path.EndsWith("_Decor_BC.png")?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;ti.alphaIsTransparency=path.EndsWith("_Decor_BC.png");ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Clamp;ti.filterMode=FilterMode.Bilinear;ti.anisoLevel=4;ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();
  }
  foreach(var row in Rows){
   string matpath=Root+"/URP/Materials/M_RSG_Archer_"+row.group+(row.group=="Decor"&&row.key.Contains("Leaves")?"_Leaves":"")+"_URP.mat";
   var mat=AssetDatabase.LoadAssetAtPath<Material>(matpath);
   if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(mat,matpath);}
   mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Base/Textures/T_RSG_Archer_"+row.group+"_BC.png"));mat.SetColor("_BaseColor",Color.white);mat.SetFloat("_Metallic",0);mat.SetFloat("_Smoothness",0.12f);mat.enableInstancing=true;EditorUtility.SetDirty(mat);
   var normalMap=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Base/Textures/T_RSG_Archer_"+row.group+"_N.png");if(normalMap){mat.SetTexture("_BumpMap",normalMap);mat.SetFloat("_BumpScale",1);mat.EnableKeyword("_NORMALMAP");}
   var mi=(ModelImporter)AssetImporter.GetAtPath(row.modelPath);mi.globalScale=1;mi.useFileScale=true;mi.bakeAxisConversion=true;mi.importAnimation=false;mi.animationType=ModelImporterAnimationType.None;mi.importCameras=false;mi.importLights=false;mi.importBlendShapes=false;mi.importVisibility=false;mi.generateSecondaryUV=false;mi.meshCompression=ModelImporterMeshCompression.Off;mi.importNormals=ModelImporterNormals.Import;mi.importTangents=ModelImporterTangents.CalculateMikk;mi.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;mi.materialLocation=ModelImporterMaterialLocation.InPrefab;mi.isReadable=false;
   if(row.group=="Decor"&&row.key.Contains("Leaves"))mat=ArcherDecorAlpha.LeafMaterial(mat);mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),row.materialSlot),mat);mi.SaveAndReimport();
   // Only create prefabs when absent. Model/texture updates preserve artist prefab edits.
   if(!AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(row.key))){
    var root=new GameObject("P_RSG_Archer_"+row.key);var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(row.modelPath));model.transform.SetParent(root.transform,false);
    var b=BoundsOf(model);model.transform.localPosition=new Vector3(-b.min.x,row.floor?-b.max.y:-b.min.y,-b.min.z);
    foreach(var mf in model.GetComponentsInChildren<MeshFilter>()){var mc=mf.gameObject.AddComponent<MeshCollider>();mc.sharedMesh=mf.sharedMesh;mc.convex=false;}
    foreach(var t in root.GetComponentsInChildren<Transform>())GameObjectUtility.SetStaticEditorFlags(t.gameObject,StaticEditorFlags.BatchingStatic|StaticEditorFlags.OccluderStatic|StaticEditorFlags.OccludeeStatic);
    PrefabUtility.SaveAsPrefabAsset(root,PrefabPath(row.key));Object.DestroyImmediate(root);
   }
  }
  AssetDatabase.SaveAssets();Scan();Debug.Log("ARCHER_INITIALIZE_COMPLETE");
 }
 public static void ConfigurePipeline(){
  PlayerSettings.colorSpace=ColorSpace.Linear;
  string p=Root+"/URP/Settings/Archer_URP.asset";
  var pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(p);
  if(!pipeline){var renderer=ScriptableObject.CreateInstance<UniversalRendererData>();AssetDatabase.CreateAsset(renderer,Root+"/URP/Settings/Archer_Renderer.asset");pipeline=UniversalRenderPipelineAsset.Create(renderer);AssetDatabase.CreateAsset(pipeline,p);}
  pipeline.shadowDistance=40;pipeline.msaaSampleCount=4;pipeline.supportsHDR=true;pipeline.renderScale=1;pipeline.shadowDepthBias=1;pipeline.shadowNormalBias=1;
  GraphicsSettings.defaultRenderPipeline=pipeline;QualitySettings.renderPipeline=pipeline;QualitySettings.shadows=UnityEngine.ShadowQuality.All;QualitySettings.shadowDistance=40;EditorUtility.SetDirty(pipeline);
  foreach(string filename in new[]{"DefaultVolumeProfile.asset","UniversalRenderPipelineGlobalSettings.asset"}){
   string source="Assets/"+filename,dest=Root+"/URP/Settings/"+filename;
   if(File.Exists(source)&&!File.Exists(dest)){string error=AssetDatabase.MoveAsset(source,dest);if(!string.IsNullOrEmpty(error))throw new Exception(error);}
  }
  var global=AssetDatabase.LoadAssetAtPath<RenderPipelineGlobalSettings>(Root+"/URP/Settings/UniversalRenderPipelineGlobalSettings.asset");
  if(global)UnityEditor.Rendering.EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset<UniversalRenderPipeline>(global);
  ArcherArtPass.ConfigureShadows();
  EditorSnapSettings.move=new Vector3(.5f,.125f,.5f);EditorSnapSettings.rotate=90;
 }
 public static BuildReport Scan(){
  var result=new List<ModelReport>();var failures=new List<string>();
  foreach(var row in Rows){
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(row.key));if(!prefab){failures.Add(row.key+": missing prefab");continue;}
   var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);var b=BoundsOf(go);var meshes=go.GetComponentsInChildren<MeshFilter>().Select(m=>m.sharedMesh).ToArray();
   foreach(var t in go.GetComponentsInChildren<Transform>())if(Quaternion.Angle(t.localRotation,Quaternion.identity)>.01f || Vector3.Distance(t.localScale,Vector3.one)>.0001f)failures.Add(row.key+": non-identity rotation/scale "+t.name);
   if(go.transform.localPosition.sqrMagnitude>.00001f)failures.Add(row.key+": root offset");
   if(!(row.group=="Decor"&&row.key.Contains("Leaves"))&&go.GetComponentsInChildren<MeshCollider>().Length!=meshes.Length)failures.Add(row.key+": missing collider");
   var expected=new Vector3(row.dimensions[0],row.dimensions[2],row.dimensions[1]);if(Vector3.Distance(b.size,expected)>.001f)failures.Add(row.key+": wrong dimensions "+b.size+" expected "+expected);
   if(row.expectedMin!=null&&row.expectedMin.Length==3){var expectedMin=new Vector3(row.expectedMin[0],row.expectedMin[2],row.expectedMin[1]);if(Vector3.Distance(b.min,expectedMin)>.001f)failures.Add(row.key+": original pivot/bounds changed "+b.min+" expected "+expectedMin);}else if(Mathf.Abs(b.min.x)>.001f||Mathf.Abs(b.min.z)>.001f||Mathf.Abs(row.floor?b.max.y:b.min.y)>.001f)failures.Add(row.key+": incorrect pivot");
   foreach(var mr in go.GetComponentsInChildren<MeshRenderer>())if(mr.sharedMaterials.Any(m=>!m||m.shader.name!="Universal Render Pipeline/Lit"))failures.Add(row.key+": missing/wrong material");
   result.Add(new ModelReport{key=row.key,prefab=PrefabPath(row.key),model=row.modelPath,guid=AssetDatabase.AssetPathToGUID(PrefabPath(row.key)),triangles=meshes.Sum(m=>(int)m.GetIndexCount(0)/3),vertices=meshes.Sum(m=>m.vertexCount),size=b.size,min=b.min,max=b.max,material=AssetDatabase.GetAssetPath(go.GetComponentInChildren<MeshRenderer>().sharedMaterial),transforms=go.GetComponentsInChildren<Transform>().Select(t=>t.name+" P="+t.localPosition+" R="+t.localEulerAngles+" S="+t.localScale).ToArray()});Object.DestroyImmediate(go);
  }
  var report=new BuildReport{unity=Application.unityVersion,totalTriangles=result.Sum(r=>r.triangles),modules=result.ToArray(),failures=failures.ToArray()};Directory.CreateDirectory(Output);File.WriteAllText(Output+"/ImportedModels.json",JsonUtility.ToJson(report,true));
  if(failures.Count>0)throw new Exception(string.Join("\n",failures));return report;
 }
}
}
