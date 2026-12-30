using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal static partial class Hooks
    {
        [ThreadStatic] private static bool distributingHeat;
        internal static void InstallRoyalPsychic(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Pawn_PsychicEntropyTracker),"TryAddEntropy"),
                prefix:new HarmonyMethod(typeof(Hooks),nameof(SplitHeat)),
                postfix:new HarmonyMethod(typeof(Hooks),nameof(ShareHeat)));
            h.Patch(AccessTools.Method(typeof(HediffSet),"CalculatePain"),
                postfix:new HarmonyMethod(typeof(Hooks),nameof(SharedPain)));
            h.Patch(AccessTools.Method(typeof(Building),"GetGizmos"),
                postfix:new HarmonyMethod(typeof(Hooks),nameof(StudySamples)));
        }
        private static void SplitHeat(Pawn ___pawn,ref float __0,out (List<Pawn> others,float share) __state)
        {
            __state=default;
            if(distributingHeat || __0<=0 || ___pawn?.IsFreeColonist!=true || RogueRun.Live is not RogueRun r)return;
            if(r.Running("rpStorm")!=null)__0*=2;
            if(r.Running("rpLinked")==null)return;
            var others=RogueRun.LinkedCrew().Where(p=>p!=___pawn && p.psychicEntropy!=null && p.GetPsylinkLevel()>0).ToList();
            if(others.Count==0)return;
            __0/=others.Count+1;
            __state=(others,__0);
        }
        private static void ShareHeat(bool __result,(List<Pawn> others,float share) __state)
        {
            if(!__result || __state.others==null)return;
            distributingHeat=true;
            try
            {
                foreach(var p in __state.others)p.psychicEntropy.TryAddEntropy(__state.share,null,true,true);
            }
            finally { distributingHeat=false; }
        }
        private static void SharedPain(Pawn ___pawn,ref float __result)
        {
            if(___pawn?.IsFreeColonist!=true || RogueRun.Live?.Running("rpLinked") is not TrialState s)return;
            if(s.painLinks.TryGetValue(___pawn.thingIDNumber,out float pain))__result=Math.Min(1f,__result+pain);
        }
        private static void StudySamples(Thing __instance,ref IEnumerable<Gizmo> __result)
        {
            if(__instance is Building_ResearchBench bench && bench.Faction==Faction.OfPlayer &&
                RogueRun.Live is RogueRun run && run.StudyingPlague)
                __result=__result.Append(new Command_Action {
                    defaultLabel="Study psychic samples",defaultDesc="Assign a colonist to research the psychic cure at this bench.",
                    icon=bench.def.uiIcon,action=()=>run.AssignCureStudy(bench)
                });
        }
    }

    public sealed class StudyPsychicSamples : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)=>
            pawn.Reserve(job.targetA,job,1,-1,null,errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(()=>RogueRun.Live?.StudyingPlague!=true ||
                TargetThingA.TryGetComp<CompPowerTrader>()?.PowerOn==false);
            yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.InteractionCell);
            var work=Toils_General.Wait(GenDate.TicksPerHour*4,TargetIndex.A);
            work.AddPreTickIntervalAction(delta=>{
                float amount=pawn.GetStatValue(StatDefOf.ResearchSpeed)*delta*.009f;
                RogueRun.Live?.CureResearch(amount);
                pawn.skills?.Learn(SkillDefOf.Intellectual,delta*.1f);
            });
            yield return work;
        }
    }

    internal sealed partial class TrialState
    {
        // Never feed pain redistributed last hour back into the next calculation.
        internal readonly Dictionary<int,float> painLinks=new Dictionary<int,float>();
    }

    public sealed partial class RogueRun
    {
        internal bool StudyingPlague=>Running("rpPlague") is TrialState s && s.rescued.Count==3 && s.progress<4;
        internal void AssignCureStudy(Building_ResearchBench bench)
        {
            if(!StudyingPlague || !bench.Spawned)return;
            var options=new List<FloatMenuOption>();
            foreach(var p in bench.Map.mapPawns.FreeColonistsSpawned.Where(p=>p.IsColonistPlayerControlled &&
                !p.Downed && !p.WorkTypeIsDisabled(WorkTypeDefOf.Research) &&
                p.skills?.GetSkill(SkillDefOf.Intellectual).TotallyDisabled==false &&
                p.CanReserveAndReach(bench,PathEndMode.InteractionCell,Danger.Some)))
                options.Add(new FloatMenuOption(p.LabelShortCap,()=>p.jobs.TryTakeOrderedJob(
                    JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("RimRogue_StudySamples"),bench))));
            if(options.Count>0)Find.WindowStack.Add(new FloatMenu(options));
            else Messages.Message("No available researcher can use this bench.",MessageTypeDefOf.RejectInput,false);
        }
        internal void CureResearch(float amount)
        {
            if(Running("rpPlague") is not TrialState s || s.rescued.Count<3 || TrialTime(s)==0)return;
            s.curePoints+=amount;
            s.progress=3f+Math.Min(1f,s.curePoints/CureTarget(s));
        }
        private static void Infect(TrialState s,Pawn p)
        {
            if(s.afflicted.Contains(p))return;
            s.afflicted.Add(p);
            p.health.AddHediff(PlagueDef);
        }
        internal void OnRoyalPsycast(Pawn pawn,string key)
        {
            if(Running("rpPlague") is not TrialState s || pawn.IsQuestLodger())return;
            Infect(s,pawn);
            var illness=pawn.health.hediffSet.GetFirstHediffOfDef(PlagueDef);
            if(illness!=null)illness.Severity+=.035f;
        }
        private void TickPlague(TrialState s)
        {
            var people=Colonists();
            foreach(var p in s.afflicted.ToArray())
            {
                if(p==null || p.Dead || p.Destroyed)continue;
                var illness=p.health.hediffSet.GetFirstHediffOfDef(PlagueDef)??p.health.AddHediff(PlagueDef);
                illness.Severity+=(.95f+(float)s.scale*.35f)/(24f*44);
                if(!p.Spawned || p.Downed)continue;
                if(illness.Severity>=.4f && !p.InMentalState && Rand.Chance(illness.Severity>=.75f?.018f:.006f))
                    p.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.Wander_Psychotic,forced:true);
                foreach(var other in people)
                    if(other.Map==p.Map && !s.afflicted.Contains(other) && other.Position.InHorDistOf(p.Position,5f) &&
                        GenSight.LineOfSight(p.Position,other.Position,p.Map) && Rand.Chance(.08f))Infect(s,other);
            }
        }
        private static ThoughtDef PsychicThought(string name)=>DefDatabase<ThoughtDef>.GetNamedSilentFail("RimRogue_Echo"+name);
        private static void EchoMood(Pawn p,string name,float penalty)
        {
            var minds=p.needs?.mood?.thoughts.memories;
            var def=PsychicThought(name);
            if(minds==null || def==null || penalty<.5f)return;
            var thought=minds.GetFirstMemoryOfDef(def);
            if(thought==null)
            {
                thought=ThoughtMaker.MakeThought(def,0);
                minds.TryGainMemory(thought);
            }
            thought.age=0;
            thought.moodOffset=1-TrialWealth.Round(penalty);
        }
        private void ClearPsychicEffects(TrialState s)
        {
            if(s.id=="rpPlague")
                foreach(var p in s.afflicted)
                    if(p?.health?.hediffSet.GetFirstHediffOfDef(PlagueDef) is Hediff h)p.health.RemoveHediff(h);
            string[] names=s.id switch {
                "rpStorm"=>new[]{"Storm"},"rpLinked"=>new[]{"Break","Loss"},
                "rpCrown"=>new[]{"Crown"},"rpEmperor"=>new[]{"Drone"},_=>Array.Empty<string>()
            };
            foreach(var p in LinkedCrew())
            {
                if(s.id=="rpLinked")p.health.hediffSet.DirtyPainCache();
                foreach(string key in names)
                    if(PsychicThought(key) is ThoughtDef def)p.needs?.mood?.thoughts.memories.RemoveMemoriesOfDef(def);
            }
        }

        private void AddLinkedGuest(TrialState s,Map map)
        {
            var q=Quest.MakeRaw();
            q.name=Trial.Get(s.id).title;
            q.root=DefDatabase<QuestScriptDef>.GetNamed("RimRogue_TrialGuests");
            q.hidden=q.hiddenInUI=true;
            var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee,Faction.OfAncients,
                tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,developmentalStages:DevelopmentalStage.Adult));
            q.AddPart(new QuestPart_ExtraFaction {extraFaction=new ExtraFaction(Faction.OfAncients,ExtraFactionType.HomeFaction),
                affectedPawns=new List<Pawn>{p}});
            q.SetInitiallyAccepted();
            Find.QuestManager.Add(q);
            s.guestQuest=q;
            p.SetFaction(Faction.OfPlayer);
            TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(hero.Position,map,6),map);
            p.ChangePsylinkLevel(1,false);
        }
        internal static List<Pawn> LinkedCrew()=>People.Where(p=>!p.IsQuestLodger() ||
            Live?.Running("rpLinked")?.Guests?.Contains(p)==true).ToList();
        internal void LinkedShock(Pawn source,bool death)
        {
            if(Running("rpLinked")==null)return;
            foreach(var p in LinkedCrew())if(p!=source)EchoMood(p,death?"Loss":"Break",death?25f:10f);
        }
        private void UpdateLink(TrialState s)
        {
            var crew=LinkedCrew();
            s.painLinks.Clear();
            foreach(var p in crew)p.health.hediffSet.DirtyPainCache();
            var pain=crew.ToDictionary(p=>p,p=>p.health.hediffSet.PainTotal);
            foreach(var p in crew)
            {
                float peak=pain.Where(k=>k.Key!=p).Select(k=>k.Value).DefaultIfEmpty().Max();
                s.painLinks[p.thingIDNumber]=peak*(.22f+.15f*(float)s.scale);
                p.health.hediffSet.DirtyPainCache();
            }
        }
        private void RemoveCrown(TrialState s)
        {
            if(s.curse==null || s.curse.Destroyed)return;
            var p=s.curse.Wearer;
            if(p!=null)
            {
                p.outfits?.forcedHandler?.SetForced(s.curse,false);
                p.apparel.Remove(s.curse);
            }
            s.curse.holdingOwner?.Remove(s.curse);
            s.curse.Destroy();
            s.curse=null;
        }
        private bool PassCrown(TrialState s,Map map)
        {
            var candidates=Colonists().Where(CanBearCrown).OrderBy(p=>p.thingIDNumber==s.linkBaseline)
                .ThenBy(p=>p.Map!=map).ToList();
            if(candidates.Count==0)return false;
            RemoveCrown(s);
            var pawn=candidates[0];
            s.curse=(Apparel)ThingMaker.MakeThing(CrownDef);
            pawn.apparel.Wear(s.curse,true);
            if(s.curse.Wearer!=pawn)return false;
            pawn.outfits?.forcedHandler?.SetForced(s.curse,true);
            s.linkBaseline=pawn.thingIDNumber;
            Messages.Message(pawn.LabelShortCap+" now bears the crown of madness.",pawn,MessageTypeDefOf.ThreatBig,false);
            return true;
        }
        private void PsychicPressure(TrialState s)
        {
            var bearer=s.curse?.Wearer;
            bool storm=s.id=="rpStorm";
            float severity=storm?(15+12*(float)s.scale)*(3-s.progress)/3:Math.Min(35,5+2*(Now-s.start)/Day);
            var targets=Colonists().Where(p=>p.Spawned && !p.Downed).ToList();
            foreach(var p in targets)
            {
                if(storm)EchoMood(p,"Storm",severity*p.GetStatValue(StatDefOf.PsychicSensitivity));
                else if(bearer?.Map==p.Map && bearer!=p && p.Position.InHorDistOf(bearer.Position,14))EchoMood(p,"Crown",severity);
            }
            if(Now<s.nextWave)return;
            s.nextWave=Now+Day*(3-TrialWealth.Round(s.scale));
            var victim=storm?targets.Where(p=>p.GetStatValue(StatDefOf.PsychicSensitivity)>.01f).RandomElementWithFallback():bearer;
            if(victim?.Spawned==true && !victim.Downed && !victim.InMentalState)
                victim.mindState.mentalStateHandler.TryStartMentalState(storm?MentalStateDefOf.Wander_Psychotic:MentalStateDefOf.Berserk,forced:true,forceWake:true);
        }
    }
}
