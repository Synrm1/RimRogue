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
        // Freeze the storyteller budget when the offer is accepted. A minimum formation
        // that cannot fit is ineligible, including when another mod changes combat power.
        private static float DarkBudget(Map map,double scale)=>Math.Min(StorytellerUtility.GlobalPointsMax,
            Math.Max(0,TrialThreatAt(map))*(.75f+.25f*(float)scale));
        private static PawnKindDef DarkKind(string name)=>DefDatabase<PawnKindDef>.GetNamedSilentFail(name);
        private static float DarkCost(PawnKindDef kind)=>kind?.race?.race!=null && kind.combatPower>0 &&
            !float.IsInfinity(kind.combatPower)?Math.Max(20,kind.combatPower):float.PositiveInfinity;
        private static string[] DarkFormation(int n)=>n switch {
            57=>new[]{"Ghoul","Ghoul","Ghoul"},
            61=>new[]{"Chimera","Chimera"},62=>new[]{"Gorehulk","Gorehulk"},
            65=>new[]{"Revenant"},66 or 112=>new[]{"Fingerspike","Toughspike","Trispike"},
            67=>new[]{"Dreadmeld"},68=>new[]{"Devourer","Chimera","Sightstealer"},
            70=>new[]{"Revenant","Sightstealer"},73=>new[]{"Nociosphere","Horaxian_Gunner","Horaxian_Underthrall"},
            77 or 80=>new[]{"Noctol","Noctol"},95 or 101=>new[]{"Metalhorror"},
            14 or 43 or 69 or 83 or 104 or 113=>new[]{"Horaxian_Underthrall","Horaxian_Gunner"},
            44 or 108 or 115=>new[]{"Fingerspike","Sightstealer"},
            114=>new[]{"Chimera","Gorehulk"},
            _=>new[]{"Sightstealer"}
        };
        private static float DarkMinimum(int n)=>DarkFormation(n).Sum(k=>DarkCost(DarkKind(k)));
        private string DarkForceCheck(int n,Map map,int goal,float budget)
        {
            if(Faction.OfEntities==null)return "No entity faction available";
            float min=DarkMinimum(n);
            if(n==101)min*=DarkCount(TrialScale,2,4);
            if(n==69)min=Math.Max(min,goal*DarkCost(DarkKind("Horaxian_Underthrall")));
            if(n is 14 or 78 or 89 or 110 or 112 or 114 or 115)min=Math.Max(400,min*3);
            if(n==57)min*=2;
            if(n==69)min=Math.Max(min,DarkMinimum(n)+(goal-2)*DarkCost(DarkKind("Horaxian_Underthrall")));
            if(n is 44 or 83 or 108 or 113)min*=2;
            if(budget<min)return "Not enough storyteller points for a safe encounter";
            return null;
        }
        private static bool ChooseSpecimens(int n,Map map,List<ThingDef> existing,int count,out List<PawnKindDef> result)
        {
            float left=DarkBudget(map,Live?.TrialScale??0);
            var kinds=DefDatabase<PawnKindDef>.AllDefs.Where(k=>k.race?.race is {IsAnomalyEntity:true,Humanlike:false} &&
                k.race.HasComp<CompHoldingPlatformTarget>() && k.race.HasComp<CompStudiable>() &&
                k.defName is not ("FleshmassNucleus" or "Revenant" or "Nociosphere" or "Metalhorror" or "Dreadmeld" or "Noctol") &&
                (n!=10 || !existing.Contains(k.race)) && (n!=12 || DarkCost(k)>=130) && DarkCost(k)<=left)
                .GroupBy(k=>k.race).Select(g=>g.OrderBy(DarkCost).First()).OrderBy(DarkCost).ToList();
            result=new List<PawnKindDef>();
            for(int i=0;i<count;i++)
            {
                int others=count-i-1;
                var viable=kinds.Where(k=>DarkCost(k)+(n==10 ? kinds.Where(x=>x!=k).Take(others).Sum(DarkCost) :
                    others*DarkCost(kinds[0]))<=left).ToList();
                if(viable.Count==0)return false;
                var picked=n==12 ? viable.Last() : viable.RandomElement();
                result.Add(picked);
                if(n==10)kinds.Remove(picked);
                left-=DarkCost(picked);
            }
            return true;
        }
        private static IncidentParms DarkParms(IncidentDef def,Map map,float points)
        {
            var parms=StorytellerUtility.DefaultParmsNow(def.category,map);
            parms.points=points;
            parms.forced=true;
            return parms;
        }
        private static bool DarkIncidentReady(Map map,string id,float points)=>DefDatabase<IncidentDef>.GetNamedSilentFail(id) is IncidentDef d &&
            d.Worker.CanFireNow(DarkParms(d,map,points));
        private static bool DarkIncident(Map map,string id,float points)=>DefDatabase<IncidentDef>.GetNamedSilentFail(id) is IncidentDef d &&
            d.Worker.TryExecute(DarkParms(d,map,points));
        private static IntVec3 DarkCenter(Map map)=>map.mapPawns.FreeColonistsSpawned.FirstOrDefault()?.Position??map.Center;
        private static IntVec3 DarkEdge(Map map,int side)
        {
            var near=(side%4) switch {
                0=>new IntVec3(map.Size.x/2,0,2),1=>new IntVec3(2,0,map.Size.z/2),
                2=>new IntVec3(map.Size.x/2,0,map.Size.z-3),_=>new IntVec3(map.Size.x-3,0,map.Size.z/2)
            };
            if(CellFinder.TryFindRandomCellNear(near,map,22,c=>c.Standable(map) && !c.Fogged(map) &&
                map.reachability.CanReachColony(c),out var cell))return cell;
            return RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0)?edge:near;
        }
        private static Pawn DarkPawn(TrialState s,Map map,PawnKindDef kind,IntVec3 pos,bool hostile=true)
        {
            var faction=DarkNamed(kind,"horax") ? Faction.OfHoraxCult??Faction.OfAncientsHostile : Faction.OfEntities;
            var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,faction,tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false));
            s.milestones.Add("new/"+p.thingIDNumber);
            if(hostile)s.raiders.Add(p);
            TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(pos,map,5),map,skip:true);
            return p;
        }
        private static void DarkAssault(Map map,List<Pawn> pawns)
        {
            foreach(var group in pawns.Where(p=>p.Spawned && p.GetLord()==null && p.kindDef.defName is not ("Nociosphere" or "Revenant")).GroupBy(p=>p.Faction))
                LordMaker.MakeNewLord(group.Key,new LordJob_AssaultColony(group.Key,canKidnap:false,canTimeoutOrFlee:false,canSteal:false),map,group.ToList());
        }
        private static void DarkWave(TrialState s,Map map,int n,float budget,IntVec3? focus=null)
        {
            var formation=DarkFormation(n).Select(DarkKind).ToList();
            if(n==57)budget*=.5f; // reserve the other half for the armor and the king
            if(n==114 && s.milestones.Contains("marksman"))formation[0]=DarkKind("Gorehulk");
            float left=budget-formation.Sum(DarkCost);
            if(left<0)throw new InvalidOperationException("Formation exceeds storyteller budget");
            var choices=formation.Where(k=>k.defName is not ("Revenant" or "Nociosphere")).ToList();
            if(n==69)choices=new List<PawnKindDef>{DarkKind("Horaxian_Underthrall")};
            int max=n is 65 or 70 or 73 ? 12 : n==60 ? 10 : n==69 ? Math.Min(16,s.goal+3):40;
            while(formation.Count<max && choices.Where(k=>DarkCost(k)<=left).TryRandomElement(out var pick))
            {
                formation.Add(pick);
                left-=DarkCost(pick);
            }
            var group=new List<Pawn>();
            var edge=focus??DarkEdge(map,s.wave);
            foreach(var kind in formation)
            {
                var spot=n==66 || n==112 && focus==null ? CellFinder.RandomSpawnCellForPawnNear(DarkCenter(map),map,16) :
                    kind.defName=="Nociosphere"?DarkCenter(map):edge;
                if(kind.defName=="Revenant")spot=new IntVec3(Mathf.Clamp(spot.x,20,map.Size.x-21),0,Mathf.Clamp(spot.z,20,map.Size.z-21));
                var p=DarkPawn(s,map,kind,spot);
                if(n==57)
                {
                    DarkImplant(p,"GhoulPlating");
                    if(group.Count==0)
                    {
                        DarkImplant(p,"GhoulBarbs");
                        p.health.AddHediff(DefDatabase<HediffDef>.GetNamed("RimRogue_GhoulKing"));
                        SetSiteTitle(p,"Ghoul King");
                        s.subjects.Add(p);
                    }
                }
                if(kind.defName=="Nociosphere")
                {
                    s.subjects.Add(p);
                    p.TryGetComp<CompActivity>()?.EnterActiveState();
                }
                group.Add(p);
            }
            DarkAssault(map,group);
            s.wave++;
            ObjectiveLetter(group[0],Trial.Get(s.id).title,"Wave "+s.wave+" · "+group.Count+" attackers.");
        }
        private static void DarkImplant(Pawn p,string id)
        {
            var h=DefDatabase<HediffDef>.GetNamedSilentFail(id);
            if(h==null || p.health.hediffSet.HasHediff(h))return;
            var r=DefDatabase<RecipeDef>.GetNamedSilentFail("Install"+id);
            var part=r?.Worker.GetPartsToApplyOn(p,r)?.FirstOrDefault()??p.RaceProps.body.corePart;
            p.health.AddHediff(h,part);
        }
    }
}
