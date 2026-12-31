using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void SurveyOverlay(Map ___map,ref bool __result)
        {
            if(!__result && RogueRun.Live?.Surveyed(___map)==true)__result=true;
        }
    }

    public sealed partial class RogueRun
    {
        private int horizonsUntil;
        private List<int> surveyedMaps=new List<int>();
        internal bool HorizonsActive => ModsConfig.OdysseyActive && Now<horizonsUntil;

        private void SaveExpeditions()
        {
            Scribe_Values.Look(ref horizonsUntil,"miracleHorizonsUntil");
            Scribe_Collections.Look(ref surveyedMaps,"miracleSurveyedMaps",LookMode.Value);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)surveyedMaps??=new List<int>();
        }

        internal static bool GateDestination(Caravan caravan,PlanetTile tile) =>
            caravan is { Spawned:true, IsPlayerControlled:true } && tile.Valid && tile!=caravan.Tile &&
            tile.Layer==caravan.Tile.Layer && Find.WorldGrid.InBounds(tile) && !Find.World.Impassable(tile);

        private static bool MoveCaravan(Caravan caravan,PlanetTile tile)
        {
            if(!GateDestination(caravan,tile))return false;
            caravan.Tile=tile;
            caravan.Notify_Teleported();
            CameraJumper.TryJumpAndSelect(caravan);
            return true;
        }

        private bool OpenHorizons()
        {
            if(HorizonsActive || !Find.Maps.Any(m=>m.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>().Any()))
                return false;
            horizonsUntil=Now+15*Day;
            foreach(var m in Find.Maps)
                foreach(var engine in m.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>())
                    if(engine.cooldownCompleteTick>Now)engine.cooldownCompleteTick=Now;
            return true;
        }

        private static bool CompleteResearch()
        {
            var manager=Find.ResearchManager;
            bool changed=false;
            // Take a snapshot so projects newly exposed by a story event stay with that story.
            var projects=DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .Where(p=>!p.IsFinished && !p.IsHidden && (p.baseCost>0 || p.knowledgeCost>0)).ToList();
            foreach(var project in projects)
            {
                if(project.IsFinished)continue;
                try
                {
                    manager.FinishProject(project,false,null,false);
                    if(project.IsFinished && manager.IsCurrentProject(project))manager.StopProject(project);
                }
                catch(Exception e)
                {
                    Log.Warning("[Rim Rogue] Could not finish "+project.defName+" with Omniscience. "+e.GetBaseException().Message);
                }
                changed|=project.IsFinished;
            }
            return changed;
        }

        internal const string TreasuryContents="10,000 silver, 1,000 gold, 1,500 plasteel, 1,000 uranium, 150 components and 30 advanced components.";
        private static bool SendTreasury(Map map)
        {
            var cargo=new List<Thing>();
            void Add(ThingDef def,int count)
            {
                while(count>0)
                {
                    var item=ThingMaker.MakeThing(def);
                    item.stackCount=Math.Min(Math.Max(1,def.stackLimit),count);
                    count-=item.stackCount;
                    cargo.Add(item);
                }
            }
            Add(ThingDefOf.Silver,10000);
            Add(ThingDefOf.Gold,1000);
            Add(ThingDefOf.Plasteel,1500);
            Add(ThingDefOf.Uranium,1000);
            Add(ThingDefOf.ComponentIndustrial,150);
            Add(ThingDefOf.ComponentSpacer,30);
            return TrialSupplies.Deliver(map,DropCellFinder.TradeDropSpot(map),cargo);
        }

        internal bool Surveyed(Map map) => map!=null && surveyedMaps.Contains(map.uniqueID);

        private bool Survey(Map map)
        {
            if(Surveyed(map))return false;
            var deposits=new Dictionary<IntVec3,ThingDef>();
            var underground=new Dictionary<IntVec3,ThingDef>();
            // Only expose mineral rock. Leave rooms, threats, and the rest of the fog intact.
            foreach(var rock in map.listerThings.AllThings.OfType<Mineable>().ToList())
            {
                var props=rock.def.building;
                if(props?.mineableThing==null || !(props.isResourceRock || props.veinMineable))continue;
                deposits[rock.Position]=props.mineableThing;
            }
            // RimWorld creates new deep deposits when a scan succeeds. Read all existing
            // deposits, including any created by mods, without inventing additional ore.
            foreach(var cell in map.AllCells)
                if(map.deepResourceGrid.CountAt(cell)>0 && map.deepResourceGrid.ThingDefAt(cell) is ThingDef d)
                    underground[cell]=d;
            if(deposits.Count+underground.Count==0)return false;
            var targets=new List<GlobalTargetInfo>();
            var summary=new List<string>();
            void AddVeins(Dictionary<IntVec3,ThingDef> cells,string label)
            {
                var stack=new Stack<IntVec3>();
                foreach(var mineral in cells.GroupBy(pair=>pair.Value).OrderBy(g=>g.Key.label))
                {
                    var remaining=new HashSet<IntVec3>(mineral.Select(pair=>pair.Key));
                    int count=0;
                    foreach(var pair in mineral)
                    {
                        if(!remaining.Remove(pair.Key))continue;
                        count++;
                        targets.Add(new GlobalTargetInfo(pair.Key,map));
                        stack.Push(pair.Key);
                        while(stack.Count>0)
                        {
                            var at=stack.Pop();
                            foreach(var dir in GenAdj.AdjacentCells)
                                if(remaining.Remove(at+dir))stack.Push(at+dir);
                        }
                    }
                    summary.Add(label+"  ·  "+mineral.Key.LabelCap+"  × "+count);
                }
            }
            AddVeins(underground,"Deep");
            AddVeins(deposits,"Rock");
            foreach(var cell in deposits.Keys)
                if(cell.Fogged(map))map.fogGrid.Unfog(cell);
            surveyedMaps.Add(map.uniqueID);
            Find.LetterStack.ReceiveLetter("Planetary Survey",string.Join("\n",summary)+
                "\n\nUse the letter targets to visit each vein. Select a deep drill to view buried deposits.",
                LetterDefOf.PositiveEvent,new LookTargets(targets));
            return true;
        }
    }
}
