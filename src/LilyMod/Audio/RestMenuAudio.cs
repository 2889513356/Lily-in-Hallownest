using System;
using System.IO;
using UnityEngine;
namespace LilyMod
{
    internal sealed class RestMenuAudio : IDisposable
    {
        readonly AudioSource source;readonly AudioClip[] clips=new AudioClip[3];
        internal RestMenuAudio(GameObject owner)
        {
            source=owner.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=0;
            for(int i=0;i<3;i++)try
            {
                using(var reader=new BinaryReader(new MemoryStream(RestMenuArt.Resource("ui_"+i+".wav"))))
                {
                    if(new string(reader.ReadChars(4))!="RIFF")throw new InvalidDataException("WAV");reader.ReadInt32();reader.ReadChars(4);
                    int channels=0,rate=0,bits=0,format=0;byte[] data=null;
                    while(reader.BaseStream.Position+8<=reader.BaseStream.Length)
                    {string key=new string(reader.ReadChars(4));int length=reader.ReadInt32();long end=reader.BaseStream.Position+length;if(key=="fmt "){format=reader.ReadInt16();channels=reader.ReadInt16();rate=reader.ReadInt32();reader.ReadInt32();reader.ReadInt16();bits=reader.ReadInt16();}if(key=="data")data=reader.ReadBytes(length);reader.BaseStream.Position=end+length%2;}
                    if(format!=1||bits!=16||channels<1||data==null)throw new InvalidDataException("PCM");
                    var samples=new float[data.Length/2];for(int k=0;k<samples.Length;k++)samples[k]=(short)(data[k*2]|data[k*2+1]<<8)/32768f;
                    ImportedAudioMix.PrepareUi(samples);
                    clips[i]=AudioClip.Create("EL-Rest-UI-"+i,samples.Length/channels,channels,rate,false);typeof(AudioClip).GetMethod("SetData",new[]{typeof(float[]),typeof(int)}).Invoke(clips[i],new object[]{samples,0});
                }
            }catch(Exception e){ModLog.Warn("Rest menu audio: "+e.Message);}
        }
        internal void Play(int index){if(index>=0&&index<clips.Length)ImportedAudioMix.PlayUi(source,clips[index]);}
        public void Dispose(){if(source!=null)UnityEngine.Object.Destroy(source);foreach(var clip in clips)if(clip!=null)UnityEngine.Object.Destroy(clip);}
    }
}
