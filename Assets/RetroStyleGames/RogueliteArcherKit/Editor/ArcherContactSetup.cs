using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad]public static class ArcherContactSetup {
 static string R=>ArcherBuild.Root;static string Request=>Path.GetFullPath("../Context/Unity_URP/ContactRequest.txt");
 static ArcherContactSetup(){EditorApplication.delayCall+=Poll;}
 static void Poll(){if(Application.isBatchMode||!File.Exists(Request))return;string token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;File.WriteAllText(Request+".done",token);try{Apply();File.WriteAllText(ArcherBuild.Output+"/ContactComplete.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/ContactError.txt",e.ToString());Debug.LogException(e);}}
 static void Capture(string filename){
  var source=Camera.main;if(!source)return;var go=new GameObject("Contact Review Camera"){hideFlags=HideFlags.HideAndDontSave};var cam=go.AddComponent<Camera>();cam.CopyFrom(source);cam.enabled=false;cam.GetUniversalAdditionalCameraData().renderShadows=true;
  var target=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).FirstOrDefault(m=>m.name=="SM_RSG_Archer_Column_D");var center=target?target.bounds.center:new Vector3(3.25f,.25f,3.25f);
  cam.transform.position=center+new Vector3(1.8f,1.6f,-2.4f);cam.transform.LookAt(center);cam.orthographic=true;cam.orthographicSize=1.1f;cam.aspect=1.2f;
  var rt=new RenderTexture(1200,1000,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};rt.Create();var prev=RenderTexture.active;
  try{cam.targetTexture=rt;cam.Render();RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;var tex=new Texture2D(1200,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1200,1000),0,0);tex.Apply();File.WriteAllBytes(ArcherBuild.Output+"/"+filename+".png",tex.EncodeToPNG());Object.DestroyImmediate(tex);}
  finally{RenderTexture.active=prev;cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}
 }
 static void Configure(GameObject root,Material[] sources,Material[] variants){var c=root.GetComponent<ArcherContactBlend>();if(!c)c=root.AddComponent<ArcherContactBlend>();c.sourceMaterials=sources;c.contactMaterials=variants;c.fadeHeight=.075f;c.Refresh();EditorUtility.SetDirty(c);}
 [MenuItem("Tools/RetroStyleGames/Archer/Setup Automatic Contact Blend")]
 public static void Apply(){
  var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Cannot save open scene");
  var shader=Shader.Find("RetroStyleGames/Archer/Contact Lit");if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Contact shader compilation failed");
  var sources=AssetDatabase.FindAssets("t:Material",new[]{R+"/URP/Materials"}).Select(g=>AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).Where(m=>m.shader.name=="Universal Render Pipeline/Lit").OrderBy(m=>m.name).ToArray();
  var variants=new List<Material>();
  foreach(var source in sources){string path=R+"/URP/Materials/"+source.name.Replace("_URP","_Contact_URP")+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}mat.CopyPropertiesFromMaterial(source);mat.shader=shader;mat.SetFloat("_Surface",1);mat.SetFloat("_ZWrite",1);mat.SetFloat("_ArcherFadeHeight",0);mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");mat.DisableKeyword("_ALPHATEST_ON");mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");mat.renderQueue=3000;mat.SetOverrideTag("RenderType","Transparent");mat.SetShaderPassEnabled("ShadowCaster",true);EditorUtility.SetDirty(mat);
   foreach(var property in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_OcclusionMap"})if(mat.GetTexture(property)!=source.GetTexture(property))throw new Exception("Map reference changed: "+property);variants.Add(mat);
  }
  var notes=new List<string>();
  foreach(string name in ArcherScenes.Names.Where(n=>n!="Overview")){
   var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");var root=scene.GetRootGameObjects().First(o=>o.name.StartsWith("P_RSG_Archer_Arena_"));var old=root.GetComponent<ArcherContactBlend>();if(old){old.fadeHeight=0;old.Refresh();}
   if(name=="Courtyard")Capture("ContactBefore");
   Configure(root,sources,variants.ToArray());
   var renderers=root.GetComponentsInChildren<MeshRenderer>();int faded=renderers.Count(r=>r.sharedMaterials.Any(m=>m&&m.shader==shader));int baseFaded=renderers.Count(r=>r.name.Contains("BaseTile")&&r.sharedMaterials.Any(m=>m&&m.shader==shader));
   notes.Add(name+": "+faded+" automatically supported renderers; base-floor renderers fading="+baseFaded);
   if(baseFaded!=0)throw new Exception("Unintended floor fade");
   if(name=="Courtyard")Capture("ContactAfter");
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   string path=R+"/URP/Assemblies/P_RSG_Archer_Arena_"+name+".prefab";var prefab=PrefabUtility.LoadPrefabContents(path);try{Configure(prefab,sources,variants.ToArray());PrefabUtility.SaveAsPrefabAsset(prefab,path);}finally{PrefabUtility.UnloadPrefabContents(prefab);}
  }
  File.WriteAllLines(ArcherBuild.Output+"/ContactReport.txt",notes.Concat(new[]{"Fade height 0.075 m; flat support detection from module bounds, tolerance 0.008 m. Includes base tiles as supports; no name-based floor exclusion. Maps and collider meshes unchanged. Solid shadow caster retained. One automatic component per arena; disable it or set Fade Height=0 to restore original materials. Inclined/irregular support surfaces require an extended contact detector."}));
  AssetDatabase.SaveAssets();ArcherScenes.RenderAll();EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();
 }
}
}





