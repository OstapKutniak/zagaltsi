using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad] public static class ArcherArtPass {
 static string R=>ArcherBuild.Root;
 static string Request=>Path.GetFullPath("../Context/Unity_URP/ArtPassRequest.txt");
 static string Warm=>R+"/URP/Materials/M_RSG_Archer_BaseTile_URP.mat";
 static string Cool=>R+"/URP/Materials/M_RSG_Archer_BaseTileCool_URP.mat";
 static ArcherArtPass(){EditorApplication.delayCall+=Poll;}
 static void Poll(){if(Application.isBatchMode||!File.Exists(Request))return;var token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;File.WriteAllText(Request+".done",token);try{Apply();File.WriteAllText(ArcherBuild.Output+"/ArtPassComplete.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/ArtPassError.txt",e.ToString());Debug.LogException(e);}}
 public static void ConfigureShadows(){
  var a=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(R+"/URP/Settings/Archer_URP.asset");if(!a)return;
  a.mainLightShadowmapResolution=4096;a.shadowCascadeCount=2;a.cascade2Split=.45f;a.shadowDistance=40;a.msaaSampleCount=4;
  var so=new SerializedObject(a);so.FindProperty("m_SoftShadowsSupported").boolValue=true;so.FindProperty("m_SoftShadowQuality").intValue=3;so.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(a);
 }
 static void MakeCoolAlbedo(){
  string src=R+"/Base/Textures/T_RSG_Archer_BaseTile_BC.png",dst=R+"/Base/Textures/T_RSG_Archer_BaseTileCool_BC.png";
  var tex=new Texture2D(2,2,TextureFormat.RGBA32,false,false);tex.LoadImage(File.ReadAllBytes(src));var px=tex.GetPixels32();
  for(int i=0;i<px.Length;i++){Color c=px[i];Color.RGBToHSV(c,out float h,out float s,out float v);float green=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.10f,.30f,s));if(h<.10f||h>.32f)green=0;var graded=Color.HSVToRGB(h+.040f*green,s*(1-.04f*green),v*(1-.015f*green));graded.a=c.a;px[i]=graded;}
  tex.SetPixels32(px);tex.Apply();File.WriteAllBytes(dst,tex.EncodeToPNG());Object.DestroyImmediate(tex);AssetDatabase.ImportAsset(dst,ImportAssetOptions.ForceSynchronousImport);
  var ti=(TextureImporter)AssetImporter.GetAtPath(dst);ti.textureType=TextureImporterType.Default;ti.sRGBTexture=true;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Clamp;ti.anisoLevel=4;ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();
  var warm=AssetDatabase.LoadAssetAtPath<Material>(Warm);var cool=AssetDatabase.LoadAssetAtPath<Material>(Cool);if(!cool){cool=new Material(warm);AssetDatabase.CreateAsset(cool,Cool);}else cool.CopyPropertiesFromMaterial(warm);cool.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(dst));cool.SetColor("_BaseColor",Color.white);EditorUtility.SetDirty(cool);
 }
 [MenuItem("Tools/RetroStyleGames/Archer/Floor Color/Mixed Original and Cool")]
 public static void MixPalette(){
  var warm=AssetDatabase.LoadAssetAtPath<Material>(Warm);var cool=AssetDatabase.LoadAssetAtPath<Material>(Cool);int original=0,cold=0;
  foreach(var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)){
   if(!mr.gameObject.scene.IsValid())continue;var mats=mr.sharedMaterials;if(!mats.Any(m=>m==warm||m==cool))continue;
   var b=mr.bounds;bool useCool=Hash("mixed-floor|"+Mathf.RoundToInt(b.center.x*2)+"|"+Mathf.RoundToInt(b.center.z*2))%3==0;
   Undo.RecordObject(mr,"Mix original and cool floors");for(int i=0;i<mats.Length;i++)if(mats[i]==warm||mats[i]==cool)mats[i]=useCool?cool:warm;mr.sharedMaterials=mats;PrefabUtility.RecordPrefabInstancePropertyModifications(mr);if(useCool)cold++;else original++;
  }
  File.WriteAllText(ArcherBuild.Output+"/"+UnityEngine.SceneManagement.SceneManager.GetActiveScene().name+"_PaletteMix.txt","Original="+original+" SlightCool="+cold+"; hash-position distribution, no checkerboard.");SceneView.RepaintAll();
 }
 [MenuItem("Tools/RetroStyleGames/Archer/Floor Color/Original Warm")]
 public static void UseWarm(){SetFloorPalette(false);}
 [MenuItem("Tools/RetroStyleGames/Archer/Floor Color/Concept Cool")]
 public static void UseCool(){SetFloorPalette(true);}
 public static void SetFloorPalette(bool cool){var old=AssetDatabase.LoadAssetAtPath<Material>(cool?Warm:Cool);var target=AssetDatabase.LoadAssetAtPath<Material>(cool?Cool:Warm);if(!target)throw new Exception("Missing floor color variant");foreach(var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)){if(!mr.gameObject.scene.IsValid())continue;var mats=mr.sharedMaterials;if(!mats.Contains(old))continue;Undo.RecordObject(mr,"Change floor palette");for(int i=0;i<mats.Length;i++)if(mats[i]==old)mats[i]=target;mr.sharedMaterials=mats;PrefabUtility.RecordPrefabInstancePropertyModifications(mr);}SceneView.RepaintAll();}
 static void LightScene(){
  RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.58f,.67f,.72f);RenderSettings.ambientEquatorColor=new Color(.43f,.53f,.48f);RenderSettings.ambientGroundColor=new Color(.30f,.35f,.29f);RenderSettings.reflectionIntensity=0;ArcherFillLight.SetFill();
  foreach(var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l=>l.type==LightType.Directional)){l.shadows=LightShadows.Soft;l.shadowStrength=.70f;l.intensity=1.1f;l.color=new Color(1,.98f,.94f);l.shadowBias=.15f;l.shadowNormalBias=.3f;l.transform.rotation=Quaternion.Euler(58,-32,0);var ad=l.GetUniversalAdditionalLightData();ad.softShadowQuality=SoftShadowQuality.High;ad.usePipelineSettings=false;EditorUtility.SetDirty(l);}
  foreach(var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)){c.allowMSAA=true;c.GetUniversalAdditionalCameraData().antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;c.GetUniversalAdditionalCameraData().antialiasingQuality=AntialiasingQuality.High;c.GetUniversalAdditionalCameraData().renderPostProcessing=true;}
 }
 static uint Hash(string s){uint h=2166136261;foreach(char c in s){h^=c;h*=16777619;}return h;}
 static void Layout(string arena){
  var path=R+"/URP/Assemblies/P_RSG_Archer_Arena_"+arena+".prefab";var root=PrefabUtility.LoadPrefabContents(path);
  try{var p=root.transform.Find("Perimeter");if(!p)throw new Exception("Missing perimeter "+arena);if(root.transform.Find("UpperWallAccents"))return;
   var before=new List<string>();var bases=new List<GameObject>();
   foreach(Transform t in p.Cast<Transform>().ToArray()){
    if(!t.name.StartsWith("LongWall_")&&!t.name.StartsWith("ShortMiddleWall_"))continue;
    var b=ArcherBuild.BoundsOf(t.gameObject);bool along=b.size.z>b.size.x;float len=Mathf.Max(b.size.x,b.size.z);uint h=Hash(arena+"|"+b.min.x.ToString("F2")+"|"+b.min.z.ToString("F2"));int variant=(int)(h%4);string key=len>1.5f?"LongWall_"+(char)('A'+variant):"ShortMiddleWall_"+(char)((len>.75f?'E':'A')+variant);
    before.Add(t.name+" min="+b.min+" size="+b.size);var go=ArcherScenes.Place(p,key,b.min.x,b.min.z,(along?90:0)+(h%3==0?180:0));go.transform.position+=Vector3.up*b.min.y;PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);bases.Add(go);Object.DestroyImmediate(t.gameObject);
   }
   var up=new GameObject("UpperWallAccents");up.transform.SetParent(root.transform,false);
   // Position-dependent selection avoids mirrored rhythm; upper blocks remain completely supported.
   var candidates=bases.Where(g=>Mathf.Max(ArcherBuild.BoundsOf(g).size.x,ArcherBuild.BoundsOf(g).size.z)>=.99f).OrderBy(g=>Hash(arena+"upper"+g.transform.position.ToString("F2"))).ToArray();
   var chosen=new List<Bounds>();int count=0;
   foreach(var g in candidates){var b=ArcherBuild.BoundsOf(g);if(chosen.Any(q=>Vector3.Distance(q.center,b.center)<2.1f))continue;bool along=b.size.z>b.size.x;float len=Mathf.Max(b.size.x,b.size.z);uint h=Hash(g.name+arena);float topLen=(h%3==0)?.5f:1;string key="ShortMiddleWall_"+(char)((topLen==1?'E':'A')+(int)(h%4));float offset=len>1.5f?((h%2==0)?0:.5f):0;var block=ArcherScenes.Place(up.transform,key,b.min.x+(along?0:offset),b.min.z+(along?offset:0),(along?90:0)+(h%2==0?180:0));block.transform.position+=Vector3.up*b.max.y;PrefabUtility.RecordPrefabInstancePropertyModifications(block.transform);var bb=ArcherBuild.BoundsOf(block);if(bb.min.x<b.min.x-.002f||bb.max.x>b.max.x+.002f||bb.min.z<b.min.z-.002f||bb.max.z>b.max.z+.002f||Mathf.Abs(bb.min.y-b.max.y)>.002f)throw new Exception("Unsupported upper wall");chosen.Add(b);if(++count>=6)break;}
   File.WriteAllLines(ArcherBuild.Output+"/"+arena+"_PerimeterBefore.txt",before);PrefabUtility.SaveAsPrefabAsset(root,path);File.WriteAllText(ArcherBuild.Output+"/"+arena+"_WallArtPass.txt","Perimeter variants varied without moving footprint. Upper wall accents="+count+"; support bounds checked.");
  }finally{PrefabUtility.UnloadPrefabContents(root);}
 }
 static void Capture(string name){var cam=Camera.main;if(!cam)return;var rt=new RenderTexture(1600,1000,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};rt.Create();var prev=RenderTexture.active;var previousTarget=cam.targetTexture;float aspect=cam.aspect;try{cam.aspect=1.6f;cam.targetTexture=rt;cam.Render();RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;var tex=new Texture2D(1600,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,1000),0,0);tex.Apply();File.WriteAllBytes(ArcherBuild.Output+"/"+name+".png",tex.EncodeToPNG());Object.DestroyImmediate(tex);}finally{RenderTexture.active=prev;cam.targetTexture=previousTarget;cam.aspect=aspect;rt.Release();Object.DestroyImmediate(rt);}}
 [MenuItem("Tools/RetroStyleGames/Archer/Apply Arena Art Pass")]
 public static void Apply(){
  Directory.CreateDirectory(ArcherBuild.Output);var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Open scene could not be saved");
  Capture("ArtPassBefore");MakeCoolAlbedo();ConfigureShadows();
  foreach(string name in ArcherScenes.Names.Where(n=>n!="Overview"))Layout(name);
  foreach(string name in ArcherScenes.Names){var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");LightScene();if(name!="Overview")MixPalette();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);Capture(name+"_ArtPass");}
  AssetDatabase.SaveAssets();ArcherValidate.Run();ArcherValidate.Export();EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();
  File.WriteAllText(ArcherBuild.Output+"/ArtPassSettings.txt","Soft shadows enabled; High filtering; 4096 shadow atlas; two cascades; 40m distance; shadow strength .70; directional intensity 1.1; trilight ambient; MSAA4 + SMAA. Original BaseColor preserved. Cool BaseColor uses deterministic selective green hue shift +0.040 turns, saturation*0.96, value*0.985 at full mask. Approximately one-third slight-cool mixed into original two-thirds. Existing normal map shared. Six supported upper accents per arena.");
 }
}
}

