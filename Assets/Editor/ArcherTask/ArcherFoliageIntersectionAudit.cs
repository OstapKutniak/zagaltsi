using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace RSG.Archer.Editor {
// Read-only content audit. Opens preview scenes; never saves or edits production objects.
public static class ArcherFoliageIntersectionAudit {
 const string Root="Assets/RetroStyleGames/RogueliteArcherKit";
 const float Eps=.0003f;
 [Serializable] public class Finding {public string obstacle;public int crossedEdges,insideSamples;public float sampledInsideArea;public Vector3[] evidencePoints;}
 [Serializable] public class LeafReport {public string scene,path;public Vector3 position,rootContact;public int triangles;public Finding[] findings;public Vector3 suggestedDelta,suggestedPosition;public bool conservativeClearanceFound;}
 [Serializable] public class Report {public string utc,method;public int leafInstances,offendingInstances;public LeafReport[] leaves;}
 public static bool IsLeaf(MeshFilter mf)=>mf.sharedMesh&&(mf.sharedMesh.name.Contains("Leaves_")||mf.name.Contains("SM_RSG_Archer_Decor_Leaves_"));
 class Geo {public bool isLeaf;public string path;public Vector3[] v;public int[] tri;public Bounds bounds;public Vector3 position,root;}
 static string PathOf(Transform t){var names=new List<string>();for(;t;t=t.parent)names.Add(t.name);names.Reverse();return string.Join("/",names);}
 static Geo Read(MeshFilter mf){var mesh=mf.sharedMesh;var verts=new Vector3[mesh.vertexCount];var tris=new List<int>();
  using(var data=MeshUtility.AcquireReadOnlyMeshData(mesh)) {var d=data[0];using(var a=new NativeArray<Vector3>(d.vertexCount,Allocator.Temp)){d.GetVertices(a);a.CopyTo(verts);}for(int s=0;s<d.subMeshCount;s++){var sub=d.GetSubMesh(s);if(sub.topology!=MeshTopology.Triangles)continue;using(var a=new NativeArray<int>(sub.indexCount,Allocator.Temp)){d.GetIndices(a,s,true);tris.AddRange(a.ToArray());}}}
  for(int i=0;i<verts.Length;i++)verts[i]=mf.transform.TransformPoint(verts[i]);var b=new Bounds(verts[0],Vector3.zero);foreach(var v in verts)b.Encapsulate(v);var rv=verts.Where(v=>v.y<b.min.y+.001f).ToArray();var root=Vector3.zero;foreach(var v in rv)root+=v;root/=Math.Max(1,rv.Length);
  return new Geo{isLeaf=IsLeaf(mf),path=PathOf(mf.transform),v=verts,tri=tris.ToArray(),bounds=b,position=mf.transform.position,root=root};
 }
 static bool RootContact(Geo leaf,Vector3 p){var d=p-leaf.root;return p.y<=leaf.bounds.min.y+.008f||(d.x*d.x+d.z*d.z<.045f*.045f&&p.y<leaf.bounds.min.y+.035f);}
 static bool RayTri(Vector3 o,Vector3 dir,Vector3 a,Vector3 b,Vector3 c,out float t){t=0;var e1=b-a;var e2=c-a;var h=Vector3.Cross(dir,e2);float det=Vector3.Dot(e1,h);if(Math.Abs(det)<1e-10f)return false;float inv=1/det;var s=o-a;float u=inv*Vector3.Dot(s,h);if(u<-.00001f||u>1.00001f)return false;var q=Vector3.Cross(s,e1);float v=inv*Vector3.Dot(dir,q);if(v<-.00001f||u+v>1.00001f)return false;t=inv*Vector3.Dot(e2,q);return t>Eps;}
 static bool Inside(Geo ob,Vector3 p){if(!ob.bounds.Contains(p)||p.y<=ob.bounds.min.y+Eps)return false;var hits=new List<float>();var dir=new Vector3(.000113f,1,.000157f).normalized;for(int k=0;k<ob.tri.Length;k+=3){if(RayTri(p,dir,ob.v[ob.tri[k]],ob.v[ob.tri[k+1]],ob.v[ob.tri[k+2]],out float t))hits.Add(t);}hits.Sort();int count=0;float last=-1;foreach(float h in hits)if(h-last>.0001f){count++;last=h;}return count%2==1;}
 static Finding Test(Geo leaf,Geo ob){if(!leaf.bounds.Intersects(ob.bounds))return null;int inside=0,cross=0;float area=0;var pts=new List<Vector3>();for(int k=0;k<leaf.tri.Length;k+=3){Vector3 a=leaf.v[leaf.tri[k]],b=leaf.v[leaf.tri[k+1]],c=leaf.v[leaf.tri[k+2]];int n=0,m=0;for(int i=0;i<=4;i++)for(int j=0;j<=4-i;j++){var p=a+(b-a)*(i/4f)+(c-a)*(j/4f);if(RootContact(leaf,p))continue;n++;if(Inside(ob,p)){m++;inside++;if(pts.Count<12)pts.Add(p);}}if(n>0)area+=Vector3.Cross(b-a,c-a).magnitude*.5f*m/n;
   var vs=new[]{a,b,c};for(int e=0;e<3;e++){var o=vs[e];var d=vs[(e+1)%3]-o;float length=d.magnitude;if(length<Eps)continue;d/=length;for(int q=0;q<ob.tri.Length;q+=3){if(RayTri(o,d,ob.v[ob.tri[q]],ob.v[ob.tri[q+1]],ob.v[ob.tri[q+2]],out float t)&&t<length-Eps){var p=o+d*t;if(RootContact(leaf,p))continue;cross++;if(pts.Count<12)pts.Add(p);}}}
  }return inside==0&&cross==0?null:new Finding{obstacle=ob.path,crossedEdges=cross,insideSamples=inside,sampledInsideArea=area,evidencePoints=pts.ToArray()};}
 static Vector3 Suggest(Geo leaf,Geo[] obstacles,out bool found){var dirs=new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back,new Vector3(1,0,1).normalized,new Vector3(-1,0,1).normalized,new Vector3(1,0,-1).normalized,new Vector3(-1,0,-1).normalized};for(int n=1;n<=60;n++)foreach(var dir in dirs){var d=dir*n*.01f;var b=new Bounds(leaf.bounds.center+d,leaf.bounds.size);b.Expand(.006f);if(obstacles.All(o=>!b.Intersects(o.bounds))){found=true;return d;}}found=false;return Vector3.zero;}
 public static LeafReport[] AuditRoots(IEnumerable<GameObject> roots,string label){
  var all=roots.SelectMany(r=>r.GetComponentsInChildren<MeshFilter>(false)).Where(m=>m.sharedMesh&&m.GetComponent<MeshRenderer>()&&m.GetComponent<MeshRenderer>().enabled).Select(Read).ToArray();
  var leaves=all.Where(g=>g.isLeaf).ToArray();
  var obstacles=all.Where(g=>!g.isLeaf&&!g.path.Contains("BaseTile_")&&!g.path.Contains("AlternativeTile_")&&!g.path.Contains("Bridge_")&&!g.path.Contains("Presentation Ground")&&g.bounds.max.y>.05f).ToArray();
  return leaves.Select(leaf=>{var findings=obstacles.Select(o=>Test(leaf,o)).Where(f=>f!=null).ToArray();bool found=false;var delta=findings.Length==0?Vector3.zero:Suggest(leaf,obstacles,out found);return new LeafReport{scene=label,path=leaf.path,position=leaf.position,rootContact=leaf.root,triangles=leaf.tri.Length/3,findings=findings,suggestedDelta=delta,suggestedPosition=leaf.position+delta,conservativeClearanceFound=found};}).ToArray();
 }
 public static Report MakeReport(IEnumerable<LeafReport> leaves){var a=leaves.ToArray();return new Report{utc=DateTime.UtcNow.ToString("o"),method="World-space triangle crossings and 15 barycentric samples per leaf triangle; excludes ground/root contact. Clearance suggestions use conservative AABB separation. Visual review still required.",leafInstances=a.Length,offendingInstances=a.Count(x=>x.findings.Length>0),leaves=a};}
 [MenuItem("Tools/RetroStyleGames/Archer/Audit Foliage Intersections (Read Only)")]
 public static void Run(){var results=new List<LeafReport>();foreach(string sceneName in new[]{"Courtyard","Passages","Crossing"}){var scene=EditorSceneManager.OpenPreviewScene(Root+"/URP/Scenes/Archer_"+sceneName+"_URP.unity");try{results.AddRange(AuditRoots(scene.GetRootGameObjects(),sceneName));}finally{EditorSceneManager.ClosePreviewScene(scene);}}
  string output=Environment.GetEnvironmentVariable("ARCHER_FOLIAGE_AUDIT_OUT");if(string.IsNullOrEmpty(output))output=Path.GetFullPath("../Context/Traps_Atlas/Foliage_Intersection_Audit.json");Directory.CreateDirectory(Path.GetDirectoryName(output));var report=MakeReport(results);File.WriteAllText(output,JsonUtility.ToJson(report,true));Debug.Log("ARCHER_FOLIAGE_AUDIT_COMPLETE "+output+" instances="+report.leafInstances+" flagged="+report.offendingInstances);}
}
}
