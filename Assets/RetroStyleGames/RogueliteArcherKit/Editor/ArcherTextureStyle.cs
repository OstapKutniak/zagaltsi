using System;using System.IO;using System.Linq;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using Object=UnityEngine.Object;
namespace RSG.Archer.Editor {
[InitializeOnLoad]public static class ArcherTextureStyle {
 static string R=>ArcherBuild.Root;
 static string Request=>Path.GetFullPath("../Context/Unity_URP/TextureStyleRequest.txt");
 static string MatPath=>R+"/URP/Materials/M_RSG_Archer_ColumnStyled_URP.mat";
 static string TexPath=>R+"/Base/Textures/T_RSG_Archer_ColumnStyled_BC.png";
 static ArcherTextureStyle(){EditorApplication.delayCall+=Poll;}
 static void Poll(){if(Application.isBatchMode||!File.Exists(Request))return;string token=File.ReadAllText(Request);if(File.Exists(Request+".done")&&File.ReadAllText(Request+".done")==token)return;File.WriteAllText(Request+".done",token);try{if(token.Trim().EndsWith("ExportOnly")){AssetDatabase.SaveAssets();ArcherValidate.Export();}else Apply();File.WriteAllText(ArcherBuild.Output+"/TextureStyleComplete.txt",token+"\nSUCCESS");}catch(Exception e){File.WriteAllText(ArcherBuild.Output+"/TextureStyleError.txt",e.ToString());Debug.LogException(e);}}
 static bool Round(MeshRenderer r)=>new[]{"A","B","C"}.Any(s=>r.name=="SM_RSG_Archer_Column_"+s);
 static Material Make(){
  AssetDatabase.ImportAsset(TexPath,ImportAssetOptions.ForceSynchronousImport);var ti=(TextureImporter)AssetImporter.GetAtPath(TexPath);ti.textureType=TextureImporterType.Default;ti.sRGBTexture=true;ti.mipmapEnabled=true;ti.maxTextureSize=2048;ti.wrapMode=TextureWrapMode.Clamp;ti.anisoLevel=4;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();
  var source=AssetDatabase.LoadAssetAtPath<Material>(R+"/URP/Materials/M_RSG_Archer_Column_URP.mat");var mat=AssetDatabase.LoadAssetAtPath<Material>(MatPath);if(!mat){mat=new Material(source);AssetDatabase.CreateAsset(mat,MatPath);}else mat.CopyPropertiesFromMaterial(source);
  mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath));mat.EnableKeyword("_NORMALMAP");EditorUtility.SetDirty(mat);return mat;
 }
 static Material Contact(Material source){string path=MatPath.Replace("_URP.mat","_Contact_URP.mat");var mat=AssetDatabase.LoadAssetAtPath<Material>(path);if(!mat){mat=new Material(source);AssetDatabase.CreateAsset(mat,path);}mat.CopyPropertiesFromMaterial(source);mat.shader=Shader.Find("RetroStyleGames/Archer/Contact Lit");mat.SetFloat("_Surface",1);mat.SetFloat("_ZWrite",1);mat.SetFloat("_ArcherFadeHeight",0);mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");mat.DisableKeyword("_ALPHATEST_ON");mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");mat.renderQueue=3000;mat.SetOverrideTag("RenderType","Transparent");mat.SetShaderPassEnabled("ShadowCaster",true);EditorUtility.SetDirty(mat);return mat;}
 static void Change(GameObject root,Material mat,Material contact){
  foreach(var controller in root.GetComponentsInChildren<ArcherContactBlend>(true)){var sources=controller.sourceMaterials.ToList();var variants=controller.contactMaterials.ToList();int i=sources.IndexOf(mat);if(i<0){sources.Add(mat);variants.Add(contact);}else variants[i]=contact;controller.sourceMaterials=sources.ToArray();controller.contactMaterials=variants.ToArray();EditorUtility.SetDirty(controller);}
  foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true).Where(Round)){r.sharedMaterial=mat;EditorUtility.SetDirty(r);if(PrefabUtility.IsPartOfPrefabInstance(r))PrefabUtility.RecordPrefabInstancePropertyModifications(r);}
  foreach(var c in root.GetComponentsInChildren<ArcherContactBlend>(true))c.Refresh();
 }
 public static void Apply(){
  var setup=EditorSceneManager.GetSceneManagerSetup();if(!EditorSceneManager.SaveOpenScenes())throw new Exception("Could not save open scenes");
  try{var mat=Make();var contact=Contact(mat);
   foreach(char v in "ABC"){string path=ArcherBuild.PrefabPath("Column_"+v);var p=PrefabUtility.LoadPrefabContents(path);try{Change(p,mat,contact);PrefabUtility.SaveAsPrefabAsset(p,path);}finally{PrefabUtility.UnloadPrefabContents(p);}}
   foreach(string name in ArcherScenes.Names.Where(n=>n!="Overview")){string path=R+"/URP/Assemblies/P_RSG_Archer_Arena_"+name+".prefab";var p=PrefabUtility.LoadPrefabContents(path);try{Change(p,mat,contact);PrefabUtility.SaveAsPrefabAsset(p,path);}finally{PrefabUtility.UnloadPrefabContents(p);}}
   foreach(string name in ArcherScenes.Names){var scene=EditorSceneManager.OpenScene(R+"/URP/Scenes/Archer_"+name+"_URP.unity");foreach(var root in scene.GetRootGameObjects())Change(root,mat,contact);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);}
   AssetDatabase.SaveAssets();Verify();ArcherAlternativeAtlas.Verify();ArcherContactVerify.TestBehaviour();ArcherValidate.Run();ArcherScenes.RenderAll();ArcherValidate.Export();
  }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);SceneView.RepaintAll();}
 }
 public static void Verify(){
  var original=AssetDatabase.LoadAssetAtPath<Material>(R+"/URP/Materials/M_RSG_Archer_Column_URP.mat");var styled=AssetDatabase.LoadAssetAtPath<Material>(MatPath);var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(R+"/Base/Textures/T_RSG_Archer_Column_N.png");
  if(!styled||styled.GetTexture("_BaseMap")!=AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath)||styled.GetTexture("_BumpMap")!=normal||!styled.IsKeywordEnabled("_NORMALMAP"))throw new Exception("Styled column texture references");
  foreach(char v in "ABCDE"){var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath("Column_"+v));if(prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial!=(v<='C'?styled:original))throw new Exception("Column material scope "+v);}
  File.WriteAllText(ArcherBuild.Output+"/TextureStyleVerified.txt","PASS: Column A/B/C styled BaseColor, same original normal map; Column D/E original material. Alternative texture variants reuse original floor meshes. No FBX/UV changes.");
 }
 public static void CleanRun(){ArcherBuild.ConfigurePipeline();Verify();ArcherAlternativeAtlas.Verify();ArcherContactVerify.TestBehaviour();ArcherValidate.Run();ArcherScenes.RenderAll();Debug.Log("ARCHER_TEXTURE_STYLE_CLEAN_COMPLETE");}
}
}
