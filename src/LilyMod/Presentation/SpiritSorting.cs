using UnityEngine;
namespace LilyMod {
 // 召唤物（黑骑士 / 狼 / 处刑人 / 魔女）必须卡在"莉莉正后方一点点"：
 //   - 不降 sortingOrder：降了就会被同层的背景建筑盖住（实机反馈"被背景挡住"）
 //   - 改成与莉莉同一 sortingOrder，用 z 微调先后（正交相机的同 order 内按 z 远近来排序）
 // 也绝不再反过来抬高莉莉——旧实现会把莉莉顶到所有敌人之上，导致她永远压在前景。
 //
 // z 必须 < 0.01f：LilyAmbientLight（环境光晕）固定在莉莉 z+0.01 上，
 // 它是受环境影响的暖白叠加层。上一版用了 0.02，召唤物整只被这层光晕盖住，
 // 贴图颜色被洗淡/染暖（用户实测反馈）。0.002 足以和莉莉分出先后，又还在光晕之前。
 internal static class SpiritSorting {
  public const float BehindZ = 0.002f;
  static Renderer owner;static int originalLayer,originalOrder;
  public static void Apply(Renderer spirit,Renderer lily) {
   if(spirit==null || lily==null)return;
   if(owner!=lily) {
    Restore();owner=lily;originalLayer=lily.sortingLayerID;originalOrder=lily.sortingOrder;
   }
   spirit.sortingLayerID=lily.sortingLayerID;
   spirit.sortingOrder=lily.sortingOrder;
   var p=spirit.transform.position;p.z=lily.transform.position.z+BehindZ;spirit.transform.position=p;
  }
  public static void Restore(){owner=null;}
 }
}
