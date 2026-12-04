using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad]public static class ArcherContactVerify {
 static ArcherContactVerify(){EditorApplication.delayCall+=Poll;}
 static void Poll(){string path=Path.GetFullPath("../Context/Unity_URP/ContactVerifyRequest.txt");if(Application.isBatchMode||!File.Exists(path))return;var token=File.ReadAllText(path);if(File.Exists(path+".done")&&File.ReadAllText(path+".done")==token)return;File.WriteAllText(path+".done",token);try{Run();File.WriteAllText(ArcherBuild.Output+"/ContactVerified.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/ContactVerifyError.txt",e.ToString());Debug.LogException(e);}}
 static void Check(bool condition,string error){if(!condition)throw new Exception(error);}
 public static void TestBehaviour(){
  var notes=new List<string>();var block=new MaterialPropertyBlock();int height=Shader.PropertyToID("_ArcherFadeHeight");
  foreach(var name in ArcherScenes.Names.Where(n=>n!="Overview")){
   var scene=EditorSceneManager.OpenScene(ArcherBuild.Root+"/URP/Scenes/Archer_"+name+"_URP.unity");var c=Object.FindFirstObjectByType<ArcherContactBlend>();Check(c,"Missing arena controller");c.Refresh();
   foreach(var r in c.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.Contains("BaseTile")||r.name.Contains("Bridge"))){r.GetPropertyBlock(block);Check(block.GetFloat(height)==0,name+" unsupported floor or bridge fades");}
   for(int i=0;i<c.sourceMaterials.Length;i++){var s=c.sourceMaterials[i];var v=c.contactMaterials[i];Check(!ShaderUtil.ShaderHasError(v.shader),"Shader compile error");foreach(var p in new[]{"_BaseMap","_BumpMap","_OcclusionMap","_MetallicGlossMap"})Check(s.GetTexture(p)==v.GetTexture(p),"Texture reference mismatch");Check(v.IsKeywordEnabled("_NORMALMAP")==s.IsKeywordEnabled("_NORMALMAP"),"Normal keyword mismatch");Check(v.GetShaderPassEnabled("ShadowCaster"),"Shadow casting disabled");}
   var support=c.GetComponentsInChildren<MeshRenderer>().First(r=>r.name.Contains("BaseTile"));var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath("ShortMiddleWall_A"));var clone=(GameObject)PrefabUtility.InstantiatePrefab(prefab);clone.transform.SetParent(c.transform);var bounds=ArcherBuild.BoundsOf(clone);clone.transform.position+=new Vector3(support.bounds.min.x+.2f-bounds.min.x,support.bounds.max.y-bounds.min.y,support.bounds.min.z+.2f-bounds.min.z);
   try{var r=clone.GetComponentInChildren<MeshRenderer>();c.Refresh();r.GetPropertyBlock(block);Check(Mathf.Abs(block.GetFloat(height)-.075f)<.0001f,"New placed module did not get fade");clone.transform.position+=Vector3.up*.2f;c.Refresh();r.GetPropertyBlock(block);Check(block.GetFloat(height)==0,"Floating object still fades");clone.transform.position-=Vector3.up*.2f;c.Refresh();r.GetPropertyBlock(block);Check(block.GetFloat(height)>.074f,"Repositioned module did not regain fade");c.enabled=false;r.GetPropertyBlock(block);Check(block.GetFloat(height)==0,"Disable did not remove fade");Check(r.sharedMaterials.All(m=>m.shader.name=="Universal Render Pipeline/Lit"),"Disable did not restore original materials");c.enabled=true;c.Refresh();}finally{Object.DestroyImmediate(clone);}
   notes.Add(name+": reopened controller and packed dependencies OK; all floor/bridge surfaces opaque; new placement, lift, reposition and disabling PASS; original texture references and normal keyword PASS; shadow caster enabled.");
  }
  File.WriteAllLines(ArcherBuild.Output+"/ContactBehaviour.txt",notes);
 }
 public static void Run(){var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Cannot save open scenes");try{TestBehaviour();ArcherValidate.Run();ArcherValidate.Export();}finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}}
 public static void CleanRun(){ArcherBuild.ConfigurePipeline();TestBehaviour();ArcherValidate.Run();ArcherScenes.RenderAll();Debug.Log("ARCHER_CONTACT_CLEAN_COMPLETE");}
}
}





// Revalidate the artist-selected 7.5 cm contact height.
