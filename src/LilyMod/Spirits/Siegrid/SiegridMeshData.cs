using System.Collections.Generic;using UnityEngine;
namespace LilyMod {
 internal sealed class SiegridMeshData {
  internal Vector3[] Vertices;internal Vector2[] UV;internal int[] Indices;
  static readonly Dictionary<string,SiegridMeshData> cache=new Dictionary<string,SiegridMeshData>();
  static readonly SiegridMeshData Plane=new SiegridMeshData {
   Vertices=new[]{new Vector3(0,50,50),new Vector3(0,-50,-50),new Vector3(0,50,-50),new Vector3(0,-50,50)},
   UV=new[]{new Vector2(1,0),new Vector2(0,1),new Vector2(1,1),new Vector2(0,0)},Indices=new[]{0,1,2,1,0,3}
  };
  internal static SiegridMeshData Get(string s){
   if(s=="StaticMesh'S_VerticalPlane'")return Plane;
   if(cache.TryGetValue(s,out var ready))return ready;
   var m=GerrodMeshData.Get(s);ready=new SiegridMeshData{Vertices=m.Vertices,UV=m.UV,Indices=m.Indices};cache.Add(s,ready);return ready;
  }
 }
}
