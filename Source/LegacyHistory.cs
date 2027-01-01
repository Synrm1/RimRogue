using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        internal string DepartureSummary(LegacyReport report)
        {
            string note=report.Title+"  ·  Legacy +"+report.projected.ToString("N0")+" permanent MP";
            int remaining=Contract.Days*Day-(Now-started);
            if(ActiveCount>0)
                note+="\n"+ActiveCount+" unfinished trial"+(ActiveCount==1 ? "" : "s")+" will expire without rewards.";
            if(remaining>0 && wallet.contracts.Count>0)
                note+="\nUnfinished contracts pay nothing. "+LegacyReport.DaysLeft(remaining)+" left.";
            if(VaultOpen) note+="\nVault slots filled   "+Stored.Count+" / "+VaultSlots;
            return note;
        }
    }

    public sealed partial class RogueTab
    {
        private int expandedLife=-1, legacyPreviewTick=-1;
        private RogueRun legacyPreviewOwner;
        private RogueRun.LegacyReport legacyPreview;
        private bool showLegacyMembers=true, showCurrentTrials, showPastTrials;

        private const string LegacyRules=
            "The colony is assessed once per day. Each area contributes 500 base permanent MP at 100% development. Exceptional colonies can go higher."+
            "\n\nThe last 15 daily assessments carry equal weight. The payout grows with each completed day until day 60. Prestige and challenge multipliers apply when this life ends."+
            "\n\nHover over an area for the latest assessment. Companion deeds remain in the memorial.";

        private const float DevelopmentHeight=186;
        private void DrawDevelopment(Rect area,RogueRun.LegacyReport report)
        {
            var panel=area.ContractedBy(1);
            Widgets.DrawBoxSolid(panel,RogueUI.Panel);
            RogueUI.Frame(panel,RogueUI.Muted);
            var title=new Rect(12,4,panel.width-24,27);
            RogueUI.Label(title,report.Title,RogueUI.Cyan);
            RogueUI.Label(title,report.SurveyText,RogueUI.Muted,anchor:TextAnchor.MiddleRight);
            TooltipHandler.TipRegion(title,LegacyRules);
            for(int i=0;i<3;i++)
            {
                var row=new Rect(12,34+i*32,panel.width-24,30);
                var tint=i==0 ? RogueUI.Cyan : i==1 ? RogueUI.Gold : RogueUI.Shard;
                var icon=i==0 ? RogueUI.Glyph.Traits : i==1 ? RogueUI.Glyph.Legacy : RogueUI.Glyph.Nexus;
                RogueUI.Icon(new Rect(row.x,row.y+4,21,21),icon,tint);
                RogueUI.Label(new Rect(row.x+27,row.y,102,30),RogueRun.LegacyReport.Labels[i],Color.white);
                double score=report.scores[i];
                var bar=new Rect(row.x+126,row.y+11,row.width-314,8);
                Widgets.DrawBoxSolid(bar,RogueUI.Surface);
                if(score>0)Widgets.DrawBoxSolid(new Rect(bar.x,bar.y,bar.width*Mathf.Min(1,(float)score/100),bar.height),tint);
                RogueUI.Frame(bar.ExpandedBy(1),RogueUI.Muted,.5f);
                RogueUI.Label(new Rect(row.xMax-184,row.y,66,30),score.ToString("0.#")+"%",tint,anchor:TextAnchor.MiddleRight);
                RogueUI.Label(new Rect(row.xMax-114,row.y,114,30),"+"+report.awards[i].ToString("N0")+" base MP",RogueUI.Gold,anchor:TextAnchor.MiddleRight);
                TooltipHandler.TipRegion(row,"Latest daily assessment\n"+(report.details[i]??"Waiting for the first survey.")+
                    "\n\n"+report.SurveyText+"   ·   "+score.ToString("0.#")+"% development");
            }
            var payout=new Rect(12,130,panel.width-24,24);
            RogueUI.Label(payout,report.ScaleText,RogueUI.Muted);
            RogueUI.Label(payout,report.total.ToString("N0")+" base permanent MP",RogueUI.Gold,anchor:TextAnchor.MiddleRight);
            RogueUI.Label(new Rect(12,154,panel.width-24,24),owner.ActiveRewardFormula,RogueUI.Muted);
            TooltipHandler.TipRegion(payout,LegacyRules);
        }

        private void DrawColonyHistory(Rect r)
        {
            int tick=Find.TickManager.TicksGame;
            if(legacyPreviewOwner!=owner || legacyPreview==null || legacyPreviewTick!=tick/60)
            {
                if(legacyPreviewOwner!=owner) { expandedLife=-1; showLegacyMembers=true; showCurrentTrials=showPastTrials=false; }
                legacyPreview=owner.ProjectLegacy();
                owner.AppendMemorial(legacyPreview);
                legacyPreviewOwner=owner;
                legacyPreviewTick=tick/60;
            }
            var report=legacyPreview;
            var header=new Rect(r.x,r.y,r.width,34);
            RogueUI.Label(header,"Colony Legacy",RogueUI.Cyan);
            RogueUI.Label(header,"End now  +"+report.projected.ToString("N0")+" permanent MP",RogueUI.Gold,GameFont.Small,TextAnchor.MiddleRight);
            TooltipHandler.TipRegion(header,LegacyRules);
            r.yMin+=38;
            float width=r.width-18;
            var list=owner.History;
            // Lay out expanded details in the same scroll view so large memorials remain readable.
            var rows=new List<(Rect box,string text,int key,bool heading,Color color)>();
            float y=DevelopmentHeight+6;
            void Row(string text,Color color,bool heading=false,int key=-1)
            {
                float height=Math.Max(key>=0 ? 50 : 34,Text.CalcHeight(text,width-(key>=0 ? 74 : 24))+14);
                rows.Add((new Rect(0,y,width,height),text,key,heading,color));
                y+=height+4;
            }
            void TrialsFor(int index,bool currentLife)
            {
                var records=owner.RecordsFor(index).ToList();
                if(!currentLife && records.Count==0) return;
                bool expanded=currentLife ? showCurrentTrials : showPastTrials;
                string title=(expanded ? "−  " : "+  ")+"Trial record"+(currentLife ? "  ·  This life" : "");
                foreach(TrialOutcome result in Enum.GetValues(typeof(TrialOutcome)))
                {
                    int count=records.Count(e=>e.result==result);
                    if(count>0) title+="  ·  "+count+" "+result.ToString().ToLowerInvariant();
                }
                Row(title,RogueUI.Gold,true,currentLife ? -2 : -3);
                if(!expanded) return;
                if(records.Count==0) Row("Completed, failed and abandoned trials will appear here.",RogueUI.Muted);
                for(int j=records.Count-1;j>=0;j--)
                {
                    var record=records[j];
                    Row(record.Caption,record.result==TrialOutcome.Completed ? tierColors[(int)record.tier] :
                        record.result==TrialOutcome.Failed ? RogueUI.Crimson : RogueUI.Muted);
                }
            }
            TrialsFor(list.Count,true);
            string current=(showLegacyMembers ? "−  " : "+  ")+"Companions  ·  "+owner.RecruitsThisLife+" recruited  ·  "+
                owner.LossesThisLife+" lost  ·  Peak population "+owner.PeakPopulation;
            Row(current,RogueUI.Cyan,true);
            if(showLegacyMembers)
                foreach(string member in report.people)Row(member,Color.white);
            y+=6;
            for(int i=list.Count-1;i>=0;i--)
            {
                string entry=list[i];
                int first=entry.IndexOf('\n');
                int details=first<0 ? -1 : entry.IndexOf('\n',first+1);
                if(details<0) { Row(entry,RogueUI.Muted,false,i);continue; }
                bool open=expandedLife==i;
                Row((open ? "−  " : "+  ")+entry.Substring(0,details),RogueUI.Muted,true,i);
                if(open)
                {
                    TrialsFor(i,false);
                    Row(entry.Substring(details+1),Color.white);
                }
            }
            Widgets.BeginScrollView(r,ref journal,new Rect(0,0,width,Math.Max(r.height,y)));
            if(journal.y<DevelopmentHeight)DrawDevelopment(new Rect(0,0,width,DevelopmentHeight),report);
            foreach(var row in rows)
            {
                if(row.box.yMax<journal.y || row.box.y>journal.y+r.height)continue;
                Widgets.DrawBoxSolid(row.box,row.heading ? RogueUI.Surface : RogueUI.Panel);
                var caption=row.box.ContractedBy(10,5);
                if(row.key>=0)
                {
                    DrawRecord(row.box,row.key);
                    caption.xMin+=50;
                }
                RogueUI.Label(caption,row.text,row.color);
                if(!row.heading)continue;
                Widgets.DrawHighlightIfMouseover(row.box);
                if(!Widgets.ButtonInvisible(row.box))continue;
                if(row.key==-2) showCurrentTrials=!showCurrentTrials;
                else if(row.key==-3) showPastTrials=!showPastTrials;
                else if(row.key==-1) showLegacyMembers=!showLegacyMembers;
                else { expandedLife=expandedLife==row.key ? -1 : row.key; showPastTrials=false; }
            }
            Widgets.EndScrollView();
        }
    }
}
