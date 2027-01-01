using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Sky = RimRogue.RogueUI.Sky;

namespace RimRogue
{
    internal sealed class FirstVictory : IExposable
    {
        internal string story, title, gift, unlock;
        internal int mp;
        internal bool endsLife;

        public FirstVictory() {}
        public void ExposeData()
        {
            Scribe_Values.Look(ref story,"story");
            Scribe_Values.Look(ref title,"title");
            Scribe_Values.Look(ref gift,"gift");
            Scribe_Values.Look(ref unlock,"unlock");
            Scribe_Values.Look(ref mp,"permanentMP");
            Scribe_Values.Look(ref endsLife,"endsLife");
        }
    }

    public sealed partial class RogueRun
    {
        // Two first wins can arrive together through Void Universe. Keep the queue
        // with the current game until credits finish and each card is dismissed.
        private List<FirstVictory> firstVictories=new List<FirstVictory>();
        private bool lifeReportPending;
        private int reportIndex=-1, departureTick;
        private ChapterWindow recap;

        private void SaveRecaps()
        {
            Scribe_Collections.Look(ref firstVictories,"firstVictories",LookMode.Deep);
            Scribe_Values.Look(ref lifeReportPending,"lifeReportPending");
            Scribe_Values.Look(ref reportIndex,"lifeReportIndex",-1);
            Scribe_Values.Look(ref departureTick,"departureTick");
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                firstVictories??=new List<FirstVictory>();
                firstVictories.RemoveAll(v=>v==null);
            }
        }

        private void QueueMilestone(StoryGoal goal,string title,int mp,string casts)
        {
            string gift,unlock;
            switch(goal.name)
            {
                case "Ship launch":
                    gift="Your first Sub Space Vault slot. Each launch adds another.";
                    unlock="Store items in Vault during a life. Choose a biome and cave preference between lives.";
                    if(ModsConfig.BiotechActive && !ModsConfig.IdeologyActive) unlock+=" Archogenes are now available.";
                    break;
                case "Royal ascent":
                    gift="Permanent psylink level "+LinkLevel+(string.IsNullOrEmpty(casts) ? "." : "\nPermanent psycasts  ·  "+casts);
                    unlock="Review inherited powers under Legacy → Imperial. "+
                        (Expanded ? "Manage psycasts in Vanilla Psycasts Expanded." : "Use Psycasts during a life to buy temporary powers.");
                    break;
                case "Archonexus":
                    gift=ModsConfig.BiotechActive ? "+1 permanent metabolic efficiency. Each completion adds another." :
                        "Transcendence earned. Metabolic efficiency and archogenes require Biotech.";
                    unlock=ModsConfig.BiotechActive ? "Archogenes are available in Endogenes and Xenogenes." :
                        "Archonexus now counts toward prestige. Review your progress under Legacy → Prestige.";
                    break;
                case "Void awakening":
                    gift="+1 Shard. Each awakening grants another.";
                    unlock="Choose permanent powers under Anomaly between lives. Sign 60-day colony challenges under Legacy → Contracts.";
                    break;
                default:
                    gift="+1 permanent bandwidth and +1 NanoMachine Point per completion.";
                    unlock=ModsConfig.BiotechActive ? "Open Legacy → Mechanitor between lives to start with a mechlink and choose your starting mechanoids." :
                        "Enable Biotech to use the mechlink, bandwidth and starting mechanoids.";
                    break;
            }
            firstVictories.Add(new FirstVictory {story=goal.name,title=title,mp=mp,endsLife=goal.endsLife,gift=gift,unlock=unlock});
        }

        private void QueueOptionalMilestone(string name,int mp,bool endsLife)
        {
            firstVictories.Add(new FirstVictory {
                title=name,mp=mp,endsLife=endsLife,
                gift="Optional story victory. Your trait and quest slots stay the same.",
                unlock="View your victory under Quests → Story quests. Optional endings do not count toward prestige."
            });
        }

        private bool ShowRecaps()
        {
            if(!lifeReportPending && firstVictories.Count==0) return false;
            if(recap!=null && Find.WindowStack.IsOpen(recap)) return true;
            if(Find.WindowStack.IsOpen<Screen_Credits>() || Find.WindowStack.IsOpen<ApotheosisWindow>()) return true;
            recap=new ChapterWindow(this,firstVictories.FirstOrDefault());
            Find.WindowStack.Add(recap);
            return true;
        }

        private sealed class ChapterWindow : Window
        {
            private readonly RogueRun run;
            private readonly FirstVictory win;
            private readonly string title, overline, button;
            private readonly Sky sky;
            private readonly List<(string label,string value,Color color)> rows=new();
            private Vector2 scroll;
            public override Vector2 InitialSize => new Vector2(Math.Min(636,UI.screenWidth-36),
                Math.Min(win==null ? 508 : 460,UI.screenHeight-36));

