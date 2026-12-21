using System.Collections;
using Elements;
using Elements.Battle;
namespace UnityEngine {
    public class Object { }
    public static class Debug { public static void LogError(string message) => throw new Exception(message); }
}
namespace Elements.Battle {
    public class BattleManager {
        public static BattleManager Instance = new();
        public List<UnitCtrl> EnemyList = new(), UnitList = new();
    }
}
namespace Elements {
    public class Skill { }
    public class SkillEffectCtrl { }
    public class NormalSkillEffect { }
    public enum eStateIconType { NONE }
    public enum ePauseType { SYSTEM }
    public enum eMissLogType { MISS_DAMAGE_CUT_NO_FRONT }
    public class DamageData { public enum eDamageType { ATK, MGC } }
    public class UnitCtrl {
        public bool IsLeftDir,IsOther,IsStealth,IdleOnly,IsDead;
        public long Hp=100;
        public float DeltaTimeForPause=1/60f;
        public UnitCtrl transform => this;
        public UnitCtrl position => this;
        public float x;
        public Action<UnitCtrl,eStateIconType,bool> OnChangeState;
        public IEnumerator Routine;
        public void AppendCoroutine(IEnumerator r,ePauseType p,object other) => Routine=r;
        public void SetMissAtk(UnitCtrl owner,eMissLogType log) {}
    }
}
public static class CheckDirection {
    public static void Main() {
        int count=0;
        foreach(bool other in new[]{false,true})
        foreach(bool left in new[]{false,true})
        foreach(int x in new[]{-1,0,1})
        foreach(bool alive in new[]{false,true})
        foreach(bool hidden in new[]{false,true}) {
            var mgr=BattleManager.Instance=new();
            var owner=new UnitCtrl{IsLeftDir=left,IsOther=other};
            var friend=new UnitCtrl{x=x,Hp=alive?20:0,IsStealth=hidden,IsOther=other};
            var group=other?mgr.EnemyList:mgr.UnitList;
            group.Add(owner);group.Add(friend);
            (other?mgr.UnitList:mgr.EnemyList).Add(new UnitCtrl{x=left?-1:1,IsOther=!other});
            var data=new DamageCutForSpecialNullificationData(DamageCutForSpecialNullificationData.eDamageCutType.ALL,
                42,30,owner,eStateIconType.NONE,DamageCutForSpecialNullificationData.eReleaseType.NO_FRONT,new(),new());
            bool active=alive&&!hidden&&(left?x<0:x>0);
            if(data.GetDamageCutValue(DamageData.eDamageType.ATK)!=(active?42:0))throw new Exception("initial check");
            if(active){
                if(!owner.Routine.MoveNext())throw new Exception("prematurely released");
                owner.IsLeftDir=!left;
                if(owner.Routine.MoveNext()||data.GetDamageCutValue(DamageData.eDamageType.MGC)!=0)
                    throw new Exception("failed to release after turning");
            }
            count++;
        }
        Console.WriteLine("NO_FRONT initialization and facing tests passed: "+count);
    }
}
