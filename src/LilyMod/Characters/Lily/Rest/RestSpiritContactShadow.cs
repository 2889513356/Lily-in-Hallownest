using UnityEngine;
namespace LilyMod {
 // Small host contact cue owned only by the bench display.
 internal sealed class RestSpiritContactShadow:System.IDisposable {
  readonly GameObject root;readonly Texture2D texture;readonly Material material;readonly Sprite sprite;readonly SpriteRenderer renderer;
  internal RestSpiritContactShadow(Transform parent){
   texture=new Texture2D(64,32,TextureFormat.RGBA32,false);texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;
   var pixels=new Color32[64*32];for(int y=0;y<32;y++)for(int x=0;x<64;x++){float a=1-Mathf.Pow((x-31.5f)/31.5f,2)-Mathf.Pow((y-15.5f)/15.5f,2);pixels[y*64+x]=new Color(0,0,0,Mathf.Pow(Mathf.Max(0,a),2)*.23f);}
   texture.SetPixels32(pixels);texture.Apply(false,true);sprite=Sprite.Create(texture,new Rect(0,0,64,32),Vector2.one*.5f,64);
   material=new Material(Shader.Find("Sprites/Default")){name="Rest spirit contact shadow"};root=new GameObject("RestSpiritContactShadow");root.transform.SetParent(parent,false);renderer=root.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.sharedMaterial=material;
  }
  internal void Tick(Vector3 ground,float width,float alpha,bool visible,Renderer body){
   root.layer=body.gameObject.layer;renderer.sortingLayerID=body.sortingLayerID;renderer.sortingOrder=body.sortingOrder;
   root.transform.position=new Vector3(ground.x,ground.y+.015f,body.transform.position.z+.0002f);root.transform.localScale=new Vector3(width,.18f,1);
   renderer.color=new Color(1,1,1,alpha);renderer.enabled=visible&&alpha>0;
  }
  public void Dispose(){if(root!=null)Object.Destroy(root);if(sprite!=null)Object.Destroy(sprite);if(material!=null)Object.Destroy(material);if(texture!=null)Object.Destroy(texture);}
 }
}
