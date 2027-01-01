using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimRogue
{
    public sealed partial class Wallet
    {
        internal int prestiges;
        internal int miraclePoints, maximumMiraclePoints;
        internal long prestigeMP;
        internal int trialFraction, mpFraction;
        // A win counts only if it happened after the previous prestige. Lifetime
        // counts still drive milestones, even for temporarily disabled expansions.
        internal Dictionary<string,int> prestigeBaseline=new Dictionary<string,int>();
        private void SavePrestige()
        {
            Scribe_Values.Look(ref prestiges,"prestigeCount");
            Scribe_Values.Look(ref miraclePoints,"miraclePoints");
            Scribe_Values.Look(ref maximumMiraclePoints,"maximumMiraclePoints");
            Scribe_Values.Look(ref prestigeMP,"prestigeMP");
            Scribe_Values.Look(ref trialFraction,"trialMPFraction");
            Scribe_Values.Look(ref mpFraction,"prestigeMPFraction");
            Scribe_Collections.Look(ref prestigeBaseline,"prestigeBaseline",LookMode.Value,LookMode.Value);
            if(Scribe.mode==LoadSaveMode.PostLoadInit && prestigeBaseline==null)
                prestigeBaseline=new Dictionary<string,int>();
        }
    }

    public sealed partial class RogueRun
    {
        internal bool WonThisCycle(StoryGoal goal) =>
            goal.Wins(wallet)>(wallet.prestigeBaseline.TryGetValue(goal.name,out int wins) ? wins : 0);
        internal string EndingStatus(StoryGoal goal) => WonThisCycle(goal) ? "Complete" : PrestigeCount==0 ? "Needed" : "Optional";
        internal bool CycleComplete => StoryGoal.All.Where(s=>s.Enabled).All(WonThisCycle);
        internal string CycleProgress
        {
            get
            {
                int required=StoryGoal.All.Count(s=>s.Enabled);
                int wins=StoryGoal.All.Count(s=>s.Enabled && WonThisCycle(s));
                return wins+" / "+required+" endings";
            }
        }
        internal static string Percent(long mp) => "+"+(mp/1000m).ToString("0.#")+"%";
        internal string PrestigeBonus => Percent(wallet.prestigeMP);
        internal int PrestigeCount => wallet.prestiges;
        internal int MiraclePoints => wallet.miraclePoints;
        internal int MaximumMiraclePoints => wallet.maximumMiraclePoints;
        // Unlock Everything can open these features without counting a prestige.
        internal bool PrestigeFeaturesUnlocked => PrestigeCount>0 || MaximumMiraclePoints>0;

        // Both reservations and drawback credits affect available MP but leave wallet.mp intact.
        private int Sacrifice => Math.Max(0,wallet.mp);
        internal const string MiracleRule="Prestige grants 1 Miracle Point per full 10,000 Max Points sacrificed. Completing every required ending this cycle adds 1 more, even below 10,000.";
        private static int SacrificeMiracles(int amount) => amount/10000;
        private int MiracleGrantFor(int amount) => SacrificeMiracles(amount)+(CycleComplete ? 1 : 0);
        private int MiracleGrant => MiracleGrantFor(Sacrifice);
        private static string MiracleReward(int count) => count.ToString("N0")+(count==1 ? " Miracle Point" : " Miracle Points");
        private static int CreditFor(int amount) => amount/100*100;
        private int PrestigeCredit => CreditFor(Sacrifice);
        private bool CanPrestige => Between && (PrestigeCount>0 || CycleComplete);
        internal bool CanPrestigeNow => PrestigeCount>0 && CanForceReincarnate;

        internal void PrestigeNow()
        {
            if(!CanPrestigeNow)return;
            // Settle the departing colony before calculating the full sacrifice.
            outcome="Prestige";
            RecordDeath(hero);
            Prestige();
        }

        private void Prestige()
        {
            if(!CanPrestige)return;
            ApplyPrestige();
        }

        private void ApplyPrestige()
        {
            int amount=Sacrifice;
            int credit=PrestigeCredit;
            string cycle=CycleSummary();
            int miracles=MiracleGrant;
            wallet.prestigeBaseline=StoryGoal.All.ToDictionary(s=>s.name,s=>s.Wins(wallet));
            wallet.prestiges++;
            wallet.prestigeMP+=credit;
            wallet.maximumMiraclePoints+=miracles;
            wallet.miraclePoints+=miracles;

            // Life memory already excludes purchased traits, genes and passions.
            // Shard purchases and lifetime story rewards are stored separately.
            wallet.purchased.Clear();
            wallet.passions.Clear();
            wallet.upgrades.Clear();
            wallet.contracts.Clear();
            wallet.nextChallenges.Clear();
            wallet.deposit=0;
            wallet.scenario=wallet.biome=null;
            wallet.preferCaves=false;
            wallet.mp=0;
            wallet.mpFraction=wallet.trialFraction=0;
            wallet.rp=0;
            string title="Prestige "+PrestigeCount+"  ·  Apotheosis";
            string gains=Percent(credit)+" permanent MP earnings  ·  +"+MiracleReward(miracles);
            string details=cycle+"\n\n"+amount.ToString("N0")+" Max Points sacrificed  ·  0 MP kept"+
                "\nPermanent MP earnings bonus  "+PrestigeBonus+
                "\nDaily RP recovery  "+RecoveryPercent(wallet.prestigeMP-credit)+" → "+RecoveryPercent(wallet.prestigeMP)+
                "\nMaximum Miracle Points  "+MaximumMiraclePoints;
            wallet.history.Add(title+"\n"+gains+"\n"+details);
            wallet.cycle=new PrestigeCycle();
            if(Current.ProgramState==ProgramState.Playing && Current.Game==game)
                Find.WindowStack.Add(new ApotheosisWindow(title,gains,details));
        }

        // Prestige is recorded in 100 MP increments. Combining both multipliers
        // before converting to whole points keeps small bonuses meaningful.
        private const int FractionUnits=100000;
        private decimal PrestigeMultiplier => 1m+wallet.prestigeMP/100000m;
        private static decimal ChallengeMultiplier(int rate) => 1m+rate/100m;
        private decimal RewardMultiplier(int rate) => PrestigeMultiplier*ChallengeMultiplier(rate);
        private string RewardFormula(int rate) =>
            "Base MP × "+PrestigeMultiplier.ToString("0.###")+" prestige × "+ChallengeMultiplier(rate).ToString("0.##")+
            " challenges = "+RewardMultiplier(rate).ToString("0.#####")+"× permanent MP";
        internal string ActiveRewardFormula => RewardFormula(challengeRate);

        // Use the wallet's existing fractional units for both MP and trial tenths.
        // Previews use the same calculation without advancing the remainder.
        private int Scaled(decimal amount,int rate,int fraction,out int remainder)
        {
            decimal total=amount*RewardMultiplier(rate)+fraction/(decimal)FractionUnits;
            remainder=(int)(total%1m*FractionUnits);
            return (int)Math.Min(int.MaxValue,total);
        }
        internal int PreviewMP(int amount) => Scaled(amount,challengeRate,wallet.mpFraction,out _);
        private int NextContractReward(int amount) => Scaled(amount,SelectedRate,wallet.mpFraction,out _);
        private int EarnMP(int amount) => CreditMP(Scaled(amount,challengeRate,wallet.mpFraction,out wallet.mpFraction));

        private int CreditMP(int gain)
        {
            wallet.mp+=gain;
            earnedMP+=gain;
            return gain;
        }
    }
}
