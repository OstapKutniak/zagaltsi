using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad]public static class ArcherAlternativeAtlas {
 static string R=>ArcherBuild.Root;static string Request=>Path.GetFullPath("../Context/Unity_URP/AlternativeAtlasRequest.txt");
 public static string MaterialPath=>R+"/URP/Materials/M_RSG_Archer_AlternativeTile_URP.mat";
 public static string VariantPath(char v)=>R+"/URP/Variants/P_RSG_Archer_AlternativeTile_"+v+".prefab";
 static ArcherAlternativeAtlas(){EditorApplication.delayCall+=Poll;}
 static void Poll(){if(Application.isBatchMode||!File.Exists(Request))return;var token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;File.WriteAllText(Request+".done",token);try{Apply();File.WriteAllText(ArcherBuild.Output+"/AlternativeAtlasComplete.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/AlternativeAtlasError.txt",e.ToString());Debug.LogException(e);}}
 static Material MakeMaterial(){
  foreach(string suffix in new[]{"BC","N"}){string path=R+"/Base/Textures/T_RSG_Archer_AlternativeTile_"+suffix+".png";AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var ti=(TextureImporter)AssetImporter.GetAtPath(path);bool n=suffix=="N";ti.textureType=n?TextureImporterType.NormalMap:TextureImporterType.Default;ti.sRGBTexture=!n;ti.convertToNormalmap=false;ti.flipGreenChannel=false;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Clamp;ti.anisoLevel=4;ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();}
  var source=AssetDatabase.LoadAssetAtPath<Material>(R+"/URP/Materials/M_RSG_Archer_BaseTile_URP.mat");var mat=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);if(!mat){mat=new Material(source);AssetDatabase.CreateAsset(mat,MaterialPath);}else mat.CopyPropertiesFromMaterial(source);
  mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(R+"/Base/Textures/T_RSG_Archer_AlternativeTile_BC.png"));mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(R+"/Base/Textures/T_RSG_Archer_AlternativeTile_N.png"));mat.EnableKeyword("_NORMALMAP");EditorUtility.SetDirty(mat);return mat;
 }
 static Material MakeContact(Material source){string path=MaterialPath.Replace("_URP.mat","_Contact_URP.mat");var shader=Shader.Find("RetroStyleGames/Archer/Contact Lit");var mat=AssetDatabase.LoadAssetAtPath<Material>(path);if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}mat.CopyPropertiesFromMaterial(source);mat.shader=shader;mat.SetFloat("_Surface",1);mat.SetFloat("_ZWrite",1);mat.SetFloat("_ArcherFadeHeight",0);mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");mat.DisableKeyword("_ALPHATEST_ON");mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");mat.renderQueue=3000;mat.SetOverrideTag("RenderType","Transparent");mat.SetShaderPassEnabled("ShadowCaster",true);EditorUtility.SetDirty(mat);return mat;}
 static void RegisterContact(GameObject root,Material source,Material contact){var c=root.GetComponent<ArcherContactBlend>();if(!c)return;var ss=c.sourceMaterials.ToList();var cc=c.contactMaterials.ToList();int i=ss.IndexOf(source);if(i<0){ss.Add(source);cc.Add(contact);}else cc[i]=contact;c.sourceMaterials=ss.ToArray();c.contactMaterials=cc.ToArray();c.Refresh();EditorUtility.SetDirty(c);}
 static uint Hash(string s){uint h=2166136261;foreach(char c in s){h^=c;h*=16777619;}return h;}
 static string Geometry(GameObject root)=>string.Join("\n",root.GetComponentsInChildren<MeshFilter>().OrderBy(m=>m.GetInstanceID()).Select(m=>m.GetInstanceID()+"|"+AssetDatabase.GetAssetPath(m.sharedMesh)+"|"+m.sharedMesh.GetInstanceID()+"|"+m.transform.localToWorldMatrix.ToString("F6")));
 static string Mix(GameObject root,string arena,Material alt){
  string before=Geometry(root);var floors=root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.StartsWith("SM_RSG_Archer_BaseTile_")).ToArray();var counts=new List<string>();
  float seed=(Hash(arena)%1000)*.013f;
  foreach(var g in floors.GroupBy(r=>r.name.Last())){
   // Same mesh/UV quadrant, just a different atlas. Broad patches plus jitter avoid a checker pattern.
   var selected=g.OrderBy(r=>{var b=r.bounds;return Mathf.PerlinNoise(b.center.x*.24f+seed,b.center.z*.24f+17.8f)+((Hash(arena+r.transform.position.ToString("F2"))%1000)/1000f)*.16f;}).Take(Mathf.Max(1,Mathf.RoundToInt(g.Count()*.30f))).ToArray();
   foreach(var r in selected){r.sharedMaterial=alt;PrefabUtility.RecordPrefabInstancePropertyModifications(r);}counts.Add(g.Key+"="+selected.Length);
  }
  if(before!=Geometry(root))throw new Exception("Floor geometry/placement changed");return arena+": "+string.Join(",",counts)+"; floor meshes and transforms unchanged";
 }
 static void MakeVariants(Material alt){
  Directory.CreateDirectory(R+"/URP/Variants");AssetDatabase.Refresh();
  foreach(char v in "ABCD"){
   string path=VariantPath(v);if(File.Exists(path)){var existing=PrefabUtility.LoadPrefabContents(path);try{existing.GetComponentInChildren<MeshRenderer>().sharedMaterial=alt;PrefabUtility.SaveAsPrefabAsset(existing,path);}finally{PrefabUtility.UnloadPrefabContents(existing);}continue;}
   var source=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath("BaseTile_"+v));var go=(GameObject)PrefabUtility.InstantiatePrefab(source);try{go.name="P_RSG_Archer_AlternativeTile_"+v;go.GetComponentInChildren<MeshRenderer>().sharedMaterial=alt;PrefabUtility.SaveAsPrefabAsset(go,path);}finally{Object.DestroyImmediate(go);}
  }
 }
 static void Overview(){var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_Overview_URP.unity");var root=GameObject.Find("Alternative Floor Materials");if(!root)root=new GameObject("Alternative Floor Materials");
  foreach(char v in "ABCD"){if(root.transform.Find("AlternativeTile_"+v))continue;var go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath(v)));go.name="AlternativeTile_"+v;go.transform.SetParent(root.transform);go.transform.position=new Vector3((v-'A')*3,0,-2.5f);var label=new GameObject("Label AlternativeTile_"+v);label.transform.SetParent(root.transform);label.transform.position=go.transform.position+new Vector3(0,-.01f,-.45f);label.transform.rotation=Quaternion.Euler(90,0,0);var text=label.AddComponent<TextMesh>();text.text="AlternativeTile_"+v;text.characterSize=.055f;text.fontSize=48;text.anchor=TextAnchor.MiddleLeft;text.color=new Color(.76f,.84f,.79f);}
  var renderers=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);var b=renderers[0].bounds;foreach(var r in renderers.Skip(1))b.Encapsulate(r.bounds);var cam=Camera.main;cam.transform.position=b.center-cam.transform.forward*32;float x=0,y=0;foreach(float a in new[]{b.min.x,b.max.x})foreach(float c in new[]{b.min.y,b.max.y})foreach(float d in new[]{b.min.z,b.max.z}){var p=cam.transform.InverseTransformPoint(new Vector3(a,c,d));x=Mathf.Max(x,Mathf.Abs(p.x));y=Mathf.Max(y,Mathf.Abs(p.y));}cam.orthographicSize=Mathf.Max(y,x/1.2f)*1.13f;EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
 }
 [MenuItem("Tools/RetroStyleGames/Archer/Add Alternative Ground Atlas")]
 public static void Apply(){
  var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Cannot save open scenes");var alt=MakeMaterial();var contact=MakeContact(alt);MakeVariants(alt);var notes=new List<string>();
  foreach(string name in ArcherScenes.Names.Where(n=>n!="Overview")){
   string path=R+"/URP/Assemblies/P_RSG_Archer_Arena_"+name+".prefab";var prefab=PrefabUtility.LoadPrefabContents(path);try{notes.Add("Prefab "+Mix(prefab,name,alt));RegisterContact(prefab,alt,contact);PrefabUtility.SaveAsPrefabAsset(prefab,path);}finally{PrefabUtility.UnloadPrefabContents(prefab);}
   var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");var root=scene.GetRootGameObjects().First(o=>o.name.StartsWith("P_RSG_Archer_Arena_"));notes.Add("Scene "+Mix(root,name,alt));RegisterContact(root,alt,contact);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  }
  Overview();AssetDatabase.SaveAssets();File.WriteAllLines(ArcherBuild.Output+"/AlternativeAtlasReport.txt",notes);Verify();ArcherContactVerify.TestBehaviour();ArcherValidate.Run();ArcherScenes.RenderAll();ArcherValidate.Export();EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();
 }
 public static void Verify(){var alt=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);if(!alt||!alt.IsKeywordEnabled("_NORMALMAP"))throw new Exception("Missing alternative material normal");foreach(char v in "ABCD"){var baseMesh=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath("BaseTile_"+v)).GetComponentInChildren<MeshFilter>().sharedMesh;var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath(v));if(prefab.GetComponentInChildren<MeshFilter>().sharedMesh!=baseMesh||prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial!=alt||PrefabUtility.GetPrefabAssetType(prefab)!=PrefabAssetType.Variant)throw new Exception("Variant does not reuse original mesh: "+v);}File.WriteAllText(ArcherBuild.Output+"/AlternativeAtlasVerified.txt","PASS: four prefab variants reference the exact original BaseTile meshes/UVs; one alternative atlas material with baked OpenGL normals; no mesh duplication.");}
 public static void CleanRun(){ArcherBuild.ConfigurePipeline();Verify();ArcherContactVerify.TestBehaviour();ArcherValidate.Run();ArcherScenes.RenderAll();Debug.Log("ARCHER_ALTERNATIVE_CLEAN_COMPLETE");}
}
}
