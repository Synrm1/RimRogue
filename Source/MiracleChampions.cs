using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        internal IEnumerable<Pawn> ChampionTargets(Miracle power)
        {
            if(MissingExpansion(power)!=null)yield break;
            foreach(var pawn in Colonists())
            {
                switch(power)
                {
                    case Miracle.ImperialMandate:
                        if(ImperialAccess && Faction.OfEmpire.allowRoyalFavorRewards && pawn.royalty!=null)
                            yield return pawn;
                        break;
                    case Miracle.TheChosenOne:
                        if(pawn!=hero && pawn.skills!=null && (pawn.skills.skills.Any(s=>CanImprove(pawn,s)) ||
                            ChampionTraits(pawn).Any()))yield return pawn;
                        break;
                    case Miracle.Ascension:
                        if(pawn!=hero && CanAscend(pawn))yield return pawn;
                        break;
                }
            }
        }

        internal bool InvokeChampion(Miracle power,Pawn target)
        {
            if(power is Miracle.TheChosenOne or Miracle.Ascension or Miracle.ImperialMandate)
            {
                // A selection can become stale while the confirmation is open.
                if(target==null || !ChampionTargets(power).Contains(target))return false;
                if(power==Miracle.TheChosenOne)return RaiseChampion(target,3);
                if(power==Miracle.Ascension)return AscendCompanion(target);
                var empire=Faction.OfEmpire;
                var priorTitle=target.royalty.GetCurrentTitleInFaction(empire)?.def;
                int before=target.royalty.GetFavor(empire);
                target.royalty.GainFavor(empire,100);
                // Royalty can spend some of the award on a promotion immediately.
                return target.royalty.GetFavor(empire)>before || target.royalty.GetCurrentTitleInFaction(empire)?.def!=priorTitle;
            }
            if(power==Miracle.SacredArsenal)return GiftPersonaWeapons();
            bool changed=false;
            foreach(var pawn in Colonists())
            {
                if(power==Miracle.PerfectChildhood)
                {
                    var age=pawn.ageTracker;
                    if(!pawn.DevelopmentalStage.Child() || !age.canGainGrowthPoints || age.AtMaxGrowthTier)continue;
                    age.growthPoints=GrowthUtility.GrowthTiers.Last().pointsRequirement;
                    changed=true;
                    continue;
                }
                if(pawn==hero)continue;
                switch(power)
                {
                    case Miracle.BoundlessPotential:
                        if(pawn.skills==null)continue;
                        var choices=pawn.skills.skills.Where(s=>CanInspire(pawn,s)).ToList();
                        choices.Shuffle();
                        foreach(var skill in choices.Take(3))
                        {
                            skill.passion=Passion.Major;
                            changed=true;
                        }
                        break;
                    case Miracle.ChosenChampions:changed|=GiftTraits(pawn,1);break;
                    case Miracle.AgeOfHeroes:changed|=RaiseChampion(pawn,2);break;
                }
            }
            return changed;
        }

        private static bool CanInspire(Pawn pawn,SkillRecord skill) =>
            !skill.TotallyDisabled && skill.passion<Passion.Major &&
            pawn.story?.traits?.allTraits.Any(t=>!t.Suppressed && t.def.ConflictsWithPassion(skill.def))!=true &&
            pawn.genes?.GenesListForReading.Any(g=>g.Active && g.def.passionMod is PassionMod mod &&
                mod.skill==skill.def && mod.modType==PassionMod.PassionModType.DropAll)!=true;

        private static bool CanImprove(Pawn pawn,SkillRecord skill) =>
            !skill.TotallyDisabled && ((skill.Level<20 && skill.GetLevel(false)<20) || CanInspire(pawn,skill));

        private static bool RaiseChampion(Pawn pawn,int traits)
        {
            bool changed=GiftTraits(pawn,traits);
            if(pawn.skills==null)return changed;
            foreach(var skill in pawn.skills.skills)
            {
                if(skill.TotallyDisabled)continue;
                // Level reads include aptitude. Never lower levels earned with a skill uncapper.
                int next=Math.Min(20,20-skill.Aptitude);
                if(skill.Level<20 && skill.GetLevel(false)<next)
                {
                    skill.Level=next;
                    changed=true;
                }
                if(!CanInspire(pawn,skill))continue;
                skill.passion=Passion.Major;
                changed=true;
            }
            return changed;
        }

        // The regular shop's strongest benefits, plus the top movement, beauty and immunity
        // degrees. A positive purchase price alone does not rule out mixed-effect traits.
        private static IEnumerable<Option> ChampionTraits(Pawn pawn)
        {
            foreach(var def in DefDatabase<TraitDef>.AllDefs)
            {
                if((!Strong.Contains(def.defName) && def.defName is not ("SpeedOffset" or "Beauty" or "Immunity")) ||
                    Anomaly(def) || Filters.Blocked(def) || def.degreeDatas.NullOrEmpty())continue;
                var data=def.degreeDatas.OrderByDescending(d=>d.degree).First();
                if(TraitPrice(def,data)>0 && CompatibleGift(pawn,def,data.degree))
                    yield return new Option(def,"t",1,suffix:"/"+data.degree);
            }
        }

        private static bool CompatibleGift(Pawn pawn,TraitDef def,int degree)
        {
            var story=pawn.story;
            if(story?.traits==null || story.traits.allTraits.Any(t=>t.def==def || t.def.ConflictsWith(def) ||
                def.ConflictsWith(t.def)) || story.Childhood?.DisallowsTrait(def,degree)==true ||
                story.Adulthood?.DisallowsTrait(def,degree)==true || pawn.kindDef.disallowedTraits?.Contains(def)==true ||
                pawn.kindDef.disallowedTraitsWithDegree?.Any(t=>t.def==def && (t.degree==null || t.degree==degree))==true ||
                pawn.WorkTagIsDisabled(def.requiredWorkTags) || def.requiredWorkTypes?.Any(pawn.WorkTypeIsDisabled)==true ||
                pawn.skills?.skills.Any(s=>s.passion!=Passion.None && def.ConflictsWithPassion(s.def))==true)return false;
            return pawn.genes?.GenesListForReading.Any(g=>g.Active &&
                g.def.suppressedTraits?.Any(t=>t.def==def && t.degree==degree)==true)!=true;
        }

        private static bool GiftTraits(Pawn pawn,int count)
        {
            var pool=ChampionTraits(pawn).ToList();
            pool.Shuffle();
            int granted=0;
            foreach(var option in pool)
                if(TryVoidBlessing(pawn,option) && ++granted==count)break;
            return granted>0;
        }

        private static IEnumerable<Option> AscensionPool(Pawn pawn)
        {
            foreach(var option in AnomalyOptions())
            {
                if(option.defaultCost<=0 || Filters.Blocked(option.def))continue;
                if(option.def is AbilityDef ability && ability.defName!="VoidTerror" &&
                    pawn.abilities.GetAbility(ability,true)==null)yield return option;
                if(option.def is TraitDef trait && CompatibleGift(pawn,trait,int.Parse(option.key.Split('/')[2])))
                    yield return option;
            }
        }

        private static bool CanAscend(Pawn pawn)
        {
            var touch=DefDatabase<HediffDef>.GetNamedSilentFail("VoidTouched");
            return touch!=null && !Filters.Blocked(touch) && pawn.health!=null && pawn.abilities!=null &&
                !pawn.health.hediffSet.HasHediff(touch) && !pawn.abilities.AllAbilitiesForReading.Any(a=>a.def.defName=="VoidTerror") &&
                AscensionPool(pawn).Select(o=>o.def).Distinct().Take(3).Count()==3;
        }

        private static bool AscendCompanion(Pawn pawn)
        {
            var touch=AnomalyOptions().First(o=>o.def is HediffDef);
            if(!TryVoidBlessing(pawn,touch))return false;
            var pool=AscensionPool(pawn).ToList();
            pool.Shuffle();
            int granted=0;
            foreach(var option in pool)
                if(TryVoidBlessing(pawn,option) && ++granted==3)break;
            return true;
        }

        private static bool GiftPersonaWeapons()
        {
            // Base Royalty provides melee weapons. Include ranged personas and subclasses
            // from mods, with melee as the fallback when no suitable ranged gift exists.
            var weapons=DefDatabase<ThingDef>.AllDefs.Where(d=>d.IsWeapon && d.equipmentType==EquipmentType.Primary &&
                d.comps?.Any(c=>typeof(CompBladelinkWeapon).IsAssignableFrom(c.compClass))==true).ToList();
            bool changed=false;
            foreach(var pawn in Colonists())
            {
                if(pawn.skills==null || pawn.equipment==null || pawn.inventory==null ||
                    pawn.WorkTagIsDisabled(WorkTags.Violent) || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))continue;
                var shooting=pawn.skills.GetSkill(SkillDefOf.Shooting);
                var melee=pawn.skills.GetSkill(SkillDefOf.Melee);
                bool ranged=!shooting.TotallyDisabled && (melee.TotallyDisabled || shooting.Level>melee.Level) &&
                    !pawn.story.traits.HasTrait(TraitDefOf.Brawler);
                weapons.Shuffle();
                foreach(var def in weapons.OrderByDescending(d=>d.IsRangedWeapon==ranged))
                {
                    if(def.IsRangedWeapon ? shooting.TotallyDisabled : melee.TotallyDisabled)continue;
                    Thing gift=null;
                    try
                    {
                        gift=ShopCart.Make(def,def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null,
                            QualityUtility.GenerateQualityReward());
                        if(!EquipmentUtility.CanEquip(gift,pawn))continue;
                        // Do not unbind or replace the colonist's existing weapon.
                        if(!pawn.inventory.innerContainer.TryAdd(gift,false))continue;
                        changed=true;
                        break;
                    }
                    catch(Exception e)
                    {
                        Log.WarningOnce("[Rim Rogue] Could not give "+def.defName+" as a persona weapon. "+
                            e.GetBaseException().Message,def.shortHash+3744281);
                    }
                    finally
                    {
                        if(gift!=null && !gift.Destroyed && !gift.Spawned && gift.ParentHolder==null)gift.Destroy();
                    }
                }
            }
            return changed;
        }
    }
}
