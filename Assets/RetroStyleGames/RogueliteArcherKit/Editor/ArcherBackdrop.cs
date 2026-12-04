using System;using System.IO;using System.Linq;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine.Rendering;using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad]public static class ArcherBackdrop {
 static string R=>ArcherBuild.Root;static string Request=>Path.GetFullPath("../Context/Unity_URP/BackdropRequest.txt");
 static ArcherBackdrop(){EditorApplication.delayCall+=Poll;}
 static void Poll(){if(Application.isBatchMode||!File.Exists(Request))return;string token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;File.WriteAllText(Request+".done",token);try{Apply();File.WriteAllText(ArcherBuild.Output+"/BackdropComplete.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/BackdropError.txt",e.ToString());Debug.LogException(e);}}
 public static void Resume(){ArcherScenes.RenderAll();ArcherValidate.Export();ArcherValidate.OpenWorkspace();File.WriteAllText(ArcherBuild.Output+"/BackdropComplete.txt","RECOVERED SUCCESS");}
 [MenuItem("Tools/RetroStyleGames/Archer/Setup Shadowed Ground Grid")]
 public static void Apply(){
  var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Open scene could not be saved");
  var shader=Shader.Find("RetroStyleGames/Archer/Soft Ground Grid");if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Ground shader not ready");
  foreach(string name in ArcherScenes.Names.Where(n=>n!="Overview")){
   var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");float w=name=="Courtyard"?12:14,h=name=="Courtyard"?10:12;
   string path=R+"/URP/Materials/M_RSG_Archer_Ground"+name+"_URP.mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}mat.SetColor("_ColorA",new Color(.10f,.19f,.15f));mat.SetColor("_ColorB",new Color(.13f,.23f,.18f));mat.SetVector("_Bounds",new Vector4(-4,-4,w+4,h+4));mat.SetFloat("_CellSize",1);EditorUtility.SetDirty(mat);
   var go=GameObject.Find("Presentation Ground");if(!go){go=GameObject.CreatePrimitive(PrimitiveType.Plane);go.name="Presentation Ground";Object.DestroyImmediate(go.GetComponent<Collider>());}go.transform.position=new Vector3(w/2,-.16f,h/2);go.transform.localScale=new Vector3((w+8)/10,1,(h+8)/10);var mr=go.GetComponent<MeshRenderer>();mr.sharedMaterial=mat;mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=true;EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  }
  AssetDatabase.SaveAssets();ArcherScenes.RenderAll();ArcherValidate.Export();EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();
 }
}
}
