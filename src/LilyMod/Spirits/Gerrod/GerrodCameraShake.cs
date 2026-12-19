using UnityEngine;
namespace LilyMod {
 // Source camera-space Y/Z become host screen X/Y. Each original shake class
 // owns one oscillator; effects never change the camera's stored base position.
 internal sealed class GerrodCameraShake:MonoBehaviour {
  sealed class Wave {internal float Began,Until,Unit,PhaseX,PhaseY;internal bool Heavy;}
  static GerrodCameraShake instance;
  readonly Wave[] waves=new Wave[2];Camera shifted;Vector3 applied;
  internal static int Plays {get;private set;}
  internal static Vector3 LastOffset {get;private set;}
  internal static bool Active=>instance!=null&&(instance.Live(0)||instance.Live(1));
  bool Live(int i)=>waves[i]!=null&&Time.time<waves[i].Until;
  internal static void Play(bool heavy,float unit,float late=0){
   if(!LilyPlugin.AttackFx||unit<=0||late>=.3f)return;
   if(instance==null){var go=new GameObject("GerrodOriginalCameraShake");DontDestroyOnLoad(go);instance=go.AddComponent<GerrodCameraShake>();}
   int index=heavy?1:0;float at=Time.time-Mathf.Max(0,late);var w=instance.waves[index];
   if(w==null||Time.time>=w.Until)instance.waves[index]=new Wave{Began=at,Until=at+.3f,Heavy=heavy,Unit=unit,PhaseX=Random.value*Mathf.PI*2,PhaseY=Random.value*Mathf.PI*2};
   else{w.Until=Mathf.Max(w.Until,at+.3f);w.Unit=unit;}
   Plays++;
  }
  void OnEnable(){Camera.onPreCull+=BeforeRender;Camera.onPostRender+=AfterRender;}
  void BeforeRender(Camera camera){
   if(camera!=Camera.main)return;Restore();Vector3 offset=Vector3.zero;
   foreach(var w in waves){if(w==null||Time.time>=w.Until)continue;
    float age=Time.time-w.Began,remaining=w.Until-Time.time;
    offset+=new Vector3(GerrodCameraOscillation.Axis(age,w.Heavy,w.PhaseX,remaining),GerrodCameraOscillation.Axis(age,w.Heavy,w.PhaseY,remaining),0)*w.Unit;
   }
   LastOffset=offset;if(offset.sqrMagnitude<=0)return;
   applied=camera.transform.right*offset.x+camera.transform.up*offset.y;shifted=camera;shifted.transform.position+=applied;
  }
  void AfterRender(Camera camera){if(camera==shifted)Restore();}
  void Restore(){if(shifted!=null)shifted.transform.position-=applied;shifted=null;applied=Vector3.zero;}
  internal static void Clear(){if(instance!=null){instance.Restore();instance.waves[0]=instance.waves[1]=null;}LastOffset=Vector3.zero;}
  void OnDisable(){Camera.onPreCull-=BeforeRender;Camera.onPostRender-=AfterRender;Restore();}
  void OnDestroy(){if(instance==this)instance=null;}
 }
}
