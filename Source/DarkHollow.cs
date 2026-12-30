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
    public sealed class StudyHollowing : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job,1,-1,null,errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(()=>RogueRun.Live?.Running("an113") is not TrialState s || s.bioStage!=job.count ||
                TargetThingA.TryGetComp<CompPowerTrader>()?.PowerOn==false);
            yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.InteractionCell);
            var work=Toils_General.Wait(GenDate.TicksPerHour*4,TargetIndex.A);
            work.AddPreTickIntervalAction(delta=>{
                var skill=job.count==0?SkillDefOf.Intellectual:SkillDefOf.Construction;
                var stat=job.count==0?StatDefOf.ResearchSpeed:StatDefOf.ConstructionSpeed;
                RogueRun.Live?.HollowWork(pawn,delta*Math.Max(.1f,pawn.GetStatValue(stat)));
                pawn.skills?.Learn(skill,delta*.05f);
            });
            yield return work;
        }
    }

    public sealed partial class RogueRun
    {
        private static float HollowTarget(TrialState s)=>GenDate.TicksPerHour*(s.bioStage==0 ? DarkCount(s.scale,8,24):DarkCount(s.scale,4,12));
        internal Gizmo HollowResearch(Building_ResearchBench bench)
        {
            var s=Running("an113");
            if(s==null || !bench.Spawned || bench.Map.uniqueID!=s.mapId || s.bioStage>1)return null;
            bool study=s.bioStage==0;
            var label=study?"Investigate hollowing":"Construct stabilizer";
            return new Command_Action {
                defaultLabel=label,defaultDesc=label+" for four hours. Repeat until complete. The finished device must be defended.",
                icon=bench.def.uiIcon,action=()=>{
                    var options=new List<FloatMenuOption>();
                    foreach(var p in bench.Map.mapPawns.FreeColonistsSpawned.Where(p=>p.IsColonistPlayerControlled && !p.Downed &&
                        !p.WorkTypeIsDisabled(study?WorkTypeDefOf.Research:WorkTypeDefOf.Construction) &&
                        p.skills?.GetSkill(study?SkillDefOf.Intellectual:SkillDefOf.Construction).TotallyDisabled==false &&
                        p.CanReserveAndReach(bench,PathEndMode.InteractionCell,Danger.Some)))
                        options.Add(new FloatMenuOption(p.LabelShortCap,()=>{
                            var job=JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("RimRogue_HollowStudy"),bench);
                            job.count=s.bioStage;p.jobs.TryTakeOrderedJob(job);
                        }));
                    if(options.Any())Find.WindowStack.Add(new FloatMenu(options));
                    else Messages.Message("No available worker can reach this bench.",MessageTypeDefOf.RejectInput,false);
                }
            };
        }
        internal void HollowWork(Pawn p,float amount)
        {
            if(Running("an113") is not TrialState s || s.bioStage>1 || p.Map?.uniqueID!=s.mapId)return;
            s.darkAmount+=amount;
            if(s.darkAmount<HollowTarget(s))return;
            if(s.bioStage==0)
            {
                s.darkAmount=0;s.bioStage=1;
                DarkLetter(s,"The pattern is clear. Select a research bench and assign a builder to construct the stabilizer.",p);
                return;
            }
            var device=DarkObject(p.Map,"RimRogue_Stabilizer");
            if(device==null)return;
            device.SetFaction(Faction.OfPlayer);
            s.factories.Add(device);s.bioStage=2;
            s.stageDue=Now+Day*DarkCount(s.scale,3,6);s.bioNext=Now;
            DarkLetter(s,"Defend the stabilizer until the transformation reverses. Its destruction will end the trial.",device);
        }
        private void HollowPulse(TrialState s,Map map)
        {
            var people=map.mapPawns.FreeColonistsSpawned.Where(CanHost).ToList();
            var next=people.Where(p=>!DarkAilment(p,"RimRogue_TrialHollow")).ToList();
            if(!next.Any())next=people;
            if(!next.TryRandomElement(out var target))return;
            if(!s.subjects.Contains(target))s.subjects.Add(target);
            foreach(var p in s.subjects.Where(DarkAlive))
            {
                var old=p.health.hediffSet.hediffs.FirstOrDefault(h=>h.def.defName=="RimRogue_TrialHollow");
                BioEffect(p,"RimRogue_TrialHollow",old==null?.15f:Math.Min(1f,old.Severity+.27f));
            }
            s.bioNext=Now+Day*DarkCount(s.scale,4,2);
            DarkLetter(s,target.LabelShortCap+" is hollowing. They still need food and sleep. Work, movement and consciousness decline as the symptoms spread. Use a research bench to investigate, then build a stabilizer.",target);
        }
        private void TickHollow(TrialState s,Map map,int dt)
        {
            if(s.bioStage<2)
            {
                if(Now>=s.bioNext)HollowPulse(s,map);
                return;
            }
            if(s.factories.FirstOrDefault()?.Spawned!=true){FinishTrial(s,false,"the stabilizer was destroyed");return;}
            if(Now>=s.bioNext && s.wave<3)
            {
                DarkWave(s,map,113,s.raidPoints*(.6f+.2f*s.wave));
                s.bioNext=Now+Day*DarkCount(s.scale,3,6)/3;
                var device=s.factories[0];
                foreach(var p in s.raiders.Where(p=>p?.Spawned==true && !p.DeadOrDowned && p.Map==map && p.CanReach(device,PathEndMode.Touch,Danger.Deadly)))
                    p.jobs?.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee,device),JobCondition.InterruptForced);
            }
            foreach(var p in s.subjects.Where(DarkAlive))
            {
                var h=p.health.hediffSet.hediffs.FirstOrDefault(x=>x.def.defName=="RimRogue_TrialHollow");
                if(h!=null)h.Severity=Math.Max(.01f,h.Severity-dt/(float)(Day*DarkCount(s.scale,3,6)));
            }
            if(Now>=s.stageDue && s.wave==3 && !DarkEnemies(s))s.progress=1;
        }
    }
}
