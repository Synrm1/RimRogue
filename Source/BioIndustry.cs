using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void ObserveBiotech(Action<Type,string,string,string> watch)
        {
            watch(typeof(ResurrectionUtility),"TryResurrect",nameof(BioResurrected),nameof(BioCorpse));
            watch(typeof(CompAtomizer),"DoAtomize",nameof(BioAtomized),nameof(BioAtomizing));
            watch(typeof(Recipe_ExtractHemogen),"OnSurgerySuccess",nameof(BioExtractedBlood),null);
            watch(typeof(Gene_Deathrest),"Notify_DeathrestStarted",nameof(BioSleeping),null);
            watch(typeof(Gene_Deathrest),"Notify_DeathrestEnded",null,nameof(BioWaking));
            watch(typeof(Pawn_AgeTracker),"TryChildGrowthMoment",null,nameof(BioGrowthMoment));
            watch(typeof(GeneUtility),"ReimplantXenogerm",nameof(BioReimplant),null);
        }
        private static void BioCorpse(Pawn __0,out bool __state)=>__state=__0?.Dead==true && __0.RaceProps.IsMechanoid && __0.Faction==Faction.OfPlayer;
        private static void BioResurrected(Pawn __0,bool __state,bool __result)
        {
            if(__state && __result && !__0.Dead)RogueRun.Live?.TrialCount("bt07",1);
        }
        private static void BioAtomizing(CompAtomizer __instance,out int __state)=>__state=__instance.SpaceLeft;
        private static void BioAtomized(CompAtomizer __instance,int __state)
        {
            if(__instance.parent.Faction==Faction.OfPlayer)RogueRun.Live?.TrialCount("bt54",__instance.SpaceLeft-__state);
        }
        private static bool AllowRecruit(Pawn __0,Faction __1)
        {
            if(__1!=Faction.OfPlayer || __0?.RaceProps.Humanlike!=true || RogueRun.Live?.Running("bt77")==null)return true;
            Messages.Message("Recruitment is suspended during quarantine.",__0,MessageTypeDefOf.RejectInput,false);
            return false;
        }
    }

    public sealed partial class RogueRun
    {
        private static IEnumerable<Pawn> MechOwners()=>People.Where(p=>p.mechanitor!=null && MechanitorUtility.IsMechanitor(p));
        private static int Bandwidth()=>MechOwners().Sum(p=>p.mechanitor.TotalBandwidth);
        private static List<Pawn> BioMechs(Map map)=>MechOwners().SelectMany(p=>p.mechanitor.ControlledPawns)
            .Where(p=>p?.Spawned==true && p.Map==map && !p.Dead && p.Faction==Faction.OfPlayer).Distinct().ToList();
        private static bool MechWork(Pawn p,params string[] roles)=>p.RaceProps.mechEnabledWorkTypes?.Any(w=>roles.Contains(w.defName))==true;

        private static PawnKindDef RepairKind(Map map)
        {
            var recipes=BioBuildings(map).OfType<Building_MechGestator>().SelectMany(b=>b.def.AllRecipes)
                .Where(r=>r.mechResurrection && r.AvailableNow && MechOwners().Any(p=>p.Map==map && r.PawnSatisfiesSkillRequirements(p))).ToList();
            return DefDatabase<PawnKindDef>.AllDefs.Where(k=>k.RaceProps.IsMechanoid && k.race.HasComp<CompOverseerSubject>() &&
                k.race.race.corpseDef!=null && recipes.Any(r=>r.fixedIngredientFilter.Allows(k.race.race.corpseDef)))
                .OrderBy(k=>k.combatPower).FirstOrDefault();
        }

        private static string BioMechRequirement(int n,Map map,int goal,int days)
        {
            if(n==54)
            {
                var capacity=BioBuildings(map).Select(b=>b.TryGetComp<CompAtomizer>()).Where(c=>c?.TicksPerAtomize>0)
                    .Sum(c=>(days-1)*Day/c.TicksPerAtomize);
                return capacity>=goal ? null : "Requires enough powered atomizers to meet the deadline";
            }
            if(!MechOwners().Any(p=>p.MapHeld==map))return "Requires a local mechanitor";
            var team=BioMechs(map);
            if(n==6)return DefDatabase<ThingDef>.AllDefs.Any(d=>d.IsResearchFinished && (d.defName=="BandNode" ||
                d.equippedStatOffsets?.Any(v=>v.stat.defName=="MechBandwidth" && v.value>0)==true)) ? null : "Requires bandwidth technology";
            if(n==7)return RepairKind(map)!=null && MechOwners().Any(p=>p.MapHeld==map && p.mechanitor.TotalBandwidth>p.mechanitor.UsedBandwidth) ?
                null : "Requires a functional gestator, resurrection recipe and free bandwidth";
            if(team.Count==0)return "Requires controlled mechs here";
            if(n==2 && !BioBuildings(map).OfType<Building_MechCharger>().Any(c=>team.Any(p=>c.IsCompatibleWithCharger(p.kindDef))))
                return "Requires a powered compatible recharger";
            if(n==4 && (!team.Any(p=>MechWork(p,"Growing","PlantCutting")) ||
                !map.zoneManager.AllZones.Any(z=>z is Zone_Growing) && !BioBuildings(map).Any(b=>b is Building_PlantGrower)))
                return "Requires a farming mech and growing area";
            if(n==5 && (!team.Any(p=>MechWork(p,"Smithing","Crafting","Tailoring","Cooking","Art")) ||
                !BioBuildings(map).OfType<Building_WorkTable>().Any(b=>b.def.AllRecipes.Any(r=>r.AvailableNow && !r.products.NullOrEmpty()))))
                return "Requires a production mech and a functioning workbench";
            if(n==11 && Bandwidth()<3*People.Count)return "Requires room for three mechs per colonist";
            if(n is 12 or 53 && !team.Any(p=>!p.Downed && p.RaceProps.IsWorkMech))return "Requires working mechs";
            if(n==12 && People.Any(p=>ManualWork(p.CurJob)))return "Pause human manual labor first";
            if(n==76 && team.Count<4)return "Requires at least four controlled mechs";
            return null;
        }

        private void TickBioMechs(TrialState s,Map map,int n)
        {
            if(n==6){s.progress=Math.Max(0,Bandwidth()-s.bioBaseline);return;}
            if(n is 4 or 5 or 7 or 54)return;
            var team=BioMechs(map);
            if(n==2)
            {
                foreach(var m in team)
                {
                    var need=m.needs?.TryGetNeed<Need_MechEnergy>();
                    if(need==null)continue;
                    if(need.CurLevelPercentage<=.25f && !s.recruits.Contains(m.thingIDNumber))s.recruits.Add(m.thingIDNumber);
                    if(need.CurLevelPercentage>=.999f && s.recruits.Remove(m.thingIDNumber))s.progress++;
                }
            }
            if(n==11)BioHold(s,team.Count>=3*Math.Max(1,People.Count));
            if(n is 12 or 53)
            {
                if(!team.Any(p=>!p.Downed && p.RaceProps.IsWorkMech)){FinishTrial(s,false,"mech workforce lost");return;}
                if(n==53 && map.pollutionGrid.TotalPollution>s.bioBaseline)FinishTrial(s,false,"pollution increased");
                if(n==12 && People.Any(p=>ManualWork(p.CurJob)))FinishTrial(s,false,"human manual labor");
            }
        }

        private static bool ManualWork(Job job)=>job?.workGiverDef?.workType?.defName is "Construction" or "Growing" or "Mining" or "PlantCutting"
            or "Smithing" or "Tailoring" or "Art" or "Crafting" or "Hauling" or "Cleaning" or "Cooking" ||
            job?.def.defName is "HaulToCell" or "HaulToContainer" or "Mine" or "Harvest" or "Sow" or "FinishFrame" or "Clean";
        internal void BioJob(Pawn p)
        {
            if(Running("bt12")!=null && p.IsFreeColonist && ManualWork(p.CurJob))TrialViolation("bt12","human manual labor");
        }
        internal void BioHarvest(Pawn p,int quantity)
        {
            if(p.IsColonyMechPlayerControlled)TrialCount("bt04",quantity);
            else if(p.IsFreeColonist)TrialViolation("bt04","human harvest");
        }

        private static void SupplyWrecks(TrialState s,Map map)
        {
            var kind=RepairKind(map);
            for(int i=0;i<s.goal;i++)
            {
                var mech=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,Faction.OfPlayer,tile:map.Tile,forceGenerateNewPawn:true));
                TrialArrivals.Spawn(mech,CellFinder.RandomSpawnCellForPawnNear(Live.hero.Position,map,8),map);
                mech.Kill(null);
                mech.Corpse?.SetForbidden(false,false);
            }
        }
    }
}
