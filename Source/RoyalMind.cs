using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal static IEnumerable<Trial> MindTrials()
        {
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Common,"rmPeace","Inner Peace","Spend {0} hours meditating across the colony.",5,12,15,60);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Common,"rmExercise","Psychic Exercise","Successfully perform {0} psycasts.",8,5,15,40);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Common,"rmGrowing","Growing Power","Grow {0} new patches of anima grass.",10,5,15,18);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Common,"rmMusic","Court Musician","Play musical instruments for {0} hours across the colony.",8,6,15,30);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Uncommon,"rmHeat","Mental Fortitude","Generate {0:N0} neural heat by psycasting without a psychic breakdown.",18,500,30,2000);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Uncommon,"rmCultivate","Cultivating Potential","Grow {0} new patches of anima grass.",20,20,45,60);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Uncommon,"rmPermit","Imperial Connections","Use {0} different imperial permits.",20,3,45,5);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Uncommon,"rmWords","Words of Wisdom","Use {0} distinct noncombat psycasts.",20,5,30,8);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Rare,"rmSpeech","The King's Speech","Give {0} encouraging or inspirational throne speeches.",30,3,90,4);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Rare,"rmScholar","The Psychic Scholar","Spend level points to learn {0} new VPE psycasts.",40,5,60,10);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Epic,"rmMaster","Master of the Mind","Finish learning every psycast in one incomplete VPE path.",90,1,90);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Legendary,"rmTriad","The Psychic Triumvirate","Develop three different VPE specialists with {0} powers each in distinct paths.",125,2,60,4);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Epic,"rmBlood","Blood of the Empire","Advance one colonist by three imperial ranks.",90,3,90);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Hold,TrialTier.Legendary,"rmDynasty","The Imperial Dynasty","Maintain three nobles of Baron rank or higher for {0} consecutive days.",150,5,60,15);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Hold,TrialTier.Legendary,"rmWanted","Wanted Criminal","Maintain at least 75 imperial visibility for {0} consecutive days.",125,30,60,45);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Epic,"rmOperations","Behind Enemy Lines","Complete {0} successful Deserter operations.",90,3,60,5);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Hold,TrialTier.Legendary,"rmEnemy","Public Enemy Number One","Reach 100 visibility, repel imperial retaliation and survive {0} days.",200,15,45,25);
        }
    }

    internal sealed partial class TrialState
    {
        internal int mindTicks, mindLastTick, specialists;
        internal Dictionary<int,int> initialRanks=new Dictionary<int,int>();
        internal void ExposeMind()
        {
            if(id is "rmSpeech" or "rmTriad" or "rmDynasty")ExposeGuests();
            if(id is "rmPeace" or "rmMusic")
            {
                Scribe_Values.Look(ref mindTicks,"mindTicks");
                Scribe_Values.Look(ref mindLastTick,"mindLastTick");
            }
            if(id=="rmBlood")Scribe_Collections.Look(ref initialRanks,"initialRanks",LookMode.Value,LookMode.Value);
            if(id=="rmTriad")Scribe_Values.Look(ref specialists,"specialists");
        }
    }

    public sealed partial class RogueRun
    {
        private static bool ImperialAccess => Faction.OfEmpire!=null && !Faction.OfEmpire.defeated &&
            !Faction.OfEmpire.HostileTo(Faction.OfPlayer);

        private static bool HasBreakdown(Pawn p) => p.health?.hediffSet.hediffs.Any(h=>h.def.defName=="PsychicBreakdown")==true;
        private static bool MindPawn(Pawn p)=>p!=null && p.IsFreeColonist && !p.IsQuestLodger() && !p.Dead;
        private static bool CanFocus(Pawn p)=>p.psychicEntropy?.IsPsychicallySensitive==true;

        private static IEnumerable<RoyalTitlePermitDef> MindPermits(Pawn p,int time)
        {
            if(p.royalty==null || !p.health.capacities.CapableOf(PawnCapacityDefOf.Talking))yield break;
            foreach(var f in p.royalty.AllFactionPermits)
            {
                var d=f.Permit;
                if(f.Faction!=Faction.OfEmpire || d?.workerClass==null ||
                   d.layerBlacklist?.Contains(p.Map.Tile.LayerDef)==true || d.IsPrerequisiteOfHeldPermit(p,f.Faction))continue;
                if(!f.OnCooldown || f.LastUsedTick+d.CooldownTicks<=time ||
                    (d.royalAid!=null && p.royalty.GetFavor(f.Faction)>=d.royalAid.favorCost))yield return d;
            }
        }

        private string MindRequirement(Trial t,Map map)
        {
            var team=map.mapPawns.FreeColonistsSpawned.Where(p=>MindPawn(p) && !p.Downed &&
                p.health.capacities.CapableOf(PawnCapacityDefOf.Moving)).ToList();
            if(team.Count==0)return "Requires an able colonist";
            int needed=TrialTarget(t);
            switch(t.id)
            {
                case "rmPeace":
                    return team.Any(p=>p.psychicEntropy!=null && p.needs?.joy!=null) ? null : "Requires a colonist who can meditate";
                case "rmGrowing":case "rmCultivate":
                    return map.listerThings.ThingsOfDef(ThingDefOf.Plant_TreeAnima).Any(tree=>
                        tree.TryGetComp<CompSpawnSubplant>()!=null && !tree.Position.Fogged(map) &&
                        team.Any(p=>MeditationFocusTypeAvailabilityCache.PawnCanUse(p,MeditationFocusDefOf.Natural) &&
                            p.CanReach(tree,PathEndMode.Touch,Danger.Some))) ? null : "Requires a reachable anima tree and a natural meditator";
                case "rmMusic":
                    return map.listerBuildings.allBuildingsColonist.OfType<Building_MusicalInstrument>().Any(inst=>
                        !inst.IsForbidden(Faction.OfPlayer) && team.Any(p=>p.needs?.joy!=null && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                        && p.CanReach(inst,PathEndMode.InteractionCell,Danger.Some))) ? null : "Requires a playable musical instrument";
                case "rmHeat":case "rmExercise":case "rmWords":
                    var casts=team.Where(CanFocus).SelectMany(KnownPsycasts).Distinct().ToList();
                    if(t.id=="rmWords")return casts.Count(d=>!HostilePsycast(d))>=needed ? null : "Needs "+needed+" different noncombat psycasts";
                    if(t.id=="rmHeat")
                    {
                        if(People.Any(p=>MindPawn(p) && HasBreakdown(p)))return "Wait for psychic breakdowns to heal";
                        return casts.Any(MindHeatSource) ? null : "Requires a psycast that produces neural heat";
                    }
                    return casts.Count>0 ? null : "Requires an available psycast";
                case "rmPermit":
                    if(!ImperialAccess)return "Requires friendly or neutral imperial relations";
                    return team.SelectMany(p=>MindPermits(p,Now+t.Days(TrialScale)*Day)).Distinct().Count()>=needed
                        ? null : "Requires "+needed+" distinct callable imperial permits";
                case "rmSpeech":
                    if(!team.Any(p=>p.ownership?.AssignedThrone?.Map==map && p.abilities?.GetAbility(AbilityDefOf.Speech,true)!=null &&
                        p.health.capacities.CapableOf(PawnCapacityDefOf.Talking)))return "Requires a speaker with a title and assigned throne";
                    return MindVisitorsAvailable(map,Math.Max(0,3-team.Count));
                default:return ExpandedMindRequirement(t,map,team,needed);
            }
        }

        private bool StartMind(TrialState s,Map map)
        {
            s.mindLastTick=Now;
            if(s.id=="rmSpeech")return ReceiveMindGuests(s,map,Math.Max(0,3-map.mapPawns.FreeColonistsSpawned.Count(p=>MindPawn(p) && !p.Downed)));
            return StartExpandedMind(s,map);
        }

        private void TickMind(TrialState s,Map map)
        {
            switch(s.id)
            {
                case "rmPeace":case "rmMusic":
                    int elapsed=Math.Min(250,Math.Max(0,Now-s.mindLastTick));
                    s.mindLastTick=Now;
                    foreach(var p in People)
                    {
                        if(!MindPawn(p) || !p.Spawned)continue;
                        bool doing=s.id=="rmPeace" ? p.psychicEntropy?.IsCurrentlyMeditating==true :
                            p.CurJob?.targetB.Thing is Building_MusicalInstrument inst && inst.IsBeingPlayed &&
                            p.jobs.curDriver is JobDriver_PlayMusicalInstrument;
                        if(doing)s.mindTicks+=elapsed;
                    }
                    s.progress=s.mindTicks/(float)GenDate.TicksPerHour;
                    break;
                case "rmHeat":
                    if(People.Any(p=>MindPawn(p) && HasBreakdown(p)))FinishTrial(s,false,"psychic breakdown");
                    break;
                case "rmScholar":case "rmMaster":case "rmTriad":case "rmBlood":case "rmDynasty":
                case "rmWanted":case "rmOperations":case "rmEnemy":
                    TickExpandedMind(s,map);break;
            }
        }

        private void EndMind(TrialState s)
        {
            if(s.guestQuest!=null)EndGuests(s);
        }

        private string MindDetail(TrialState s)=>s.id switch {
            "rmPeace" or "rmMusic"=>s.progress.ToString("0.#")+" colony hours",
            "rmSpeech" when s.guestQuest!=null=>"Visiting listeners will leave after the trial",
            "rmHeat"=>"A psychic breakdown fails this trial",
            "rmGrowing" or "rmCultivate"=>"Meditate near an anima tree with a natural focus",
            "rmPermit" or "rmWords" or "rmScholar"=>s.milestones.Count+" distinct uses recorded",
            "rmTriad"=>s.specialists+" / 3 specialists in separate paths",
            "rmWanted" or "rmEnemy"=>DeserterDetail(s),
            "rmDynasty"=>s.linkBaseline+" / 3 nobles at Baron rank or above",
            _=>null
        };
    }
}
