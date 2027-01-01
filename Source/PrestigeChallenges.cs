using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private const int ChallengeCap=50, ChallengeDelay=30*Day;
        private HashSet<string> challenges=new HashSet<string>();
        private int challengeRate, challengeRemainder, challengeBank;
        private bool challengeMature;
        private LifeMemory protectedMemory;
        internal bool ChallengeActive(string id) => challenges.Contains(id);

        private void SaveChallenges()
        {
            Scribe_Collections.Look(ref challenges,"activeChallenges",LookMode.Value);
            Scribe_Values.Look(ref challengeRate,"challengeRate");
            Scribe_Values.Look(ref challengeRemainder,"challengeHundredths");
            Scribe_Values.Look(ref challengeBank,"pendingChallengeMP");
            Scribe_Values.Look(ref challengeMature,"challengeMature");
            Scribe_Deep.Look(ref protectedMemory,"suppressedInheritance");
            if(Scribe.mode!=LoadSaveMode.PostLoadInit)return;
            challenges??=new HashSet<string>();
            // Retire restrictions on load, keeping any MP already banked for day 30.
            if(Challenge.Normalize(challenges))challengeRate=ActiveRate;
        }

        internal bool SuspendsSkill(SkillDef skill) => ChallengeActive(Challenge.SkillGroup(skill));
        private bool SuspendsShard(string key) => key.StartsWith("t/") ? ChallengeActive("anomalyTraits") :
            key.StartsWith("a/") ? ChallengeActive("abilities") : key.StartsWith("v/") && ChallengeActive("void");
        internal bool ItemShopLocked => TrialShopLocked || ChallengeActive("items");
        private static int StartingRP(int cap,HashSet<string> ids) => ids.Contains("empty") ? 0 : ids.Contains("half") ? cap/2 : cap;
        internal int PlannedRP(int cap) => StartingRP(cap,wallet.nextChallenges);

        // The review, price preview and actual handoff all recheck the same loadout.
        // A refund or a changed scenario can make an earlier choice inapplicable.
        private string ChallengeBlock(Challenge c,LifeMemory inherited)
        {
            if(!c.Available || !PrestigeFeaturesUnlocked || inherited==null) return "Unavailable";
            bool HasUpgrade(string prefix) => wallet.UpgradeKeys.Any(k=>k.StartsWith(prefix));
            switch(c.id)
            {
                case "combat": case "field": case "craft": case "study":
                    return inherited.Skills.Any(s=>Challenge.SkillGroup(s)==c.id && inherited.SkillLevel(s)>0)
                        ? null : "Requires a level in this group";
                case "passions":
                    return inherited.Skills.Any(s=>AppliedPassion(s,inherited.BasePassion(s))>inherited.BasePassion(s))
                        ? null : "Requires a purchased passion";
                case "traits":
                    return wallet.upgrades.Any(k=>k.Key.StartsWith("t/") && k.Value>0) ? null : "Requires a positive MP trait";
                case "half": case "empty": return MP>0 ? null : "Requires available MP";
                case "deposit": case "withdraw": case "repair": return VaultOpen ? null : "Requires Ship Launch";
                case "mechs":
                    return MechanitorUnlocked && wallet.startWithMechlink && wallet.startingMechs.Count>0
                        ? null : "Requires starting mechs and mechlink";
                case "endo": return HasUpgrade("g/") ? null : "Requires a purchased endogene";
                case "casts":
                    return RoyalShop && wallet.permanentCasts.Any(a=>a!=null && EligibleCast(a,LinkLevel))
                        ? null : "Requires a permanent psycast";
                case "psychic": case "heat": return RoyalShop && LinkLevel>0 ? null : "Requires a permanent psylink";
                case "anomalyTraits":
                    return wallet.shardUpgrades.Keys.Any(k=>k.StartsWith("t/")) || wallet.innateTraits.Any(t=>t?.AnomalyBenefit==true)
                        ? null : "Requires a beneficial Anomaly trait";
                case "abilities": return inherited.HasAnomalyPower || HasUpgrade("a/") ? null : "Requires an Anomaly ability";
                case "void": return inherited.touched || HasUpgrade("v/") ? null : "Requires Void touched";
                default: return null;
            }
        }

        private IEnumerable<Challenge> SelectedChallenges(LifeMemory inherited) =>
            Challenge.All.Where(c=>wallet.nextChallenges.Contains(c.id) && ChallengeBlock(c,inherited)==null);
        private int SelectedRate => SelectedChallenges(memory).Sum(c=>c.bonus);
        private int ActiveRate => Math.Min(ChallengeCap,Challenge.All.Where(c=>ChallengeActive(c.id)).Sum(c=>c.bonus));

        private void ToggleChallenge(Challenge choice)
        {
            if(!Between) return;
            if(wallet.nextChallenges.Remove(choice.id)) return;
            if(ChallengeBlock(choice,memory)!=null) return;
            if(choice.alternative!=null) wallet.nextChallenges.Remove(choice.alternative);
            wallet.nextChallenges.Add(choice.id);
        }

        private void StartChallenges(LifeMemory inherited)
        {
            foreach(var c in SelectedChallenges(inherited)) challenges.Add(c.id);
            challengeRate=ActiveRate;
            wallet.nextChallenges.Clear();
            if(inherited.Skills.Any(SuspendsSkill) || ChallengeActive("abilities") || ChallengeActive("void"))
                protectedMemory=inherited;
        }

        private bool HasChallengeBonus => challengeRate>0 || challengeBank>0;
        private bool ChallengeDue => HasChallengeBonus && started>=0 && Now-started>=ChallengeDelay;
        internal string PendingChallengeWarning => HasChallengeBonus && !challengeMature && !ChallengeDue ?
            "\n\nLeaving before day 30 forfeits the Prestige Challenge bonus. Earned base MP stays with you." : "";
        internal string ChallengeProgress => !HasChallengeBonus ? null :
            "Prestige Challenges  ·  "+(challengeRate>0 ? "+"+challengeRate+"% permanent MP  ·  " : "")+
            (challengeMature ? "Active for this life" : challengeBank+" pending  ·  "+Math.Max(0,(ChallengeDelay-(Now-started))/(float)Day).ToString("0.0")+" days to payout");
        internal string ChallengeTooltip => challengeRate==0 ? "Previously earned bonus MP becomes permanent on day 30." :
            (challenges.Count<=8
                ? string.Join("\n",Challenge.All.Where(c=>ChallengeActive(c.id)).Select(c=>c.name+"  ·  "+c.description))
                : string.Join("\n",Challenge.All.Where(c=>ChallengeActive(c.id)).GroupBy(c=>c.group)
                    .Select(g=>g.Key+"  ·  "+string.Join(", ",g.Select(c=>c.name)))))+
            "\n\nThe extra permanent MP unlocks after 30 days. Restrictions last for this life.";
        internal int PreviewWithChallenges(int gain) => challengeMature || ChallengeDue ?
            gain+(int)(((long)gain*challengeRate+challengeRemainder)/100) : gain;

        // Contracts mature in the next life, after its 30-day challenge gate.
        private int NextContractReward(int amount)
        {
            int gain=Scaled(amount,wallet.mpFraction,out _);
            int rate=PrestigeFeaturesUnlocked ? Math.Min(ChallengeCap,SelectedRate) : 0;
            return gain+(int)((long)gain*rate/100);
        }

        // Every normal payout passes through here once, after wealth and prestige.
        // Delay only the bonus. Maintain fractional credit for small rewards.
        private int CreditMP(int gain)
        {
            MatureChallenges();
            if(challengeRate>0)
            {
                long hundredths=(long)gain*challengeRate+challengeRemainder;
                challengeRemainder=(int)(hundredths%100);
                int extra=(int)(hundredths/100);
                if(challengeMature) gain+=extra;
                else challengeBank+=extra;
            }
            wallet.mp+=gain;
            earnedMP+=gain;
            return gain;
        }

        private void MatureChallenges()
        {
            if(challengeMature || !ChallengeDue)return;
            challengeMature=true;
            int payout=challengeBank;
            challengeBank=0;
            wallet.mp+=payout;
            earnedMP+=payout;
            Messages.Message("Prestige Challenges  ·  Day 30  ·  +"+payout+" permanent MP."+
                (challengeRate>0 ? " Future rewards include the "+challengeRate+"% bonus." : ""),
                MessageTypeDefOf.PositiveEvent,false);
        }

        private sealed partial class BoundaryWindow
        {
            private string challengeGroup="All";
            private static readonly string[] ChallengeGroups={"All","Skills","Supplies","Legacy","Powers","Selected"};

            private void ChallengePanel(Rect area)
            {
                var ids=run.wallet.nextChallenges;
                var choices=Challenge.All.Where(c=>c.Available || ids.Contains(c.id)).Select(c=>
                    (choice:c,reason:run.ChallengeBlock(c,run.memory),on:ids.Contains(c.id))).ToList();
                int selected=choices.Where(x=>x.on && x.reason==null).Sum(x=>x.choice.bonus);
                int count=choices.Count(x=>x.on && x.reason==null);
                var header=new Rect(area.x,area.y,area.width-118,26);
                string cap=selected>=ChallengeCap ? "Cap reached" : "Max +"+ChallengeCap+"%";
                RogueUI.Label(header,count+" active   ·   +"+Math.Min(selected,ChallengeCap)+"% permanent MP   ·   "+cap,RogueUI.Gold);
                TooltipHandler.TipRegion(header,"Survive 30 days to collect the bonus on all permanent MP earned since arrival. Later rewards include it immediately. Ending early loses only the pending bonus.");
                if(RogueUI.Button(new Rect(area.xMax-110,area.y,110,26),"Clear all",ids.Count>0))
                {
                    ids.Clear();
                    legacyScroll=Vector2.zero;
                    return;
                }
                string info=ids.Count>count ? "Unavailable selections are skipped. Review them under Selected." :
                    selected>=ChallengeCap ? "Extra restrictions add no further MP. The bonus pays on day 30, then as you earn." :
                    "Day 30 pays the bonus since arrival. Later earnings include it immediately.";
                RogueUI.Label(new Rect(area.x,area.y+27,area.width,24),info,ids.Count>count?RogueUI.Amber:RogueUI.Muted);
                var groups=ChallengeGroups.Where(g=>g=="All" || g=="Selected" || choices.Any(x=>x.choice.group==g)).ToList();
                float width=area.width/groups.Count;
                for(int i=0;i<groups.Count;i++)
                {
                    var group=groups[i];
                    if(RogueUI.Button(new Rect(area.x+i*width,area.y+55,width-3,29),group,selected:challengeGroup==group))
                    {
                        challengeGroup=group;
                        legacyScroll=Vector2.zero;
                    }
                }
                var rows=choices.Where(x=>challengeGroup=="All" || (challengeGroup=="Selected" ? x.on : x.choice.group==challengeGroup))
                    .OrderBy(x=>x.reason!=null && !x.on).ToList();
                var list=Below(area,90);
                if(rows.Count==0)
                {
                    RogueUI.Label(list,"No challenges selected for the next life.",RogueUI.Muted,anchor:TextAnchor.UpperLeft);
                    return;
                }
                Rows(list,rows.Count,78,(i,row)=>{
                    var (c,reason,on)=rows[i];
                    var other=c.alternative==null ? null : choices.FirstOrDefault(x=>x.on && x.choice.id==c.alternative).choice;
                    int old=other!=null && run.ChallengeBlock(other,run.memory)==null ? other.bonus : 0;
                    int gain=Math.Min(ChallengeCap,selected-old+c.bonus)-Math.Min(ChallengeCap,selected);
                    string action=on ? "Remove" : reason!=null ? "Locked" : other!=null ? "Swap" : gain==0 ? "Add" : "Add +"+gain+"%";
                    string hint=reason ?? (other!=null ? "Replaces "+other.name+"." : "Applies for one life.")+
                        " Combined bonuses stop at +50%. Suspended upgrades stay reserved.";
                    if(c.group=="Skills" && c.id!="passions") hint+=" Only base levels reset. Keep passions and recover your best levels next life.";
                    var ink=reason!=null ? RogueUI.Muted : on ? RogueUI.Gold : RogueUI.Cyan;
                    string title=c.name+"   ·   +"+c.bonus+"%"+(reason!=null ? "   ·   "+reason : other!=null ? "   ·   Replaces "+other.name : "");
                    RogueUI.Label(new Rect(12,row.y+3,row.width-148,23),title,ink);
                    RogueUI.Label(new Rect(12,row.y+26,row.width-148,44),c.description,reason==null?Color.white:RogueUI.Muted,anchor:TextAnchor.UpperLeft);
                    TooltipHandler.TipRegion(new Rect(0,row.y,row.width-130,row.height),hint);
                    if(RogueUI.Button(new Rect(row.xMax-123,row.y+18,112,36),action,on || reason==null,on,hint))
                        run.ToggleChallenge(c);
                });
            }
        }
    }
}
