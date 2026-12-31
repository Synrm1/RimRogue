using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        // Pair a completed landing with an actual launch during this trial.
        // In particular, a scenario spawning a ship isn't a free flight.
        internal int voyageEngine=-1, voyageDistance;
        internal void ExposeTravel()
        {
            Scribe_Values.Look(ref voyageEngine,"voyageEngine",-1);
            Scribe_Values.Look(ref voyageDistance,"voyageDistance");
        }
    }

    internal static partial class Hooks
    {
        internal static void InstallOdysseyTravel(Harmony h)
        {
            void Attach(Type type,string name,string prefix,string postfix=null)
            {
                try
                {
                    h.Patch(AccessTools.Method(type,name),
                        prefix==null ? null : new HarmonyMethod(typeof(Hooks),prefix),
                        postfix==null ? null : new HarmonyMethod(typeof(Hooks),postfix));
                }
                catch(Exception error) { Log.Warning("[Rim Rogue] Could not watch "+type.Name+"."+name+" – "+error); }
            }
            Attach(typeof(WorldComponent_GravshipController),"TakeoffEnded",nameof(VoyageTakeoff));
            Attach(typeof(WorldComponent_GravshipController),"LandingEnded",nameof(VoyageLanded));
            Attach(typeof(Caravan_PathFollower),"TryEnterNextPathTile",nameof(BeforeLandmark),nameof(AfterLandmark));
            Attach(typeof(Building_GravEngine),"CanLaunch",null,nameof(VoyageLaunchCheck));
            Attach(typeof(GravshipUtility),"TryGetPathFuelCost",null,nameof(VoyageFuel));
            Attach(typeof(GravshipUtility),"MaxDistForFuel",nameof(VoyageRange));
            Attach(typeof(Building_GravEngine),"get_FuelPerTile",null,nameof(VoyageFuelLabel));
            // Only substitute the fuel check inside CanLaunch. Tank readouts, trading
            // and trial requirements still see the real amount on board.
            h.Patch(AccessTools.Method(typeof(Building_GravEngine),"CanLaunch"),
                transpiler:new HarmonyMethod(typeof(Hooks),nameof(HorizonsCheck)));
            Attach(typeof(Building_GravEngine),"ConsumeFuel",nameof(SpendVoyageFuel));
            ExpandedGravships.Install(h);
        }

        private static IEnumerable<CodeInstruction> HorizonsCheck(IEnumerable<CodeInstruction> instructions)
        {
            var fuel=AccessTools.PropertyGetter(typeof(Building_GravEngine),"TotalFuel");
            foreach(var instruction in instructions)
            {
                yield return instruction;
                if(instruction.Calls(fuel))
                {
                    yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(Hooks),nameof(MinimumLaunchFuel));
                }
            }
        }

        private static float MinimumLaunchFuel(float actual,Building_GravEngine engine) =>
            engine.Faction==Faction.OfPlayer && RogueRun.Live?.HorizonsActive==true ? Math.Max(10f,actual) : actual;

        private static bool SpendVoyageFuel(Building_GravEngine __instance)
        {
            if(__instance.Faction!=Faction.OfPlayer || RogueRun.Live?.HorizonsActive!=true)return true;
            __instance.cooldownCompleteTick=GenTicks.TicksGame;
            return false;
        }

        private static void VoyageTakeoff(Gravship ___gravship,PlanetTile ___takeoffTile,PlanetTile ___landingTile)
        {
            if(___gravship?.Engine is Building_GravEngine e && e.Faction==Faction.OfPlayer)
                RogueRun.Live?.VoyageStarted(e,___takeoffTile,___landingTile);
        }

        private static void VoyageLanded(Gravship ___gravship,Map ___map)
        {
            if(___map!=null && ___gravship?.Engine is Building_GravEngine e && e.Faction==Faction.OfPlayer)
                RogueRun.Live?.VoyageFinished(e,___map);
        }

        private static void BeforeLandmark(Caravan ___caravan,out PlanetTile __state) => __state=___caravan.Tile;
        private static void AfterLandmark(Caravan ___caravan,PlanetTile __state)
        {
            if(___caravan.IsPlayerControlled && __state.Valid && ___caravan.Tile!=__state)
                RogueRun.Live?.VisitLandmark(___caravan.Tile);
        }

        private static void VoyageLaunchCheck(Building_GravEngine __instance,ref AcceptanceReport __result)
        {
            if(!__result.Accepted || __instance.Faction!=Faction.OfPlayer || !(RogueRun.Live is RogueRun run))return;
            if(run.Running("blockade")!=null)__result="Orbital Blockade prevents gravship launches";
            else if(run.Running("fumes")!=null && __instance.TotalFuel<ExpandedGravships.FumesMinimum(__instance))
                __result="Running on Fumes  ·  "+ExpandedGravships.FumesRequirement;
        }

        // Route selection and ConsumeFuel both query this method. Modify only
        // the returned cost so the game's cached quote stays at the normal rate.
        private static void VoyageFuel(bool __result,ref float __2)
        {
            if(__result)__2=RogueRun.Live?.HorizonsActive==true ? 0 : __2*VoyageFuelFactor;
        }
        private static void VoyageRange(ref float __0)
        {
            if(RogueRun.Live?.HorizonsActive==true)__0=1000000f;
            else __0/=VoyageFuelFactor;
        }
        private static void VoyageFuelLabel(ref float __result)
        {
            __result*=VoyageFuelFactor;
        }
        internal static float VoyageFuelFactor => RogueRun.Live is RogueRun r ?
            r.Running("fumes")!=null ? 3f : r.Running("blackbox")?.progress>=1 ? 1.5f : 1f : 1f;
    }

    public sealed partial class RogueRun
    {
        private static bool NaturalLandmark(Landmark landmark)
        {
            var def=landmark?.def;
            return def!=null && def.category!="structure" &&
                def.defName is not ("Harbor" or "AncientQuarry" or "AncientSmokeVent" or "AncientToxVent" or "AncientHeatVent" or "TerraformingScar");
        }

        internal void VisitLandmark(PlanetTile tile)
        {
            if(Running("landmarks")!=null && tile.Valid && NaturalLandmark(tile.Tile.Landmark))
                MarkTrial("landmarks",tile.ToString());
        }

        private static bool CanFlyTo(Building_GravEngine engine,PlanetTile dest,bool fumes)
        {
            var origin=engine.Map.Tile;
            if(!dest.Valid || dest==origin || !GravshipUtility.TryGetPathFuelCost(origin,dest,out float fuel,out int distance,10f,engine.FuelUseageFactor))return false;
            return fuel*(fumes ? 3f : 1f)<=engine.TotalFuel && distance*dest.LayerDef.rangeDistanceFactor<=engine.MaxLaunchDistance;
        }

        private static bool NearbyLanding(Building_GravEngine ship,bool fumes)
        {
            var origin=ship.Map.Tile;
            // An orbital start can descend to an empty surface tile even when
            // no world object is within range. Quote the trip from the actual ship.
            var start=origin.LayerDef.isSpace ? Find.WorldGrid.Surface.GetClosestTile(origin) : origin;
            if(start.Valid)
            {
                if(start!=origin && CanFlyTo(ship,start,fumes) && TileFinder.IsValidTileForNewSettlement(start,null,true))return true;
                var seen=new HashSet<PlanetTile>{start};
                var frontier=new Queue<PlanetTile>();
                var neighbors=new List<PlanetTile>();
                frontier.Enqueue(start);
                while(frontier.Count>0 && seen.Count<500)
                {
                    neighbors.Clear();
                    start.Layer.GetTileNeighbors(frontier.Dequeue(),neighbors);
                    foreach(var dest in neighbors)
                    {
                        if(!seen.Add(dest) || !CanFlyTo(ship,dest,fumes))continue;
                        if(TileFinder.IsValidTileForNewSettlement(dest,null,true))return true;
                        frontier.Enqueue(dest);
                    }
                }
            }
            return Find.WorldObjects.MapParents.Any(m=>m.Spawned && m.GravShipCanLandOn
                && (m is not Site site || !site.preventGravshipLanding)
                && (!m.RequiresSignalJammerToReach || ship.HasSignalJammer) && CanFlyTo(ship,m.Tile,fumes)
                && (!m.Tile.LayerDef.isSpace || OrbitalCrewReady(ship.Map,ship)));
        }

        private static IEnumerable<Building_GravEngine> ReadyVoyageShips(Map map)
        {
            if(!map.mapPawns.FreeColonistsSpawned.Any(p=>p.IsColonistPlayerControlled && !p.Downed &&
                p.health.capacities.CapableOf(PawnCapacityDefOf.Moving) && p.skills?.GetSkill(SkillDefOf.Intellectual).TotallyDisabled==false))
                return Enumerable.Empty<Building_GravEngine>();
            return map.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>().Where(e=>
                e.MissingComponents.Count==0 && e.TotalFuel>=50f && e.MaxLaunchDistance>0 &&
                e.GravshipComponents.OfType<CompPilotConsole>().Any(c=>c.CanUseNow().Accepted));
        }

        private string TravelRequirement(Trial t,Map map)
        {
            if(!ModsConfig.OdysseyActive)return "Requires Odyssey";
            if(t.id=="orbitalhome")
            {
                if(map.Tile.LayerDef.isSpace)return null;
                if(!Tech("OrbitalTech") || !Tech("BasicGravtech"))return "Requires orbital tech and basic gravtech";
                return ExodusRoute(map,out _,out _) ? null : "Requires a reachable orbital destination and vacuum protection";
            }
            var ships=ReadyVoyageShips(map).ToList();
            if(t.id=="landmarks")
            {
                var landmarks=Find.World.landmarks?.landmarks;
                if(landmarks==null || !map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed))return "No explorers or landmarks here";
                int left=TrialTarget(t);
                foreach(var entry in landmarks)
                {
                    PlanetTile tile=entry.Key;
                    if(!tile.Valid || tile==map.Tile || tile.Layer!=map.Tile.Layer || !NaturalLandmark(entry.Value))continue;
                    float range=map.Tile.Layer.ApproxDistanceInTiles(map.Tile,tile);
                    if((range<=50 && Find.WorldReachability.CanReach(map.Tile,tile)) ||
                        (ships.Any(e=>range<=e.MaxLaunchDistance+2 && CanFlyTo(e,tile,false)) && TileFinder.IsValidTileForNewSettlement(tile,null,true)))
                        if(--left==0)return null;
                }
                return "Too few reachable natural landmarks";
            }
            if(ships.Count==0)return "Requires a ready, fueled gravship and an able pilot";
            if(t.id=="blockade")
            {
                if(map.Tile.LayerDef.isSpace || FinderMechFaction()==null || !CanRaid(map))
                    return "Requires a surface home vulnerable to mechanoid raids";
                return null;
            }
            if(t.id=="fumes" && !ships.Any(e=>e.TotalFuel>=ExpandedGravships.FumesMinimum(e)))
            {
                if(ExpandedGravships.Active && ships.All(e=>e.MaxFuel<150f))
                    return "Needs more active thruster range or tank capacity for a triple-cost launch";
                return ExpandedGravships.FumesRequirement;
            }
            var ship=ships.OrderByDescending(e=>e.MaxLaunchDistance).FirstOrDefault(e=>t.id=="fumes"
                ? e.TotalFuel>=ExpandedGravships.FumesMinimum(e) && (NearbyLanding(e,true) ||
                    ExpandedGravships.HasGravlift(e) && Find.WorldGrid.Orbit!=null && OrbitalCrewReady(map,e))
                : NearbyLanding(e,false));
            if(ship==null)return "No landing site in fuel and thruster range";
            if(t.id=="haul")
            {
                float bestCooldown=Math.Max(1,GravshipUtility.LaunchCooldownFromQuality(1f));
                int jumps=1+(int)(t.Days(TrialScale)*Day/bestCooldown);
                int reach=Math.Min(ship.MaxLaunchDistance,GravshipUtility.MaxDistForFuel(ship.MaxFuel,map.Tile.Layer,map.Tile.Layer,10f,ship.FuelUseageFactor));
                if((long)jumps*reach<TrialTarget(t))return "Needs more gravship range for this distance";
            }
            return null;
        }

        private bool StartTravelTrial(TrialState state,Map map)
        {
            if(state.id=="orbitalhome" && !map.Tile.LayerDef.isSpace)
            {
                if(!ExodusRoute(map,out var destination,out var tile))return false;
                if(destination==null)
                {
                    var site=SiteMaker.MakeSite(ExodusPlatform,tile,Faction.OfAncientsHostile,true,state.raidPoints,ExodusSite);
                    if(site==null || !site.GravShipCanLandOn)return false;
                    site.customLabel="Orbital homestead";
                    state.destinations.Add(site.ID);
                    Find.WorldObjects.Add(site);
                    destination=site;
                }
                Find.LetterStack.ReceiveLetter("A Home Without Ground","This landing site is in range. Bring fuel and life support. Any orbital home counts.",LetterDefOf.NeutralEvent,destination);
            }
            if(state.id=="blockade")state.nextWave=state.start;
            return true;
        }

        internal void VoyageStarted(Building_GravEngine engine,PlanetTile origin,PlanetTile destination)
        {
            if(!origin.Valid || !destination.Valid || origin==destination)return;
            // Also catch departures initiated by another mod bypassing the console.
            TrialViolation("blockade","launched during the blockade");
            if(!board.active.Any(s=>s.id is "firstflight" or "pilot" or "haul" or "fumes"))return;
            if(!GravshipUtility.TryGetPathFuelCost(origin,destination,out _,out int distance))distance=0;
            foreach(var s in board.active)
            {
                if(s.id is not ("firstflight" or "pilot" or "haul" or "fumes"))continue;
                s.voyageEngine=engine.thingIDNumber;
                s.voyageDistance=Math.Max(0,distance);
            }
        }

        internal void VoyageFinished(Building_GravEngine engine,Map destination)
        {
            VisitLandmark(destination.Tile);
            bool accident=engine.launchInfo?.doNegativeOutcome==true || ExpandedGravships.LaunchFlag(engine,"forcedMishap");
            foreach(var s in board.active)
            {
                if(s.voyageEngine!=engine.thingIDNumber || TrialTime(s)==0)continue;
                s.voyageEngine=-1;
                switch(s.id)
                {
                    case "firstflight":if(!accident)s.progress++;break;
                    case "pilot":s.progress=accident ? 0 : s.progress+1;break;
                    case "haul":s.progress+=s.voyageDistance;break;
                    case "fumes":s.progress++;break;
                }
                s.voyageDistance=0;
            }
        }

        private void TickTravelTrial(TrialState state,Map map)
        {
            if(state.id=="orbitalhome")
            {
                // Hold trials already pause their timer during gravship travel.
                if(!People.Any(p=>!p.IsQuestLodger() && p.MapHeld?.Tile.LayerDef.isSpace==true))state.holdSince=-1;
                else if(state.holdSince<0)state.holdSince=Now;
                state.progress=state.holdSince<0 ? 0 : (Now-state.holdSince)/(float)Day;
                return;
            }
            if(state.id!="blockade")return;
            if(map==null || !map.IsPlayerHome){FinishTrial(state,false,"blockaded settlement lost");return;}
            RecordClearedWave(map,state);
            if(state.wave>=state.goal || Now<state.nextWave || TrialTime(state)==0)return;

            // Four waves on the original settlement. Delayed entry retries the
            // same wave without shifting the other attacks or granting credit.
            state.nextWave=Now+GenDate.TicksPerHour;
            var mechs=FinderMechFaction();
            if(mechs==null || !CanRaid(map))return;
            for(int attempt=0;attempt<2;attempt++)
            {
                var parms=WaveParms(map,WavePoints(state.raidPoints,state.wave));
                parms.faction=mechs;
                if(attempt!=0 || !parms.raidArrivalMode.Worker.CanUseWith(parms))parms.raidArrivalMode=null;
                int before=state.raiders.Count;
                var previous=spawningTrialRaid;
                spawningTrialRaid=state;
                bool fired;
                try { fired=IncidentDefOf.RaidEnemy.Worker.TryExecute(parms); }
                finally { spawningTrialRaid=previous; }
                if(state.raiders.Count>before)
                {
                    ++state.wave;
                    state.nextWave=state.start+(int)((long)state.duration*Day*state.wave/state.goal);
                    return;
                }
                if(fired){FinishTrial(state,false,"could not track the blockade attackers");return;}
            }
        }

        private void EndTravelTrial(TrialState state)
        {
            if(state.id=="orbitalhome")EndExpedition(state);
            // Fuel and launch restrictions are scoped to Running(), so no
            // engine or mod settings need to be undone when the trial ends.
            state.voyageEngine=-1;
            state.voyageDistance=0;
        }
    }
}
