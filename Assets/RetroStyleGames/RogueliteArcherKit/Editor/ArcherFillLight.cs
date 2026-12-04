using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad]public static class ArcherFillLight {
 static string R=>ArcherBuild.Root;static string Request=>Path.GetFullPath("../Context/Unity_URP/FillRequest.txt");
 static ArcherFillLight(){EditorApplication.delayCall+=Poll;}
 static void Poll(){if(Application.isBatchMode||!File.Exists(Request))return;string token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;File.WriteAllText(Request+".done",token);try{Apply();File.WriteAllText(ArcherBuild.Output+"/FillComplete.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/FillError.txt",e.ToString());Debug.LogException(e);}}
 static void Capture(string name){var source=Camera.main;if(!source)return;var go=new GameObject("Temporary Fill Preview"){hideFlags=HideFlags.HideAndDontSave};var cam=go.AddComponent<Camera>();cam.CopyFrom(source);cam.enabled=false;cam.GetUniversalAdditionalCameraData().renderShadows=true;
  var target=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).FirstOrDefault(m=>m.name=="SM_RSG_Archer_Column_D");var center=target?target.bounds.center:new Vector3(3.25f,.25f,3.25f);cam.transform.position=center+new Vector3(1.8f,1.6f,-2.4f);cam.transform.LookAt(center);cam.orthographic=true;cam.orthographicSize=1.4f;cam.aspect=1.2f;
  var rt=new RenderTexture(1200,1000,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};rt.Create();var prev=RenderTexture.active;try{cam.targetTexture=rt;cam.Render();RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;var tex=new Texture2D(1200,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1200,1000),0,0);tex.Apply();File.WriteAllBytes(ArcherBuild.Output+"/"+name+".png",tex.EncodeToPNG());Object.DestroyImmediate(tex);}finally{RenderTexture.active=prev;cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}}
 public static void SetFill(){
  // Constant, neutral-cool fill lifts unlit face planes without another shadow-casting sun.
  RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.53f,.56f,.55f);RenderSettings.ambientIntensity=1;
  var probe=new SphericalHarmonicsL2();probe.AddAmbientLight(new Color(.24f,.27f,.26f));RenderSettings.ambientProbe=probe;
 }
 [MenuItem("Tools/RetroStyleGames/Archer/Soften Face Shading")]
 public static void Apply(){
  var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Scene save failed");Capture("FaceShadingBefore");var notes=new List<string>();
  foreach(string name in ArcherScenes.Names){var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");var before=RenderSettings.ambientProbe;notes.Add(name+" previous SH L0="+before[0,0]+","+before[1,0]+","+before[2,0]);SetFill();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);if(name=="Courtyard")Capture("FaceShadingAfter");}
  File.WriteAllLines(ArcherBuild.Output+"/FillReport.txt",notes.Concat(new[]{"Ambient fill changed only. Directional light intensity, shadow strength, shadow bias, quality and color preserved. Source meshes, normals and textures unchanged."}));AssetDatabase.SaveAssets();ArcherScenes.RenderAll();ArcherValidate.Export();EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();
 }
}
}
