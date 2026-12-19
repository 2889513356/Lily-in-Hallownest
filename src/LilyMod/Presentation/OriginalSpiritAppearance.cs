using System;
using UnityEngine;
namespace LilyMod {
 // Scoped to Groa/Gerrod. Other spirits keep their accepted transition pipeline.
 // Implements the recovered unoccluded body/appearance expression, not source fog or depth outlines.
 internal sealed class OriginalSpiritAppearance : IDisposable {
  readonly MeshRenderer renderer;
  Material original,effect;
  float age,weight,face;
  bool active;
  internal OriginalSpiritAppearance(MeshRenderer owner){renderer=owner;}
  internal void Strike(bool appearing){
   if(!appearing){Reset();return;}
   Reset();if(renderer==null||renderer.sharedMaterial==null)return;
   original=renderer.sharedMaterial;
   if(effect==null){
    effect=new Material(GerrodMaterial.LoadShader("Assets/ELSpiritAppearance.shader")){name="EL original spirit appearance"};
    effect.SetTexture("_FilterNoise",GerrodMaterial.LoadAppearanceNoise());
   }
   effect.mainTexture=original.mainTexture;
   effect.color=original.HasProperty("_Color")?original.color:Color.white;
   effect.renderQueue=original.renderQueue;
   age=0;weight=1;active=true;renderer.sharedMaterial=effect;Apply();
  }
  internal void Tick(float seconds){
   if(!active)return;
   if(renderer==null||renderer.sharedMaterial!=effect){Reset();return;}
   age+=Mathf.Max(0,seconds);if(age>=.5f){Reset();return;}
   weight=KnightSpiritBodyFx.AppearanceWeight(age);Apply();
  }
  internal void UpdateBounds(float facing){face=facing;if(active)Apply();}
  void Apply(){
   var b=renderer.localBounds;
   effect.SetVector("_ObjectBounds",new Vector4(b.min.x,b.min.y,1f/Mathf.Max(b.size.x,.00001f),1f/Mathf.Max(b.size.y,.00001f)));
   effect.SetFloat("_MirrorX",face>0?1:0);effect.SetFloat("_SpiritFilterAlpha",weight);
  }
  internal void Reset(){if(renderer!=null&&effect!=null&&renderer.sharedMaterial==effect)renderer.sharedMaterial=original;original=null;active=false;age=weight=0;}
  public void Dispose(){Reset();if(effect!=null)UnityEngine.Object.Destroy(effect);effect=null;}
 }
}
