using System;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed class DeadSunCondition : GameCondition_NoSunlight
    {
        public override float TemperatureOffset() => -Math.Min(60f,2f*TicksPassed/GenDate.TicksPerDay);
        public override float SkyTargetLerpFactor(Map map) => 1f;
    }

    [DefOf]
    internal static class DisasterDefs
    {
        public static GameConditionDef RimRogue_EyeStorm;
        public static GameConditionDef RimRogue_DeadSun;
        public static GameConditionDef RimRogue_MachineSilence;
        static DisasterDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(DisasterDefs));
    }

    internal sealed partial class TrialState
    {
        internal IntVec3 stormEye=IntVec3.Invalid;
        internal int stormPhase,stormWarning,stormPulse,deserted=-1;

        internal void ExposeDisasters()
        {
            Scribe_Values.Look(ref deserted,"desertedSince",-1);
            if(id!="eye") return;
            Scribe_Values.Look(ref stormEye,"stormEye",IntVec3.Invalid);
            Scribe_Values.Look(ref stormPhase,"stormPhase");
            Scribe_Values.Look(ref stormWarning,"stormWarning");
            Scribe_Values.Look(ref stormPulse,"stormPulse");
        }
    }

    public sealed partial class RogueRun
    {
        private static GameConditionDef DisasterDef(string id) => id switch {
            "sun" => DisasterDefs.RimRogue_DeadSun,
            "eye" => DisasterDefs.RimRogue_EyeStorm,
            "silence" => DisasterDefs.RimRogue_MachineSilence,
            _ => null
        };

        private string DisasterRequirement(Trial t,Map map)
        {
            if(map==null || !map.IsPlayerHome || map.Tile.Layer!=Find.WorldGrid.Surface)
                return "Requires a surface settlement";
            if(map.mapPawns.FreeColonistsSpawnedCount==0)return "Needs a colonist here";
            var def=DisasterDef(t.id);
            if(def==null)return "Missing trial condition";
            if(map.gameConditionManager.ConditionIsActive(def))return "Condition already active";
            if(t.id=="sun" && map.gameConditionManager.ConditionIsActive(MiracleDefs.RimRogue_Paradise))
                return "Wait for Paradise to end";
            if(t.id=="silence")
            {
                if(!CanRaid(map)) return "Raids unavailable here";
                if(!PoweredHome(map))return "Requires a powered settlement";
            }
            return null;
        }

        private bool StartDisaster(TrialState s,Map map)
        {
            if(DisasterRequirement(Trial.Get(s.id),map)!=null)return false;
            if(s.id=="eye")
            {
                // Keep the final refuge reachable even on a mountain map.
                s.stormEye=GenRadial.RadialCellsAround(map.Center,Math.Min(60f,map.Size.x*.2f),true)
                    .FirstOrDefault(c=>c.InBounds(map) && c.Standable(map) && !c.Fogged(map) &&
                        map.reachability.CanReachColony(c));
                if(s.stormEye==default)s.stormEye=hero.Position;
                s.stormPulse=Now+GenDate.TicksPerHour;
            }
            if(s.id=="silence") s.nextWave=Now+5*Day;
            var def=DisasterDef(s.id);
            var effect=GameConditionMaker.MakeCondition(def,TrialTime(s)+251);
            s.conditions.Add(effect.uniqueID);
            map.gameConditionManager.RegisterCondition(effect);
            if(!EffectsActive(map,s))return false;
            if(s.id=="silence")UpdateSilentPawns(map,true);
            var target=s.id=="eye" ? s.stormEye : map.Center;
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,def.description+
                "\n\nKeep at least one colonist at this settlement. Leaving it empty for a day forfeits the trial.",
                LetterDefOf.ThreatSmall,new TargetInfo(target,map));
            return true;
        }

        private void TickDisaster(TrialState s,Map map)
        {
            if(map==null || !map.IsPlayerHome || !EffectsActive(map,s))
            {
                FinishTrial(s,false,"the required condition or settlement was lost");
                return;
            }
            if(map.mapPawns.FreeColonistsSpawnedCount>0)s.deserted=-1;
            else if(s.deserted<0)
            {
                s.deserted=Now;
                Messages.Message(Trial.Get(s.id).title+" · Return a colonist within one day to keep the trial active.",
                    new TargetInfo(map.Center,map),MessageTypeDefOf.CautionInput);
            }
            else if(Now-s.deserted>=Day || TrialTime(s)==0)
            {
                FinishTrial(s,false,"settlement left empty");
                return;
            }
            if(s.id=="eye" && TrialTime(s)>0)TickEye(s,map);
            if(s.id=="silence")
            {
                if(!RaidsEnabled){FinishTrial(s,false,"raids disabled");return;}
                UpdateSilentPawns(map);
                RecordClearedWave(map,s);
                if(s.wave<4 && TrialTime(s)>0 && Now>=s.nextWave)
                {
                    if(LaunchTrialRaid(map,s)) s.nextWave=s.start+(5+10*s.wave)*Day;
                    else s.nextWave=Now+GenDate.TicksPerHour;
                }
            }
        }

        private void EndDisaster(TrialState s)
        {
            EndConditions(s);
            if(s.id=="silence")RestoreSilentPawns(TrialMap(s));
        }

        private string DisasterDetail(TrialState s)
        {
            var map=TrialMap(s);
            if(map==null)return "Settlement missing";
            if(s.deserted>=0)return "Return a colonist within "+TrialClock(s.deserted+Day-Now);
            if(s.id=="eye")
            {
                int width=2*EyeRadius(s,map,s.stormPhase)+1;
                return "Safe zone "+width+" × "+width+" · "+(s.stormPhase<5 ?
                    "Shrinks in "+TrialClock(s.start+(s.stormPhase+1)*5*Day-Now) : "Final refuge");
            }
            if(s.id=="sun")return "Sunless · "+(-Math.Min(60f,2f*(Now-s.start)/Day)).ToString("0.#")+"°C below normal";
            return s.wave<4 ? "Attack "+(s.wave+1)+"/4 in "+TrialClock(s.nextWave-Now) :
                s.raiders.Count!=0 ? "Repel the final attack" : "All four attacks repelled · Hold the settlement";
        }

        private static int EyeRadius(TrialState s,Map map,int phase)
        {
            int start=(int)(Math.Min(map.Size.x,map.Size.z)*.46f);
            int end=Math.Min(start,24-TrialWealth.Round(10*s.scale));
            return start-(start-end)*phase/5;
        }

        private void TickEye(TrialState s,Map map)
        {
            int elapsed=Now-s.start;
            int phase=Math.Min(5,elapsed/(5*Day));
            if(phase>s.stormPhase)
            {
                s.stormPhase=phase;
                Messages.Message("The storm has closed in. Stay within the red border, even indoors.",
                    new TargetInfo(s.stormEye,map),MessageTypeDefOf.ThreatBig);
            }
            if(phase<5 && elapsed>=(phase*5+4)*Day && s.stormWarning<=phase)
            {
                s.stormWarning=phase+1;
                Messages.Message("The storm closes in one day. Move inside the cyan border.",
                    new TargetInfo(s.stormEye,map),MessageTypeDefOf.CautionInput);
            }
            if(Now<s.stormPulse)return;
            s.stormPulse=Now+GenDate.TicksPerHour;
            int radius=EyeRadius(s,map,phase);
            // Do not damage terrain, buildings or the entire map's wildlife.
            foreach(var pawn in map.mapPawns.AllPawnsSpawned.ToArray())
            {
                if(!pawn.Spawned || pawn.Dead || (pawn.Faction==null && !pawn.RaceProps.Humanlike))continue;
                var delta=pawn.Position-s.stormEye;
                if(Math.Max(Math.Abs(delta.x),Math.Abs(delta.z))<=radius)continue;
                pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn,4f,999f));
                if(Running("eye")!=s)break;
            }
        }

        internal void DrawDisaster()
        {
            if(Event.current?.type!=EventType.Repaint || Running("eye") is not TrialState s ||
                Find.CurrentMap is not Map map || map.uniqueID!=s.mapId || WorldRendererUtility.WorldRendered ||
                Find.ScreenshotModeHandler.Active || Find.WindowStack.NonImmediateDialogWindowOpen)return;
            void Border(int step,Color color)
            {
                int r=EyeRadius(s,map,step);
                var a=GenMapUI.LabelDrawPosFor(s.stormEye+new IntVec3(-r,0,-r));
                var b=GenMapUI.LabelDrawPosFor(s.stormEye+new IntVec3(r,0,r));
                var c=new Vector2(a.x,b.y);
                var d=new Vector2(b.x,a.y);
                Widgets.DrawLine(a,c,color,2f);
                Widgets.DrawLine(c,b,color,2f);
                Widgets.DrawLine(b,d,color,2f);
                Widgets.DrawLine(d,a,color,2f);
            }
            Border(s.stormPhase,new Color(1f,.25f,.16f,.9f));
            if(s.stormPhase<5)Border(s.stormPhase+1,new Color(.3f,.94f,1f,.7f));
            GenMapUI.DrawThingLabel(GenMapUI.LabelDrawPosFor(s.stormEye),"Eye of the Storm",Color.white);
        }
    }
}
