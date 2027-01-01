using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // A life-local snapshot separates inherited strengths from progress made here.
        // Names remain usable if a skill mod is temporarily disabled.
        private Dictionary<string,int> arrivalSkills;
        private int arrivalEnhancements;

        private void SaveColonistDevelopment()
        {
            Scribe_Collections.Look(ref arrivalSkills,"legacyArrivalSkills",LookMode.Value,LookMode.Value);
            Scribe_Values.Look(ref arrivalEnhancements,"legacyArrivalEnhancements");
        }

        private void StartColonistDevelopment()
        {
            arrivalSkills=new Dictionary<string,int>();
            arrivalEnhancements=0;
            if(life<=1 || hero==null)return;
            if(hero.skills!=null)
                foreach(var skill in hero.skills.skills)
                    if(skill?.def!=null)arrivalSkills[skill.def.defName]=DevelopmentLevel(skill);
            arrivalEnhancements=EnhancementValue(hero);
        }

        // Some uncappers raise the stored level while leaving the UI getter capped.
        private static int DevelopmentLevel(SkillRecord skill) =>
            Math.Max(0,Math.Max(skill.Level,skill.levelInt+skill.Aptitude));

        private static double Proficiency(int level) => level<=20 ? level/20d :
            1d+.25d*(level-20)/level;

        private static int EnhancementValue(Pawn pawn)
        {
            if(pawn.health?.hediffSet==null)return 0;
            int value=0;
            foreach(var h in pawn.health.hediffSet.hediffs)
            {
                var def=h.def;
                if(def.isBad)continue;
                var part=def.addedPartProps;
                if(part!=null)
                {
                    if(!part.betterThanNatural && part.partEfficiency<=1f)continue;
                }
                else if(!(h is Hediff_Implant) && !def.countsAsAddedPartOrImplant)continue;
                value+=def.spawnThingOnRemoved?.techLevel==TechLevel.Archotech || part?.partEfficiency>=1.5f ? 2 : 1;
            }
            return value;
        }

        private double DevelopmentHealth(Pawn pawn)
        {
            var set=pawn.health?.hediffSet;
            if(set==null)return 0;
            double health=pawn.health.summaryHealth.SummaryHealthPercent;
            // Some stable disabilities barely affect summary health. Count a missing
            // branch once, and never include fingers hidden beneath a replacement arm.
            foreach(var missing in set.GetMissingPartsCommonAncestors())
                if(missing.Part!=null && !set.PartOrAnyAncestorHasDirectlyAddedParts(missing.Part))
                    health-=Math.Min(.2,.02+missing.Part.coverageAbsWithChildren);
            foreach(var h in set.hediffs)
                if(h.def.isBad && h.def.chronic && h.Visible)health-=.08;
            double enhancements=EnhancementValue(pawn);
            if(pawn==hero)enhancements-=.5*Math.Min(enhancements,arrivalEnhancements);
            return Math.Max(0,health)*(.8+.2*(1-Math.Exp(-enhancements/3))/(1-Math.Exp(-2d)));
        }

        // Called by the daily colony sampler. Children contribute to the population
        // and wellbeing measures without being expected to fill adult professions.
        private double ColonistScore(List<Pawn> people)
        {
            if(arrivalSkills==null)StartColonistDevelopment(); // Saves predating this feature.
            int count=0,workers=0,moodCount=0;
            double health=0,mood=0,proficiency=0;
            var professions=new Dictionary<SkillDef,double>();
            foreach(var pawn in people)
            {
                if(pawn==null || pawn.Dead)continue;
                count++;
                health+=DevelopmentHealth(pawn);
                if(pawn.needs?.mood!=null)
                {
                    mood+=pawn.needs.mood.CurLevel;
                    moodCount++;
                }
                if(!pawn.DevelopmentalStage.Adult() || pawn.skills==null)continue;
                workers++;
                foreach(var skill in pawn.skills.skills.Where(s=>s?.def!=null && !s.TotallyDisabled)
                    .OrderByDescending(DevelopmentLevel).Take(3))
                {
                    int level=DevelopmentLevel(skill);
                    int inherited=pawn==hero && arrivalSkills.TryGetValue(skill.def.defName,out int prior)
                        ? Math.Min(prior,level) : 0;
                    proficiency+=Proficiency(level)-.5*Proficiency(inherited);
                    double coverage=Math.Min(12,level)/12d-.5*Math.Min(12,inherited)/12d;
                    if(!professions.TryGetValue(skill.def,out double best) || coverage>best)
                        professions[skill.def]=coverage;
                }
            }
            if(count==0)
            {
                colonistBreakdown="No surviving free colonists.";
                return 0;
            }
            // Use a fixed number of specialties so adding skill definitions never
            // increases the amount of work a colony needs for full coverage.
            double diversity=professions.Values.OrderByDescending(v=>v).Take(8).Sum()/8;
            double population=(1-Math.Exp(-count/8d))/(1-Math.Exp(-20/8d));
            double skills=35*proficiency/(3*Math.Max(1,workers)), size=20*population;
            double wellness=15*health/count, happiness=15*(moodCount==0 ? .5 : mood/moodCount);
            colonistBreakdown="Skills   "+skills.ToString("0.0")+" / 35   ·   Best three per adult"+
                "\nPopulation   "+size.ToString("0.0")+" / 20   ·   "+count+(count==1 ? " free colonist" : " free colonists")+
                "\nHealth and implants   "+wellness.ToString("0.0")+" / 15"+
                "\nHappiness   "+happiness.ToString("0.0")+" / 15"+
                "\nProfessional diversity   "+(15*diversity).ToString("0.0")+" / 15   ·   Eight specialties at level 12";
            return skills+size+wellness+happiness+15*diversity;
        }
    }
}
