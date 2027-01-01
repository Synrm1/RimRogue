using System;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // Overview estimates the same end-of-life rewards that RecordDeath settles.
        // Previewing the exchange must never end a contract or spend fractional MP.
        internal string PrestigePrompt(LegacyReport departure=null)
        {
            int amount=Sacrifice;
            if(departure!=null)
            {
                int contracts=ModsConfig.AnomalyActive && VoidShop && started>=0 && Now-started>=Contract.Days*Day
                    ? Contract.All.Where(Signed).Sum(c=>c.reward) : 0;
                amount+=PreviewMP(departure.total+contracts);
            }
            long after=wallet.prestigeMP+CreditFor(amount);
            int grant=MiracleGrantFor(amount);
            return (departure==null ? "Prestige now?" : "End life "+Life+" now and prestige?")+
                "\n\n"+(departure==null ? "Full sacrifice" : "Estimated sacrifice including final rewards")+"   "+amount.ToString("N0")+" Max Points"+
                "\nPermanent MP earnings   "+PrestigeBonus+" → "+Percent(after)+
                "\nDaily RP recovery   "+RecoveryPercent(wallet.prestigeMP)+" → "+RecoveryPercent(after)+
                "\nMaximum Miracle Points   "+MaximumMiraclePoints+" → "+(MaximumMiraclePoints+grant)+
                "  (+"+SacrificeMiracles(amount)+" from MP, +"+(CycleComplete?1:0)+" from endings)"+
                "\n\nYou start at 0 MP and 0 RP. MP upgrades, contracts and this cycle’s ending checklist reset. "+
                "Story milestones, vault contents and Shard purchases stay."+
                (departure==null ? " Scenario and biome choices reset." : " Your colony and items outside the vault stay behind.")+
                " This cannot be undone.";
        }

        private sealed partial class BoundaryWindow
        {
            private void PrestigePanel(Rect area)
            {
                var view=new Rect(0,0,area.width-18,Math.Max(area.height,310));
                Widgets.BeginScrollView(area,ref legacyScroll,view);
                float split=(float)Math.Floor(view.width*.35f);
                RogueUI.Label(new Rect(0,0,split,32),"This cycle  ·  "+run.CycleProgress,RogueUI.Amber);
                float y=38;
                foreach(var goal in StoryGoal.All.Where(g=>g.Enabled))
                {
                    bool won=run.WonThisCycle(goal);
                    var row=new Rect(0,y,split-10,36);
                    Widgets.DrawBoxSolid(row,won?RogueUI.Surface:RogueUI.Panel);
                    RogueUI.Insignia(new Rect(6,y+7,22,22),goal.name,won);
                    RogueUI.Label(new Rect(34,y,row.width-130,36),goal.name,Color.white);
                    RogueUI.Label(new Rect(row.xMax-96,y,86,36),run.EndingStatus(goal),
                        won?RogueUI.Amber:RogueUI.Muted,GameFont.Small,TextAnchor.MiddleRight);
                    TooltipHandler.TipRegion(row,goal.name=="Royal ascent" && ModEndings.HasDeserters ? "Either Empire or Deserters completes Royal Ascent." : goal.objective);
                    y+=40;
                }

                float x=split+10, width=view.width-x;
                Rect Line(float top,float height)=>new Rect(x,top,width,height);
                RogueUI.Label(Line(0,32),"Prestige "+run.PrestigeCount+"  ·  "+run.PrestigeBonus+" MP earnings",RogueUI.Amber);
                Widgets.DrawBoxSolid(Line(38,102),RogueUI.Panel);
                long after=run.wallet.prestigeMP+run.PrestigeCredit;
                string recovery="Daily RP recovery   "+RecoveryPercent(run.wallet.prestigeMP)+" → "+RecoveryPercent(after);
                RogueUI.Label(Line(40,24).ContractedBy(10,0),run.Sacrifice.ToString("N0")+" MP sacrificed after refunds  ·  0 MP kept",Color.white);
                RogueUI.Label(Line(65,24).ContractedBy(10,0),Percent(run.PrestigeCredit)+" MP earnings this cycle   ·   "+Percent(after)+" total after prestige",RogueUI.Amber);
                RogueUI.Label(Line(90,24).ContractedBy(10,0),recovery,RogueUI.Amber);
                var grant=Line(115,24).ContractedBy(10,0);
                int miracles=run.MiracleGrant;
                RogueUI.Label(grant,"+"+MiracleReward(miracles)+"   ·   New maximum  "+(run.MaximumMiraclePoints+miracles).ToString("N0"),RogueUI.Grace);
                TooltipHandler.TipRegion(grant,MiracleRule);
                RogueUI.Label(Line(144,48),"Every full 100 MP sacrificed adds 0.1% to permanent MP earnings and 0.01 percentage points to daily RP recovery.",RogueUI.Muted);
                RogueUI.Label(Line(194,54),"MP purchases and contracts reset. Story rewards, vault contents, Shard purchases and the protagonist’s own progress stay with you.",RogueUI.Muted);
                string requirement=run.PrestigeCount==0 && !run.CycleComplete ?
                    "Complete every listed ending to unlock your first prestige." :
                    run.CycleComplete ? "All endings complete. You earn 1 extra Miracle Point." :
                    "Prestige anytime. Finish all listed endings for 1 extra Miracle Point.";
                RogueUI.Label(new Rect(0,253,view.width-230,50),requirement,RogueUI.Muted);
                if(RogueUI.Button(new Rect(view.width-217,256,217,42),run.CanPrestige?"Prestige…":"Prestige locked",run.CanPrestige,run.CanPrestige,accent:RogueUI.Amber))
                {
                    string prompt=run.PrestigePrompt();
                    var dialog=Dialog_MessageBox.CreateConfirmation(prompt,()=>{
                        run.Prestige();
                        options=null;
                        legacyScroll=Vector2.zero;
                    },true);
                    dialog.layer=WindowLayer.Super;
                    Find.WindowStack.Add(dialog);
                }
                TooltipHandler.TipRegion(new Rect(0,0,split-10,34),run.CycleSummary());
                Widgets.EndScrollView();
            }
        }
    }
}
