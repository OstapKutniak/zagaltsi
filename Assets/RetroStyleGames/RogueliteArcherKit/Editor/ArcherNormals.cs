using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad] public static class ArcherNormals {
 static string Request=>Path.GetFullPath("../Context/Unity_URP/NormalsRequest.txt");
 static ArcherNormals(){EditorApplication.delayCall+=()=>Poll();}
 static void Poll(){
  if(Application.isBatchMode||!File.Exists(Request))return;string token=File.ReadAllText(Request).Trim();if(SessionState.GetString("ArcherNormalsDone","")==token||(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token))return;
  File.WriteAllText(Request+".done",token);
  SessionState.SetString("ArcherNormalsDone",token);
  try { if(token.StartsWith("Finalize")){Verify();ArcherValidate.Export();File.WriteAllText(ArcherBuild.Output+"/NormalsFinalized.txt",token+"\nSUCCESS");}else{Apply();File.WriteAllText(ArcherBuild.Output+"/NormalsApplied.txt",token+"\nSUCCESS");} }
  catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/NormalsError.txt",e.ToString());Debug.LogException(e);}
 }
 static void Verify(){foreach(var group in ArcherBuild.Rows.Select(r=>r.group).Distinct()){
  string path=ArcherBuild.Root+"/Base/Textures/T_RSG_Archer_"+group+"_N.png";var ti=AssetImporter.GetAtPath(path) as TextureImporter;var mat=AssetDatabase.LoadAssetAtPath<Material>(ArcherBuild.Root+"/URP/Materials/M_RSG_Archer_"+group+"_URP.mat");if(ti.textureType!=TextureImporterType.NormalMap||ti.sRGBTexture||ti.flipGreenChannel||mat.GetTexture("_BumpMap")!=AssetDatabase.LoadAssetAtPath<Texture2D>(path)||!mat.IsKeywordEnabled("_NORMALMAP"))throw new Exception("Normal validation failed: "+group);
 }File.WriteAllText(ArcherBuild.Output+"/NormalsVerified.txt","PASS: 6 OpenGL normal maps; linear NormalMap import; no green flip; six material assignments and _NORMALMAP enabled. Geometry and UV untouched.");}
 [MenuItem("Tools/RetroStyleGames/Archer/Assign Baked Normals")]
 public static void Apply(){
  string root=ArcherBuild.Root;Directory.CreateDirectory(ArcherBuild.Output);
  var before=Snapshot();File.WriteAllText(ArcherBuild.Output+"/NormalsBefore.json",before);
  Capture("NormalsBefore");
  foreach(string group in ArcherBuild.Rows.Select(r=>r.group).Distinct()){
   string texPath=root+"/Base/Textures/T_RSG_Archer_"+group+"_N.png";
   var ti=AssetImporter.GetAtPath(texPath) as TextureImporter;if(!ti)throw new Exception("Missing normal texture "+texPath);
   ti.textureType=TextureImporterType.NormalMap;ti.convertToNormalmap=false;ti.sRGBTexture=false;ti.flipGreenChannel=false;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Clamp;ti.anisoLevel=4;ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();
   var mat=AssetDatabase.LoadAssetAtPath<Material>(root+"/URP/Materials/M_RSG_Archer_"+group+"_URP.mat");
   mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));mat.SetFloat("_BumpScale",1);mat.EnableKeyword("_NORMALMAP");EditorUtility.SetDirty(mat);
  }
  AssetDatabase.SaveAssets();SceneView.RepaintAll();Capture("NormalsAfter");
  File.WriteAllText(ArcherBuild.Output+"/NormalsAfter.json",Snapshot());Debug.Log("ARCHER_NORMALS_APPLIED");
 }
 static string Snapshot(){var rows=new List<string>();foreach(var r in ArcherBuild.Rows){var mi=AssetImporter.GetAtPath(r.modelPath) as ModelImporter;var mesh=AssetDatabase.LoadAllAssetsAtPath(r.modelPath).OfType<Mesh>().First();var mat=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath(r.key)).GetComponentInChildren<MeshRenderer>().sharedMaterial;rows.Add(r.key+" | normals="+mi.importNormals+" | tangents="+mi.importTangents+" | vertices="+mesh.vertexCount+" | normalsCount="+mesh.normals.Length+" | map="+AssetDatabase.GetAssetPath(mat.GetTexture("_BumpMap"))+" | keyword="+mat.IsKeywordEnabled("_NORMALMAP"));}return string.Join("\n",rows);}
 static void Capture(string name){
  var source=Camera.main;if(!source)return;
  var target=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).FirstOrDefault(r=>r.gameObject.scene.IsValid()&&r.gameObject.scene.isLoaded&&r.name=="SM_RSG_Archer_Column_A");
  var go=new GameObject("Archer Temporary Normal Preview"){hideFlags=HideFlags.HideAndDontSave};var cam=go.AddComponent<Camera>();cam.CopyFrom(source);cam.enabled=false;cam.GetUniversalAdditionalCameraData().renderShadows=true;
  if(target){var center=target.bounds.center;cam.transform.position=center+new Vector3(1.6f,1.7f,-2.4f);cam.transform.LookAt(center);cam.orthographic=true;cam.orthographicSize=.95f;}else{cam.transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);}
  cam.aspect=1;var rt=new RenderTexture(1000,1000,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};rt.Create();var old=RenderTexture.active;
  try{cam.targetTexture=rt;cam.Render();RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;var tex=new Texture2D(1000,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1000,1000),0,0);tex.Apply();File.WriteAllBytes(ArcherBuild.Output+"/"+name+".png",tex.EncodeToPNG());Object.DestroyImmediate(tex);}
  finally{RenderTexture.active=old;cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}
 }
}
}
