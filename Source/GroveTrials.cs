using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal static IEnumerable<Trial> GroveTrials()
        {
            const TrialGroup group=TrialGroup.Ideology;
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Common,"ig19","Roots of Faith","Plant a new Gauranlen tree from a seed. A pod will sprout if you lack a seed.",10,1,12);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Uncommon,"ig20","The Connection","Form a new Gauranlen bond and raise its connection strength to {0}%.",18,60,25,85);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Uncommon,"ig21","Children of Nature","Raise {0} new dryads from trees connected to colonists.",20,3,35,5);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Rare,"ig22","Gifts of the Forest","Have dryads produce {0} resources for the colony.",35,300,35,700);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Epic,"ig24","The Living Grove","Maintain 3 or more connected Gauranlen trees and {0} living dryads at once.",75,10,50,14);
            yield return new Trial(group,TrialRule.Survive,TrialTier.Legendary,"ig26","The World Tree","Protect a special Gauranlen tree for {1} days against three attacks, blight and fire. Defeat all attackers.",175,0,30,40);

            yield return new Trial(group,TrialRule.Deadline,TrialTier.Common,"ig27","Beyond Flesh","Install an artificial body part on a colonist.",10,1,15);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Uncommon,"ig28","Neural Awakening","Complete {0} neural supercharges.",18,10,25,25);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Uncommon,"ig29","The Perfect Sleep","Accumulate {0} nights of accelerated sleep. Each colonist needs four hours per night.",15,20,40,45);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Rare,"ig30","Rejuvenation","Complete {0} biosculpter age reversal cycles.",35,3,45,6);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Rare,"ig31","Biological Reconstruction","Heal {0} permanent injuries through biosculpter bioregeneration.",40,3,90,4);
            yield return new Trial(group,TrialRule.Quantity,TrialTier.Rare,"ig32","Mechanical Evolution","Install {0} artificial parts on colonists. Each installation site counts once per pawn.",35,8,40,14);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Epic,"ig33","Synthetic Society","Give every adult colonist at least {0} artificial body parts.",80,3,60,4);
            yield return new Trial(group,TrialRule.Hold,TrialTier.Legendary,"ig34","The Flesh Is Weak","For {0} days, keep every adult fitted with 5 artificial parts and neural supercharge them at least every 3 days.",150,30,60,40);
        }
    }

    internal sealed partial class TrialState
    {
        internal int worldTree=-1, groveSeason, groveRotUntil=-1, sleepDay=-1;
        internal Dictionary<int,int> groveTimes=new Dictionary<int,int>();
        internal void ExposeGrove()
        {
            if(id=="ig26")
            {
                Scribe_Values.Look(ref worldTree,"worldTree",-1);
                Scribe_Values.Look(ref groveSeason,"groveSeason");
                Scribe_Values.Look(ref groveRotUntil,"groveRotUntil",-1);
            }
            if(id is "ig29" or "ig34")
            {
                Scribe_Values.Look(ref sleepDay,"sleepDay",-1);
                Scribe_Collections.Look(ref groveTimes,"groveTimes",LookMode.Value,LookMode.Value);
                if(Scribe.mode==LoadSaveMode.PostLoadInit)groveTimes??=new Dictionary<int,int>();
            }
        }
    }

    public sealed partial class RogueRun
    {
        private string GroveRequirement(Trial t,Map map)
        {
            int target=TrialTarget(t);
            var crew=map.mapPawns.FreeColonistsSpawned.Where(p=>!p.Downed && !p.IsQuestLodger()).ToList();
            if(crew.Count==0)return "Requires an available colonist";
            switch(t.id)
            {
                case "ig19":case "ig20":case "ig21":case "ig22":case "ig24":case "ig26":
                    return TreeRequirement(t,map,crew,target);
                default:return AugmentRequirement(t,map,crew,target);
            }
        }

        private bool BeginGrove(TrialState s,Map map)
        {
            switch(s.id)
            {
                case "ig19":return ProvidePod(map);
                case "ig20":
                    s.recruits=Find.Maps.SelectMany(GroveTrees).Where(c=>c.Connected).Select(c=>c.parent.thingIDNumber).ToList();
                    break;
                case "ig26":return BeginWorldTree(s,map);
            }
            return true;
        }

        private void TickGrove(TrialState s,Map map)
        {
            switch(s.id)
            {
                case "ig20":
                    s.progress=Find.Maps.SelectMany(GroveTrees).Where(c=>ConnectedToColony(c) && !s.recruits.Contains(c.parent.thingIDNumber))
                        .Select(c=>c.ConnectionStrength*100f).DefaultIfEmpty(0f).Max();
                    break;
                case "ig24":
                    var trees=Find.Maps.SelectMany(GroveTrees).Where(ConnectedToColony).ToList();
                    s.progress=trees.Count>=3 ? trees.Sum(LivingDryads) : 0;
                    break;
                case "ig26":TickWorldTree(s,map);break;
                case "ig29":TrackSleep(s);break;
                case "ig33":case "ig34":CheckAdultImplants(s);break;
            }
        }

        private void EndGrove(TrialState s)
        {
            if(s.id=="ig26" && !s.fought && WorldTree(s) is Plant tree)
            {
                tree.DeSpawn();
                tree.Destroy();
            }
        }

        private string GroveDetail(TrialState s)
        {
            switch(s.id)
            {
                case "ig20":return "Only connections made after acceptance count.";
                case "ig21":return "New births count. Caste changes do not.";
                case "ig22":return "Production counts as soon as a dryad drops its goods.";
                case "ig24":
                    var trees=Find.Maps.SelectMany(GroveTrees).Where(ConnectedToColony).ToList();
                    return trees.Count+" connected trees  ·  "+trees.Sum(LivingDryads)+" dryads";
                case "ig26":return "Attacks  "+s.wave+" / 3  ·  "+s.raiders.Count+" attackers left"+
                    (s.groveRotUntil>Now ? "  ·  Clear blight in "+TrialClock(s.groveRotUntil-Now) : "");
                case "ig29":return "At most one night per colonist per 24 hours.";
                case "ig31":return "Only scars or missing parts actually restored by a cycle count.";
                case "ig33":case "ig34":
                    var adults=AdultResidents().ToList();
                    int goal=s.id=="ig34" ? 5 : s.goal;
                    return adults.Count(p=>ResidentReady(s,p,goal))+" / "+adults.Count+" adults ready";
                default:return null;
            }
        }
    }
}
