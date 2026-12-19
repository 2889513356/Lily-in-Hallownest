using System;using System.Collections.Generic;using System.Linq;using System.Reflection;using System.Reflection.Emit;
using HarmonyLib;using UnityEngine;using UnityEngine.Audio;
namespace LilyMod {
 // FMOD event renders already contain the source event's relative mix. Remove
 // only inconsistent host gains; never normalize every weapon to the same RMS.
 internal static class ImportedAudioMix {
  internal const float UiGain=1.6f,UiPeakLimit=.89f;
  static Harmony hooks;static AudioMixerGroup effects,ui;static bool warned;
  internal static int PatchedPlayers {get;private set;}
  internal static void Install(){
   if(hooks!=null)return;var patcher=new Harmony("com.lilymod.imported-audio-mix");
   try{
    foreach(var spec in new[]{new object[]{typeof(SpiritAudio),"Emit"},new object[]{typeof(PoundPresentation),"Play"},new object[]{typeof(SilvaAudio),"Play"},new object[]{typeof(GroaAudio),"Play"},new object[]{typeof(GerrodAudio),"Play"},new object[]{typeof(SiegridAudio),"Play"}}){
     var method=AccessTools.Method((Type)spec[0],(string)spec[1]);if(method==null)throw new MissingMethodException(((Type)spec[0]).Name,(string)spec[1]);
     patcher.Patch(method,transpiler:new HarmonyMethod(typeof(ImportedAudioMix),nameof(BeforePlayback)));PatchedPlayers++;
    }hooks=patcher;ModLog.Info("Imported audio mix ready: six scoped players, source event gain and native buses");
   }catch(Exception e){patcher.UnpatchSelf();PatchedPlayers=0;ModLog.Error("Imported audio mix installation: "+e);}
  }
  static IEnumerable<CodeInstruction> BeforePlayback(IEnumerable<CodeInstruction> input){
   var code=input.ToList();var play=AccessTools.Method(typeof(AudioSource),"Play",Type.EmptyTypes);var configure=AccessTools.Method(typeof(ImportedAudioMix),nameof(ConfigureEvent));
   if(code.Count(c=>c.Calls(play))!=1)throw new InvalidOperationException("Expected one scoped AudioSource.Play call");
   foreach(var instruction in code){if(instruction.Calls(play)){var duplicate=new CodeInstruction(OpCodes.Dup);duplicate.labels.AddRange(instruction.labels);instruction.labels.Clear();yield return duplicate;yield return new CodeInstruction(OpCodes.Call,configure);}yield return instruction;}
  }
  static void ConfigureEvent(AudioSource source)=>Configure(source,false);
  internal static void Configure(AudioSource source,bool menu){
   if(!source)return;ResolveBuses();source.volume=1;source.spatialBlend=0;source.ignoreListenerPause=menu;
   var bus=menu?(ui?ui:effects):effects;if(bus)source.outputAudioMixerGroup=bus;
   else if(!warned){warned=true;ModLog.Warn("Imported audio: native SFX bus not available yet; retrying on next cue");}
  }
  static void ResolveBuses(){
   if(!effects){var hero=HeroController.SilentInstance;if(hero){var native=hero.GetComponent<AudioSource>();if(!native)native=hero.footStepsRunAudioSource;if(native)effects=native.outputAudioMixerGroup;}}
   if(effects&&ui)return;
   foreach(var group in Resources.FindObjectsOfTypeAll<AudioMixerGroup>()){
    if(!ui&&group.audioMixer.name=="UI"&&group.name=="Master")ui=group;
    if(!effects&&group.audioMixer.name=="Master"&&group.name=="Actors")effects=group;
   }
  }
  internal static float PrepareUi(float[] samples){float peak=0;foreach(float x in samples)peak=Mathf.Max(peak,Mathf.Abs(x));float gain=peak>0?Mathf.Min(UiGain,UiPeakLimit/peak):1;for(int i=0;i<samples.Length;i++)samples[i]*=gain;return gain;}
  internal static void PlayUi(AudioSource source,AudioClip clip){if(!source||!clip)return;Configure(source,true);source.PlayOneShot(clip,1);}
  internal static void Release(){hooks?.UnpatchSelf();hooks=null;effects=ui=null;PatchedPlayers=0;warned=false;}
 }
}
