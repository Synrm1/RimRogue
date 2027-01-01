using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // Per-world state. These names never go into the cross-life wallet.
        private HashSet<string> startingScience;
        private TechLevel startingTechnology;
        private static readonly int[] TechnologyValues={0,0,10,25,50,75,90,100};

        private void SaveScience()
        {
            Scribe_Collections.Look(ref startingScience,"legacyStartingResearch",LookMode.Value);
            Scribe_Values.Look(ref startingTechnology,"legacyStartingTechnology",TechLevel.Undefined);
        }

        private static TechLevel PlayerTechnology => Faction.OfPlayer?.def?.techLevel ?? TechLevel.Undefined;

        private void StartScience()
        {
            // StartedNewGame runs after scenario grants and ApplyPlayerStartingResearch.
            startingTechnology=PlayerTechnology;
            startingScience=new HashSet<string>();
            foreach(var project in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                if(project.IsFinished) startingScience.Add(project.defName);
        }

        private void LoadScience()
        {
            if(startingScience!=null)return;

            // A pre-update life has no snapshot. Reconstruct the vanilla starting
            // grants so research already earned during this life still counts.
            startingTechnology=PlayerTechnology;
            startingScience=new HashSet<string>();
            void Exclude(ResearchProjectDef project)
            {
                if(project==null || !startingScience.Add(project.defName) || project.prerequisites==null)return;
                foreach(var prerequisite in project.prerequisites) Exclude(prerequisite);
            }
            var tags=Faction.OfPlayer?.def?.startingResearchTags;
            if(tags!=null)
                foreach(var project in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                    if(tags.Any(project.HasTag)) Exclude(project);
            if(game.Scenario==null)return;
            var field=AccessTools.Field(typeof(ScenPart_StartingResearch),"project");
            foreach(var part in game.Scenario.AllParts.OfType<ScenPart_StartingResearch>())
                Exclude(field?.GetValue(part) as ResearchProjectDef);
        }

        private static int TechnologyIndex(TechLevel level) =>
            Math.Max(0,Math.Min(TechnologyValues.Length-1,(int)level));

        private double ScienceScore()
        {
            if(startingScience==null || Find.ResearchManager==null)return 0;
            // Read each distinct project once, regardless of how many times it
            // was finished or which mod supplied the work. Unspent research,
            // refunded projects and cost-free placeholders grant no credit.
            var counts=new int[TechnologyValues.Length];
            double cost=0;
            int finished=0;
            foreach(var project in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                float price=project.Cost;
                if(!(price>0) || float.IsInfinity(price) || startingScience.Contains(project.defName) || !project.IsFinished) continue;
                cost+=price;
                finished++;
                counts[TechnologyIndex(project.techLevel)]++;
            }

            // 100,000 points reaches 100% investment. Larger research trees
            // continue to contribute with diminishing returns.
            double investment=100*Math.Log(1+cost/10000d)/Math.Log(11);
            var technology=PlayerTechnology;
            int origin=TechnologyValues[TechnologyIndex(startingTechnology)];
            bool advanced=technology!=TechLevel.Undefined && technology!=startingTechnology;
            double tier=TechnologyValues[TechnologyIndex(technology)];
            if(!advanced)
            {
                // Fixed-tech factions earn the mean tier value of their four
                // highest projects. Missing entries count as zero.
                tier=0;
                int needed=4;
                for(int i=counts.Length-1;i>0 && needed>0;i--)
                {
                    int used=Math.Min(needed,counts[i]);
                    tier+=used*TechnologyValues[i]/4d;
                    needed-=used;
                }
            }
            double advancement=0.6*tier+0.4*Math.Max(0,tier-origin);
            scienceBreakdown=finished.ToString("N0")+" completed projects  ·  "+cost.ToString("N0")+" research points"+
                "\nFaction technology  "+startingTechnology+" → "+technology+
                "\n"+(advanced ? "Faction tier" : "Best four project tiers")+"  "+tier.ToString("0.#")+" / 100"+
                "\nResearch investment  "+investment.ToString("0.#")+"%  (60% weight)"+
                "\nTechnology and progress  "+advancement.ToString("0.#")+"%  (40% weight)";
            return 0.6*investment+0.4*advancement;
        }
    }
}
