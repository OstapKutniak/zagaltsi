using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

namespace RSG.Archer.Editor {
public static class ArcherScenes {
 static string R=>ArcherBuild.Root;
 static int seq;
 public static readonly string[] Names={"Overview","Courtyard","Passages","Crossing"};
 static Transform Group(Transform parent,string name){var o=new GameObject(name);o.transform.SetParent(parent,false);return o.transform;}
 public static GameObject Place(Transform parent,string key,float x,float z,float yaw=0){
  var asset=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath(key));if(!asset)throw new Exception("Missing module "+key);
  var go=(GameObject)PrefabUtility.InstantiatePrefab(asset);go.name=key+"_"+(++seq).ToString("D3");go.transform.SetParent(parent,false);go.transform.localRotation=Quaternion.Euler(0,yaw,0);
  var b=ArcherBuild.BoundsOf(go);go.transform.position+=new Vector3(x-b.min.x,0,z-b.min.z);PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);return go;
 }
 static void Floor(Transform parent,int x0,int z0,int w,int h){for(int z=z0;z<z0+h;z++)for(int x=x0;x<x0+w;x++){
  int hash=(x*31+z*17+x*z*3+89)%20;char v=hash<11?'A':hash<16?'B':hash<19?'C':'D';Place(parent,"BaseTile_"+v,x,z,((x*7+z*3)%4)*90);
 }}
 static void Wall(Transform parent,float x,float z,float length,bool alongZ=false){
  int n=0;while(length>.001f){float l=length>=1.999f?2:length>=.999f?1:.5f;string key=l==2?"LongWall_"+(char)('A'+n%4):"ShortMiddleWall_"+(char)((l==1?'E':'A')+n%4);
   Place(parent,key,x,z,alongZ?90:0);if(alongZ)z+=l;else x+=l;length-=l;n++;
  }
 }
 // Identify actual imported L orientation from its collider instead of assuming FBX handedness.
 static void Corner(Transform parent,float x,float z,int missingX,int missingZ,char variant){
  var go=Place(parent,"CornerWall_"+variant,0,0);var mc=go.GetComponentInChildren<MeshCollider>();
  for(int rot=0;rot<4;rot++){
   go.transform.SetPositionAndRotation(Vector3.zero,Quaternion.Euler(0,rot*90,0));var b=ArcherBuild.BoundsOf(go);go.transform.position=new Vector3(-b.min.x,0,-b.min.z);Physics.SyncTransforms();
   bool correct=true;for(int qx=0;qx<2;qx++)for(int qz=0;qz<2;qz++){
    bool hit=mc.Raycast(new Ray(new Vector3(qx==0?.25f:1.25f,2,qz==0?.25f:1.25f),Vector3.down),out var hitInfo,3);
    if(hit==(qx==missingX&&qz==missingZ))correct=false;
   }
   if(correct){go.transform.position+=new Vector3(x,0,z);PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);return;}
  }
  throw new Exception("Cannot resolve L corner orientation "+variant);
 }
 static void Perimeter(Transform p,float w,float h,bool doors){
  Corner(p,0,0,1,1,'A');Corner(p,w-1.5f,0,0,1,'B');Corner(p,0,h-1.5f,1,0,'C');Corner(p,w-1.5f,h-1.5f,0,0,'D');
  foreach(float z in new[]{0,h-.5f})if(doors){Wall(p,1.5f,z,w*.5f-2.5f);Wall(p,w*.5f+1,z,w*.5f-2.5f);}else Wall(p,1.5f,z,w-3);
  Wall(p,0,1.5f,h-3,true);Wall(p,w-.5f,1.5f,h-3,true);
 }
 static GameObject MakeArena(string name){
  seq=0;var root=new GameObject("P_RSG_Archer_Arena_"+name);var floors=Group(root.transform,"Floor");var walls=Group(root.transform,"Perimeter");var cover=Group(root.transform,"Cover");
  if(name=="Courtyard"){
   Floor(floors,0,0,12,10);Perimeter(walls,12,10,true);
   foreach(var p in new[]{new Vector2(3,3),new Vector2(8,3),new Vector2(3,6),new Vector2(8,6)})Place(cover,"ShortMiddleWall_"+((p.x<5)?"A":"C"),p.x,p.y);
   Place(cover,"Column_D",1.5f,7);Place(cover,"Column_E",10,7);Place(cover,"Column_A",1.5f,2);Place(cover,"Column_C",9.5f,2);
  }else if(name=="Passages"){
   Floor(floors,0,0,14,12);Perimeter(walls,14,12,true);var dividers=Group(root.transform,"Dividers");
   Wall(dividers,4,1.5f,3,true);Wall(dividers,4,7,3.5f,true);Wall(dividers,9.5f,1.5f,5,true);Wall(dividers,9.5f,9,1.5f,true);
   Place(cover,"Column_D",2,8);Place(cover,"Column_E",6.5f,8.5f);Place(cover,"Column_B",11.5f,3);Place(cover,"Column_C",6,3);Place(cover,"ShortMiddleWall_G",6,6);
  }else{
   Floor(floors,0,0,5,12);Floor(floors,9,0,5,12);var bridge=Group(root.transform,"Bridges");
   for(int x=5;x<9;x++)foreach(int z in new[]{3,4,8,9})Place(bridge,"Bridge_"+(char)('A'+(x+z)%4),x,z,90);
   // Two islands, each with openings aligned to the two 2 m wide bridges.
   foreach(float offset in new[]{0,9}){
    Corner(walls,offset,0,1,1,'A');Corner(walls,offset+3.5f,0,0,1,'B');Corner(walls,offset,10.5f,1,0,'C');Corner(walls,offset+3.5f,10.5f,0,0,'D');
    Wall(walls,offset+1.5f,0,2);Wall(walls,offset+1.5f,11.5f,2);
    float outside=offset==0?0:13.5f;float inside=offset==0?4.5f:9;
    Wall(walls,outside,1.5f,9,true);Wall(walls,inside,1.5f,1.5f,true);Wall(walls,inside,5,3,true);Wall(walls,inside,10,.5f,true);
   }
   Place(cover,"Column_D",1.5f,8);Place(cover,"Column_E",11.5f,3);Place(cover,"Column_A",2,2);Place(cover,"Column_C",10.5f,9);Place(cover,"ShortMiddleWall_F",1.5f,5.5f);Place(cover,"ShortMiddleWall_H",11,6);
  }
  return root;
 }
 public static void Build(){
  ArcherBuild.ConfigurePipeline();
  foreach(string name in Names){
   string path=R+"/URP/Scenes/Archer_"+name+"_URP.unity";
   if(File.Exists(path))continue; // Never replace the artist's edited scenes on a later update.
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   GameObject content;
   if(name=="Overview"){
    seq=0;content=new GameObject("Module Overview");
    foreach(var row in ArcherBuild.Rows){int i=row.variant[0]-'A';int line=row.group=="BaseTile"?0:row.group=="Bridge"?1:row.group=="ShortMiddleWall"?(i<4?2:3):row.group=="LongWall"?4:row.group=="CornerWall"?5:row.group=="Gateway"?7:6;if(row.group=="ShortMiddleWall"&&i>=4)i-=4;
     var go=Place(content.transform,row.key,i*3,line*2.5f);Label(content.transform,row.key,new Vector3(i*3,-.01f,line*2.5f-.45f));
    }
   }else{
    string assembly=R+"/URP/Assemblies/P_RSG_Archer_Arena_"+name+".prefab";
    if(!File.Exists(assembly)){var built=MakeArena(name);PrefabUtility.SaveAsPrefabAsset(built,assembly);Object.DestroyImmediate(built);}
    content=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(assembly));
   }
   SetupScene(content,name=="Overview");EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),path);
  }
  EditorBuildSettings.scenes=Names.Select(n=>new EditorBuildSettingsScene(R+"/URP/Scenes/Archer_"+n+"_URP.unity",true)).ToArray();
  AssetDatabase.SaveAssets();Debug.Log("ARCHER_SCENES_COMPLETE");
 }
 static void Label(Transform parent,string text,Vector3 p){var o=new GameObject("Label "+text);o.transform.SetParent(parent,false);o.transform.position=p;o.transform.rotation=Quaternion.Euler(90,0,0);var tm=o.AddComponent<TextMesh>();tm.text=text;tm.characterSize=.055f;tm.fontSize=48;tm.anchor=TextAnchor.MiddleLeft;tm.color=new Color(.76f,.84f,.79f);}
 static void SetupScene(GameObject content,bool overview){
  RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.58f,.64f,.66f);RenderSettings.reflectionIntensity=0;RenderSettings.skybox=null;RenderSettings.fog=false;
  var lightGo=new GameObject("Sun");var light=lightGo.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.35f;light.color=new Color(1,.96f,.88f);light.shadows=LightShadows.Soft;light.shadowBias=.05f;light.shadowNormalBias=.25f;lightGo.transform.rotation=Quaternion.Euler(50,-35,0);RenderSettings.sun=light;
  var camera=new GameObject("Main Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.105f,.15f,.16f);camera.nearClipPlane=.1f;camera.farClipPlane=100;camera.allowHDR=true;camera.allowMSAA=true;
  var data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=false;data.renderShadows=true;data.antialiasing=AntialiasingMode.None;
  var b=ArcherBuild.BoundsOf(content);var center=b.center;var direction=overview?new Vector3(3,22,-11):new Vector3(5,18,-14);camera.transform.position=center+direction.normalized*32;camera.transform.LookAt(center);
  float maxX=0,maxY=0;foreach(float x in new[]{b.min.x,b.max.x})foreach(float y in new[]{b.min.y,b.max.y})foreach(float z in new[]{b.min.z,b.max.z}){var v=camera.transform.InverseTransformPoint(new Vector3(x,y,z));maxX=Mathf.Max(maxX,Mathf.Abs(v.x));maxY=Mathf.Max(maxY,Mathf.Abs(v.y));}
  camera.aspect=overview?1.2f:1.6f;camera.orthographicSize=Mathf.Max(maxY,maxX/camera.aspect)*1.13f;
 }
 public static void RenderAll(){
  ArcherBuild.ConfigurePipeline();Directory.CreateDirectory(ArcherBuild.Output);
  foreach(string name in Names){EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");var cam=Camera.main;int w=name=="Overview"?1800:1920;int h=name=="Overview"?1500:1200;cam.aspect=(float)w/h;
   var rt=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);rt.antiAliasing=4;rt.Create();
   // Camera.Render initializes the active SRP, then requests use its supported single-camera path.
   cam.targetTexture=rt;cam.Render();RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});
   var old=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(w,h,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,w,h),0,0);tex.Apply();File.WriteAllBytes(ArcherBuild.Output+"/"+name+".png",tex.EncodeToPNG());RenderTexture.active=old;cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(tex);
  }Debug.Log("ARCHER_RENDER_COMPLETE");
 }
}
}
