using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimRogue
{
    internal enum TrialOutcome { Completed, Failed, Abandoned, Expired }

    // Keep the labels seen at resolution. A missing mod in a later life must
    // neither erase an entry nor require an obsolete ThingDef to load it.
    internal sealed class TrialRecord : IExposable
    {
        internal int entry, day, mp;
        internal string title, detail;
        internal TrialTier tier;
        internal TrialOutcome result;

        public TrialRecord() {}
        public void ExposeData()
        {
            Scribe_Values.Look(ref entry,"historyIndex");
            Scribe_Values.Look(ref day,"day");
            Scribe_Values.Look(ref title,"trial");
            Scribe_Values.Look(ref tier,"rarity");
            Scribe_Values.Look(ref result,"result");
            Scribe_Values.Look(ref mp,"permanentMP");
            Scribe_Values.Look(ref detail,"detail");
        }

        internal string Caption
        {
            get
            {
                var text="Day "+day+"  ·  "+title+"  ·  "+tier+"  ·  "+result;
                if(result==TrialOutcome.Completed) text+="  ·  +"+mp.ToString("N0")+" permanent MP";
                return text+(string.IsNullOrEmpty(detail) ? "" : "\n"+detail.CapitalizeFirst());
            }
        }
    }

    public sealed partial class Wallet
    {
        internal List<TrialRecord> trialRecords=new List<TrialRecord>();

        private void SaveTrialRecords()
        {
            Scribe_Collections.Look(ref trialRecords,"trialRecords",LookMode.Deep);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                trialRecords??=new List<TrialRecord>();
                trialRecords.RemoveAll(r=>r==null);
            }
        }
    }

    public sealed partial class RogueRun
    {
        // Archive appends this life at the next History index. Prestige entries
        // may be interleaved, so the index isn't just the life number.
        internal IEnumerable<TrialRecord> RecordsFor(int index) =>
            wallet.trialRecords.Where(r=>r.entry==index);

        private void LogTrial(TrialState state,TrialOutcome result,string detail=null,int mp=0)
        {
            var trial=Trial.Get(state.id);
            if(trial==null || wallet==null)return;
            wallet.trialRecords.Add(new TrialRecord {
                entry=History.Count, day=1+Math.Max(0,Now-started)/Day,
                title=trial.title, tier=trial.TierAt(state.scale), result=result, mp=mp, detail=detail
            });
        }

        private void LogForfeit(TrialState state,int loss)
        {
            var (days,_,cut)=TrialForfeit.Terms(Trial.Get(state.id).TierAt(state.scale));
            string terms="Slot locked for "+days+(days==1 ? " day" : " days");
            if(loss>0) terms+="  ·  −"+loss.ToString("N0")+" RP";
            if(cut>0) terms+="  ·  −"+cut+"% to trial earnings during the lock";
            LogTrial(state,TrialOutcome.Abandoned,terms);
        }
    }
}
