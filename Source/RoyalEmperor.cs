using System;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static readonly string[] imperialPowers={"Stun","Burden","Invisibility"};

        // A cleared commander still counts when the last caravan leaves between two polls.
        internal void CheckEmperorExit(WarCamp camp)
        {
            var s=Running("rpEmperor");
            if(s==null || !s.warSites.Contains(camp.ID) || s.rescued.Contains(camp.ID) || TrialTime(s)==0)return;
            if(camp.rival is Pawn p && (p.Dead || p.IsPrisonerOfColony || p.Downed))CompleteSite(s,camp);
        }

        private void DeployCommander(TrialState s,WarCamp camp,int index)
        {
            var map=camp.Map;
            bool boss=index==3;
            if(camp.rival==null)
            {
                var member=map.mapPawns.AllPawnsSpawned.FirstOrDefault(p=>p.Faction==camp.Faction);
                var cell=CellFinder.RandomClosewalkCellNear(member?.Position??map.Center,map,6);
                var pawn=PawnGenerator.GeneratePawn(new PawnGenerationRequest(SpecialistKind("industrial"),camp.Faction,
                    tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,allowAddictions:false,
                    developmentalStages:DevelopmentalStage.Adult));
                SetSiteTitle(pawn,commanders[index].CapitalizeFirst());
                GenSpawn.Spawn(pawn,cell,map);
                camp.rival=pawn;
                EquipSpecialist("vanguard",pawn);
                if(boss)
                {
                    s.emperorStart=Now;
                    Gear(pawn,"Apparel_ArmorCataphractPrestige");
                    Gear(pawn,"Apparel_ArmorHelmetCataphractPrestige");
                    pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed("RimRogue_Sovereign"));
                    foreach(var parts in pawn.RaceProps.body.AllParts.Where(part=>part.def==BodyPartDefOf.Arm &&
                        !pawn.health.hediffSet.PartIsMissing(part)).ToList())
                        if(!pawn.health.hediffSet.HasDirectlyAddedPartFor(parts))
                            pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed("BionicArm"),parts);
                }
                // The first vanilla call creates the psylink at level one regardless of the requested amount.
                for(int level=pawn.GetPsylinkLevel();level<(boss?6:3);level++)
                    pawn.ChangePsylinkLevel(1,false);
                foreach(var name in imperialPowers.Concat(new[]{"BlindingPulse","VertigoPulse"}))
                {
                    var d=CombatCast(name);
                    if(d?.IsPsycast==true && pawn.abilities?.GetAbility(d)==null)pawn.abilities?.GainAbility(d);
                }
                LordMaker.MakeNewLord(camp.Faction,new LordJob_DefendBase(camp.Faction,cell,0),map,new[]{pawn});
                Find.LetterStack.ReceiveLetter(pawn.LabelShortCap,"Defeat the commander at this stronghold. Death, capture or incapacitation counts.",LetterDefOf.ThreatBig,pawn);
            }
        }

        private void TickCommander(TrialState s,WarCamp camp,int index)
        {
            if(camp.rival==null)DeployCommander(s,camp,index);
            var map=camp.Map;
            bool boss=index==3;
            var rival=camp.rival;
            if(rival.DeadOrDowned || rival.IsPrisonerOfColony)
            {CompleteSite(s,camp);return;}
            if(!rival.Spawned || rival.Map!=map)return;
            if(boss)
            {
                for(int i=0;i<3;i++)
                    if(s.rescued.Contains(s.warSites[i]) && CombatCast(imperialPowers[i]) is AbilityDef d &&
                        rival.abilities?.GetAbility(d)!=null)rival.abilities.RemoveAbility(d);
                var effect=rival.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed("RimRogue_Sovereign"));
                if(s.emperorStart<0)s.emperorStart=Now;
                int phase=(Now-s.emperorStart)/(GenDate.TicksPerHour*2)+1;
                float hp=rival.health.summaryHealth.SummaryHealthPercent;
                if(effect!=null)
                {
                    float stage=hp<.5f || phase>=3?.85f:hp<.8f || phase>=2?.45f:.1f;
                    if(stage>effect.Severity)
                    {
                        effect.Severity=stage;
                        rival.psychicEntropy?.RemoveAllEntropy();
                        rival.psychicEntropy?.OffsetPsyfocusDirectly(1f);
                        Messages.Message("The God Emperor · "+(stage>.8f?"Last stand":"Wrath"),rival,MessageTypeDefOf.ThreatBig,false);
                    }
                }
            }
            if(rival.CurJob?.ability!=null || rival.InMentalState || rival.stances.stunner.Stunned || rival.abilities==null)return;
            var target=map.mapPawns.FreeColonistsSpawned.Where(p=>!p.Downed && rival.HostileTo(p))
                .OrderBy(p=>p.Position.DistanceToSquared(rival.Position)).FirstOrDefault();
            if(target==null)return;
            rival.psychicEntropy?.OffsetPsyfocusDirectly(.06f);
            var spells=rival.abilities.AllAbilitiesForReading.OfType<Psycast>().Where(c=>c.def.IsPsycast &&
                (imperialPowers.Contains(c.def.defName) || c.def.defName is "BlindingPulse" or "VertigoPulse" ||
                    (c.def.modContentPack!=null && !c.def.modContentPack.IsOfficialMod && c.def.hostile))).ToList();
            spells.Shuffle();
            foreach(var cast in spells)
            {
                var aim=cast.def.defName=="Invisibility"?rival:target;
                if(!cast.CanCast || !cast.CanApplyPsycastTo(aim) || !cast.CanApplyOn(new LocalTargetInfo(aim)) ||
                    !cast.verb.CanHitTarget(aim) || !cast.verb.ValidateTarget(aim,false))continue;
                var job=cast.GetJob(aim,LocalTargetInfo.Invalid);
                if(job==null)continue;
                rival.jobs.StartJob(job,JobCondition.InterruptForced);
                break;
            }
        }

        private void EmperorAssault(TrialState s,Map map)
        {
            foreach(var pawn in Colonists())EchoMood(pawn,"Drone",(12+12*(float)s.scale)*pawn.GetStatValue(StatDefOf.PsychicSensitivity));
            if(Now<s.nextWave || TrialTime(s)==0)return;
            s.nextWave=Now+GenDate.TicksPerHour;
            var faction=s.warFactions.FirstOrDefault(WarHostile);
            if(faction==null || !CanRaid(map))return;
            s.raiders.RemoveAll(p=>p==null || p.Dead || p.MapHeld==null);
            int previous=s.raiders.Count;
            bool sent=LaunchWarRaid(s,map,faction,s.raidPoints*(.7f+.1f*s.wave),true);
            if(!sent && previous==s.raiders.Count)return;
            foreach(var pawn in s.raiders.Skip(previous).Where(p=>p.RaceProps.Humanlike && !p.DeadOrDowned))
                pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed("RimRogue_Thrall"));
            s.wave++;
            s.nextWave=Now+(6-TrialWealth.Round(2*s.scale))*Day;
        }
    }
}
