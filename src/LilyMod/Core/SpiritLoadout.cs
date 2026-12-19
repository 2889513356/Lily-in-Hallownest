// 不依赖Unity的技能域模型；界面、存档和输入只通过此接口改变装备。
using System;
using System.Collections.Generic;

namespace LilyMod
{
    public enum SpiritCastKind { Exclusive, Insertable }

    public static class SpiritCastPolicy
    {
        // Existing Knight chains are checked separately by their animation windows.
        public static bool Allows(SpiritCastKind kind,bool otherBusy)
            => kind==SpiritCastKind.Insertable || !otherBusy;

        // Off-hand (Insertable) spirits are detached summons: their animation,
        // cooldown and actor lifetime never own Lily's melee admission or an
        // Exclusive spirit's execution slot. Only a running Exclusive
        // presentation (Eleine), an in-progress Knight combo, and another
        // skill's attack window count as busy. `offHandBusy` is an explicit
        // parameter so callers cannot silently fold it back into the gate.
        public static bool OtherBusy(bool exclusiveBusy,bool offHandBusy,
            bool comboLocked,bool attackWindowActive,bool isKnight)
        {
            return exclusiveBusy || comboLocked || (!isKnight && attackWindowActive);
        }
    }

    // An off-hand (Insertable) spirit cast is completely detached from Lily's
    // melee recovery: it consumes the melee input for exactly ONE frame so the
    // native Attack() is swallowed without ever writing attack_time /
    // attackDuration / attack_cooldown. SpiritMenu restores RequestedSlot in a
    // finally block, so slot identity alone cannot carry this across to the
    // later HeroController.Update of the same frame. Frame-scoped marking keeps
    // a held attack key from suppressing subsequent Knight swings.
    public static class IndependentAttackGate
    {
        static int markedFrame=int.MinValue;
        public static void Mark(int currentFrame) { markedFrame=currentFrame; }
        public static bool Consumed(int currentFrame) { return markedFrame==currentFrame; }
        // Slot 0 shares the physical attack key; slots 1/2 are independent keys
        // and never reach HeroController.Attack. Downward pogo is never eaten.
        public static bool ShouldMark(bool insertable,bool pressed,int slot,bool downward)
        {
            if(!insertable || !pressed || slot!=0 || downward) return false;
            return true;
        }
        public static bool ShouldConsume(bool downward,int currentFrame)
            => !downward && Consumed(currentFrame);
    }

    public sealed class SpiritDefinition
    {
        public readonly string Id, Name;
        public readonly bool Main;
        public readonly int MaxUses;
        public readonly float Cooldown;
        public readonly SpiritCastKind CastKind;
        public SpiritDefinition(string id, string name, bool main, int maxUses, float cooldown, SpiritCastKind castKind=SpiritCastKind.Exclusive)
        {
            if (string.IsNullOrEmpty(id) || maxUses < -1 || cooldown < 0 || float.IsNaN(cooldown) || float.IsInfinity(cooldown))
                throw new ArgumentException("Invalid spirit definition");
            Id=id; Name=name; Main=main; MaxUses=maxUses; Cooldown=cooldown; CastKind=castKind;
        }
    }

    public sealed class SpiritLoadout
    {
        public const int SetCount=2, SlotCount=3;
        public static int NavigateIndex(int index,int delta,int count)
        {
            if(count<=0) return 0;
            return Math.Max(0,Math.Min(count-1,index+delta));
        }
        readonly Dictionary<string,SpiritDefinition> definitions=new Dictionary<string,SpiritDefinition>();
        readonly Dictionary<string,int> uses=new Dictionary<string,int>();
        readonly Dictionary<string,float> readyAt=new Dictionary<string,float>();
        readonly Dictionary<string,float> castAt=new Dictionary<string,float>();
        // Read-only HUD timestamps share the same scaled clock as CanCast.
        public float LastCastAt(string id) { float t; return id!=null && castAt.TryGetValue(id,out t)?t:float.NegativeInfinity; }
        public float CooldownReadyAt(string id) { float t; return id!=null && readyAt.TryGetValue(id,out t)?t:0f; }
        readonly string[,] slots=new string[SetCount,SlotCount];
        public int ActiveSet { get; private set; }
        // EL表确认的s5000等级攻击倍率；尚不应用到现有HK伤害，以免重复加成。
        public static readonly float[] KnightAttackFactors={1f,1.2f,1.4f,1.6f,1.8f,2f};

