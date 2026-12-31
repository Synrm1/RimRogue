using System;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueTab
    {
        private Vector2 trialScroll;
        private Trial focusTrial;
        private readonly System.Collections.Generic.Dictionary<Trial,string> trialBlocks=new System.Collections.Generic.Dictionary<Trial,string>();
        private int availabilityTick=-1, previousActive=-1, previousLocks=-1;
        private double previousScale=-1;
        private float previewThreat;
        private Map previewMap;
        private RogueRun availabilityRun;
        private static readonly Color[] tierColors={
            new Color32(184,206,209,255),new Color32(121,226,173,255),new Color32(125,190,255,255),
            new Color32(184,159,255,255),new Color32(249,196,99,255),new Color32(255,145,210,255)
        };
        private void DrawTrials(Rect area)
        {
            var active=owner.ActiveTrials.ToList();
            var paid=owner.PurchasedOffers.ToList();
            var choices=owner.TrialOffers.ToList();
            double scale=owner.TrialScale;
            int locked=owner.LockedQuestSlots;
            if(previousScale!=scale || previewMap!=Find.CurrentMap || availabilityRun!=owner || previousActive!=active.Count ||
                previousLocks!=locked || availabilityTick!=Find.TickManager.TicksGame/60)
            {
                previousScale=scale;
                previewMap=Find.CurrentMap;
                previewThreat=choices.Concat(paid).Any(t=>t.Raid) ? owner.TrialThreat() : 0;
                availabilityRun=owner;
                availabilityTick=Find.TickManager.TicksGame/60;
                previousActive=active.Count;
                previousLocks=locked;
                trialBlocks.Clear();
                locationCounts.Clear();
            }

            var slots=new Rect(0,area.y,(area.width-144)*.55f,34);
            string usage=locked==0 ? active.Count+" / "+owner.QuestSlots :
                Math.Max(0,owner.QuestSlots-active.Count-locked)+" free of "+owner.QuestSlots;
            RogueUI.Label(slots,"Quest slots   "+usage,RogueUI.Cyan);
            TooltipHandler.TipRegion(slots,RogueRun.StartingQuestSlots+" starting slots  ·  +"+(owner.QuestSlots-RogueRun.StartingQuestSlots)+" from endings\n"+
                "Up to "+owner.TrialOfferLimit+" offers per refresh. Each extra slot adds one offer.\n"+
                "Each required story ending adds one permanent quest slot on its first win. Royal Ascent branches share a slot.");
            string when=owner.TrialDays+" day"+(owner.TrialDays==1?"":"s");
            RogueUI.Label(new Rect(slots.xMax,area.y,area.width-slots.width-148,34),"Refresh in "+when,RogueUI.Muted,GameFont.Small,TextAnchor.MiddleRight);
            string shopBlock=owner.TrialShopBlock();
            if(RogueUI.Button(new Rect(area.width-136,area.y,136,34),"Buy trial offer",shopBlock==null,
                hint:shopBlock ?? "Spend RP for an extra random offer of a chosen rarity. Free offers refresh as usual."))
                Find.WindowStack.Add(new TrialShop(owner,trial=>{
                    availabilityTick=-1;
                    focusTrial=trial;
                }));

            float header=38;
            if(locked>0)
            {
                var row=new Rect(0,area.y+header,area.width,26);
                RogueUI.Label(row,owner.LockedSlotSummary().Truncate(row.width),RogueUI.Gold);
                TooltipHandler.TipRegion(row,owner.LockedSlotDetails());
                header+=30;
            }
            var body=new Rect(0,area.y+header,area.width,area.height-header);
            float height=body.width<740 ? 166 : 132;
            float ExtraHeight(Trial t) => string.IsNullOrEmpty(owner.Running(t.id)?.lastRejected) ? 0 : 25;
            float activeExtra=active.Sum(ExtraHeight);
            float total=activeExtra+(active.Count+paid.Count+choices.Count)*height+(active.Count>0?30:0)+(paid.Count>0?30:0)+30+(choices.Count==0?48:0);
            var view=new Rect(0,0,body.width-18,Math.Max(body.height,total));
            if(focusTrial!=null)
            {
                int row=active.IndexOf(focusTrial);
                float top=row>=0 ? 30+row*height+active.Take(row).Sum(ExtraHeight) : (active.Count>0 ? 30+active.Count*height+activeExtra : 0);
                if(row<0 && paid.Count>0)
                {
                    int bought=paid.IndexOf(focusTrial);
                    top+=bought<0 ? 30+paid.Count*height : bought*height;
                }
                trialScroll=new Vector2(0,Math.Min(top,view.height-body.height));
                focusTrial=null;
            }
            Widgets.BeginScrollView(body,ref trialScroll,view);
            float y=0;
            TrialState locate=null;
            void SectionRows(string label,System.Collections.Generic.List<Trial> rows)
            {
                RogueUI.Label(new Rect(0,y,view.width,26),label,RogueUI.Muted);
                y+=30;
                foreach(var trial in rows)
                {
                    float step=height+ExtraHeight(trial);
                    DrawTrialCard(new Rect(0,y,view.width,step-6),trial,ref locate);
                    y+=step;
                }
            }
            if(active.Count>0) SectionRows("IN PROGRESS",active);
            if(paid.Count>0) SectionRows("PURCHASED   ·   Kept until accepted or this life ends",paid);
            SectionRows("AVAILABLE   ·   Colony wealth   +"+TrialWealth.Bonus(scale)+"% permanent MP",choices);
            if(choices.Count==0)
                RogueUI.Label(new Rect(10,y,view.width-20,44),"No free offers left. New trials arrive every 5 days. Active trials continue.",RogueUI.Muted);
            Widgets.EndScrollView();
            // Closing the main tab clears owner, so finish drawing all cards first.
            if(locate!=null) LocateTrial(locate);
        }

        private const string MythicalWarning="This trial could derail your story and change the course of history.";

        private void DrawUnknownTrial(Rect card,Trial t,double scale,Color tint)
        {
            var run=owner;
            if(!trialBlocks.TryGetValue(t,out string block))trialBlocks[t]=block=run.TrialBlock(t);
            float width=card.width-194;
            RogueUI.Label(new Rect(15,card.y+6,width,26),"???   /   Mythical trial",tint);
            RogueUI.Label(new Rect(15,card.y+34,width,card.height-70),MythicalWarning,RogueUI.Gold);
            RogueUI.Label(new Rect(15,card.yMax-32,width,24),"Details revealed on acceptance.",RogueUI.Muted);
            string message=MythicalWarning+"\n\nThe objective, deadline, permanent MP and bonus item stay hidden until you accept. Effects may begin immediately and can outlast the trial."+
                "\n\nIf you abandon this trial\n"+run.ForfeitTerms(TrialTier.Mythical,false);
            TooltipHandler.TipRegion(new Rect(10,card.y,width,card.height),message);
            var action=new Rect(card.xMax-168,card.center.y-18,156,36);
            if(!RogueUI.Button(action,block==null ? "Accept the unknown" : "Unavailable",block==null,block==null,
                block==null ? message : "You cannot accept this trial right now."))return;
            var map=Find.CurrentMap;
            int points=t.Raid && previewThreat>0 ? t.FirstRaidPoints(previewThreat,scale) : 0;
            int reward=run.TrialReward(t);
            var dialog=Dialog_MessageBox.CreateConfirmation("Accept a Mythical trial?\n\n"+message,()=>{
                if(Find.CurrentMap!=map || run.TrialScale!=scale || run.TrialBlock(t)!=null || run.TrialReward(t)!=reward)
                    Messages.Message("This offer changed. Review the trial board.",MessageTypeDefOf.RejectInput,false);
                else run.AcceptTrial(t,points);
                trialScroll=Vector2.zero;
            });
            dialog.forcePause=true;
            Find.WindowStack.Add(dialog);
        }

        private void DrawTrialCard(Rect card,Trial t,ref TrialState locate)
        {
            var state=owner.Running(t.id);
            bool active=state!=null;
            double scale=state?.scale ?? previousScale;
            var tier=t.TierAt(scale);
            var tint=tierColors[(int)tier];
            RogueUI.TrialFrame(card,tint,(int)tier);
            if(!active && tier==TrialTier.Mythical)
            {
                DrawUnknownTrial(card,t,scale,tint);
                return;
            }
            float width=card.width-194;
            var title=new Rect(15,card.y+4,width,25);
            RogueUI.Label(title,t.title+"   ·   "+t.group+"   /   "+tier,tint);
            int target=owner.TrialTarget(t);
            int points=!active && t.Raid && previewThreat>0 ? t.FirstRaidPoints(previewThreat,scale) : 0;
            int days=state?.duration ?? t.Days(scale);
            string objective=t.Objective(target,days,state?.minQuality ?? t.MinimumQuality(scale),
                state?.moodPercent ?? t.MoodPercent(scale));
            string rejection=string.IsNullOrEmpty(state?.lastRejected) ? null : "Didn’t count  ·  "+state.lastRejected;
            RogueUI.Label(new Rect(15,card.y+29,width,card.height-86-(rejection==null ? 0 : 25)),objective,Color.white);
            if(rejection!=null)
                RogueUI.Label(new Rect(15,card.yMax-82,width,24),rejection.Truncate(width),RogueUI.Amber);
            string extra=active ? owner.RemainingObjectives(state) : null;
            string detail;
            if(active)
            {
                int left=owner.TrialTime(state);
                float elapsed=1f-left/(float)(days*GenDate.TicksPerDay);
                float fraction=target>0 ? state.progress/target : elapsed;
                detail=owner.TrialProgress(state)+"  ·  "+RogueRun.TrialClock(left)+" left";
                var bar=new Rect(15,card.yMax-7,width,3);
                Widgets.DrawBoxSolid(bar,RogueUI.Surface);
                bar.width*=Mathf.Clamp01(fraction);
                Widgets.DrawBoxSolid(bar,tint);
            }
            else
            {
                detail=(t.survival?"Survive ":"Time limit   ")+days+" days";
                if(t.id=="breach")detail+="   ·   Immediate containment breach";
                else if(t.Raid)detail+="   ·   "+(t.id=="horsemen" ? "Day 9 raid" : t.Simultaneous ? "Simultaneous raids" : "Immediate raid")+
                    (points>0 && !t.Simultaneous ? "   ·   "+points+" points" : "");
            }
            string block=null;
            if(!active && !trialBlocks.TryGetValue(t,out block))trialBlocks[t]=block=owner.TrialBlock(t);
            if(block!=null)extra=block;
            else if(t.Raid && extra==null && t.target>1 && (active || points>0))
                extra=(t.Simultaneous ? "Army points  ·  " : "Wave points  ·  ")+string.Join(" / ",Enumerable.Range(0,t.target).Select(i=>
                    RogueRun.WavePoints(state?.raidPoints ?? points,i).ToString("N0")))+"  ·  Hover for schedule";
            if(extra!=null)RogueUI.Label(new Rect(15,card.yMax-57,width,23),extra.Truncate(width),block!=null ? RogueUI.Gold : RogueUI.Muted);
            var prize=TrialPrize.For(t.id,tier);
            float detailWidth=width;
            bool inspecting=false;
            if(prize.item!=null)
            {
                // Keep the action buttons a consistent size and use the wide footer for long item names.
                string label=prize.Label;
                float w=Math.Min(width*.56f,Text.CalcSize(label).x+37);
                var loot=new Rect(15+width-w,card.yMax-34,w,24);
                Widgets.DrawHighlightIfMouseover(loot);
                Widgets.ThingIcon(new Rect(loot.x+2,loot.y+1,22,22),prize.item);
                RogueUI.Label(new Rect(loot.x+28,loot.y,w-28,24),label.Truncate(w-29),tint);
                TooltipHandler.TipRegion(loot,prize.Details);
                inspecting=Mouse.IsOver(loot);
                detailWidth-=w+8;
            }
            RogueUI.Label(new Rect(15,card.yMax-34,detailWidth,24),detail.Truncate(detailWidth),RogueUI.Cyan);
            string impact=tier+"   ·   "+Trial.Impact(tier);
            string tip=impact+"\n\n"+objective+"\n"+detail+(extra!=null ? "\n"+extra : "");
            if(rejection!=null)tip+="\n\n"+rejection;
            if(t.Encounter && !t.RoyalOrder && !t.IdeologyOrder && !t.Bio && !t.Dark)tip+="\n\n"+RogueRun.EncounterNotice(t.id);
            if(t.Raid && (active || points>0))tip+="\n"+RogueRun.WavePlan(t,state?.raidPoints ?? points);
            if(!inspecting)TooltipHandler.TipRegion(new Rect(10,card.y,width,card.height),tip);
            int mp=owner.TrialReward(t);
            var payout=new Rect(card.xMax-168,active ? card.y+8 : card.center.y-37,156,28);
            RogueUI.Label(payout,"+"+mp+" permanent MP",RogueUI.Gold,GameFont.Small,TextAnchor.MiddleCenter);
            int qualityBonus=state?.qualityBonus ?? t.QualityBonus(scale);
            string wealth=tier+"   ·   "+t.RatedMP(scale,qualityBonus).ToString("0.##")+" base permanent MP"+
                "\nColony wealth   +"+TrialWealth.Bonus(scale)+"% permanent MP";
            if(qualityBonus>0) wealth+="\nBase includes the larger of the tier minimum and the +"+qualityBonus+"% quality adjustment.";
            string cut=owner.TrialCutNotice();
            if(cut!="")wealth+="\n"+cut+". The reduction applies at completion.";
            TooltipHandler.TipRegion(payout,wealth+"\nThe reward includes any prestige bonus.\n"+
                "Difficulty and permanent MP follow the storyteller’s wealth curve.\n"+
                "Accepting locks the wealth bonus, up to +150%.");
            if(active)
            {
                if(!locationCounts.TryGetValue(t,out int count))locationCounts[t]=count=RogueRun.TrialLocations(state).Count;
                string pin=state.pinned ? "Unpin from map" : "Pin to map";
                if(RogueUI.Button(new Rect(payout.x,payout.yMax+3,count>0 ? 74 : 156,34),
                    count>0 ? (state.pinned ? "Unpin" : "Pin") : pin,selected:state.pinned,hint:pin))
                    state.pinned=!state.pinned;
                if(count>0 && RogueUI.Button(new Rect(payout.x+80,payout.yMax+3,76,34),"Locate",
                    hint:count==1 ? "Jump to the current objective." :
                    "Jump to target "+(state.nextLocation%count+1)+" of "+count+". Use Locate again to cycle through targets."))
                    locate=state;
            }
            if(RogueUI.Button(new Rect(payout.x,active ? payout.yMax+42 : card.center.y-4,156,36),active?"Abandon trial":
                block==null ? "Accept trial" : block.Truncate(148),block==null,!active && block==null,block))
            {
                var run=owner;
                var offerMap=Find.CurrentMap;
                bool hunting=!active && t.id=="hunt";
                var pack=hunting ? run.HuntPack(offerMap,points) : default;
                if(hunting && pack.kind==null)
                {
                    availabilityTick=-1;
                    Messages.Message("No local predator pack fits the current threat points.",MessageTypeDefOf.RejectInput,false);
                    return;
                }
                string text=active ? "Abandon "+t.title+"? You will lose your progress on this trial and receive no reward." :
                    t.title+"   ·   "+days+" days\n"+impact+"\n\n"+objective+"\n\n"+wealth+"\nReward   +"+mp+" permanent MP"+
                    (prize.item!=null ? "\nBonus item   "+prize.Label : "")+"\nLowering the threat scale fails this trial. Unfinished trials expire at reincarnation.";
                text+=(active ? "\n\n" : "\n\nIf you abandon this trial\n")+run.ForfeitTerms(tier,active);
                if(!active && t.Encounter && !t.RoyalOrder && !t.IdeologyOrder && !t.Bio && !t.Dark)text+="\n\n"+RogueRun.EncounterNotice(t.id);
                if(!active && t.Raid)
                {
                    string wave=hunting ? "Immediate pack   ·   "+pack.count+" × "+pack.kind.LabelCap+"   ·   "+
                        pack.kind.combatPower.ToString("0.##")+" points each" : RogueRun.WavePlan(t,points);
                    text+="\n\n"+wave+"\nAbandoning the trial leaves attackers on the map. Dismissing them with Divine Intervention forfeits this reward.";
                    if(ModsConfig.OdysseyActive)text+="\nLeaving by gravship during an attack fails this trial. Future waves follow you between attacks.";
                }
                if(!active && t.id=="breach") text+="\n\nAll eligible captives will be released immediately. Abandoning the trial does not put them back.";
                if(!active && t.id=="pandora") text+="\n\nThe first event triggers immediately. Further events arrive on days 3, 6, 9 and 12.";
                if(!active && t.Calamity && ModsConfig.OdysseyActive)
                    text+="\n\nThis calamity follows your gravship until the trial ends.";
                var confirm=Dialog_MessageBox.CreateConfirmation(text,()=>{
                    if(active)
                    {
                        if(run.Running(t.id)==state) run.AbandonTrial(t);
                    }
                    else if(offerMap!=Find.CurrentMap || run.TrialScale!=scale || run.TrialReward(t)!=mp ||
                        hunting && run.HuntPack(offerMap,points)!=pack)
                        Messages.Message("Trial terms changed. Review the new offer before accepting.",MessageTypeDefOf.RejectInput,false);
                    else run.AcceptTrial(t,points);
                    trialScroll=Vector2.zero;
                });
                confirm.forcePause=true;
                Find.WindowStack.Add(confirm);
            }
        }
    }
}
