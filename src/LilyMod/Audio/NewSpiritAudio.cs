using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace LilyMod
{
    // The original FMOD events have been mixed independently by the source game's event system.
    // The release clock supplies the event age, so several cues crossed in a slow frame retain their offsets.
    internal sealed class NewSpiritAudio : MonoBehaviour
    {
        static NewSpiritAudio current;
        static readonly MethodInfo SetSamples = typeof(AudioClip).GetMethod("SetData", new[]{typeof(float[]),typeof(int)});
        static readonly string DirectoryPath = Path.Combine(Path.GetDirectoryName(typeof(NewSpiritAudio).Assembly.Location), "skin", "audio");
        static readonly Dictionary<string,int> Counts=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,int>>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(typeof(NewSpiritAudio).Assembly.Location),"skin","spirits","fx","audio-counts.json")));
        static readonly string[] Keys=new List<string>(Counts.Keys).ToArray();
        internal static int VariantCount(string key)=>Counts.TryGetValue(key,out var n)?n:0;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        readonly List<AudioSource> voices = new List<AudioSource>();
        readonly HashSet<string> warnings = new HashSet<string>(StringComparer.Ordinal);
        bool warmed, gamePaused;
        int played;
        internal static int PlayedCount => current == null ? 0 : current.played;
        internal static int LoadedCount => current == null ? 0 : current.clips.Count;

        static NewSpiritAudio Player()
        {
            if(current != null) return current;
            var go = new GameObject("Lily.NewSpirit.Audio");
            DontDestroyOnLoad(go);
            return current = go.AddComponent<NewSpiritAudio>();
        }

        // Call on equipment/charge start so no file I/O or PCM decoding is on the first hammer frame.
        internal static void Warm()
        {
            var p = Player();
            if(p.warmed) return;
            
            foreach(var key in Keys)for(int variant=0;variant<VariantCount(key);variant++)p.Load(key,variant);
            // A single release can start five overlapping events, including long acoustic tails.
            for(int i=p.voices.Count;i<8;i++) p.NewVoice();
            int wanted=0;foreach(var count in Counts.Values)wanted+=count;p.warmed=p.clips.Count==wanted;
        }

        internal static bool Play(string sourceKey, float lateBy = 0f)
        {
            if(string.IsNullOrEmpty(sourceKey)) return false;
            var player=Player();
            int slash=sourceKey.LastIndexOf('/');
            string key=slash>=0 ? sourceKey.Substring(slash+1) : sourceKey;
            if(Array.IndexOf(Keys,key)<0){ player.Warn(key,"unknown event "+key); return false; }
            var clip=player.Load(key,UnityEngine.Random.Range(0,VariantCount(key)));
            if(clip == null) return false;
            int skip=Mathf.Max(0, Mathf.RoundToInt(lateBy*clip.frequency));
            if(skip>=clip.samples) return false;
            AudioSource voice=null;
            if(!player.gamePaused) foreach(var s in player.voices) if(!s.isPlaying){voice=s; break;}
            if(voice==null) voice=player.NewVoice();
            // Shares the hero's SFX bus; the game's master/SFX sliders and snapshots apply once.
            var hero=HeroController.SilentInstance;
            if(hero!=null){ var heroSfx=hero.GetComponent<AudioSource>(); if(heroSfx==null) heroSfx=hero.footStepsRunAudioSource; if(heroSfx!=null) voice.outputAudioMixerGroup=heroSfx.outputAudioMixerGroup; }
            voice.clip=clip;
            voice.timeSamples=skip;
            voice.Play();
            if(player.gamePaused) voice.Pause();
            player.played++;
            return true;
        }

        AudioSource NewVoice()
        {
            var v=gameObject.AddComponent<AudioSource>(); v.playOnAwake=false; v.spatialBlend=0f; v.volume=1f; voices.Add(v); return v;
        }

        void Warn(string key, string message){ if(warnings.Add(key)) ModLog.Warn("NewSpirit audio: "+message); }
        AudioClip Load(string key,int variant=0)
        {
            string cacheKey=variant==0?key:key+"#"+variant;
            if(clips.TryGetValue(cacheKey,out var cached)) return cached;
            if(warnings.Contains(key)) return null;
            string file="newspirit_attack_"+key+"_"+variant+".wav";
            AudioClip clip=null;
            try{
                using(var reader=new BinaryReader(File.OpenRead(Path.Combine(DirectoryPath,file)))){
                    var stream=reader.BaseStream;
                    if(reader.ReadUInt32()!=0x46464952) throw new InvalidDataException("RIFF missing");
                    reader.ReadUInt32(); if(reader.ReadUInt32()!=0x45564157) throw new InvalidDataException("WAVE missing");
                    int rate=0, ch=0, format=0, bits=0; byte[] pcm=null;
                    while(stream.Position+8<=stream.Length){
                        uint kind=reader.ReadUInt32(), size=reader.ReadUInt32(); long end=stream.Position+size;
                        if(end>stream.Length) throw new InvalidDataException("truncated chunk");
                        if(kind==0x20746d66 && size>=16){format=reader.ReadUInt16();ch=reader.ReadUInt16();rate=reader.ReadInt32();reader.ReadUInt32();reader.ReadUInt16();bits=reader.ReadUInt16();}
                        if(kind==0x61746164) pcm=reader.ReadBytes(checked((int)size));
                        stream.Position=end+(size&1);
                    }
                    if(format!=1 || ch!=2 || bits!=16 || rate!=48000 || pcm==null || pcm.Length==0 || pcm.Length%(2*ch)!=0) throw new InvalidDataException("invalid stereo PCM");
                    var samples=new float[pcm.Length/2]; for(int i=0;i<samples.Length;i++) samples[i]=(short)(pcm[2*i]|pcm[2*i+1]<<8)/32768f;
                    clip=AudioClip.Create("NewSpirit/"+key,samples.Length/ch,ch,rate,false);
                    if(clip==null || SetSamples==null || !(bool)SetSamples.Invoke(clip,new object[]{samples,0})) throw new InvalidOperationException("PCM upload failed");
                    clips.Add(cacheKey,clip);return clip;
                }
            }catch(Exception e){if(clip!=null) Destroy(clip); Warn(key,file+": "+e.GetBaseException().Message); return null;}
        }
        void Update()
        {
            var gm=GameManager.UnsafeInstance; bool pause=Time.timeScale<=0f||(gm!=null && gm.isPaused);
            if(pause==gamePaused) return;
            gamePaused=pause;
            foreach(var s in voices){if(pause)s.Pause();else s.UnPause();}
        }
        internal static void StopPlayback(){if(current!=null)foreach(var voice in current.voices)voice.Stop();}
        void OnDestroy(){foreach(var c in clips.Values) if(c!=null) Destroy(c); if(current==this) current=null;}
    }
}