        public void Register(SpiritDefinition definition)
        {
            if(definition==null || definitions.ContainsKey(definition.Id)) throw new ArgumentException("Duplicate spirit");
            definitions.Add(definition.Id,definition); uses.Add(definition.Id,definition.MaxUses); readyAt.Add(definition.Id,0f);
        }
        static void Validate(int set,int slot)
        { if(set<0 || set>=SetCount || slot<0 || slot>=SlotCount) throw new ArgumentOutOfRangeException(); }
        public string Get(int set,int slot) { Validate(set,slot); return slots[set,slot]; }
        public SpiritDefinition Find(string id)
        { SpiritDefinition definition; return id!=null && definitions.TryGetValue(id,out definition)?definition:null; }
        // 所有装备修改都要求调用方确认休息点状态；空ID为卸下。
        public bool Equip(int set,int slot,string id,bool atRest)
        {
            Validate(set,slot);
            if(!atRest) return false;
            if(string.IsNullOrEmpty(id)) { slots[set,slot]=null; return true; }
            if(!definitions.ContainsKey(id)) return false;
            // 同组同技能移动而非复制；跨组资源始终按技能ID共享，不能切组刷次数。
            for(int i=0;i<SlotCount;i++) if(slots[set,i]==id) slots[set,i]=null;
            slots[set,slot]=id; return true;
        }
        public bool SwitchSet(bool busy)
        { if(busy) return false; ActiveSet=1-ActiveSet; return true; }
        public int Remaining(string id) { return uses.ContainsKey(id)?uses[id]:0; }
        public bool RestoreUses(string id,int value)
        {
            var d=Find(id); if(d==null || d.MaxUses<0 || value<0 || value>d.MaxUses) return false;
            uses[id]=value; return true;
        }
        public float CooldownLeft(string id,float now)
        { return readyAt.ContainsKey(id)?Math.Max(0,readyAt[id]-now):0; }
        public bool CanCast(int slot,float now)
        {
            Validate(ActiveSet,slot);
            string id=slots[ActiveSet,slot];
            return id!=null && definitions.ContainsKey(id) && uses[id]!=0 && now>=readyAt[id];
        }
        // EL checks inventory before the summon action, including manual
        // recall. The last token triggers automatic soft disappearance; it
        // does not grant a zero-inventory bypass of the recast/input gates.
        public bool CanToggleSummon(int slot,float now,bool summoned)
        {
            Validate(ActiveSet,slot);
            string id=slots[ActiveSet,slot];
            return id!=null && definitions.ContainsKey(id) && uses[id]!=0 && now>=readyAt[id];
        }
        public bool CommitSummonToggle(int slot,float now,bool summoned)
        {
            if(!CanToggleSummon(slot,now,summoned)) return false;
            string id=slots[ActiveSet,slot];
            castAt[id]=now;
            readyAt[id]=now+definitions[id].Cooldown;
            return true;
        }
        // Key by spirit rather than equipped slot: an already summoned spirit
        // can finish its command after Lily switches to the other skill set.
        public bool ConsumeUse(string id)
        {
            if(id==null || !uses.ContainsKey(id) || uses[id]==0) return false;
            if(uses[id]>0) uses[id]--;
            return true;
        }
        // 仅在执行器接受施放之后调用；检查和资源扣除集中于一处。
        public bool CommitCast(int slot,float now)
        {
            if(!CanCast(slot,now)) return false;
            string id=slots[ActiveSet,slot];
            if(uses[id]>0) uses[id]--;
            castAt[id]=now;
            readyAt[id]=now+definitions[id].Cooldown;
            return true;
        }
        public void RefillAtRest()
        { foreach(var d in definitions.Values) { uses[d.Id]=d.MaxUses; readyAt[d.Id]=0f; } castAt.Clear(); }
        // 快照只包含装备；技能定义和运行状态不允许由存档任意注入。
        public string[] ExportSlots()
        {
            var result=new string[SetCount*SlotCount];
            for(int s=0;s<SetCount;s++) for(int i=0;i<SlotCount;i++) result[s*SlotCount+i]=slots[s,i]??"";
            return result;
        }
        public bool RestoreSlots(string[] values,int activeSet)
        {
            if(values==null || values.Length!=SetCount*SlotCount || activeSet<0 || activeSet>=SetCount) return false;
            var restored=new string[SetCount,SlotCount];
            for(int s=0;s<SetCount;s++)
            {
                var seen=new HashSet<string>();
                for(int i=0;i<SlotCount;i++)
                {
                    string id=values[s*SlotCount+i];
                    if(string.IsNullOrEmpty(id)) continue;
                    if(!definitions.ContainsKey(id) || !seen.Add(id)) return false;
                    restored[s,i]=id;
                }
            }
            Array.Copy(restored,slots,slots.Length); ActiveSet=activeSet; return true;
        }
    }
}
