// LocalTicks 2, for cc004/PCRCalculator @ a626800d.
// LocalTicks contributions by Codex, 2026-12-15/21. See LICENSE and NOTICE.md.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Elements.Battle;

namespace Elements
{
    // An alarm advances only when the top-level SYSTEM group actually advances.
    // A UB can run many internal updates without advancing this group.
    internal static class TickMath
    {
        // The single precision += and -= loops in the original game are distinct.
        // Compute exactly those operations once per distinct duration per worker.
        // Refuse arbitrary huge inputs instead of spending unbounded time on setup.
        [ThreadStatic] private static Dictionary<float,int> up;
        [ThreadStatic] private static Dictionary<float,int> down;

        internal static int Count(float limit, bool subtract)
        {
            if (!(limit > 0f && limit <= 10000f)) return 0;
            var cache = subtract ? down ??= new() : up ??= new();
            if (cache.TryGetValue(limit, out int n)) return n;
            float dt = BattleManager.DeltaTime_60fps;
            if (subtract)
            {
                for (float t=limit; t>0; t-=dt) n++;
            }
            else
            {
                for (float t=0f; t<=limit; t+=dt) n++;
            }
            if (cache.Count >= 1024) cache.Clear();
            cache[limit] = n;
            return n;
        }
    }

    // Insertion tickets are immutable. An alarm is reinserted by its original
    // ticket, not by enqueue time at expiration or by the priority queue's tie order.
    internal sealed class TickAlarm
    {
        internal int Left;
        internal int Ticket, Started;
        internal IEnumerator Routine;
        internal UnitClock Clock;
        internal TickAlarm(int left) { Left = left; }
        internal void Wake()
        {
            if (Clock == null) return;
            var c = Clock;
            Clock = null;
            // If the reverse pass has visited the slot already, its current tick
            // belongs to the elapsed span. Otherwise MoveNext consumes it below.
            int end = c.Stream.Visiting && Ticket < c.Stream.Cursor ? c.Before : c.Now;
            Left -= Math.Max(0, end - Started);
            if (Left <= 0) throw new InvalidOperationException("Alarm advanced past its dispatch slot.");
            c.Stream.Restore(Routine, Ticket);
            Routine = null;
        }
    }

    internal sealed class UnitClock
    {
        internal readonly UnitCtrl Unit;
        internal readonly TickStream Stream;
        internal int Now, Before;
        private readonly PriorityQueue<TickAlarm,int> calendar = new();

        internal UnitClock(UnitCtrl unit, TickStream stream)
        {
            Unit = unit;
            Stream = stream;
        }
        internal void Arm(TickAlarm alarm)
        {
            alarm.Clock = this;
            alarm.Started = Now;
            calendar.Enqueue(alarm, checked(Now + alarm.Left));
        }
        internal void Advance()
        {
            Before = Now;
            if (calendar.Count == 0 || !Unit.FlagDeltaTimeForPause) return;
            Now++;
            while (calendar.TryPeek(out var alarm, out int end) && end <= Now)
            {
                calendar.Dequeue();
                alarm.Wake();
            }
        }
        // All invalidations return the affected iterators to the normal ordered
        // path. The iterator itself still decides whether to finish or continue.
        internal void Invalidate()
        {
            while (calendar.TryDequeue(out var alarm, out _)) alarm.Wake();
        }
        internal void OnPauseChange()
        {
            if (Stream.Visiting) Invalidate();
        }
        internal void Clear()
        {
            while (calendar.TryDequeue(out var alarm, out _))
            {
                alarm.Clock = null;
                alarm.Routine = null;
            }
            Unit.LocalBuffClock = null;
        }
    }

    internal sealed class TickStream
    {
        private readonly struct Slot
        {
            internal readonly IEnumerator Work;
            internal readonly int Ticket;
            internal Slot(IEnumerator work,int ticket) { Work=work; Ticket=ticket; }
        }
        private readonly List<Slot> active = new(96);
        private readonly List<UnitClock> clocks = new(8);
        private int serial, changed;
        private readonly TickStream root;
        private readonly PriorityQueue<ActionDelay,int> delays = new();
        internal int Pass;
        internal ActionDelay Awaiting;
        internal TickStream(TickStream group = null) { root = group ?? this; }
        internal bool Visiting;
        internal int Cursor;
        internal int Count => active.Count;

        internal void Add(IEnumerator work) => active.Add(new Slot(work,++serial));
        internal void Arm(UnitCtrl unit, IEnumerator work, TickAlarm alarm)
        {
            var clock = unit.LocalBuffClock;
            if (clock == null || clock.Stream != this)
            {
                clock = new UnitClock(unit,this);
                unit.LocalBuffClock = clock;
                clocks.Add(clock);
            }
            alarm.Routine = work;
            alarm.Ticket = ++serial;
            clock.Arm(alarm);
        }
        private int Find(int ticket)
        {
            int lo=0, hi=active.Count;
            while (lo<hi)
            {
                int mid=(lo+hi)>>1;
                if (active[mid].Ticket < ticket) lo=mid+1;
                else hi=mid;
            }
            return lo;
        }
        internal void Restore(IEnumerator work, int ticket)
        {
            active.Insert(Find(ticket),new Slot(work,ticket));
            changed++;
        }

        internal void PauseChanged()
        {
            if (!Visiting) return;
            for (int i=0; i<clocks.Count; i++) clocks[i].Invalidate();
        }

        internal void Clear()
        {
            for (int i=0; i<clocks.Count; i++) clocks[i].Clear();
            clocks.Clear();
            while (delays.TryDequeue(out var d,out _)) if (d.Owner!=null) d.Detach();
            Awaiting=null;
            Pass=0;
            active.Clear();
            changed = serial = Cursor = 0;
            Visiting = false;
        }
        internal void Run()
        {
            Visiting=true;
            Cursor=int.MaxValue;
            try
            {
                ++Pass;
                while (delays.TryPeek(out var d,out int due) && due<=Pass)
                {
                    delays.Dequeue();
                    d.Wake();
                }
                for (int i=0; i<clocks.Count; i++) clocks[i].Advance();
                // Work created inside MoveNext is strictly newer and first runs
                // next pass. A dispel can instead restore older slots immediately.
                for (int i=active.Count-1; i>=0; --i)
                {
                    var slot=active[i];
                    Cursor=slot.Ticket;
                    int epoch=changed;
                    bool keep=slot.Work.MoveNext();
                    if (epoch!=changed) i=Find(slot.Ticket);
                    if (root.Awaiting != null)
                    {
                        var d = root.Awaiting;
                        root.Awaiting=null;
                        delays.Enqueue(d,d.Register(this,slot.Work,slot.Ticket));
                        keep=false;
                    }
                    if (!keep) active.RemoveAt(i);
                }
            }
            finally
            {
                Visiting=false;
            }
        }
    }
}
