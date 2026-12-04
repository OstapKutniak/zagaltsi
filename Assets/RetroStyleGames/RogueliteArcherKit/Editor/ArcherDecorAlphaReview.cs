using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
public static class ArcherDecorAlphaReview {
 static string R=>ArcherBuild.Root;
 static string Out=>Path.GetFullPath("../Context/Decor_Optimization_20261126/Unity_Independent");
 static string Id(Object o){if(!o)return "null";string g;long id;AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out g,out id);return AssetDatabase.GetAssetPath(o)+" guid="+g+" localID="+id;}
 static string Layout(Scene s)=>string.Join("\n",s.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).Select(t=>t.name+"|"+t.localToWorldMatrix.ToString("F7")).OrderBy(x=>x));
 static void Layer(GameObject o){foreach(var t in o.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;}
 static void Capture(Camera c,string name){var old=RenderTexture.active;var target=c.targetTexture;var rt=new RenderTexture(1400,1000,24,RenderTextureFormat.ARGB32){antiAliasing=4};Texture2D tex=null;try{c.targetTexture=rt;c.aspect=1.4f;c.Render();RenderPipeline.SubmitRenderRequest(c,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;tex=new Texture2D(1400,1000,TextureFormat.RGBA32,false);tex.ReadPixels(new Rect(0,0,1400,1000),0,0);tex.Apply();File.WriteAllBytes(Out+"/"+name+".png",tex.EncodeToPNG());}finally{RenderTexture.active=old;c.targetTexture=target;rt.Release();Object.DestroyImmediate(rt);if(tex)Object.DestroyImmediate(tex);}}
 [MenuItem("Tools/RSG/Read Only Decor Alpha Review")]
 public static void Run(){
 Directory.CreateDirectory(Out);var report=new StringBuilder();var failures=new List<string>();var scenes=Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s=>s.isLoaded).ToArray();var snapshots=scenes.ToDictionary(s=>s.handle,s=>Layout(s));var dirty=scenes.ToDictionary(s=>s.handle,s=>s.isDirty);var active=SceneManager.GetActiveScene();Scene preview=default(Scene);var ephemeral=new List<GameObject>();
 try{
  report.AppendLine("READ-ONLY DECOR ALPHA REVIEW "+DateTime.UtcNow.ToString("O"));int total=0;
  foreach(var row in ArcherBuild.Rows.Where(x=>x.group=="Decor")){
   var asset=AssetDatabase.LoadAssetAtPath<GameObject>(row.modelPath);var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath(row.key));var importer=AssetImporter.GetAtPath(row.modelPath) as ModelImporter;int tris=0;
   report.AppendLine("MODEL "+row.key+" "+Id(asset)+" normals="+importer.importNormals+" tangents="+importer.importTangents);
   foreach(var mf in asset.GetComponentsInChildren<MeshFilter>(true)){tris+=mf.sharedMesh.triangles.Length/3;report.AppendLine(" MESH "+Id(mf.sharedMesh)+" vertices="+mf.sharedMesh.vertexCount+" tris="+mf.sharedMesh.triangles.Length/3);}
   total+=tris;int expected=row.key=="Decor_Leaves_A"?60:row.key=="Decor_Leaves_B"?100:row.key.Contains("Rock")?84:row.key.Contains("Shard")?13:row.key.Contains("Masonry")?20:16;if(tris!=expected)failures.Add(row.key+" triangles "+tris);
   foreach(var pair in importer.GetExternalObjectMap())report.AppendLine(" REMAP "+pair.Key.name+" -> "+Id(pair.Value));
   foreach(var rr in prefab.GetComponentsInChildren<MeshRenderer>(true))foreach(var m in rr.sharedMaterials){report.AppendLine(" MATERIAL "+Id(m)+" shader="+m.shader.name+" alphaClip="+m.GetFloat("_AlphaClip")+" cutoff="+m.GetFloat("_Cutoff")+" cull="+m.GetFloat("_Cull")+" normalScale="+m.GetFloat("_BumpScale")+" keywords="+string.Join(",",m.shaderKeywords));report.AppendLine(" NORMAL "+Id(m.GetTexture("_BumpMap")));if(row.key.Contains("Leaves")&&(!m.IsKeywordEnabled("_ALPHATEST_ON")||m.GetFloat("_Cull")!=0||Math.Abs(m.GetFloat("_Cutoff")-.5f)>.001f))failures.Add(row.key+" cutout settings");}
   int colliders=prefab.GetComponentsInChildren<Collider>(true).Length;report.AppendLine(" COLLIDERS "+colliders);if(row.key.Contains("Leaves")&&colliders!=0)failures.Add(row.key+" collider");
  }
  report.AppendLine("DECOR_TRIANGLES "+total);if(total!=377)failures.Add("Decor total "+total);
  foreach(string suffix in new[]{"BC","N"}){var path=R+"/Base/Textures/T_RSG_Archer_Decor_"+suffix+".png";var ti=(TextureImporter)AssetImporter.GetAtPath(path);report.AppendLine("TEXTURE "+path+" type="+ti.textureType+" sRGB="+ti.sRGBTexture+" alpha="+ti.alphaSource+" alphaTransparency="+ti.alphaIsTransparency+" mipmap="+ti.mipmapEnabled+" coverage="+ti.mipMapsPreserveCoverage+" coverageReference="+ti.alphaTestReferenceValue+" greenFlip="+ti.flipGreenChannel);}
  foreach(var s in scenes){report.AppendLine("LOADED_SCENE "+s.path);foreach(var rr in s.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<MeshRenderer>(true)).Where(x=>{var f=x.GetComponent<MeshFilter>();return f&&f.sharedMesh&&f.sharedMesh.name.Contains("Decor_Leaves");})){var b=new MaterialPropertyBlock();rr.GetPropertyBlock(b);report.AppendLine(" LEAF_RENDERER "+rr.name+" position="+rr.transform.position.ToString("F6")+" materials="+string.Join("|",rr.sharedMaterials.Select(Id))+" contactHeight="+b.GetFloat("_ArcherFadeHeight"));}}
  var ambientMode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;float intensity=RenderSettings.ambientIntensity;var sky=RenderSettings.ambientSkyColor;var equator=RenderSettings.ambientEquatorColor;var ground=RenderSettings.ambientGroundColor;
  preview=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(preview);RenderSettings.ambientMode=ambientMode;RenderSettings.ambientLight=ambient;RenderSettings.ambientIntensity=intensity;RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=equator;RenderSettings.ambientGroundColor=ground;
  var leaves=new List<GameObject>();foreach(string key in new[]{"Decor_Leaves_A","Decor_Leaves_B"}){var go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath(key)),preview);ephemeral.Add(go);go.transform.position=key.EndsWith("A")?Vector3.zero:new Vector3(.7f,0,0);Layer(go);leaves.Add(go);}
  var lightGo=new GameObject("Temporary alpha review light");SceneManager.MoveGameObjectToScene(lightGo,preview);ephemeral.Add(lightGo);lightGo.layer=31;var light=lightGo.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.3f;light.color=Color.white;light.cullingMask=1<<31;light.shadows=LightShadows.Soft;lightGo.transform.rotation=Quaternion.Euler(45,-35,0);
  var cameraGo=new GameObject("Temporary alpha review camera");SceneManager.MoveGameObjectToScene(cameraGo,preview);ephemeral.Add(cameraGo);var cam=cameraGo.AddComponent<Camera>();cam.orthographic=true;cam.orthographicSize=.42f;cam.nearClipPlane=.01f;cam.farClipPlane=50;cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.08f,.11f,.12f,1);cam.allowMSAA=true;var extra=cameraGo.AddComponent<UniversalAdditionalCameraData>();extra.renderPostProcessing=false;extra.antialiasing=AntialiasingMode.None;
  Bounds bounds=leaves[0].GetComponentInChildren<Renderer>().bounds;foreach(var go in leaves.Skip(1))bounds.Encapsulate(go.GetComponentInChildren<Renderer>().bounds);Vector3 center=bounds.center;
  var poses=new[]{new Vector3(.25f,.55f,-1.2f),new Vector3(.25f,.45f,1.2f),new Vector3(.25f,.035f,-1.2f)};var labels=new[]{"Leaves_Front","Leaves_Back","Leaves_Grazing"};for(int i=0;i<poses.Length;i++){cam.transform.position=center+poses[i];cam.transform.LookAt(center);Capture(cam,labels[i]);}
 }catch(Exception e){failures.Add(e.ToString());throw;}
 finally{
  foreach(var go in ephemeral)if(go)Object.DestroyImmediate(go);if(preview.IsValid()&&preview.isLoaded)EditorSceneManager.CloseScene(preview,true);if(active.IsValid()&&active.isLoaded)SceneManager.SetActiveScene(active);
  foreach(var s in scenes)if(s.IsValid()&&s.isLoaded){bool same=Layout(s)==snapshots[s.handle];report.AppendLine("ORIGINAL_SCENE_GUARD "+s.path+" layoutSame="+same+" dirtyBefore="+dirty[s.handle]+" dirtyAfter="+s.isDirty);if(!same||s.isDirty!=dirty[s.handle])failures.Add("Original scene guard "+s.path);}
  report.AppendLine("FAILURES "+failures.Count);foreach(var f in failures)report.AppendLine(f);File.WriteAllText(Out+"/Evidence.txt",report.ToString());File.WriteAllText(Out+"/Complete.txt",failures.Count==0?"PASS":"FAIL");
 }
 Debug.Log("ARCHER_DECOR_ALPHA_READONLY_REVIEW_COMPLETE");
 }
}
}

