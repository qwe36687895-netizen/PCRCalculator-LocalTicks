// LocalTicks contributions by Codex, 2026-12-15/21. See LICENSE and NOTICE.md.
// LocalTicks, Codex, 2026-12-15.
using System;
using System.Collections;
using System.Collections.Generic;
using Elements.Battle;

namespace Elements
{
    // A fixed ExecTime is reached by adding the same float as in the game. The
    // dispatch stream counts actual visits, including per-unit blackout visits.
    // Movement, continuous effects, projectile travel, and triggers are untouched.
    internal sealed class ActionDelay
    {
        [ThreadStatic] static Dictionary<(float,float),(int,float)> lengths;
        readonly Skill skill;
        readonly ActionParameter action;
        readonly float beforeDue;
        readonly int steps;
        internal float Time;
        internal int Start, Ticket;
        internal IEnumerator Work;
        internal TickStream Owner;

        private ActionDelay(Skill skill, ActionParameter action, float time, int steps, float beforeDue)
        {
            this.skill=skill;
            this.action=action;
            Time=time;
            this.steps=steps;
            this.beforeDue=beforeDue;
        }

        internal static ActionDelay Request(TickStream root, Skill skill, ActionParameter action,
                                            bool ignoreCancel, float time, float target)
        {
            if (root == null || !(target-time >= 0.25f && time>=0f && target<=120f)
                || action.ActionType == eActionType.TRIGER) return null;
            lengths ??= new();
            if (!lengths.TryGetValue((time,target),out var length))
            {
                float t=time;
                do
                {
                    length.Item2=t;
                    t+=BattleManager.DeltaTime_60fps;
                    length.Item1++;
                } while (t<target);
                if (lengths.Count>=4096) lengths.Clear();
                lengths.Add((time,target),length);
            }
            var d=new ActionDelay(ignoreCancel ? null : skill, ignoreCancel ? null : action,
                                    time,length.Item1,length.Item2);
            root.Awaiting=d;
            return d;
        }

        internal int Register(TickStream stream, IEnumerator work, int ticket)
        {
            Owner=stream;
            Start=stream.Pass;
            Work=work;
            Ticket=ticket;
            if (skill!=null) (skill.TickWaits ??= new()).Add(this);
            if (action!=null) (action.TickWaits ??= new()).Add(this);
            return Start + steps;
        }

        internal static void WakeAll(List<ActionDelay> group)
        {
            if (group==null) return;
            while (group.Count>0) group[group.Count-1].Wake();
        }

        internal void Wake()
        {
            if (Owner==null) return;
            int elapsed = Owner.Pass - Start;
            if (Owner.Visiting && Ticket<Owner.Cursor) elapsed--;
            // Only re-run the partial span if interrupted. The caller still
            // performs the last addition, cancel test, callback, and hit.
            if (elapsed==steps-1) Time=beforeDue;
            else for(int n=0; n<elapsed; n++) Time+=BattleManager.DeltaTime_60fps;
            Owner.Restore(Work,Ticket);
            Detach();
        }

        internal void Detach()
        {
            skill?.TickWaits?.Remove(this);
            action?.TickWaits?.Remove(this);
            Work=null;
            Owner=null;
        }
    }
}
