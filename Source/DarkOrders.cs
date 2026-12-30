using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static bool DarkOverlap(string a,string b)=>a switch {
            "an008" or "an012" or "an110"=>b is "breach" or "an110" or "an115",
            "an077" or "an080" or "an115"=>b is "nightterror" or "an077" or "an080" or "an115",
            "an083"=>b is "an076" or "an069",
            "an090" or "an096" or "an105"=>b is "an090" or "an096" or "an105",
            "an095" or "an101"=>b is "an095" or "an101",
            "an088" or "an092" or "an093" or "an097"=>b is "an088" or "an092" or "an093" or "an097",
            _=>Trial.Get(a)?.Dark==true && DarkVisit(Trial.Get(a).DarkNo) && b is "solo" or "last"
        };
        private static bool DarkVisit(int n)=>n is 14 or 33 or 34 or 36 or 43 or 44 or 45 or 49 or 51 or 53 or 56 or 67 or 92 or 93 or 95 or 101 or 105 or 112 or 113 or 115;
        private static bool DarkMode=>ModsConfig.AnomalyActive && Find.Anomaly!=null &&
            Find.Storyteller.difficulty.AnomalyPlaystyleDef?.enableAnomalyContent==true;
        private static ThingDef DarkDef(string name)=>DefDatabase<ThingDef>.GetNamed(name);
        private static bool DarkAlive(Pawn p)=>p!=null && !p.Dead && !p.Destroyed;
        private static bool DarkHeld(Pawn p)=>DarkAlive(p) && p.TryGetComp<CompHoldingPlatformTarget>()?.CurrentlyHeldOnPlatform==true;
        private static int DarkCount(double scale,int lo,int hi)=>lo+TrialWealth.Round(scale*(hi-lo));
        private static bool DarkOnce(TrialState s,string key)
        {
            if(s.milestones.Contains(key))return false;
            s.milestones.Add(key);
            return true;
        }
        private static void DarkLetter(TrialState s,string text,Thing target=null)
        {
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,text,LetterDefOf.NeutralEvent,target);
        }
        private string DarkRequirement(Trial t,Map map)
        {
            if(!DarkMode)return "Enable Anomaly or Ambient Horror";
            if(t.Encounter && board.active.Any(a=>Trial.Get(a.id)?.Encounter==true))return "Another Mythical encounter is active";
            int n=t.DarkNo,goal=t.Target(TrialScale);
            if(t.DarkCombat && !RaidsEnabled)return "Requires hostile threats";
            if(map.Tile.LayerDef.isSpace && (t.DarkCombat || n is 9 or 10 or 16 or 75 or 88 or 90 or 94))return "Requires a surface settlement";
            Rand.PushState();
            try
            {
                if((DarkVisit(n) || t.DarkCombat) && !RCellFinder.TryFindRandomPawnEntryCell(out _,map,0))return "No safe arrival cell";
                if(t.DarkCombat && DarkForceCheck(n,map,goal,DarkBudget(map,TrialScale)) is string danger)return danger;
                if(DarkSiteCount(n,goal)>0 && DarkSiteCheck(n,map,goal) is string site)return site;
                if(n is >=28 and <=44 or 105 && CircleCheck(n,map,goal) is string ritual)return ritual;
                if(n<=22 || n is 65 or 104 or 110 or 115)
                    if(LabCheck(n,map,goal) is string lab)return lab;
                if(n>=45 && DarkSpecialCheck(n,map,goal) is string unavailable)return unavailable;
                return null;
            }
            catch(Exception ex)
            {
                Log.WarningOnce("[Rim Rogue] Checking "+t.id+" failed. "+ex,GenText.StableStringHash(t.id));
                return "Incompatible Anomaly definitions";
            }
            finally { Rand.PopState(); }
        }

        private bool BeginDark(TrialState s,Map map)
        {
            int n=Trial.Get(s.id).DarkNo;
            s.bioLast=Now;
            s.bioNext=Now+Day;
            try
            {
                if((DarkSiteCount(n,s.goal)==0 || OpenDarkSites(n,s,map)) &&
                    SetupDark(n,s,map))return true;
            }
            catch(Exception ex){Log.Warning("[Rim Rogue] Unable to start "+s.id+". "+ex);}
            foreach(var p in s.raiders.Concat(s.subjects).Distinct().Where(p=>DarkAlive(p) && p.Spawned && p.Faction!=Faction.OfPlayer && s.milestones.Contains("new/"+p.thingIDNumber)).ToList())p.Destroy();
            EndDark(s);
            Messages.Message("Anomaly trial unavailable. Your offers are unchanged.",MessageTypeDefOf.RejectInput,false);
            return false;
        }
        private bool SetupDark(int n,TrialState s,Map map)
        {
            if(n<=22)return StartLab(n,s,map);
            if(n is >=28 and <=44 or 105 && !StartCircle(n,s,map))return false;
            if(n is >=45 and <=56 or 92 or 93 or 95 or 101 or 105 or 113 && !StartVisitors(n,s,map))return false;
            if(n>=101)return StartDarkStory(n,s,map);
            if(n>=87)return StartArtifact(n,s,map);
            if(n is >=57 and <=83)return StartNight(n,s,map);
            return true;
        }

        private void TickDark(Trial t,TrialState s,Map map)
        {
            if(!DarkMode || map==null){FinishTrial(s,false,"Anomaly or settlement unavailable");return;}
            int n=t.DarkNo;
            try
            {
                int dt=Math.Max(0,Math.Min(Now-s.bioLast,500));
                s.bioLast=Now;
                if(s.warSites.Count>0 && !TrackDarkSites(s))return;
                if(n<=22)TickLab(n,s,map,dt);
                else if(n<=44)TickCircle(n,s,map);
                else if(n<=56)TickVisitors(n,s,map);
                else if(n<=83)TickNight(n,s,map);
                else if(n<=97)TickArtifact(n,s,map,dt);
                else TickDarkStory(n,s,map,dt);
                if(board.active.Contains(s))EvaluateTrial(t,s);
            }
            catch(Exception e)
            {
                Log.Error("[Rim Rogue] Error tracking "+s.id+". "+e);
                FinishTrial(s,false,"Anomaly objective unavailable");
            }
        }
        private void EndDark(TrialState s)
        {
            if(ModsConfig.AnomalyActive)
            {
                EndDarkStory(s);
                EndArtifact(s);
            }
            EndBio(s);
        }
        private string DarkDetail(TrialState s)
        {
            int n=Trial.Get(s.id).DarkNo;
            if(n>=101)return StoryProgress(n,s);
            if(n==4)return "Secure for "+(s.holdSince<0?0:(Now-s.holdSince)/(float)Day).ToString("0.0")+" / 3 days";
            if(n==8)return "Secure · "+s.subjects.Count(DarkHeld)+" / "+s.goal+" · "+TrialClock(TrialTime(s))+" remaining";
            if(n==43)return s.fought ? "Counter-ritual complete. Defeat the siege." : "Complete a psychic ritual during the siege.";
            if(n==44 && s.bioStage<s.steps.Count)return "Next ritual · "+DefDatabase<PsychicRitualDef>.GetNamed(s.steps[s.bioStage]).LabelCap;
            if(n==37 && s.fought)return "The ritual is complete. Resolve the provoked threat.";
            if(n==45)return s.subjects.FirstOrDefault() is Pawn visitor ? "Visitor · "+visitor.LabelShortCap : null;
            if(n is 53 or 56)
            {
                int treated=s.subjects.Count(p=>p!=null && s.recruits.Contains(p.thingIDNumber) &&
                    !DarkAilment(p,"RimRogue_VoidFever") && !DarkAilment(p,"RimRogue_NightTremor"));
                return (n==53 ? $"Surgical inspection {s.recruits.Count}/{s.bioBaseline}  ·  " : "")+$"Treated {treated}/{s.bioBaseline}";
            }
            if(n==95)return $"Surgical inspection {Math.Min(1,s.recruits.Count)}/1  ·  Eliminate all metalhorrors";
            if(n==83)return $"Raids {s.wave}/3  ·  {(DarkEnemies(s)?"Defeat remaining attackers":"Keep fallen allies from rising")}";
            if(n==60)return "Incursions sent "+s.wave+" / "+s.goal;
            if(n==59)return s.fought ? "Contact confirmed. Eliminate the sightstealers." : "Awaiting detection";
            if(n==67)return s.fought ? "Get the expedition back to the surface." : "Kill the dreadmeld below the gate.";
            if(n==94)return "Obsession limit · "+s.bioBaseline;
            if(s.warSites.Count>0)return "Sites · "+string.Join(", ",s.warSites.Where(i=>!s.rescued.Contains(i)).Select(i=>WarSite(i)?.LabelCap.ToString()));
            return null;
        }
    }
}
