using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    internal static class TrialArrivals
    {
        // Keep the original pawn on its intended tile. Guest quests, lord jobs,
        // medical checks and trial cleanup all use it in the same tick.
        internal static void Spawn(Pawn pawn,IntVec3 cell,Map map,bool skip=false)
        {
            GenSpawn.Spawn(pawn,cell,map);
            if(pawn.Spawned)Show(pawn.Position,map,pawn.RaceProps.IsMechanoid,skip);
        }

        internal static void Land(IntVec3 cell,Map map)=>Show(cell,map,false,false);
        internal static void Skip(Pawn pawn)=>Show(pawn.Position,pawn.Map,false,true);

        // One arrival per cluster avoids a wall of impact sounds from large raids.
        private static int lastTick=-1,lastMap=-1;
        private static readonly List<IntVec3> recent=new List<IntVec3>();

        private static void Show(IntVec3 cell,Map map,bool mech,bool skip)
        {
            if(map==null || !cell.InBounds(map) || Current.ProgramState!=ProgramState.Playing)return;
            int tick=Find.TickManager.TicksGame;
            if(lastTick!=tick || lastMap!=map.uniqueID)
            {
                recent.Clear();
                lastTick=tick;
                lastMap=map.uniqueID;
            }
            if(recent.Count>=12)return;
            foreach(var prior in recent)if(prior.InHorDistOf(cell,2.5f))return;
            recent.Add(cell);

            // Visual randomness must never change the next visitor, wave or loot roll.
            Rand.PushState(Gen.HashCombineInt(cell.GetHashCode(),tick));
            try
            {
                var pod=DefDatabase<FleckDef>.GetNamedSilentFail(mech?"RimRogue_TrialMechPod":"RimRogue_TrialPod");
                if(skip || cell.Roofed(map) || map.generatorDef.isUnderground || pod==null)
                {
                    EffecterDefOf.Skip_ExitNoDelay.Spawn(cell,map,.75f).Cleanup();
                    return;
                }
                var target=cell.ToVector3Shifted();
                var shadow=DefDatabase<FleckDef>.GetNamedSilentFail("RimRogue_TrialPodShadow");
                if(shadow!=null)FleckMaker.Static(target,map,shadow,2f);
                // At 60 ticks per second and -210 cells/s² the shell brakes from
                // 42 cells/s over twelve ticks, covering 3.85 cells. Approach
                // from the side along the north edge so it starts on the map.
                var from=target.z+3.85f<map.Size.z ? Vector3.forward :
                    (target.x<map.Size.x/2f ? Vector3.right : Vector3.left);
                var data=FleckMaker.GetDataStatic(target+from*3.85f,map,pod,1.9f);
                data.velocity=from*(-42f);
                data.airTimeLeft=.2f;
                map.flecks.CreateFleck(data);
                FleckMaker.ThrowDustPuff(target,map,1.6f);
            }
            catch(Exception e)
            {
                Log.WarningOnce("[Rim Rogue] Trial arrival effect unavailable. "+e.GetBaseException().Message,72985417);
            }
            finally{Rand.PopState();}
        }
    }
}
