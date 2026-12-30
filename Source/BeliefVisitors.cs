using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static List<Ideo> OtherBeliefs(IEnumerable<Ideo> existing) =>
            Find.IdeoManager.IdeosListForReading.Where(i=>i!=null && !i.hidden && i.StructureMeme!=null)
                .Except(existing).ToList();

        private static Pawn FindCounsellor(string id,List<Pawn> team)
        {
            if(id=="if05")return team.FirstOrDefault(p=>!p.Downed &&
                p.abilities?.AllAbilitiesForReading.Any(a=>LeaderOration(a.def))==true);
            return team.FirstOrDefault(p=>!p.Downed && p.abilities?.AllAbilitiesForReading.Any(a=>
                a.EffectComps.Any(c=>id=="if03" ? c is CompAbilityEffect_Reassure : c is CompAbilityEffect_Counsel))==true);
        }

        private static int NeededCaptives(Map map,Ideo faith,int goal) =>
            Math.Max(0,goal-map.mapPawns.PrisonersOfColonySpawned.Count(p=>p.Ideo!=null && p.Ideo!=faith &&
                p.guest.Recruitable && !p.IsQuestLodger()));

        private static int VisitCount(string id,Ideo faith,List<Pawn> team,int goal)
        {
            if(id=="if50")return 3;
            if(id=="if05")return Math.Max(0,3-team.Count(p=>p.Ideo==faith && !p.Downed));
            if(id=="if09")return Math.Max(0,10-team.Count(p=>p.Ideo==faith));
            if(id=="if51" || id=="if54")return Math.Max(0,(id=="if51"?3:4)-team.Select(p=>p.Ideo).Distinct().Count());
            return Math.Max(0,goal+1-team.Count(p=>p.Ideo==faith && p.DevelopmentalStage.Adult() && !p.Downed));
        }

        private string BeliefVisitorRequirement(Trial t,Map map,List<Pawn> team,int target)
        {
            var faith=hero.Ideo;
            if(t.id is "if08" or "if52")
            {
                if(!team.Any(p=>!p.Downed && !p.WorkTypeIsDisabled(WorkTypeDefOf.Warden)))
                    return "Requires a warden";
                if(t.id=="if52" && !CanWork(SkillDefOf.Medicine))return "Requires a doctor";
                if(t.id=="if08" && NeededCaptives(map,faith,target)==0)return null;
                if(t.id=="if08" && OtherBeliefs(new[]{faith}).Count==0)return "Requires another ideology";
                if(!RaidsEnabled || Faction.OfAncientsHostile?.HostileTo(Faction.OfPlayer)!=true || PawnKindDefOf.Pirate==null)
                    return "Requires a hostile faction and enabled threats";
                return MindVisitorsAvailable(map,target);
            }
            if(t.id is "if03" or "if04" or "if05")
            {
                var guide=FindCounsellor(t.id,team);
                if(t.id=="if05" && guide==null)return "Requires a leader with a speech ability";
                if(guide==null)return t.id=="if03" ? "Requires a colonist with Reassure" : "Requires a colonist with Counsel";
                faith=guide.Ideo;
            }
            if(t.id=="if09")faith=team.GroupBy(p=>p.Ideo).OrderByDescending(g=>g.Count()).FirstOrDefault()?.Key ?? faith;
            int count=VisitCount(t.id,faith,team,target);
            if(count>0 && (Running("solo")!=null || Running("last")!=null))return "Solo trial active";
            if(t.id is "if51" or "if54" && OtherBeliefs(team.Select(p=>p.Ideo)).Count<count)
                return "Requires enough distinct ideologies in the world";
            return MindVisitorsAvailable(map,count);
        }

        internal bool AssigningTrialFaith { get; private set; }
        private void AssignTrialFaith(Pawn pawn,Ideo faith)
        {
            bool previous=AssigningTrialFaith;
            try { AssigningTrialFaith=true; pawn.ideo.SetIdeo(faith); }
            finally { AssigningTrialFaith=previous; }
        }

        private bool BeginBeliefVisit(TrialState s,Map map)
        {
            if(s.id=="if08" || s.id=="if52")return WoundedArrivals(s,map);
            var team=map.mapPawns.FreeColonistsSpawned.Where(Believer).ToList();
            if(s.id is "if03" or "if04" or "if05")
            {
                var guide=FindCounsellor(s.id,team);
                if(guide==null)return false;
                s.belief=guide.Ideo;
            }
            if(s.id=="if09")s.belief=team.GroupBy(p=>p.Ideo).OrderByDescending(g=>g.Count()).FirstOrDefault()?.Key ?? s.belief;
            int count=VisitCount(s.id,s.belief,team,s.goal);
            if(count==0)return true;
            var others=OtherBeliefs(team.Select(p=>p.Ideo));
            if(!ReceiveMindGuests(s,map,count))return false;
            for(int i=0;i<count;i++)
            {
                var guest=s.Guests[i];
                if(s.id=="if50")continue;
                var religion=s.id is "if51" or "if54" ? others[i] : s.belief;
                AssignTrialFaith(guest,religion);
                if(s.id=="if09")guest.ideo.Reassure(1f);
            }
            return true;
        }

        private bool WoundedArrivals(TrialState s,Map map)
        {
            bool mercy=s.id=="if52";
            int count=mercy ? s.goal : NeededCaptives(map,s.belief,s.goal);
            if(count==0)return true;
            if(!RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))return false;
            var alternatives=OtherBeliefs(new[]{s.belief});
            var pawns=new List<Pawn>();
            for(int i=0;i<count;i++)
            {
                var pawn=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Pirate,
                    Faction.OfAncientsHostile,tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,
                    forceAddFreeWarmLayerIfNeeded:true,allowAddictions:false,developmentalStages:DevelopmentalStage.Adult,
                    fixedIdeo:mercy ? null : alternatives[i%alternatives.Count],forceRecruitable:!mercy,
                    dontGiveWeapon:true));
                if(mercy)pawn.guest.Recruitable=false;
                HealthUtility.TryAnesthetize(pawn);
                pawn.health.AddHediff(HediffDefOf.Cut,pawn.RaceProps.body.corePart).Severity=4f+(float)s.scale*3;
                pawns.Add(pawn);
            }
            foreach(var pawn in pawns)TrialArrivals.Spawn(pawn,CellFinder.RandomSpawnCellForPawnNear(edge,map,6),map);
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,
                "A group of wounded combatants lies near the edge of the map. Capture them before they recover. "+
                (mercy ? "Tend each captive and release them safely. They will not join the colony." :
                    "Convert each prisoner to "+s.belief.name+" before recruiting them.")+
                " Other eligible prisoners also count. The arrivals remain if you abandon the trial.",
                LetterDefOf.NeutralEvent,pawns);
            return true;
        }

        private void CheckBeliefVisitors(TrialState s,Map map)
        {
            var visitors=s.Guests;
            if(visitors==null || visitors.Count<3 || visitors.Any(p=>p==null || p.Dead || !p.IsFreeColonist))
            {FinishTrial(s,false,"a guest was lost");return;}
            TrackFaithDays(s,visitors.All(p=>p.Spawned && p.Map==map && p.needs?.food?.Starving!=true &&
                p.ownership?.OwnedBed is Building_Bed bed && bed.Spawned && bed.Map==map &&
                bed.Position.Roofed(map) && bed.GetRoom()?.PsychologicallyOutdoors==false));
        }

        private void BeliefRecruit(Pawn pawn)
        {
            if(Running("if08") is TrialState s && s.recruits.Contains(pawn.thingIDNumber) && pawn.Ideo==s.belief)
                MarkTrial(s.id,pawn.thingIDNumber.ToString());
        }
    }
}
