using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // The pursuers fight under a hostile faction with no permanent diplomatic effects.
        private bool RoyalAttack(TrialState s,Map map,PawnKindDef kind,float points,string label,int minimum=1)
        {
            if(kind==null || Faction.OfAncientsHostile==null || !RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))return false;
            var faction=Faction.OfAncientsHostile;
            int count=s.id=="rbDuel" ? 1 : Math.Max(minimum,TrialWealth.Round(points/Math.Max(90,kind.combatPower)));
            var attackers=new List<Pawn>();
            for(int i=0;i<count;i++)
            {
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,faction,tile:map.Tile,
                    forceGenerateNewPawn:true,canGeneratePawnRelations:false,mustBeCapableOfViolence:true));
                if(s.id is "rbHunters" or "rbSanctuary" or "rbDuel")
                {
                    Gear(p,"MeleeWeapon_LongSword");
                    Train(p,SkillDefOf.Melee,12+TrialWealth.Round(6*s.scale));
                }
                if(s.id=="rbHunters")
                {
                    Gear(p,"Apparel_ShieldBelt");
                    Gear(p,"Apparel_PsychicFoilHelmet");
                }
                if(s.id=="rbDuel")
                {
                    int level=3+TrialWealth.Round(3*s.scale);
                    if(p.GetPsylinkLevel()==0)p.ChangePsylinkLevel(1,false);
                    if(p.GetPsylinkLevel()<level)p.ChangePsylinkLevel(level-p.GetPsylinkLevel(),false);
                    EquipSpecialist("mindstorm",p);
                }
                TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(edge,map,7),map);
                attackers.Add(p);
            }
            LordMaker.MakeNewLord(faction,new LordJob_AssaultColony(faction,canKidnap:false,canSteal:false,
                canTimeoutOrFlee:s.id!="rbDuel"),map,attackers);
            s.raiders.AddRange(attackers);
            RememberRaid(attackers);
            RecordRaiders(attackers);
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,label+"  ·  "+count+" attackers.",LetterDefOf.ThreatBig,attackers);
            return true;
        }

        private static void PruneRoyalAttack(TrialState s,Map map)=>s.raiders.RemoveAll(p=>p==null || p.Dead || p.Downed ||
            p.MapHeld!=map || (!p.HostileTo(Faction.OfPlayer) && !p.InAggroMentalState));

        internal void BattleDamage(Pawn victim,DamageInfo damage)
        {
            var source=damage.Instigator;
            if(source?.Faction!=Faction.OfPlayer)return;
            if(Running("rbDuel") is TrialState duel && duel.raiders.Contains(victim))
            {
                if(source.thingIDNumber==duel.rbChampion)duel.fought=true;
                else duel.hurt=true;
            }
            if(Running("rbWarfare") is not TrialState battle || !battle.raiders.Contains(victim))return;
            if(source is Pawn caster && (caster.CurJob?.ability?.def?.IsPsycast==true ||
                (damage.Weapon==null && !damage.Def.isExplosive && !damage.Def.isRanged && damage.WeaponBodyPartGroup==null &&
                 caster.CurJob?.verbToUse?.IsMeleeAttack!=true)))return;
            battle.hurt=true;
        }

        internal void BattleCast(Pawn caster,Def power,LocalTargetInfo aim)
        {
            if(caster?.Faction!=Faction.OfPlayer)return;
            if(Running("rbInquisition") is TrialState scrutiny)scrutiny.rbPressure++;
            if(Running("rbWarfare") is TrialState warfare && warfare.raiders.Count>0 && caster.Map==TrialMap(warfare) && BattlePsycast(power))
            {
                float radius=power is AbilityDef ability ? ability.EffectRadius :
                    RoyalMindMods.Read(power,"radius") is float range ? range : 0f;
                if(warfare.raiders.Any(enemy=>enemy!=null && (enemy==aim.Thing || enemy.Spawned && enemy.Map==caster.Map &&
                    (power.defName=="Neuroquake" || aim.IsValid && enemy.Position.InHorDistOf(aim.Cell,radius)))))
                    warfare.fought=true;
            }
            if(Running("rbDuel") is TrialState duel && duel.raiders.Count>0 && caster.Map==TrialMap(duel) &&
                caster.CurJob?.targetA.Thing is Pawn target && (duel.raiders.Contains(target) || target.thingIDNumber==duel.rbChampion))
            {
                if(caster.thingIDNumber!=duel.rbChampion)duel.hurt=true;
            }
        }

        private void TickChallenge(TrialState s,Map map)
        {
            bool duel=s.id=="rbDuel", warfare=s.id=="rbWarfare";
            if(duel && s.rbChampion<0)
            {
                var choices=Champions(map).ToList();
                if(choices.Count==0){FinishTrial(s,false,"no eligible champion");return;}
                if(choices.Count==1)s.rbChampion=choices[0].thingIDNumber;
                else
                {
                    if(!Find.WindowStack.Windows.Any(w=>w is FloatMenu))
                        Find.WindowStack.Add(new FloatMenu(choices.Select(p=>new FloatMenuOption(
                            "Champion  ·  "+p.LabelShortCap,()=>s.rbChampion=p.thingIDNumber)).ToList()){forcePause=true});
                    return;
                }
            }
            var chosen=duel ? map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>p.thingIDNumber==s.rbChampion) : null;
            if(duel && (chosen==null || chosen.Downed)){FinishTrial(s,false,"champion defeated or absent");return;}
            if(s.hurt){FinishTrial(s,false,duel?"another defender intervened":"conventional attack");return;}
            if(s.wave==0)
            {
                if(Now<s.nextWave || TrialTime(s)==0)return;
                s.nextWave=Now+GenDate.TicksPerHour;
                var kind=duel ? PawnKindDefOf.Empire_Fighter_Janissary : SpecialistKind("shieldwall");
                string text=duel ? chosen.LabelShortCap+" must fight alone." : warfare ?
                    "Defeat the attackers with psycasts. Mind-controlled enemies may harm each other." :
                    "Witch hunters have arrived with psychic foil helmets and shield belts.";
                if(RoyalAttack(s,map,kind,s.raidPoints*(warfare?.7f:1f),text,warfare?3:1))s.wave=1;
                return;
            }
            if(duel && AttackersRemain(map,s))
            {
                CastInBattle(map,s);
                Pursue(s,map,chosen);
            }
            if(AttackersRemain(map,s))return;
            if((duel || warfare) && !s.fought){FinishTrial(s,false,duel?"champion did not fight":"no psycast used");return;}
            s.progress=1;
        }

        private static void Pursue(TrialState s,Map map,Thing target)
        {
            foreach(var p in s.raiders)
            {
                if(p==null || p.Map!=map || p.Dead || p.Downed || !p.HostileTo(Faction.OfPlayer) || p.InMentalState ||
                    p.stances.stunner.Stunned || p.CurJob?.ability!=null || p.CurJob?.targetA.Thing==target ||
                    !p.CanReach(target,PathEndMode.Touch,Danger.Deadly))continue;
                var job=JobMaker.MakeJob(JobDefOf.AttackMelee,target);
                job.expiryInterval=1000;
                job.maxNumMeleeAttacks=4;
                p.jobs.StartJob(job,JobCondition.InterruptForced);
            }
        }

        private static int PatrolDays(TrialState s)=>9-TrialWealth.Round(3*s.scale);

        private void TickInquisition(TrialState s,Map map)
        {
            if(TrialTime(s)==0)return;
            PruneRoyalAttack(s,map);
            if(Now>=s.nextWave)
            {
                bool ok=RoyalAttack(s,map,PawnKindDefOf.Empire_Fighter_Trooper,s.raidPoints*.65f,
                    "The Inquisition has dispatched another patrol.");
                s.nextWave=Now+(ok?PatrolDays(s)*Day:GenDate.TicksPerHour);
                if(ok)s.wave++;
            }
            int tier=s.rbThreshold+1;
            if(s.rbPressure<3*tier || Now<s.rbAttack)return;
            var kind=tier==1 ? PawnKindDefOf.Empire_Fighter_Trooper :
                tier==2 ? PawnKindDefOf.Empire_Fighter_Janissary : PawnKindDefOf.Empire_Fighter_Cataphract;
            string group=tier switch {1=>"patrol",2=>"investigators",3=>"execution squad",_=>"expeditionary army"};
            s.rbAttack=Now+GenDate.TicksPerHour;
            if(!RoyalAttack(s,map,kind,s.raidPoints*(tier==4 ? 2f : .35f+.35f*tier),"Psycasts have drawn an imperial "+group+"."))return;
            s.wave++;
            if(tier==4){s.rbThreshold=0;s.rbPressure-=12;}
            else s.rbThreshold=tier;
        }

        private static IntVec3 SanctuarySpot(Map map)
        {
            var tree=ThingDefOf.Plant_TreeAnima;
            var grass=ThingDefOf.Plant_GrassAnima;
            if(tree==null || grass==null)return IntVec3.Invalid;
            var origin=map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.Downed);
            if(origin==null)return IntVec3.Invalid;
            foreach(var cell in GenRadial.RadialCellsAround(origin.Position,55,true))
            {
                if(!cell.InBounds(map) || cell.Fogged(map) || cell.DistanceToSquared(origin.Position)<28*28 ||
                    cell.GetPlant(map)!=null || cell.Roofed(map) || !PlantUtility.CanEverPlantAt(tree,cell,map) ||
                    !origin.CanReach(cell,PathEndMode.Touch,Danger.Some))continue;
                if(GenRadial.RadialCellsAround(cell,7f,false).Where(c=>c.InBounds(map) && !c.Roofed(map) &&
                    c.GetEdifice(map)==null && PlantUtility.CanEverPlantAt(grass,c,map)).Take(70).Count()==70)return cell;
            }
            return IntVec3.Invalid;
        }

        private bool StartSanctuary(TrialState s,Map map)
        {
            var cell=SanctuarySpot(map);
            if(!cell.IsValid)return false;
            var tree=(Plant)GenSpawn.Spawn(ThingDefOf.Plant_TreeAnima,cell,map);
            tree.Growth=1f;
            s.rbTree=tree.thingIDNumber;
            s.nextWave=Now+3*Day;
            Find.LetterStack.ReceiveLetter("The Last Sanctuary","Guard this tree for "+s.duration+" days against three assaults. Grow "+
                s.goal+" anima grass at this tree and complete a linking ritual here. Grass consumed in the ritual still counts.",
                LetterDefOf.NeutralEvent,tree);
            return true;
        }

        internal void BattleGrass(Thing tree)
        {
            if(tree!=null && Running("rbSanctuary") is TrialState s && tree.thingIDNumber==s.rbTree)
                s.rbGrass++;
        }

        private static Thing RoyalTree(TrialState s)=>TrialMap(s)?.listerThings.ThingsOfDef(ThingDefOf.Plant_TreeAnima)
            .FirstOrDefault(p=>p.thingIDNumber==s.rbTree);

        private void TickSanctuary(TrialState s,Map map)
        {
            var tree=RoyalTree(s);
            if(tree==null){FinishTrial(s,false,"anima tree lost");return;}
            PruneRoyalAttack(s,map);
            if(s.wave<3 && Now>=s.nextWave && TrialTime(s)>0)
            {
                s.nextWave=Now+GenDate.TicksPerHour;
                if(RoyalAttack(s,map,SpecialistKind("shieldwall"),s.raidPoints*(.65f+s.wave*.2f),"Raiders are attacking the anima tree!"))
                {
                    s.wave++;
                    s.nextWave=s.start+(3+s.wave*(s.duration/3))*Day;
                }
            }
            Pursue(s,map,tree);
            if(TrialTime(s)==0 && s.fought && s.wave==3 && s.raiders.Count==0 && s.rbGrass>=s.goal)s.progress=s.goal;
        }

        private static void EndSanctuary(TrialState s)
        {
            // Only remove the extra tree when the player cancels or fails the contract.
            if(s.progress>=s.goal || RoyalTree(s) is not Thing tree)return;
            tree.DeSpawn();
            tree.Destroy();
        }
    }
}
