using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;

namespace RSG.Archer.Editor {
[InitializeOnLoad] public static class ArcherDecorAlpha {
 static string R => ArcherBuild.Root;
 static string Request => Path.GetFullPath("../Context/Unity_URP/DecorAlphaRequest.txt");
 static bool running;
 static ArcherDecorAlpha(){EditorApplication.update+=Poll;}
 static void Poll(){
  if(running||Application.isBatchMode||EditorApplication.isCompiling||!File.Exists(Request))return;
  string token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;
  running=true;try{if(token.StartsWith("REVIEW")){var alphaImporter=(TextureImporter)AssetImporter.GetAtPath(R+"/Base/Textures/T_RSG_Archer_Decor_BC.png");alphaImporter.mipMapsPreserveCoverage=true;alphaImporter.alphaTestReferenceValue=.5f;alphaImporter.SaveAndReimport();ArcherDecorAlphaReview.Run();}else Apply();File.WriteAllText(Request+".done",token);File.WriteAllText(Request+".result","SUCCESS");}
  catch(Exception e){File.WriteAllText(Request+".done",token);File.WriteAllText(Request+".result",e.ToString());Debug.LogException(e);}finally{running=false;}
 }
 public static Material LeafMaterial(Material stone){
  string path=R+"/URP/Materials/M_RSG_Archer_Decor_Leaves_URP.mat";
  var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(!m){m=new Material(stone);AssetDatabase.CreateAsset(m,path);}
  m.CopyPropertiesFromMaterial(stone);m.shader=Shader.Find("Universal Render Pipeline/Lit");
  m.SetFloat("_Surface",0);m.SetFloat("_AlphaClip",1);m.SetFloat("_Cutoff",.5f);m.SetFloat("_Cull",0);m.SetFloat("_ZWrite",1);
  m.EnableKeyword("_ALPHATEST_ON");m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=2450;m.SetOverrideTag("RenderType","TransparentCutout");
  m.doubleSidedGI=true;EditorUtility.SetDirty(m);return m;
 }
 static string Layout(GameObject root)=>string.Join("\n",root.GetComponentsInChildren<Transform>(true).Select(t=>t.name+"|"+t.localToWorldMatrix.ToString("F6")).OrderBy(x=>x));
 static void Map(GameObject root,Material stone,Material stoneContact,Material leaf,Material leafContact){
  string before=Layout(root);
  foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true)){
   var mf=renderer.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh||!mf.sharedMesh.name.Contains("Leaves"))continue;
   var mats=renderer.sharedMaterials;bool changed=false;
   for(int i=0;i<mats.Length;i++)if(mats[i]==stone||mats[i]==stoneContact){mats[i]=mats[i]==stoneContact?leafContact:leaf;changed=true;}
   if(changed){renderer.sharedMaterials=mats;PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);EditorUtility.SetDirty(renderer);}
  }
  foreach(var blend in root.GetComponentsInChildren<ArcherContactBlend>(true)){
   var a=blend.sourceMaterials.ToList();var b=blend.contactMaterials.ToList();int i=a.IndexOf(leaf);
   if(i<0){a.Add(leaf);b.Add(leafContact);}else b[i]=leafContact;
   blend.sourceMaterials=a.ToArray();blend.contactMaterials=b.ToArray();
   blend.heightLimitedMaterials=(blend.heightLimitedMaterials??Array.Empty<Material>()).Concat(new[]{leaf}).Distinct().ToArray();
   blend.Refresh();PrefabUtility.RecordPrefabInstancePropertyModifications(blend);EditorUtility.SetDirty(blend);
  }
  if(before!=Layout(root))throw new Exception("Decor alpha update moved scene geometry");
 }
 public static void Apply(){
  if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Could not save current scenes");
  var setup=EditorSceneManager.GetSceneManagerSetup();
  try{
   AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
   foreach(string suffix in new[]{"BC","N"}){
    string path=R+"/Base/Textures/T_RSG_Archer_Decor_"+suffix+".png";
    var ti=(TextureImporter)AssetImporter.GetAtPath(path);bool normal=suffix=="N";
    ti.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;ti.sRGBTexture=!normal;ti.flipGreenChannel=false;
    ti.alphaSource=normal?TextureImporterAlphaSource.None:TextureImporterAlphaSource.FromInput;ti.alphaIsTransparency=!normal;ti.mipMapsPreserveCoverage=!normal;ti.alphaTestReferenceValue=.5f;ti.SaveAndReimport();
   }
   var stone=AssetDatabase.LoadAssetAtPath<Material>(R+"/URP/Materials/M_RSG_Archer_Decor_URP.mat");
   var stoneContact=AssetDatabase.LoadAssetAtPath<Material>(R+"/URP/Materials/M_RSG_Archer_Decor_Contact_URP.mat");
   var leaf=LeafMaterial(stone);string cp=R+"/URP/Materials/M_RSG_Archer_Decor_Leaves_Contact_URP.mat";
   var contact=AssetDatabase.LoadAssetAtPath<Material>(cp);if(!contact){contact=new Material(stoneContact);AssetDatabase.CreateAsset(contact,cp);}
   contact.CopyPropertiesFromMaterial(stoneContact);contact.SetFloat("_Cull",0);contact.SetFloat("_AlphaClip",1);contact.SetFloat("_Cutoff",.5f);contact.EnableKeyword("_ALPHATEST_ON");contact.doubleSidedGI=true;EditorUtility.SetDirty(contact);
   foreach(var row in ArcherBuild.Rows.Where(x=>x.group=="Decor")){
    var mi=(ModelImporter)AssetImporter.GetAtPath(row.modelPath);mi.importNormals=ModelImporterNormals.Import;mi.importTangents=ModelImporterTangents.CalculateMikk;
    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),row.materialSlot),row.key.Contains("Leaves")?leaf:stone);mi.SaveAndReimport();
   }
   foreach(string path in AssetDatabase.FindAssets("t:Prefab",new[]{R+"/URP/Prefabs",R+"/URP/Assemblies"}).Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.Contains("/Assemblies/")||p.Contains("P_RSG_Archer_Decor_Leaves_"))){
    var root=PrefabUtility.LoadPrefabContents(path);try{Map(root,stone,stoneContact,leaf,contact);PrefabUtility.SaveAsPrefabAsset(root,path);}finally{PrefabUtility.UnloadPrefabContents(root);}
   }
   foreach(string path in AssetDatabase.FindAssets("t:Scene",new[]{R+"/URP/Scenes"}).Select(AssetDatabase.GUIDToAssetPath)){
    var scene=EditorSceneManager.OpenScene(path);foreach(var root in scene.GetRootGameObjects())Map(root,stone,stoneContact,leaf,contact);
    EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   }
   AssetDatabase.SaveAssets();ArcherBuild.Scan();ArcherDecorAtlas.Verify();ArcherScenes.RenderAll();ArcherDecorAtlas.RenderDecor();
  }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();}
 }
}
}
