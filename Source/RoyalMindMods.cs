using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    // The optional packs use their own ability types and world state. No assembly
    // references are required when those packs are absent.
    internal static class RoyalMindMods
    {
        private static readonly Type PathType=RogueRun.Expanded ? AccessTools.TypeByName("VanillaPsycastsExpanded.PsycasterPathDef") : null;
        private static readonly Type CastType=RogueRun.Expanded ? AccessTools.TypeByName("VanillaPsycastsExpanded.AbilityExtension_Psycast") : null;
        private static readonly Type VefComp=RogueRun.Expanded ? AccessTools.TypeByName("VEF.Abilities.CompAbilities") : null;
        private static readonly Type NetworkType=ModsConfig.IsActive("OskarPotocki.VFE.Deserters") ?
            AccessTools.TypeByName("VFED.WorldComponent_Deserters") : null;
        internal static object Network=>NetworkType?.GetField("Instance")?.GetValue(null);
        internal static object Read(object instance,string field)
        {
            if(instance==null)return null;
            var type=instance.GetType();
            return type.GetField(field)?.GetValue(instance) ?? type.GetProperty(field)?.GetValue(instance);
        }
        private static IEnumerable<T> Items<T>(object instance,string name) =>
            Read(instance,name) is IEnumerable values ? values.OfType<T>() : Enumerable.Empty<T>();
        internal static object Extension(Def d)=>CastType==null ? null : d?.modExtensions?.FirstOrDefault(e=>CastType.IsInstanceOfType(e));
        internal static Def Path(Def d)=>Read(Extension(d),"path") as Def;
        internal static IEnumerable<Def> Paths=>PathType==null || VefComp==null || CastType==null ?
            Enumerable.Empty<Def>() : GenDefDatabase.GetAllDefsInDatabaseForDef(PathType).Where(p=>Items<Def>(p,"abilities").Any());
        internal static IEnumerable<Def> Powers(Def path)=>Items<Def>(path,"abilities");
        internal static Hediff Implant(Pawn p)=>p.health?.hediffSet.hediffs.FirstOrDefault(h=>h.def.defName=="VPE_PsycastAbilityImplant");
        private static ThingComp Component(Pawn p)=>VefComp==null ? null : p.AllComps.FirstOrDefault(c=>VefComp.IsInstanceOfType(c));
        internal static IEnumerable<Def> Known(Pawn pawn)
        {
            foreach(var a in Items<object>(Component(pawn),"LearnedAbilities"))
                if(Read(a,"def") is Def d && Extension(d)!=null)yield return d;
        }
        internal static bool Open(Hediff implant,Def path)=>Items<Def>(implant,"unlockedPaths").Contains(path);
        internal static bool Accessible(Pawn pawn,Def path)=>path.GetType().GetMethod("CanPawnUnlock",new[]{typeof(Pawn)})?
            .Invoke(path,new object[]{pawn}) is true;

        internal static bool VisitingSpecialist(Pawn pawn,IEnumerable<Def> ordered,int minimum)
        {
            for(int i=0;i<minimum && pawn.GetPsylinkLevel()<minimum;i++)pawn.ChangePsylinkLevel(1,false);
            if(pawn.GetPsylinkLevel()<minimum)return false;
            var implant=Implant(pawn);
            var comp=Component(pawn);
            if(implant==null || comp==null)return false;
            var path=ordered.FirstOrDefault(d=>Powers(d).Count()>=minimum && Accessible(pawn,d));
            if(path==null)return false;
            if(!Open(implant,path))implant.GetType().GetMethod("UnlockPath")?.Invoke(implant,new object[]{path});
            foreach(var d in Powers(path).OrderBy(d=>Read(Extension(d),"level") as int? ?? 0).Take(Math.Max(1,minimum-1)))
            {
                var extension=Extension(d);
                extension?.GetType().GetMethod("UnlockWithPrereqs")?.Invoke(extension,new object[]{comp});
            }
            int unlocked=Known(pawn).Count(d=>Path(d)==path);
            return unlocked>=minimum-1 && unlocked<minimum;
        }

        internal static bool Operation(QuestScriptDef d)=>d!=null &&
            (d.defName=="VFED_PlotMission" || d.modExtensions?.Any(x=>x?.GetType().Name=="QuestExtension_Deserter")==true);
        internal static bool CanOrder(object world,int count)
        {
            if(Items<Quest>(world,"ServiceQuests").Count(q=>Operation(q.root) && q.State==QuestState.NotYetAccepted)>=count)return true;
            float points=StorytellerUtility.DefaultThreatPointsNow(Find.World);
            return world?.GetType().GetMethod("EnsureQuestListFilled")!=null &&
                DefDatabase<QuestScriptDef>.AllDefs.Any(d=>d.defName!="VFED_PlotMission" && Operation(d) && d.CanRun(points,Find.World));
        }
        internal static bool FillOperations(int count)
        {
            var world=Network;
            world?.GetType().GetMethod("EnsureQuestListFilled")?.Invoke(world,null);
            return Items<Quest>(world,"ServiceQuests").Count(q=>Operation(q.root) && q.State==QuestState.NotYetAccepted)>=count;
        }
    }

    public sealed partial class RogueRun
    {
        private static List<RoyalTitleDef> EmpireRanks()=>Faction.OfEmpire.def.RoyalTitlesAwardableInSeniorityOrderForReading;
        private static int EmpireRank(Pawn p)=>EmpireRanks().IndexOf(p.royalty?.GetCurrentTitle(Faction.OfEmpire));
        private static RoyalTitleDef DynastyRank()=>DefDatabase<RoyalTitleDef>.GetNamedSilentFail("Baron");
        private static bool NobleRank(Pawn p)=>p.royalty?.GetCurrentTitle(Faction.OfEmpire)?.seniority>=DynastyRank()?.seniority;
        private static bool SupportsDeserters=>RoyalMindMods.Read(RoyalMindMods.Network,"Active") is true &&
            RoyalMindMods.Read(RoyalMindMods.Network,"Locked") is false;
        private static int CurrentVisibility=>RoyalMindMods.Read(RoyalMindMods.Network,"Visibility") as int? ?? -1;
        private static string PathKey(Pawn p,Def path)=>p.thingIDNumber+"/"+path.defName;

        // Match a path to each of three different people. Three specializations
        // on a single powerful caster can never satisfy the Triumvirate.
        private static int Specialists(IEnumerable<IEnumerable<Def>> paths)
        {
            int best=0;
            var choices=paths.Select(p=>p.Distinct().ToList()).Where(p=>p.Count>0).OrderBy(p=>p.Count).ToList();
            var taken=new HashSet<Def>();
            void Match(int i)
            {
                best=Math.Max(best,taken.Count);
                for(;i<choices.Count && best<3;i++)
                    foreach(var d in choices[i])
                    {
                        if(!taken.Add(d))continue;
                        Match(i+1);
                        taken.Remove(d);
                        if(best>=3)return;
                    }
            }
            Match(0);
            return best;
        }

        private static IEnumerable<Def> Specialties(Pawn p,int count)=>RoyalMindMods.Known(p)
            .GroupBy(RoyalMindMods.Path).Where(g=>g.Key!=null && g.Count()>=count).Select(g=>g.Key);

        private string PsychicStudyRequirement(Trial t,Map map,List<Pawn> team,int target)
        {
            if(!Expanded)return "Requires Vanilla Psycasts Expanded";
            var paths=RoyalMindMods.Paths.ToList();
            var scholars=team.Where(p=>CanFocus(p) && RoyalMindMods.Implant(p)!=null).ToList();
            if(paths.Count==0 || scholars.Count==0)return "Requires an active VPE psycaster";
            var possible=new List<List<Def>>();
            int potential=0;
            foreach(var p in scholars)
            {
                var implant=RoyalMindMods.Implant(p);
                long budget=(long)(RoyalMindMods.Read(implant,"points") as int? ?? 0)+Math.Max(0,LevelLimit-p.GetPsylinkLevel());
                var known=RoyalMindMods.Known(p).ToHashSet();
                var skills=new List<Def>();
                foreach(var path in paths)
                {
                    bool open=RoyalMindMods.Open(implant,path);
                    if(!open && !RoyalMindMods.Accessible(p,path))continue;
                    var powers=RoyalMindMods.Powers(path).ToList();
                    int missing=powers.Count(d=>!known.Contains(d));
                    int owned=powers.Count-missing;
                    long spend=budget-(open ? 0 : 1);
                    if(t.id=="rmMaster" && missing>0 && missing<=spend)return null;
                    if(missing>0 && spend>0)
                    {
                        int add=(int)Math.Min(missing,spend);
                        potential+=add;
                        if(t.id=="rmScholar")budget-=add+(open ? 0 : 1);
                    }
                    if(powers.Count>=target && owned+Math.Max(0,spend)>=target)skills.Add(path);
                }
                possible.Add(skills);
            }
            if(t.id=="rmMaster")return "Requires a path that can still be completed";
            if(t.id=="rmScholar")return potential>=target ? null : "Insufficient available VPE unlocks";
            int guests=Math.Max(0,3-scholars.Count);
            var options=paths.Where(d=>RoyalMindMods.Powers(d).Count()>=target).ToList();
            for(int i=0;i<guests;i++)possible.Add(options);
            if(Specialists(possible)<3)return "Requires three accessible VPE paths";
            if(Specialists(scholars.Select(p=>Specialties(p,target)))>=3)return "Already specialized";
            return MindVisitorsAvailable(map,guests);
        }

        private string ExpandedMindRequirement(Trial t,Map map,List<Pawn> team,int target)
        {
            if(t.id is "rmScholar" or "rmMaster" or "rmTriad")return PsychicStudyRequirement(t,map,team,target);
            if(t.id is "rmBlood" or "rmDynasty")
            {
                if(!ModEndings.HasEmpire || !ImperialAccess || SupportsDeserters)return "Requires the allied or neutral VFE Empire";
                if(!team.Any(p=>p.royalty!=null))return "Requires a colonist eligible for a title";
                if(t.id=="rmBlood")
                {
                    if(!team.Any(p=>p.royalty!=null && EmpireRank(p)+target<EmpireRanks().Count))return "No room for three further ranks";
                }
                else
                {
                    if(DynastyRank()==null || !EmpireRanks().Any(d=>d.seniority>=DynastyRank().seniority))return "No high imperial ranks available";
                    if(MindVisitorsAvailable(map,Math.Max(0,3-team.Count)) is string blocked)return blocked;
                    if(team.Count(NobleRank)>=Math.Min(3,team.Count))return null;
                }
                return TributeReady(map) ? null : "Requires access to imperial tribute collectors";
            }
            if(!ModEndings.HasDeserters || !SupportsDeserters || CurrentVisibility<0 ||
                Faction.OfEmpire?.HostileTo(Faction.OfPlayer)!=true || Faction.OfEmpire.defeated)
                return "Requires an active VFE Deserters campaign";
            if(!map.listerBuildings.AllBuildingsColonistOfDef(ThingDefOf.CommsConsole)
                .Any(c=>c.TryGetComp<CompPowerTrader>()?.PowerOn==true && team.Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Warden) &&
                    p.CanReach(c,Verse.AI.PathEndMode.InteractionCell,Danger.Some))))return "Requires working communications";
            if(t.id=="rmEnemy" && (!CanRaid(map) || map.Tile.Layer!=Find.WorldGrid.Surface))return "Requires a surface home vulnerable to attack";
            if(t.id=="rmOperations" && !RoyalMindMods.CanOrder(RoyalMindMods.Network,target))return "No available operations";
            return null;
        }

        private bool StartExpandedMind(TrialState s,Map map)
        {
            var team=map.mapPawns.FreeColonistsSpawned.Where(p=>MindPawn(p) && !p.Downed).ToList();
            switch(s.id)
            {
                case "rmScholar":
                    foreach(var p in People.Where(MindPawn))
                        s.priorMastery.AddRange(RoyalMindMods.Known(p).Select(d=>PathKey(p,d)));
                    break;
                case "rmMaster":
                    foreach(var p in People.Where(MindPawn))
                    {
                        var known=RoyalMindMods.Known(p).ToHashSet();
                        foreach(var path in RoyalMindMods.Paths)
                            if(RoyalMindMods.Powers(path).All(known.Contains))s.priorMastery.Add(PathKey(p,path));
                    }
                    break;
                case "rmTriad":
                    return ReceiveMindGuests(s,map,Math.Max(0,3-team.Count(p=>CanFocus(p) && RoyalMindMods.Implant(p)!=null)));
                case "rmBlood":
                    foreach(var p in People.Where(MindPawn))s.initialRanks[p.thingIDNumber]=EmpireRank(p);
                    return SummonTribute(s,map);
                case "rmDynasty":
                    if(!ReceiveMindGuests(s,map,Math.Max(0,3-team.Count)))return false;
                    return team.Count(NobleRank)>=Math.Min(3,team.Count) || SummonTribute(s,map);
                case "rmOperations":return RoyalMindMods.FillOperations(s.goal);
            }
            return true;
        }

        private static IncidentDef MindTribute=>DefDatabase<IncidentDef>.GetNamedSilentFail("CaravanArrivalTributeCollector");
        private static bool TributeReady(Map map)
        {
            if(MindTribute==null || map.Tile.Layer!=Find.WorldGrid.Surface)return false;
            var parms=StorytellerUtility.DefaultParmsNow(MindTribute.category,map);
            parms.faction=Faction.OfEmpire;
            parms.forced=true;
            return MindTribute.Worker.CanFireNow(parms);
        }
        private bool SummonTribute(TrialState s,Map map)
        {
            if(MindTribute==null || map==null)return false;
            var parms=StorytellerUtility.DefaultParmsNow(MindTribute.category,map);
            parms.faction=Faction.OfEmpire;
            parms.forced=true;
            bool ok=MindTribute.Worker.TryExecute(parms);
            s.nextWave=Now+(ok ? 15*Day : Day);
            return ok;
        }

        private void HoldMind(TrialState s,bool active)
        {
            if(!active)s.holdSince=-1;
            else if(s.holdSince<0)s.holdSince=Now;
            s.progress=s.holdSince<0 ? 0 : (Now-s.holdSince)/(float)Day;
        }

        internal void MindVisibility(int visibility)
        {
            if(Running("rmWanted") is TrialState wanted)HoldMind(wanted,visibility>=75);
            if(visibility>=100 && Running("rmEnemy") is TrialState enemy && enemy.holdSince<0)enemy.holdSince=Now;
        }

        private string DeserterDetail(TrialState s)
        {
            string label="Imperial visibility "+CurrentVisibility+"/100";
            if(s.id=="rmWanted")return label+(CurrentVisibility<75 ? " · Below 75, streak reset" : " · Keep at 75 or higher");
            if(s.holdSince<0)return label+" · Reach 100 to trigger retaliation";
            return "Retaliation "+(s.wave==0 ? "incoming" : s.raiders.Count>0 ? "underway" : "defeated")+
                " · Survive "+TrialClock(Math.Max(0,s.holdSince+s.goal*Day-Now));
        }

        private void TickExpandedMind(TrialState s,Map map)
        {
            var team=People.Where(MindPawn);
            switch(s.id)
            {
                case "rmScholar":case "rmMaster":case "rmTriad":
                    if(!Expanded){FinishTrial(s,false,"Vanilla Psycasts Expanded unavailable");return;}
                    if(s.id=="rmScholar")return;
                    if(s.id=="rmMaster")
                    {
                        foreach(var p in team)
                        {
                            var known=RoyalMindMods.Known(p).ToHashSet();
                            if(known.Count==0)continue;
                            if(RoyalMindMods.Paths.Any(path=>!s.priorMastery.Contains(PathKey(p,path)) &&
                                RoyalMindMods.Powers(path).All(known.Contains))){s.progress=1;break;}
                        }
                        return;
                    }
                    s.specialists=Specialists(team.Concat(s.Guests?.Where(p=>p!=null && !p.Dead && p.Faction==Faction.OfPlayer)
                        ?? Enumerable.Empty<Pawn>()).Select(p=>Specialties(p,s.goal)));
                    s.progress=s.specialists==3 ? s.goal : s.goal*s.specialists/3f;
                    return;
                case "rmBlood":case "rmDynasty":
                    if(!ModEndings.HasEmpire || !ImperialAccess || SupportsDeserters){FinishTrial(s,false,"imperial access lost");return;}
                    if(s.id=="rmBlood")
                    {
                        foreach(var p in team)
                        {
                            int rank=EmpireRank(p);
                            if(!s.initialRanks.TryGetValue(p.thingIDNumber,out int initial))s.initialRanks[p.thingIDNumber]=rank;
                            else s.progress=Math.Max(s.progress,rank-initial);
                        }
                    }
                    else
                    {
                        s.linkBaseline=team.Count(NobleRank)+(s.Guests?.Count(p=>p!=null && !p.Dead && p.Faction==Faction.OfPlayer && NobleRank(p)) ?? 0);
                        HoldMind(s,s.linkBaseline>=3);
                    }
                    if(s.progress<s.goal && s.nextWave>0 && Now>=s.nextWave && map?.IsPlayerHome==true)SummonTribute(s,map);
                    return;
            }
            if(!SupportsDeserters || CurrentVisibility<0){FinishTrial(s,false,"deserter network lost");return;}
            if(s.id=="rmOperations")return;
            MindVisibility(CurrentVisibility);
            if(s.id!="rmEnemy" || s.holdSince<0)return;
            if(map==null || !map.IsPlayerHome){FinishTrial(s,false,"settlement lost");return;}
            if(s.wave==0 && s.nextWave<=Now)
            {
                s.nextWave=Now+GenDate.TicksPerHour;
                if(Faction.OfEmpire?.HostileTo(Faction.OfPlayer)!=true){FinishTrial(s,false,"Empire no longer hostile");return;}
                LaunchWarRaid(s,map,Faction.OfEmpire,Math.Max(650,s.raidPoints),true);
                if(s.raiders.Count>0)s.wave=1;
            }
            if(s.wave>0 && !AttackersRemain(map,s))s.raiders.Clear();
            s.progress=Math.Min((Now-s.holdSince)/(float)Day,s.wave>0 && s.raiders.Count==0 ? s.goal : s.goal-.1f);
        }
    }
}
