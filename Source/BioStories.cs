using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static void ClearBioEffect(Pawn p,string key)
        {
            if(DefDatabase<HediffDef>.GetNamedSilentFail(key) is HediffDef d && p.health.hediffSet.GetFirstHediffOfDef(d) is Hediff h)
                p.health.RemoveHediff(h);
        }
        private static void BioEffect(Pawn p,string key,float severity)
        {
            var d=DefDatabase<HediffDef>.GetNamed(key);
            var h=p.health.hediffSet.GetFirstHediffOfDef(d) ?? p.health.AddHediff(d);
            h.Severity=severity;
        }

        // Only reversible stat genes. Never write to the permanent upgrade ledger, alter
        // an inherited gene, or remove somebody else's newer copy of the same definition.
        private static void MutateColonists(TrialState s)
        {
            var options=DefDatabase<GeneDef>.AllDefs.Where(g=>g.geneClass==typeof(Gene) && g.biostatArc==0 && g.prerequisite==null &&
                g.passionMod==null && g.forcedTraits.NullOrEmpty() && g.suppressedTraits.NullOrEmpty() && g.abilities.NullOrEmpty() &&
                (!g.statOffsets.NullOrEmpty() || !g.statFactors.NullOrEmpty()) && !Filters.Astrogene(g) &&
                !DefDatabase<SkillDef>.AllDefs.Any(skill=>g.AptitudeFor(skill)!=0)).ToList();
            foreach(var p in People.ToList())
            {
                if(p.genes==null)continue;
                var pool=options.Where(g=>!p.genes.GenesListForReading.Any(old=>old.def==g || old.def.ConflictsWith(g) || g.ConflictsWith(old.def))).ToList();
                if(!pool.TryRandomElement(out var gene))continue;
                var added=p.genes.AddGene(gene,true);
                if(added!=null && p.genes.Xenogenes.Contains(added))s.mutations.Add(added);
            }
            s.wave++;
            Messages.Message("Mutation cycle "+s.wave+" · Temporary genes have changed.",MessageTypeDefOf.CautionInput,false);
        }

        private static void SpreadBioPollution(TrialState s,Map map,int intensity)
        {
            var grid=map.pollutionGrid;
            if(grid==null || !grid.AllPollutableCells.Where(c=>grid.CanPollute(c) && !grid.IsPolluted(c)).TryRandomElement(out var cell))return;
            int pumps=BioBuildings(map).Count(b=>b.TryGetComp<CompPollutionPump>()!=null);
            int size=TrialWealth.Round((60+180*s.scale)*intensity/(1d+pumps*.4d));
            PollutionUtility.GrowPollutionAt(cell,map,Math.Max(1,size));
            Messages.Message("Pollution outbreak · "+map.Parent.LabelCap,new TargetInfo(cell,map),MessageTypeDefOf.NegativeEvent,false);
        }

        private void BioSun(TrialState s,int n)
        {
            float days=Math.Min(1000,Math.Max(0,Now-s.bioLast))/(float)Day;
            s.bioLast=Now;
            foreach(var p in People.ToList())
            {
                bool sun=p.Spawned && !p.Position.Roofed(p.Map) && p.Map.skyManager.CurSkyGlow>.55f;
                if(n==47)
                {
                    if(sun)
                    {
                        if(!s.exposedPawns.Contains(p))s.exposedPawns.Add(p);
                        BioEffect(p,"RimRogue_SunWeakness",1f);
                    }
                    else ClearBioEffect(p,"RimRogue_SunWeakness");
                }
                else if(sun)
                {
                    float resistance=p.GetStatValue(StatDefOf.ToxicEnvironmentResistance);
                    if(resistance<1f)HealthUtility.AdjustSeverity(p,HediffDefOf.ToxicBuildup,days*(float)(2.5+s.scale)*(1-resistance));
                }
            }
        }

        private void Uprising(TrialState s,Map map)
        {
            if(s.progress>=s.goal)return;
            var team=BioMechs(map);
            if(team.Count==0){FinishTrial(s,false,"the entire network was lost");return;}
            if(Now<s.bioNext)return;
            var faction=FinderMechFaction();
            // Escalate against the original network size, even as the workforce shrinks.
            if(s.bioBaseline==0)s.bioBaseline=team.Count;
            int count=Math.Min(team.Count,Math.Max(1,TrialWealth.Round(s.bioBaseline*(.12+.1*s.scale)))+s.wave);
            s.wave++;
            foreach(var mech in team.InRandomOrder().Take(count))
            {
                var controller=MechanitorUtility.GetOverseer(mech);
                if(controller==null)continue;
                s.rebels.Add(mech);
                s.milestones.Add("owner/"+mech.thingIDNumber+"/"+controller.thingIDNumber);
                controller.relations.RemoveDirectRelation(PawnRelationDefOf.Overseer,mech);
                mech.SetFaction(faction);
                LordMaker.MakeNewLord(faction,new LordJob_AssaultColony(faction,canTimeoutOrFlee:false),map,new[]{mech});
                Find.LetterStack.ReceiveLetter("Machine uprising",mech.LabelCap+" has turned hostile. Destroy the remaining transmitters.",LetterDefOf.ThreatBig,mech);
            }
            s.bioNext=Now+BioInterval(s)*Day;
        }
        private static void RestoreBioMechs(TrialState s)
        {
            foreach(var p in s.rebels.Where(p=>p?.Spawned==true && !p.Dead && p.Faction==Find.FactionManager.OfMechanoids))
            {
                var owner=MechOwners().FirstOrDefault(o=>s.milestones.Contains("owner/"+p.thingIDNumber+"/"+o.thingIDNumber));
                p.SetFaction(Faction.OfPlayer);
                if(owner!=null && MechanitorUtility.GetOverseer(p)==null)owner.relations.AddDirectRelation(PawnRelationDefOf.Overseer,p);
            }
        }

        private void TickBioStory(TrialState s,Map map,int n)
        {
            switch(n)
            {
                case 47:case 78:BioSun(s,n);break;
                case 57:case 84:
                    if(Now>=s.bioNext)
                    {
                        foreach(var home in Find.Maps.Where(m=>m.IsPlayerHome && (n==84 || m==map)).ToList())
                            SpreadBioPollution(s,home,n==57 ? 5 : 3);
                        s.bioNext=Now+(n==57 ? BioInterval(s) : 2)*Day;
                    }
                    if(n==57 && map.pollutionGrid.TotalPollutionPercent>.5f)FinishTrial(s,false,"pollution exceeded 50%");
                    break;
                case 75:
                    if(s.wave==0 || Now>=s.bioNext && TrialTime(s)>0)
                    {
                        MutateColonists(s);
                        s.bioNext=Now+5*Day;
                    }
                    break;
                case 76:Uprising(s,map);break;
                case 77:
                    foreach(var p in People.ToList())
                    {
                        if(!s.exposedPawns.Contains(p))s.exposedPawns.Add(p);
                        if(s.progress>=3)ClearBioEffect(p,"RimRogue_GenePlague");
                        else BioEffect(p,"RimRogue_GenePlague",Math.Min(1,.1f+(Now-s.start)/(Day*(float)(45-15*s.scale))));
                    }
                    if(s.progress>=3 && !s.fought)
                    {
                        s.fought=true;
                        Messages.Message("Cure synthesized. Quarantine remains until day 60.",MessageTypeDefOf.PositiveEvent,false);
                    }
                    break;
                case 80:
                    if(s.wave>s.warSites.Count && !AttackersRemain(map,s))
                    {
                        if(OpenBioSites(s,map,n))s.raiders.Clear();
                    }
                    if(s.wave<s.goal && s.wave==s.warSites.Count && Now>=s.bioNext && SendBioWave(s,map,n))
                        s.bioNext=Now+BioInterval(s)*Day;
                    break;
                case 82:
                    if(s.wave<s.goal && Now>=s.bioNext && SendBioWave(s,map,n))s.bioNext=Now+10*Day;
                    if(s.wave==s.goal && s.bioStage==0 && !AttackersRemain(map,s) && OpenBioSites(s,map,n))s.bioStage=1;
                    break;
                case 85:
                    if(Now>=s.bioNext && s.progress<s.goal && SendBioWave(s,map,n))
                        s.bioNext=Now+(BioInterval(s)+3)*Day;
                    break;
                case 86:MechanicalGod(s,map);break;
            }
        }

        private void MechanicalGod(TrialState s,Map map)
        {
            if(s.bioStage==3)return;
            if(s.bioStage==2)
            {
                s.factories.RemoveAll(t=>t?.Spawned!=true);
                if(s.factories.Count==0)
                {
                    if(!AttackersRemain(map,s) && OpenBioSites(s,map,86)){s.progress=3;s.bioStage=3;}
                    return;
                }
                if(Now>=s.bioNext)
                {
                    foreach(var factory in s.factories)SendBioWave(s,map,86,factory.Position);
                    s.bioNext=Now+BioInterval(s)*Day;
                }
                return;
            }
            if(AttackersRemain(map,s))return;
            s.raiders.Clear();
            if(s.bioStage==0)
            {
                if(s.wave<2+TrialWealth.Round(s.scale))
                {
                    if(Now>=s.bioNext && SendBioWave(s,map,86))s.bioNext=Now+2*Day;
                    return;
                }
                s.bioStage=1;
                if(!SendBioWave(s,map,86)){s.bioStage=0;return;}
                s.progress=1;
                BioCondition(s,map,DefDatabase<GameConditionDef>.GetNamedSilentFail("SolarFlare"),2*Day);
                return;
            }
            EndConditions(s);
            s.conditions.Clear();
            for(int i=0;i<2+TrialWealth.Round(2*s.scale);i++)
            {
                if(!RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))continue;
                var cell=CellFinder.RandomClosewalkCellNear(edge,map,15);
                if(!cell.Standable(map) || cell.GetEdifice(map)!=null)continue;
                var factory=GenSpawn.Spawn(FleetDef("BioFactory"),cell,map);
                factory.SetFaction(FinderMechFaction());
                s.factories.Add(factory);
            }
            if(s.factories.Count==0)return;
            s.bioStage=2;s.progress=2;s.bioNext=Now+Day;
            Find.LetterStack.ReceiveLetter("Hostile mechanoid factories","Destroy the marked factories. They start deploying reinforcements tomorrow.",
                LetterDefOf.ThreatBig,new LookTargets(s.factories));
        }
    }
}