            internal ChapterWindow(RogueRun run,FirstVictory win)
            {
                this.run=run;
                this.win=win;
                layer=WindowLayer.Super;
                forcePause=absorbInputAroundWindow=true;
                closeOnCancel=true;
                closeOnAccept=true;
                if(win!=null)
                {
                    sky=win.story switch {
                        "Ship launch"=>Sky.Vault, "Royal ascent"=>Sky.Royalty,
                        "Archonexus"=>Sky.Ideology, "Void awakening"=>Sky.Anomaly,
                        "Mechhive"=>Sky.Odyssey, _=>Sky.Stories
                    };
                    overline="FIRST VICTORY   /   "+(win.endsLife ? "LIFE COMPLETE" : "LIFE CONTINUES");
                    title=win.title;
                    rows.Add(("Reward","+"+win.mp.ToString("N0")+" permanent MP",RogueUI.Gold));
                    if(win.story!=null)rows.Add(("First victory","+1 trait slot   ·   +1 quest slot",RogueUI.Cyan));
                    rows.Add(("Milestone",win.gift,Color.white));
                    rows.Add(("Where to find it",win.unlock,RogueUI.Muted));
                    button=run.firstVictories.Count>1 ? "Next milestone" : run.lifeReportPending ? "Life report" : "Return to colony";
                    return;
                }

                sky=Sky.History;
                title="Life "+run.life+"   ·   "+run.game.World.info.name;
                overline="END OF LIFE   /   "+run.ProtagonistName.ToUpperInvariant();
                button="Continue to setup";
                int ticks=Math.Max(0,run.departureTick-run.started);
                int years=ticks/GenDate.TicksPerYear, days=ticks%GenDate.TicksPerYear/Day;
                string duration=(years>0 ? years+(years==1?" year, ":" years, ") : "")+
                    (ticks<Day ? "Less than a day" : days+(days==1?" day":" days"));
                var trials=run.RecordsFor(run.reportIndex).ToList();
                var wins=trials.Where(t=>t.result==TrialOutcome.Completed).OrderByDescending(t=>t.tier).ThenByDescending(t=>t.mp).ToList();
                rows.Add((run.hero?.Dead==true && !run.shipEnding ? "Cause of death" : "Departure",(run.outcome ?? "Death").CapitalizeFirst(),RogueUI.Grace));
                rows.Add(("Survived",duration,Color.white));
                rows.Add(("Companions",run.RecruitsThisLife+" recruited   ·   "+run.LossesThisLife+" lost",Color.white));
                string counts=wins.Count+" completed";
                foreach(var result in new[]{TrialOutcome.Failed,TrialOutcome.Abandoned,TrialOutcome.Expired})
                {
                    int count=trials.Count(t=>t.result==result);
                    if(count>0) counts+="   ·   "+count+" "+result.ToString().ToLowerInvariant();
                }
                rows.Add(("Trials",counts,Color.white));
                if(wins.Count>0) rows.Add(("Greatest trial",wins[0].title+"   ·   "+wins[0].tier,RogueUI.Cyan));
                if(!string.IsNullOrEmpty(run.legacyResult)) rows.Add(("Colony Legacy",run.legacyResult,RogueUI.Cyan));
                rows.Add(("Earned","+"+run.earnedMP.ToString("N0")+" permanent MP",RogueUI.Gold));
            }

            public override void PostClose()
            {
                base.PostClose();
                if(win==null) run.lifeReportPending=false;
                else run.firstVictories.Remove(win);
                run.recap=null;
            }

            public override void DoWindowContents(Rect r)
            {
                RogueUI.Backdrop(r,sky);
                var banner=new Rect(0,0,r.width,90);
                RogueUI.Banner(banner,sky);
                Widgets.DrawBoxSolid(banner.ContractedBy(1),new Color32(7,12,24,145));
                var crest=new Rect(18,18,54,54);
                if(win!=null) RogueUI.Insignia(crest,win.story,true);
                else RogueUI.Icon(crest,RogueUI.Glyph.History,RogueUI.Gold);
                var heading=new Rect(88,11,r.width-104,25);
                RogueUI.Label(heading,overline.Truncate(heading.width),RogueUI.Gold);
                heading.y=36; heading.height=42;
                var font=Text.Font;
                Text.Font=GameFont.Medium;
                RogueUI.Label(heading,title.Truncate(heading.width),RogueUI.Grace,GameFont.Medium);
                Text.Font=font;
                TooltipHandler.TipRegion(banner,title);

                var body=new Rect(0,104,r.width,r.height-158);
                float labelWidth=Mathf.Min(158,body.width*.32f);
                float width=body.width-18;
                float valueWidth=width-labelWidth-16;
                float RowHeight(string value) => Mathf.Max(44,Text.CalcHeight(value,valueWidth)+18);
                float height=rows.Sum(row=>RowHeight(row.value)+4)-4;
                var view=new Rect(0,0,width,Math.Max(height,body.height));
                Widgets.BeginScrollView(body,ref scroll,view);
                float y=0;
                foreach(var row in rows)
                {
                    float h=RowHeight(row.value);
                    Widgets.DrawBoxSolid(new Rect(0,y,width,h),RogueUI.Panel);
                    RogueUI.Label(new Rect(12,y,labelWidth-20,h),row.label,RogueUI.Muted);
                    RogueUI.Label(new Rect(labelWidth,y,valueWidth,h),row.value,row.color);
                    y+=h+4;
                }
                Widgets.EndScrollView();
                if(RogueUI.Button(new Rect(r.center.x-114,r.height-40,228,40),button,selected:true,
                    accent:win==null ? RogueUI.Cyan : RogueUI.Gold)) Close();
            }
        }
    }
}
