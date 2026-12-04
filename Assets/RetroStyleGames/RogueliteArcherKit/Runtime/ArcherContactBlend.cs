using System.Collections.Generic;
using UnityEngine;

namespace RSG.Archer {
/// <summary>One controller per arena. Finds flat supporting module surfaces automatically.
/// Texture files, mesh data and collider geometry are never edited.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class ArcherContactBlend : MonoBehaviour {
 [Range(0f,.25f)] public float fadeHeight=.075f;
 [Tooltip("Maximum vertical gap to a supporting surface, in metres.")]
 public float contactTolerance=.008f;
 public Material[] sourceMaterials;
 public Material[] contactMaterials;
 [Tooltip("Only these source materials receive height-limited fade for small decorative props.")] public Material[] heightLimitedMaterials;
 [Range(0.05f,0.5f)] public float smallAssetHeightFraction=.25f;
 static readonly int Height=Shader.PropertyToID("_ArcherFadeHeight"), Level=Shader.PropertyToID("_ArcherContactY");
 double nextRefresh;
 readonly List<MeshRenderer> renderers=new List<MeshRenderer>();
 MaterialPropertyBlock block;
 void OnEnable(){nextRefresh=0;Refresh();}
 void Update(){if(Time.realtimeSinceStartupAsDouble<nextRefresh)return;nextRefresh=Time.realtimeSinceStartupAsDouble+.5;Refresh();}
 void OnValidate(){nextRefresh=0;}
 int MaterialIndex(Material m){if(sourceMaterials==null||contactMaterials==null)return -1;for(int i=0;i<sourceMaterials.Length&&i<contactMaterials.Length;i++)if(m==sourceMaterials[i]||m==contactMaterials[i])return i;return -1;}
 bool IsModule(MeshRenderer r){if(!r||!r.enabled||!r.gameObject.activeInHierarchy)return false;foreach(var m in r.sharedMaterials)if(MaterialIndex(m)>=0)return true;return false;}
 [ContextMenu("Refresh Contact Blend")]
 public void Refresh(){
  if(sourceMaterials==null||contactMaterials==null)return;
  if(block==null)block=new MaterialPropertyBlock();
  GetComponentsInChildren(false,renderers);
  for(int i=renderers.Count-1;i>=0;i--)if(!IsModule(renderers[i]))renderers.RemoveAt(i);
  foreach(var r in renderers){
   Bounds b=r.bounds;bool supported=false;float support=b.min.y;
   foreach(var other in renderers){
    if(r==other)continue;Bounds s=other.bounds;
    if(Mathf.Abs(s.max.y-b.min.y)>contactTolerance||s.center.y>=b.center.y)continue;
    float overlapX=Mathf.Min(s.max.x,b.max.x)-Mathf.Max(s.min.x,b.min.x);
    float overlapZ=Mathf.Min(s.max.z,b.max.z)-Mathf.Max(s.min.z,b.min.z);
    if(overlapX>.015f&&overlapZ>.015f){supported=true;support=Mathf.Max(support,s.max.y);}
   }
   bool active=supported&&fadeHeight>0;
   float effectiveHeight=fadeHeight;foreach(var m in r.sharedMaterials){int index=MaterialIndex(m);if(index>=0&&heightLimitedMaterials!=null&&System.Array.IndexOf(heightLimitedMaterials,sourceMaterials[index])>=0)effectiveHeight=Mathf.Min(effectiveHeight,b.size.y*smallAssetHeightFraction);}
   var mats=r.sharedMaterials;bool changed=false;
   for(int j=0;j<mats.Length;j++){int k=MaterialIndex(mats[j]);if(k<0)continue;var desired=active?contactMaterials[k]:sourceMaterials[k];if(desired&&mats[j]!=desired){mats[j]=desired;changed=true;}}
   if(changed)r.sharedMaterials=mats;
   r.GetPropertyBlock(block);block.SetFloat(Height,active?effectiveHeight:0);block.SetFloat(Level,support);r.SetPropertyBlock(block);
  }
 }
 void OnDisable(){
  if(block==null)block=new MaterialPropertyBlock();
  foreach(var r in renderers){if(!r)continue;var mats=r.sharedMaterials;bool changed=false;
   for(int j=0;j<mats.Length;j++){int k=MaterialIndex(mats[j]);if(k>=0&&mats[j]!=sourceMaterials[k]){mats[j]=sourceMaterials[k];changed=true;}}
   if(changed)r.sharedMaterials=mats;
   r.GetPropertyBlock(block);block.SetFloat(Height,0);r.SetPropertyBlock(block);
  }
 }
}
}



