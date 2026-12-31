using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld.Planet;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueTab
    {
        private Vector2 miracleScroll;
        private void ChooseMiracle(Miracle power,string name,string detail,string price)
        {
            var run=owner;
            var map=Find.CurrentMap;
            void Confirm(Pawn target,Caravan caravan,PlanetTile destination)
            {
                var prompt="Spend "+price+" on "+name+"?\n\n"+detail;
                if(target!=null)prompt+="\n\n"+target.LabelShortCap;
                if(caravan!=null)prompt+="\n\n"+caravan.LabelCap+"  →  Tile "+destination.tileId;
                if(run.MiracleTrialWarning(power,map) is string warning)prompt+="\n\n"+warning;
                var dialog=Dialog_MessageBox.CreateConfirmation(prompt,()=>{
                    if(run.InvokeSelectedMiracle(power,map,target,caravan,destination))
                        Messages.Message(name+"  ·  "+price+" spent.",MessageTypeDefOf.PositiveEvent,false);
                },true,name);
                dialog.forcePause=true;
                Find.WindowStack.Add(dialog);
            }
            void Destination(Caravan caravan)
            {
                Find.MainTabsRoot.EscapeCurrentTab(false);
                CameraJumper.TryJumpAndSelect(caravan);
                Find.WorldTargeter.BeginTargeting(info=>{
                    if(!RogueRun.GateDestination(caravan,info.Tile))return false;
                    Confirm(null,caravan,info.Tile);
                    return true;
                },true,extraLabelGetter:info=>RogueRun.GateDestination(caravan,info.Tile)
                    ? "Teleport "+caravan.LabelCap+" here" : "Choose a different passable tile",showCancelButton:true);
            }

            List<FloatMenuOption> options;
            if(power is Miracle.TheChosenOne or Miracle.ImperialMandate or Miracle.Ascension)
                options=run.ChampionTargets(power).Select(p=>new FloatMenuOption(p.LabelShortCap,
                    ()=>Confirm(p,null,PlanetTile.Invalid))).ToList();
            else if(power==Miracle.CelestialGate)
                options=Find.WorldObjects.Caravans.Where(c=>c.Spawned && c.IsPlayerControlled)
                    .Select(c=>new FloatMenuOption(c.LabelCap+"  ·  Tile "+c.Tile.tileId,()=>Destination(c))).ToList();
            else
            {
                Confirm(null,null,PlanetTile.Invalid);
                return;
            }
            if(options.Count>0)Find.WindowStack.Add(new FloatMenu(options));
            else Messages.Message("No eligible targets. Your Miracle Points are unchanged.",MessageTypeDefOf.RejectInput,false);
        }

        private void DrawMiracles(Rect area)
        {
            float half=(area.width-8)/2;
            void Balance(float x,string label,int value,Color tint)
            {
                var box=new Rect(x,0,half,48);
                Widgets.DrawBoxSolid(box,RogueUI.Panel);
                Widgets.DrawBoxSolid(new Rect(x,0,3,48),tint);
                RogueUI.Icon(new Rect(x+10,10,28,28),RogueUI.Glyph.Grace,tint);
                RogueUI.Label(new Rect(x+44,0,half-120,48),label,RogueUI.Muted);
                RogueUI.Label(new Rect(x+half-74,0,62,48),value.ToString("N0"),tint,GameFont.Medium,TextAnchor.MiddleRight);
                TooltipHandler.TipRegion(box,"Earn 1 Miracle Point per prestige and 1 more for every full 10,000 Max Points sacrificed. Miracle Points refill with each new life.");
            }
            Balance(0,"Available Miracle Points",owner.MiraclePoints,RogueUI.Grace);
            Balance(half+8,"Maximum Miracle Points",owner.MaximumMiraclePoints,RogueUI.Grace);

            var areaList=new Rect(0,58,area.width,area.height-58);
            float step=area.width<645 ? 104 : 83;
            float contentHeight=step*Enum.GetValues(typeof(Miracle)).Cast<Miracle>().Count(m=>RogueRun.MissingExpansion(m)==null);
            bool scroll=areaList.height<contentHeight;
            var view=new Rect(0,0,area.width-(scroll?18:0),Math.Max(areaList.height,contentHeight));
            Widgets.BeginScrollView(areaList,ref miracleScroll,view);
            int index=0;
            void Row(Miracle power,string name,string detail)
            {
                if(RogueRun.MissingExpansion(power)!=null)return;
                var row=new Rect(0,index*step,view.width,step-4);
                index++;
                if(row.yMax<miracleScroll.y || row.y>miracleScroll.y+areaList.height)return;
                Widgets.DrawBoxSolid(row,index%2==1 ? RogueUI.Panel : RogueUI.Surface);
                int cost=RogueRun.MiracleCost(power);
                string price=cost==1 ? "1 Miracle Point" : cost+" Miracle Points";
                string block=owner.MiracleBlock(power);
                RogueUI.Label(new Rect(12,row.y+4,row.width-180,25),name,RogueUI.Grace);
                RogueUI.Label(new Rect(12,row.y+30,row.width-180,row.height-30),detail,RogueUI.Muted,GameFont.Small,TextAnchor.UpperLeft);
                var button=new Rect(row.xMax-158,row.center.y-19,148,38);
                string label=block=="Insufficient points" ? price : block??price;
                string hint=price+"\n"+detail+(block==null ? "" : "\n"+block);
                if(RogueUI.Button(button,label,block==null,block==null,hint,RogueUI.Grace))
                    ChooseMiracle(power,name,detail,price);
            }
            Row(Miracle.DivineIntervention,"Divine Intervention","Dismiss active raiders on this map immediately.");
            Row(Miracle.SecondChance,"Second Chance","Resurrect the protagonist at their next death in this life.");
            Row(Miracle.PerfectRestoration,"Perfect Restoration","Heal all colonists and regrow missing body parts. Installed parts stay in place.");
            Row(Miracle.EternalYouth,"Eternal Youth","Return adult colonists older than 21 to biological age 21.");
            Row(Miracle.RewriteReality,"Rewrite Reality","End negative conditions affecting this map. Active sources can cause them again.");
            Row(Miracle.CollectiveEnlightenment,"Collective Enlightenment","All colonists except the protagonist gain 2 levels in each enabled skill, up to 20.");
            Row(Miracle.Awakening,"Awakening","Every companion on this map gains 1 psylink level, up to their cap. The protagonist is excluded.");
            Row(Miracle.VoidDescent,"Void Descent","Each companion on this map gains a random Anomaly blessing. The protagonist is excluded.");
            Row(Miracle.Genesis,"Genesis","Turn all exposed natural soil on this map into rich soil.");
            Row(Miracle.BountifulHarvest,"Bountiful Harvest","Fully grow all planted crops on this map.");
            Row(Miracle.DivineInspiration,"Divine Inspiration","Give each eligible colonist a random inspiration suited to their skills.");
            Row(Miracle.GoldenAge,"Golden Age","All colonists gain +50% global work speed and +20 mood for "+RogueRun.GoldenAgeDays+" days.");
            Row(Miracle.AbsoluteLoyalty,"Absolute Loyalty","Recruit all eligible prisoners across the colony.");
            Row(Miracle.Paradise,"Paradise","Keep the outdoor temperature on this map at 21°C for 60 days.");
            Row(Miracle.UniversalPeace,"Universal Peace","Restore relations to at least neutral with every faction open to peace.");
            Row(Miracle.MachineAscension,"Machine Ascension","Repair, recharge and resurrect colony mechs on this map. Dead mechs need a corpse.");
            Row(Miracle.DivineRevelation,"Divine Revelation","Convert every colonist to the protagonist’s ideology.");
            Row(Miracle.CelestialVoyage,"Celestial Voyage","Refuel the gravship on this map and reset its launch cooldown.");
            Row(Miracle.DivineArchitecture,"Divine Architecture","Finish unblocked construction plans on this map for free. Return delivered materials.");
            Row(Miracle.MastersTouch,"Master’s Touch","Raise equipped weapon and apparel quality on this map by one tier, up to Legendary.");
            Row(Miracle.Reconstruction,"Reconstruction","Repair colony buildings, weapons and apparel on this map.");
            Row(Miracle.JudgementDay,"Judgement Day","Strike every hostile pawn on this map with divine lightning.");
            Row(Miracle.Bloodlust,"Bloodlust","Double melee damage, halve ranged cooldowns and suppress pain for 24 hours.");
            Row(Miracle.GuardianAngel,"Guardian Angel","Each companion survives one lethal injury this life and collapses for six hours.");
            Row(Miracle.DivineDisarmament,"Divine Disarmament","Destroy the equipped weapons of all hostile pawns on this map.");
            Row(Miracle.BoundlessPotential,"Boundless Potential","Give each companion three random major passions in eligible skills.");
            Row(Miracle.ChosenChampions,"Chosen Champions","Give each companion a random, compatible beneficial trait.");
            Row(Miracle.TranscendentLearning,"Transcendent Learning","Companions learn skills five times as fast for 30 days.");
            Row(Miracle.TheChosenOne,"The Chosen One","Choose a companion to gain level 20 and major passions in enabled skills, plus three beneficial traits.");
            Row(Miracle.UnbreakableWill,"Unbreakable Will","Protect all colonists from mental breaks for 30 days.");
            Row(Miracle.ImperialMandate,"Imperial Mandate","Choose a colonist to receive 100 honor from the Empire.");
            Row(Miracle.SacredArsenal,"Sacred Arsenal","Give eligible colonists a persona weapon in their inventory, favoring their strongest combat skill.");
            Row(Miracle.PerfectChildhood,"Perfect Childhood","Raise every eligible child to the maximum growth tier for their current growth period.");
            Row(Miracle.Purification,"Purification","Clear pollution, toxic buildup and toxic wastepacks on this map.");
            Row(Miracle.Ascension,"Ascension","Choose a companion to receive Void touched and three compatible Anomaly blessings.");
            Row(Miracle.CelestialGate,"Celestial Gate","Choose a caravan and teleport it to a passable world tile.");
            Row(Miracle.LimitlessHorizons,"Limitless Horizons","Launch your gravships without fuel or cooldowns for 15 days. Normal range limits apply.");
            Row(Miracle.PlanetarySurvey,"Planetary Survey","Reveal mineral veins on this map and locate existing deep deposits without a scanner.");
            Row(Miracle.Omniscience,"Omniscience","Finish all visible research projects, including modded research.");
            Row(Miracle.AgeOfHeroes,"Age of Heroes","Give all companions level 20 and major passions in enabled skills, plus two beneficial traits.");
            Row(Miracle.GardenOfEden,"Garden of Eden","Colonists need no food, sleep or recreation for 60 days.");
            Row(Miracle.DivineTreasury,"Divine Treasury",RogueRun.TreasuryContents);
            Row(Miracle.Apotheosis,"Apotheosis","Double movement, manipulation, consciousness and work speed. Prevent aging and disease for this life.");
            Widgets.EndScrollView();
        }
    }
}
