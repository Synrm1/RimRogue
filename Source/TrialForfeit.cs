using System;
using System.Linq;
using Verse;

namespace RimRogue
{
    // Each abandoned trial occupies its own slot until its original timer expires.
    internal sealed class TrialForfeit : IExposable
    {
        internal TrialTier tier;
        internal int until;
        internal static (int days,int rpPercent,int mpPercent) Terms(TrialTier tier) => tier switch {
            TrialTier.Common    => ( 1, 0, 0),
            TrialTier.Uncommon  => ( 3, 2, 0),
            TrialTier.Rare      => ( 5, 5, 0),
            TrialTier.Epic      => (10,10,10),
            TrialTier.Legendary => (15,20,25),
            TrialTier.Mythical  => (30,30,50),
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public TrialForfeit() {}
        public void ExposeData()
        {
            Scribe_Values.Look(ref tier,"tier");
            Scribe_Values.Look(ref until,"until");
        }
    }

    public sealed partial class RogueRun
    {
        internal int LockedQuestSlots => board.forfeits.Count(f=>f.until>Now);
        private int FirstUnlock => board.forfeits.Where(f=>f.until>Now).Min(f=>f.until)-Now;

        // A weaker penalty can resume if it outlasts a stronger one.
        private TrialForfeit StrongestForfeit
        {
            get
            {
                TrialForfeit strongest=null;
                foreach(var f in board.forfeits)
                {
                    if(f.until<=Now || TrialForfeit.Terms(f.tier).mpPercent==0)continue;
                    if(strongest==null || f.tier>strongest.tier || f.tier==strongest.tier && f.until>strongest.until)
                        strongest=f;
                }
                return strongest;
            }
        }
        private int TrialCut => StrongestForfeit is TrialForfeit f ? TrialForfeit.Terms(f.tier).mpPercent : 0;

        private int ForfeitCost(int percent) => Math.Min(wallet.rp,Trial.Reward(MP,percent));

        internal string ForfeitTerms(TrialTier tier,bool exact)
        {
            var (days,rp,cut)=TrialForfeit.Terms(tier);
            string text="One quest slot locks for "+days+(days==1 ? " day." : " days.");
            if(rp>0)text+=exact ? "\nLose "+ForfeitCost(rp)+" RP ("+rp+"% of maximum RP, limited to your balance)." :
                "\nLose "+rp+"% of maximum RP, limited to your balance.";
            if(cut>0)text+="\nEarn "+cut+"% less permanent MP from trials for "+days+" days. Only the strongest reduction applies.";
            return text;
        }

        internal string TrialCutNotice()
        {
            var f=StrongestForfeit;
            return f==null ? "" : "−"+TrialForfeit.Terms(f.tier).mpPercent+"% permanent MP from trials for "+TrialClock(f.until-Now);
        }

        internal string LockedSlotSummary()
        {
            int count=LockedQuestSlots;
            string label=count+(count==1 ? " slot locked" : " slots locked")+"  ·  Next unlock in "+TrialClock(FirstUnlock);
            string cut=TrialCutNotice();
            return cut=="" ? label : label+"  ·  "+cut;
        }

        internal string LockedSlotDetails()
        {
            var rows=board.forfeits.Where(f=>f.until>Now).OrderBy(f=>f.until).Select(f=>{
                int cut=TrialForfeit.Terms(f.tier).mpPercent;
                return f.tier+"  ·  Unlocks in "+TrialClock(f.until-Now)+(cut>0 ? "  ·  −"+cut+"% permanent MP from trials" : "");
            });
            return string.Join("\n",rows)+"\n\nOnly the strongest active reduction applies when you complete a trial.\nReincarnation clears all locks and reductions.";
        }

        private void ApplyForfeit(Trial t,TrialState state)
        {
            var tier=t.TierAt(state.scale);
            var (days,rp,_)=TrialForfeit.Terms(tier);
            wallet.rp-=ForfeitCost(rp);
            board.forfeits.Add(new TrialForfeit {tier=tier,until=Now+days*Day});
        }
    }
}
