using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal static class TrialSupplies
    {
        internal static bool Deliver(Map map,IntVec3 near,Thing item)=>Deliver(map,near,new List<Thing>{item});

        // Only accept detached stacks. A rejected batch stays with the caller for retry.
        internal static bool Deliver(Map map,IntVec3 near,List<Thing> items)
        {
            if(map==null || map.Disposed || !near.InBounds(map) || items.NullOrEmpty() ||
                items.Any(t=>t==null || t.Destroyed || t.Spawned || t.ParentHolder!=null ||
                    t.def.category!=ThingCategory.Item || t.stackCount<1 || t.stackCount>t.def.stackLimit) ||
                items.Distinct().Count()!=items.Count)return false;

            // A pod opens by placing its contents near the impact cell. Check for enough
            // clear ground for the entire batch, including non-stackable rewards.
            bool surface=map.generatorDef?.isUnderground==false && !map.IsPocketMap && !map.Tile.LayerDef.isSpace &&
                !map.Biome.inVacuum && Current.ProgramState==ProgramState.Playing;
            var cells=new List<IntVec3>();
            foreach(var cell in GenRadial.RadialCellsAround(near,24f,true))
            {
                if(!Clear(cell,map) || !map.reachability.CanReach(near,cell,PathEndMode.OnCell,TraverseParms.For(TraverseMode.PassDoors)))continue;
                if(cells.Count<items.Count)cells.Add(cell);
                if(surface && !cell.Roofed(map) && !cell.GetTerrain(map).IsSubstructure &&
                    map.terrainGrid.FoundationAt(cell)?.IsSubstructure!=true &&
                    DropCellFinder.IsGoodDropSpot(cell,map,false,false,false) &&
                    GenRadial.RadialCellsAround(cell,4f,false).Where(c=>Clear(c,map)).Take(items.Count).Count()==items.Count)
                {
                    if(TryPod(map,cell,items))return true;
                    surface=false;
                }
                if(!surface && cells.Count==items.Count)break;
            }
            if(cells.Count<items.Count)return false;

            // Closed maps and cramped bases still receive the original stacks. Never
            // merge into existing goods so an interrupted delivery can be rolled back.
            bool placed=false;
            try
            {
                for(int i=0;i<items.Count;i++)
                    if(!GenPlace.TryPlaceThing(items[i],cells[i],map,ThingPlaceMode.Direct))return false;
                placed=true;
                TrialArrivals.Land(cells[0],map);
                return true;
            }
            finally
            {
                if(!placed)foreach(var item in items)if(item.Spawned)item.DeSpawn();
            }
        }

        private static bool Clear(IntVec3 cell,Map map)=>cell.InBounds(map) && !cell.Fogged(map) &&
            cell.Standable(map) && !cell.GetTerrain(map).IsWater && cell.GetTerrain(map).defName is not ("Space" or "EmptySpace") &&
            cell.GetThingList(map).All(t=>t is Filth or Mote || t is Plant && t.def.plant?.IsTree==false);

        private static bool TryPod(Map map,IntVec3 cell,List<Thing> items)
        {
            var pod=new ActiveTransporterInfo{openDelay=30,leaveSlag=false};
            bool sent=false;
            try
            {
                foreach(var item in items)
                    if(!pod.innerContainer.TryAdd(item,false))return false;
                DropPodUtility.MakeDropPodAt(cell,map,pod);
                sent=items.All(t=>t.MapHeld==map);
            }
            catch(Exception ex)
            {
                // Another mod can throw after the skyfaller has already spawned.
                sent=items.All(t=>t.MapHeld==map);
                Log.WarningOnce("[Rim Rogue] Trial supply pod interrupted. "+ex.GetBaseException().Message,83421531);
            }
            finally
            {
                if(!sent)pod.innerContainer.Clear();
            }
            return sent;
        }
    }
}
