using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal static IEnumerable<Trial> CrusadeTrials()
        {
            const TrialGroup g=TrialGroup.Ideology;
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"ic18","The Grand Basilica","Build the supplied basilica plan and protect its altar against three waves of desecrators.",150,3,45);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"ic57","Relic Hunters","Recover the sacred relic from the marked ancient complex and bring it to a home map.",45,1,25);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"ic59","Guardians of the Faith","Keep the entrusted relic in this settlement and repel three waves of thieves.",85,3,20);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"ic60","The Inquisition","Defeat a raid of armored zealots with incendiary weapons and heavy melee gear.",85,1,10);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"ic62","War of Beliefs","Clear three marked strongholds and defeat the high priest at the final fortress.",175,3,45);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"ic68","The Wandering Faith","Carry the relic to three sacred sites. Stay three days at each, defeat the hunters and return the relic home.",325,4,60);
        }
    }

    internal sealed partial class TrialState
    {
        internal Thing sacredObject;
        internal IntVec3 basilicaCenter=IntVec3.Invalid;
        internal void ExposeCrusade()
        {
            if(id is "ic57" or "ic62" or "ic68")ExposeWar();
            if(id=="ic18")Scribe_Values.Look(ref basilicaCenter,"basilicaCenter",IntVec3.Invalid);
            Scribe_References.Look(ref sacredObject,"sacredObject");
        }
    }

    public sealed partial class RogueRun
    {
        private static ThingDef HolyObject(string id)=>DefDatabase<ThingDef>.GetNamedSilentFail(
            id=="ic18"?"RimRogue_BasilicaStone":"RimRogue_SacredRelic");
        private string CrusadeRequirement(Trial t,Map map)
        {
            if(!RaidsEnabled || map.Tile.Layer!=Find.WorldGrid.Surface)return "Requires surface combat";
            if(Faction.OfAncientsHostile==null || SpecialistKind("industrial")==null || SpecialistKind("shieldwall")==null)
                return "No eligible attackers";
            var team=map.mapPawns.FreeColonistsSpawned.Where(p=>!p.DeadOrDowned && !p.IsQuestLodger() &&
                p.health.capacities.CapableOf(PawnCapacityDefOf.Moving)).ToList();
            if(!team.Any(p=>!p.WorkTagIsDisabled(WorkTags.Violent)))return "Needs an able defender";
            if(t.id is "ic18" or "ic57" or "ic59" or "ic68")
            {
                if(HolyObject(t.id)==null)return "Missing trial artifact";
                if(!team.Any(p=>p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)))
                    return "Requires a colonist able to carry the artifact";
            }
            if(t.id is "ic18" or "ic59" or "ic60")
            {
                if(!RCellFinder.TryFindRandomPawnEntryCell(out _,map,0))return "No raid entry point";
                if(t.id=="ic18")return BasilicaRequirement(map,team);
                if(t.id=="ic60" && CombatGear("firestorm").Concat(CombatGear("shieldwall"))
                    .Any(id=>DefDatabase<ThingDef>.GetNamedSilentFail(id)==null))return "Missing incendiary or melee equipment";
                return null;
            }
            if(WarCampDef==null)return "Missing expedition sites";
            if(t.id=="ic57")
            {
                if(SitePartDefOf.AncientComplex==null || LayoutDefOf.AncientComplex_Loot==null || Faction.OfAncients==null)
                    return "No ancient complexes";
            }
            else if(SitePartDefOf.BanditCamp==null || !WarForces(map).Any(WarCampFaction))
                return "No hostile stronghold faction";
            int count=t.id=="ic57" ? 1 : 3;
            return RecoveryTiles(map,count).Count<count ? "Not enough reachable sites" : null;
        }

        private bool BeginCrusade(TrialState s,Map map)
        {
            if(s.id=="ic60")return CrusadeWave(s,map);
            if(s.id is "ic18" or "ic59" or "ic68")
            {
                var host=map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.DeadOrDowned && !p.IsQuestLodger());
                if(host==null)return false;
                s.sacredObject=ThingMaker.MakeThing(HolyObject(s.id));
                if(s.id=="ic18")s.sacredObject.SetFaction(Faction.OfPlayer);
                var parcel=s.id=="ic18" ? s.sacredObject.TryMakeMinified() : s.sacredObject;
                if(parcel==null || !GenPlace.TryPlaceThing(parcel,host.Position,map,ThingPlaceMode.Near))return false;
                TrialArrivals.Land(parcel.Position,map);
                string text;
                if(s.id=="ic18")
                {
                    int side=BasilicaRadius(s)*2+1;
                    text="Install this altar on open ground. Select it to place the "+side+" × "+side+" basilica plan. Once construction finishes, defend the altar against three attacks. Restore missing sections before the deadline.";
                }
                else if(s.id=="ic59")
                {
                    text="Keep the sacred relic on this map. The first thieves arrive tomorrow. Moving the relic into storage is safe, but taking it off the map or letting the thieves escape with it fails the trial.";
                    s.nextWave=Now+Day;
                }
                else text="Bring this relic to each of the three marked pilgrimage sites in any order. Keep the relic and a colonist there for three consecutive days, repel the hunters, then return to your original home tile. Gravships are welcome.";
                Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,text,LetterDefOf.NeutralEvent,parcel);
            }
            return s.id is "ic18" or "ic59" || OpenHolySites(s,map);
        }

        private void TickCrusade(TrialState s,Map map)
        {
            if(!RaidsEnabled){FinishTrial(s,false,"raids disabled");return;}
            if(s.id is "ic57" or "ic62" or "ic68"){VisitHolySites(s);return;}
            if(map==null || !map.IsPlayerHome){FinishTrial(s,false,"settlement lost");return;}
            if(s.id=="ic59" && (s.sacredObject==null || s.sacredObject.Destroyed || s.sacredObject.MapHeld!=map))
            {FinishTrial(s,false,"the sacred relic was lost");return;}
            if(s.id=="ic18" && !CheckBasilica(s,map))return;
            PruneRoyalAttack(s,map);
            if(s.raiders.Count>0)
            {
                if(s.id=="ic59")StealRelic(s,map);
                if(s.id=="ic18")Pursue(s,map,s.sacredObject);
                return;
            }
            s.progress=s.wave;
            if(s.wave>=s.goal || s.nextWave>Now || TrialTime(s)==0)return;
            if(!CrusadeWave(s,map))s.nextWave=Now+GenDate.TicksPerHour;
        }

        private bool CrusadeWave(TrialState s,Map map)
        {
            string warning=s.id switch{
                "ic18"=>"Desecrators have come to tear down the altar.",
                "ic59"=>"Thieves are approaching the sacred relic.",
                _=>"Incendiary zealots and armored swordsmen are attacking."
            };
            bool melee=s.id=="ic18";
            if(!RoyalAttack(s,map,SpecialistKind(melee?"shieldwall":"industrial"),
                WavePoints(s.raidPoints,s.wave)*(s.id=="ic60"?0.9f:0.75f),warning,2))return false;
            s.wave++;
            s.nextWave=Now+(s.id=="ic59"?4:2)*Day;
            if(s.id=="ic60")
            {
                for(int i=0;i<s.raiders.Count;i++)
                {
                    var p=s.raiders[i];
                    if(i%2==0)
                    {
                        Gear(p,i%4==0?"Gun_IncendiaryLauncher":"Weapon_GrenadeMolotov");
                        Train(p,SkillDefOf.Shooting,9+TrialWealth.Round(6*s.scale));
                    }
                    else
                    {
                        Gear(p,"Apparel_PowerArmor");
                        Gear(p,"Apparel_PowerArmorHelmet");
                        Gear(p,"MeleeWeapon_LongSword");
                        Gear(p,"Apparel_ShieldBelt");
                        Train(p,SkillDefOf.Melee,11+TrialWealth.Round(6*s.scale));
                    }
                }
            }
            return true;
        }

        private static void StealRelic(TrialState s,Map map)
        {
            var item=s.sacredObject;
            if(!item.Spawned || s.raiders.Any(p=>p.CurJob?.def==JobDefOf.Steal && p.CurJob.targetA.Thing==item))return;
            foreach(var thief in s.raiders.OrderBy(p=>p.Position.DistanceToSquared(item.Position)))
            {
                if(!thief.Spawned || thief.InMentalState || thief.stances.stunner.Stunned ||
                   !thief.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) ||
                   !thief.CanReserveAndReach(item,PathEndMode.ClosestTouch,Danger.Deadly) ||
                   !RCellFinder.TryFindBestExitSpot(thief,out var exit,TraverseMode.ByPawn,true))continue;
                var job=JobMaker.MakeJob(JobDefOf.Steal,item,exit);
                job.count=1;
                thief.jobs.StartJob(job,JobCondition.InterruptForced);
                break;
            }
        }

        private void EndCrusade(TrialState s)
        {
            if(s.sacredObject!=null && !s.sacredObject.Destroyed)
            {
                if(s.sacredObject.ParentHolder is MinifiedThing box)box.Destroy();
                else s.sacredObject.Destroy();
            }
            EndWar(s);
        }

        private string CrusadeDetail(TrialState s)
        {
            if(s.id=="ic18" && s.holdSince<0)return "Install the altar and select Plan basilica";
            if(s.id=="ic57")return s.sacredObject==null ? "Find the relic in the marked complex" : "Return the relic to a home map";
            if(s.id=="ic62")return "Strongholds remaining  ·  "+string.Join(", ",s.warSites.Where(id=>!s.rescued.Contains(id))
                .Select(id=>WarSite(id)?.Tile.tileId.ToString()??"?"));
            if(s.id=="ic68")return PilgrimageDetail(s);
            if(s.raiders.Count>0)return "Wave "+s.wave+"  ·  "+s.raiders.Count+" attackers remain";
            if(s.id=="ic18" && s.wave==s.goal)return "Restore the basilica";
            return "Next wave in "+TrialClock(s.nextWave-Now);
        }
    }
}
