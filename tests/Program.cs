// LocalTicks contributions by Codex, 2026-12-15/21. See LICENSE and NOTICE.md.
// Exercise the actual server scheduler against an independent reverse iterator loop.
using System.Collections;
using Elements;
using Elements.Battle;
namespace Elements.Battle
{
    static class BattleManager { internal const float DeltaTime_60fps=1/60f; }
}
namespace Elements
{
    enum eActionType { TRIGER, OTHER }
    class UnitCtrl
    {
        internal UnitClock LocalBuffClock;
        internal bool FlagDeltaTimeForPause=true;
        internal void Flip()
        {
            LocalBuffClock?.OnPauseChange();
            FlagDeltaTimeForPause=!FlagDeltaTimeForPause;
        }
    }
    class Skill { internal List<ActionDelay> TickWaits; internal bool Cancel; }
    class ActionParameter
    {
        internal eActionType ActionType = eActionType.OTHER;
        internal List<ActionDelay> TickWaits;
        internal bool Canceled;
    }
}
class Program
{
    const float dt=BattleManager.DeltaTime_60fps;
    static int drift;
    static void CheckTimes()
    {
        int n=0;
        foreach (var limit in Enumerable.Range(1,7200).SelectMany(i=>new[]{i/60f,MathF.BitIncrement(i/60f),MathF.BitDecrement(i/60f)}))
        {
            int adds=0,subs=0;float x=0,y=limit;
            do { x+=dt; adds++; } while (!(x>limit));
            do { y-=dt; subs++; } while (y>0);
            if (TickMath.Count(limit,false)!=adds || TickMath.Count(limit,true)!=subs) throw new Exception($"bad {limit:R}");
            if (adds != (int)(limit*60)+1) drift++;
            n++;
        }
        foreach(var v in new float[]{0,-1,float.NaN,float.PositiveInfinity,10001f})
            if(TickMath.Count(v,false)!=0||TickMath.Count(v,true)!=0) throw new Exception("out of range");
        Console.WriteLine($"Exact duration tests {n}, formula would differ {drift}; one second takes {TickMath.Count(1,false)} additions.");
    }
    sealed class Scenario
    {
        readonly UnitCtrl[] units=Enumerable.Range(0,4).Select(i=>new UnitCtrl()).ToArray();
        readonly Skill[] skills=Enumerable.Range(0,5).Select(i=>new Skill()).ToArray();
        readonly ActionParameter[] acts=Enumerable.Range(0,5).Select(i=>new ActionParameter()).ToArray();
        readonly List<IEnumerator> slow=new();
        readonly List<(int u,int id,TickAlarm a)> byId=new();
        readonly HashSet<int> canceled=new();
        readonly TickStream fast;
        readonly Random rng;
        readonly List<(int frame,int id,int kind,int value)> events=new();
        int frame,serial;
        internal Scenario(int seed,bool use) { if(use)fast=new TickStream();rng=new Random(seed); }
        void Add(IEnumerator e) { if(fast!=null)fast.Add(e);else slow.Add(e); }
        void Arm(int u,IEnumerator e,TickAlarm a)
        {
            if (fast==null) slow.Add(e);
            else fast.Arm(units[u],e,a);
        }
        IEnumerator Buff(int id,int u,float duration,TickAlarm a)
        {
            float t=0;
            while (!canceled.Contains(id))
            {
                if(units[u].FlagDeltaTimeForPause && (fast==null?(t+=dt)>duration:--a.Left==0))break;
                yield return null;
            }
            events.Add((frame,id,0,canceled.Contains(id)?0:1));
        }
        IEnumerator Seal(int id,int u,float duration,TickAlarm a)
        {
            while((fast==null?duration>0:a.Left>0) && !canceled.Contains(id))
            {
                if(units[u].FlagDeltaTimeForPause){ if(fast==null)duration-=dt;else a.Left--; }
                yield return null;
            }
            events.Add((frame,id,1,canceled.Contains(id)?0:1));
        }
        IEnumerator Delay(int id,Skill s,ActionParameter ac,float t,float bound,bool ignore)
        {
            for(int hit=0;hit<3;hit++)
            {
                while(true)
                {
                    t+=dt;
                    if(!ignore && (s.Cancel||ac.Canceled))
                    {
                        events.Add((frame,id,2,BitConverter.SingleToInt32Bits(t)));
                        yield break;
                    }
                    if(t>=bound)break;
                    var d=ActionDelay.Request(fast,s,ac,ignore,t,bound);
                    yield return null;
                    if(d!=null)t=d.Time;
                }
                events.Add((frame,id,3+hit,BitConverter.SingleToInt32Bits(t)));
                bound+=0.6223f;
            }
        }
        void NewTimer(int kind,int u,float t)
        {
            int id=++serial;
            var a=new TickAlarm(TickMath.Count(t,kind==1));
            var e=kind==0?Buff(id,u,t,a):Seal(id,u,t,a);
            byId.Add((u,id,a));
            if(kind==1 || e.MoveNext()) Arm(u,e,a);
        }
        IEnumerator Cause(int kind,int u,int k,int when)
        {
            while(frame<when)yield return null;
            Signal(kind,u,k);
        }
        void Signal(int kind,int u,int k)
        {
            var unit=units[u];int team=k%skills.Length;
            switch(kind)
            {
                case 0:unit.Flip();break;
                case 1:
                    if(byId.Count>0)
                    {
                        var v=byId[k%byId.Count];
                        v.a.Wake();
                        canceled.Add(v.id);
                    }
                    break;
                case 2:
                    unit.LocalBuffClock?.Invalidate();
                    foreach(var x in byId) if(x.u==u && (x.id+k)%4!=0)canceled.Add(x.id);
                    break;
                case 3:
                    skills[team].Cancel=true;
                    ActionDelay.WakeAll(skills[team].TickWaits);
                    break;
                case 4:
                    acts[team].Canceled=true;
                    ActionDelay.WakeAll(acts[team].TickWaits);
                    break;
                case 5:skills[team].Cancel=acts[team].Canceled=false;break;
                case 6:case 7:NewTimer(k%2,u,0.1f+(k%45)*dt);break;
                case 8:case 9:Add(Delay(++serial,skills[team],acts[(team+1)%5],dt*(k%20),0.7f+(k%81)*dt,kind==9));break;
                case 10:
                    fast?.PauseChanged();
                    foreach(var x in units)x.FlagDeltaTimeForPause=!x.FlagDeltaTimeForPause;
                    break;
            }
        }
        internal List<(int,int,int,int)> Run()
        {
            for(int q=0;q<28;q++) NewTimer(q%2,q%4,1f);
            for(frame=1;frame<=420;frame++)
            {
                if(frame<220)
                {
                    if(rng.Next(3)==0)Add(Cause(rng.Next(11),rng.Next(4),rng.Next(1000),frame+rng.Next(16)));
                    if(rng.Next(3)==0)Signal(rng.Next(11),rng.Next(4),rng.Next(1000));
                }
                if(frame==240)foreach(var u in units)u.FlagDeltaTimeForPause=true;
                if(frame<240 && rng.Next(8)==0)continue;
                if(fast!=null)fast.Run();
                else for(int j=slow.Count-1;j>=0;j--)if(!slow[j].MoveNext())slow.RemoveAt(j);
            }
            fast?.Clear();
            if(units.Any(x=>x.LocalBuffClock!=null))throw new Exception("clock retained");
            return events;
        }
    }
    static void Memo()
    {
        var d=new Dictionary<int,int>{{1,5},{12,3}};
        var table=new Dictionary<int,string>{{1,"a"}};
        int calls=0;
        Dictionary<int,int> Expand(Dictionary<int,int> a, Dictionary<int,string> b) { calls++;return new(a); }
        var values=LocalNodeMemo<string>.Expand(d,table,Expand);
        values[1]=99;
        if(LocalNodeMemo<string>.Expand(d,table,Expand)[1]!=5 || calls!=1)throw new Exception("aliased result");
        d[1]=3;
        if(LocalNodeMemo<string>.Expand(d,table,Expand)[1]!=3 || calls!=2)throw new Exception("aliased input");
        LocalNodeMemo<string>.Expand(d,new(table),Expand);
        if(calls!=3)throw new Exception("catalog not checked");
        Console.WriteLine("Node memo input, output and catalog isolation passed.");
    }
    static void Main()
    {
        CheckTimes();Memo();
        int emitted=0;
        for(int i=0;i<3000;i++)
        {
            var a=new Scenario(i,false).Run();var b=new Scenario(i,true).Run();
            if(!a.SequenceEqual(b))
            {
                int k=0;
                while(k<a.Count&&k<b.Count&&a[k]==b[k])k++;
                throw new Exception($"first difference {i} {k}: {a.ElementAtOrDefault(k)} vs {b.ElementAtOrDefault(k)}");
            }
            emitted+=a.Count;
        }
        Console.WriteLine($"PASS 3000 differential schedules, {emitted} ordered events.");
    }
}
