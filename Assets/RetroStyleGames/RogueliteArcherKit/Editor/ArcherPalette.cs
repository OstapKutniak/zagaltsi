using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace RSG.Archer.Editor {
public class ArcherPalette:EditorWindow {
 string filter="";Vector2 scroll;
 [MenuItem("Tools/RetroStyleGames/Archer/Module Palette")]
 public static void ShowPalette(){GetWindow<ArcherPalette>("Archer Modules");}
 static Transform PlacementParent(){var roots=Object.FindObjectsByType<ArcherContactBlend>(FindObjectsSortMode.None);return roots.Length==1?roots[0].transform:null;}
 void OnGUI(){
  EditorGUILayout.LabelField("ROGUELITE ARCHER KIT",EditorStyles.boldLabel);
  EditorGUILayout.HelpBox("Environment foundation • 0.5 m grid • 90° rotation\nFloor and bridge tops: Y = 0. Walls and columns: base Y = 0.\nCorners are authored at 0.75 m high; straight walls at 0.5 m.",MessageType.Info);
  using(new EditorGUILayout.HorizontalScope()){
   if(GUILayout.Button("Set grid")){EditorSnapSettings.move=new Vector3(.5f,.125f,.5f);EditorSnapSettings.rotate=90;}
   if(GUILayout.Button("Snap selection"))foreach(var t in Selection.transforms){Undo.RecordObject(t,"Snap Archer Module");var p=t.position;t.position=new Vector3(Mathf.Round(p.x*2)/2,Mathf.Round(p.y*8)/8,Mathf.Round(p.z*2)/2);PrefabUtility.RecordPrefabInstancePropertyModifications(t);}
  }
  filter=EditorGUILayout.TextField("Find",filter);scroll=EditorGUILayout.BeginScrollView(scroll);
  foreach(var group in ArcherBuild.Rows.GroupBy(r=>r.group)){
   EditorGUILayout.Space();EditorGUILayout.LabelField(group.Key,EditorStyles.boldLabel);
   foreach(var row in group.Where(r=>r.key.ToLowerInvariant().Contains(filter.ToLowerInvariant())))using(new EditorGUILayout.HorizontalScope()){
    EditorGUILayout.LabelField(row.key,GUILayout.MinWidth(140));
    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherBuild.PrefabPath(row.key));
    if(GUILayout.Button("Find",GUILayout.Width(45))){Selection.activeObject=prefab;EditorGUIUtility.PingObject(prefab);}
    if(GUILayout.Button("Place",GUILayout.Width(50))){var p=SceneView.lastActiveSceneView?SceneView.lastActiveSceneView.pivot:Vector3.zero;var go=ArcherScenes.Place(PlacementParent(),row.key,Mathf.Round(p.x*2)/2,Mathf.Round(p.z*2)/2);Undo.RegisterCreatedObjectUndo(go,"Place Archer Module");Selection.activeGameObject=go;}
   }
  }
  EditorGUILayout.Space();EditorGUILayout.LabelField("Alternative ground — same BaseTile meshes",EditorStyles.boldLabel);
  foreach(char v in "ABCD")using(new EditorGUILayout.HorizontalScope()){
   EditorGUILayout.LabelField("AlternativeTile_"+v,GUILayout.MinWidth(140));var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ArcherAlternativeAtlas.VariantPath(v));
   if(GUILayout.Button("Find",GUILayout.Width(45))&&prefab){Selection.activeObject=prefab;EditorGUIUtility.PingObject(prefab);}
   if(GUILayout.Button("Place",GUILayout.Width(50))&&prefab){var p=SceneView.lastActiveSceneView?SceneView.lastActiveSceneView.pivot:Vector3.zero;var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);go.transform.SetParent(PlacementParent(),true);go.transform.position=new Vector3(Mathf.Round(p.x*2)/2,0,Mathf.Round(p.z*2)/2);Undo.RegisterCreatedObjectUndo(go,"Place alternative floor");Selection.activeGameObject=go;}
  }
  EditorGUILayout.EndScrollView();
  EditorGUILayout.LabelField("Scenes",EditorStyles.boldLabel);
  using(new EditorGUILayout.HorizontalScope())foreach(string name in ArcherScenes.Names)if(GUILayout.Button(name)&&EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(ArcherBuild.Root+"/URP/Scenes/Archer_"+name+"_URP.unity");
  EditorGUILayout.HelpBox("Replace FBX or PNG in the same path and keep its .meta file. Existing prefab instances update automatically. Preserve model node names, material slots and UV layout. Use a separate arena copy for your own layout.",MessageType.None);
 }
}
}
