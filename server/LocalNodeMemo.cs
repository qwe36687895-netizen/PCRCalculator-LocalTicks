// LocalTicks contributions by Codex, 2026-12-15/21. See LICENSE and NOTICE.md.
// LocalTicks. Codex, 2026-12-15. Only immutable node expansion is memoized.
using System;
using System.Collections.Generic;

namespace Elements
{
    // The node catalog is immutable for a server run. Each worker has four slots.
    // Match the catalog instance and every (id,level), including zeros. Neither the
    // original dictionaries nor the working copy returned to the caller are shared.
    internal sealed class LocalNodeMemo<T>
    {
        [ThreadStatic] private static LocalNodeMemo<T>[] ring;
        [ThreadStatic] private static int cursor;
        private Dictionary<int,T> catalog;
        private Dictionary<int,int> input;
        private Dictionary<int,int> output;

        internal static Dictionary<int,int> Expand(
            Dictionary<int,int> levels, Dictionary<int,T> nodes,
            Func<Dictionary<int,int>,Dictionary<int,T>,Dictionary<int,int>> original)
        {
            if (levels == null || levels.Count == 0 || nodes == null || levels.Count>4096)
                return original(levels,nodes);
            ring ??= new LocalNodeMemo<T>[4];
            for(int i=0; i<ring.Length; i++)
            {
                var e=ring[i];
                if(e==null || !ReferenceEquals(nodes,e.catalog) || levels.Count!=e.input.Count) continue;
                bool same=true;
                foreach(var pair in levels)
                {
                    if(!e.input.TryGetValue(pair.Key,out int v) || v!=pair.Value)
                    {
                        same=false;
                        break;
                    }
                }
                if(same) return new Dictionary<int,int>(e.output);
            }
            var result=original(levels,nodes);
            ring[cursor]=new LocalNodeMemo<T>{catalog=nodes,input=new(levels),output=new(result)};
            cursor=(cursor+1)%ring.Length;
            return result;
        }
    }
}
