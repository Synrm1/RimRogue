using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        internal string DebugOfferBlock(Trial trial)
        {
            if(!CanDebug || trial==null || Trial.Get(trial.id)!=trial)return "Trial testing unavailable";
            if(GravshipInFlight)return "Wait for landing";
            if(!Here || !hero.Map.IsPlayerHome)return "Open the protagonist’s home map";
            return Running(trial.id)!=null ? "Already active" : null;
        }

        // Any catalog entry can be inspected on the board, even before it is playable.
        internal bool DebugOfferTrial(Trial trial)
        {
            if(DebugOfferBlock(trial)!=null)return false;
            if(board.next<=Now)EnsureTrials();
            if(board.purchasedOffers.Contains(trial.id))return true;
            board.offers.Remove(trial.id);
            board.offers.Insert(0,trial.id);
            return true;
        }

        internal string DebugStartBlock(Trial trial)
        {
            string reason=DebugOfferBlock(trial);
            if(reason!=null)return reason;
            // Keep real setup checks (e.g. world sites, installed DLC, conflicting encounters).
            // A developer can repeat a trial without waiting for a refresh, slot or cooldown.
            Rand.PushState();
            try { return TrialSetupRequirement(trial,hero.Map) ?? TrialStartCondition(trial); }
            finally { Rand.PopState(); }
        }

        internal bool DebugStartTrial(Trial trial)
        {
            string reason=DebugStartBlock(trial);
            if(reason!=null)
            {
                Messages.Message(reason,MessageTypeDefOf.RejectInput,false);
                return false;
            }
            int points=trial.Raid ? trial.FirstRaidPoints(TrialThreat(),TrialScale) : 0;
            return StartTrial(trial,points);
        }
    }

    public sealed partial class RogueTab
    {
        private sealed class TrialTester : Window
        {
            private readonly RogueRun run;
            private readonly Action<Trial> showBoard;
            private readonly double scale;
            private readonly Trial[] catalog;
            private Trial[] matches;
            private Trial selected;
            private string query="",offerBlock,startBlock;
            private TrialGroup? group;
            private TrialTier? rarity;
            private Vector2 listScroll,detailScroll;

            public override Vector2 InitialSize=>new Vector2(Math.Min(930,UI.screenWidth-24),Math.Min(612,UI.screenHeight-28));

            internal TrialTester(RogueRun run,Action<Trial> showBoard)
            {
                this.run=run;
                this.showBoard=showBoard;
                forcePause=absorbInputAroundWindow=doCloseX=true;
                closeOnAccept=false;
                scale=run.TrialScale;
                catalog=Trial.All.OrderBy(t=>t.title,StringComparer.OrdinalIgnoreCase).ThenBy(t=>t.group).ToArray();
                Filter();
            }

            private TrialTier Tier(Trial t)=>t.TierAt(run.Running(t.id)?.scale ?? scale);

            private void Filter()
            {
                var term=query.Trim();
                matches=catalog.Where(t=>
                    (!group.HasValue || t.group==group) && (!rarity.HasValue || Tier(t)==rarity) &&
                    (t.title.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 ||
                     t.id.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
                listScroll=Vector2.zero;
                Pick(matches.FirstOrDefault());
            }

            // A paused window only needs to run potentially expensive map checks on selection.
            private void Pick(Trial trial)
            {
                selected=trial;
                detailScroll=Vector2.zero;
                offerBlock=run.DebugOfferBlock(trial);
                startBlock=offerBlock ?? run.DebugStartBlock(trial);
            }

            private void Dropdown<T>(Rect rect,string all,T? current,Action<T?> set) where T:struct,Enum
            {
                if(!RogueUI.Button(rect,(current?.ToString() ?? all)+"  ▾",selected:current.HasValue))return;
                var options=new List<FloatMenuOption>{new FloatMenuOption(all,()=>{set(null);Filter();})};
                foreach(T item in Enum.GetValues(typeof(T)))
                    options.Add(new FloatMenuOption(item.ToString(),()=>{set(item);Filter();}));
                Find.WindowStack.Add(new FloatMenu(options));
            }

            public override void DoWindowContents(Rect rect)
            {
                if(!run.CanDebug){Close(false);return;}
                float w=rect.width;
                RogueUI.Label(new Rect(0,0,w-30,33),"Trial tester",RogueUI.Cyan,GameFont.Medium);
                RogueUI.Label(new Rect(0,0,w-38,33),matches.Length+" / "+catalog.Length+" trials",RogueUI.Muted,
                    GameFont.Small,TextAnchor.MiddleRight);
                float filter=Math.Min(158,w*.22f);
                var input=new Rect(0,41,w-2*filter-86,32);
                string value=Widgets.TextField(input,query,100);
                if(value!=query){query=value;Filter();}
                if(query.Length==0)RogueUI.Label(input.ContractedBy(5),"Search by trial name or ID",RogueUI.Muted);
                Dropdown(new Rect(input.xMax+6,41,filter,32),"All groups",group,v=>group=v);
                Dropdown(new Rect(input.xMax+12+filter,41,filter,32),"All rarities",rarity,v=>rarity=v);
                if(RogueUI.Button(new Rect(w-68,41,68,32),"Clear",group!=null || rarity!=null || query!=""))
                {
                    UI.UnfocusCurrentTextField();
                    query="";
                    group=null;
                    rarity=null;
                    Filter();
                }
                var list=new Rect(0,85,Mathf.Floor(w*.44f),rect.height-85);
                if(matches.Length==0)
                {
                    RogueUI.Label(new Rect(0,96,w,40),"No trials match these filters.",RogueUI.Muted);
                    return;
                }
                DrawList(list);
                DrawSelection(new Rect(list.xMax+12,list.y,w-list.width-12,list.height));
            }

            private void DrawList(Rect list)
            {
                const float step=52;
                var view=new Rect(0,0,list.width-18,Math.Max(list.height,step*matches.Length));
                Widgets.BeginScrollView(list,ref listScroll,view);
                int first=Math.Max(0,(int)(listScroll.y/step));
                int last=Math.Min(matches.Length,Mathf.CeilToInt((listScroll.y+list.height)/step)+1);
                for(int i=first;i<last;i++)
                {
                    var t=matches[i];
                    var row=new Rect(0,i*step,view.width,step-3);
                    var tier=Tier(t);
                    var tint=tierColors[(int)tier];
                    bool chosen=selected==t;
                    Widgets.DrawBoxSolid(row,chosen ? Color.Lerp(RogueUI.Surface,tint,.18f) : RogueUI.Panel);
                    Widgets.DrawBoxSolid(new Rect(0,row.y,chosen?4:2,row.height),tint);
                    if(Mouse.IsOver(row))Widgets.DrawHighlight(row);
                    RogueUI.Label(new Rect(12,row.y+1,row.width-18,24),t.title.Truncate(row.width-20),Color.white);
                    string sub=t.group+"   ·   "+tier+(run.Running(t.id)!=null?"   ·   Active":"");
                    RogueUI.Label(new Rect(12,row.y+23,row.width-18,23),sub.Truncate(row.width-20),tint);
                    if(Widgets.ButtonInvisible(row))Pick(t);
                }
                Widgets.EndScrollView();
            }

            private void DrawSelection(Rect panel)
            {
                var t=selected;
                var state=run.Running(t.id);
                double level=state?.scale ?? scale;
                var tier=Tier(t);
                var tint=tierColors[(int)tier];
                int days=state?.duration ?? t.Days(level);
                string objective=t.Objective(state?.goal ?? t.Target(level),days,state?.minQuality ?? t.MinimumQuality(level),
                    state?.moodPercent ?? t.MoodPercent(level));
                string terms=days+" days   ·   +"+run.TrialReward(t)+" permanent MP";
                var prize=TrialPrize.For(t.id,tier);
                if(prize.item!=null)terms+="\n"+prize.Label;
                if(t.Raid && startBlock==null)objective+="\n\n"+RogueRun.WavePlan(t,t.FirstRaidPoints(run.TrialThreat(),level));
                if(t.Encounter && !t.RoyalOrder && !t.IdeologyOrder && !t.Bio && !t.Dark)objective+="\n\n"+RogueRun.EncounterNotice(t.id);
                RogueUI.TrialFrame(panel,tint,(int)tier);
                var inner=panel.ContractedBy(14);
                var info=new Rect(inner.x,inner.y,inner.width,inner.height-55);
                string status=startBlock==null ? "Ready to start" : "Start test unavailable  ·  "+startBlock;
                string text=t.group+"   /   "+tier+"   ·   "+t.id+"\n\n"+objective+"\n\n"+terms+
                    "\n\n"+status+"\n\nSpawn offer puts this trial first on the board. Normal acceptance rules apply."+
                    "\n\nStart test skips the draw, slot limit and cooldown. Rewards and forfeiture penalties apply to this save.";
                var view=new Rect(0,0,info.width-18,0);
                view.height=Math.Max(info.height,40+Text.CalcHeight(text,view.width));
                Widgets.BeginScrollView(info,ref detailScroll,view);
                RogueUI.Label(new Rect(0,0,view.width,32),t.title,tint,GameFont.Medium);
                RogueUI.Label(new Rect(0,40,view.width,view.height-40),text,Color.white,GameFont.Small,TextAnchor.UpperLeft);
                Widgets.EndScrollView();

                float half=(inner.width-8)/2;
                var offer=new Rect(inner.x,inner.yMax-39,half,39);
                if(RogueUI.Button(offer,"Spawn offer",offerBlock==null,hint:offerBlock) && run.DebugOfferTrial(t))
                    ReturnToBoard(t);
                if(RogueUI.Button(new Rect(offer.xMax+8,offer.y,half,39),"Start test",startBlock==null,true,startBlock,tint))
                {
                    string warning=tier==TrialTier.Mythical ? MythicalWarning+"\n\n" : "";
                    var dialog=Dialog_MessageBox.CreateConfirmation("Start "+t.title+" now?\n\n"+warning+objective+
                        "\n\n"+terms+"\n\nThis affects your current save immediately. Abandoning the trial applies the usual penalties.",
                        ()=>{
                            if(run.DebugStartTrial(t))ReturnToBoard(t);
                            else Pick(t);
                        },true,"Start test");
                    dialog.forcePause=true;
                    Find.WindowStack.Add(dialog);
                }
            }

            private void ReturnToBoard(Trial trial)
            {
                Close(false);
                showBoard(trial);
            }
        }
    }
}
