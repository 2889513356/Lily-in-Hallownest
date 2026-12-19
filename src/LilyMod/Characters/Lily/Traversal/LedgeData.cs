// Generated from EL cooked command assets and referenced curves.
namespace LilyMod { internal static class LedgeData {
internal sealed class Profile { public string Animation; public float InputLock; public bool UseIK; public float[][] Times, Values; }
public static readonly Profile Low = new Profile { Animation="ACTION/wall_climb_low", InputLock=0.1f, UseIK=false, Times=new float[][]{new float[]{0f},new float[]{0f,0.1333f},new float[]{0f,0.133f}}, Values=new float[][]{new float[]{1f},new float[]{0f,1.0000001f},new float[]{0f,1f}} };
public static readonly Profile Middle = new Profile { Animation="ACTION/wall_climb_high", InputLock=0.35f, UseIK=true, Times=new float[][]{new float[]{0.066f,0.2f},new float[]{0f,0.066f,0.1666f,0.233f,0.366f,0.5f},new float[]{0f,0.066f,0.1666f,0.233f,0.3666f,0.5f}}, Values=new float[][]{new float[]{1f,1f},new float[]{0f,0.1f,0.1f,0.47f,0.79f,1f},new float[]{0f,0.15f,0.53f,0.72f,0.96f,1f}} };
public static readonly Profile High = new Profile { Animation="ACTION/wall_climb_high", InputLock=0.35f, UseIK=true, Times=new float[][]{new float[]{0.066f,0.2f},new float[]{0f,0.066f,0.1666f,0.233f,0.366f,0.5f},new float[]{0f,0.066f,0.1666f,0.233f,0.3666f,0.5f}}, Values=new float[][]{new float[]{1f,1f},new float[]{0f,0.1f,0.1f,0.47f,0.79f,1f},new float[]{0f,0.15f,0.53f,0.72f,0.96f,1f}} };
public static float Sample(Profile profile, int axis, float time) {
var t=profile.Times[axis]; var v=profile.Values[axis];
if(time<=t[0]) return v[0];
for(int i=1;i<t.Length;i++) if(time<=t[i]) return v[i-1]+(v[i]-v[i-1])*(time-t[i-1])/(t[i]-t[i-1]);
return v[v.Length-1];
}
}}
