using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        internal int visitingAlpha;
        internal void ExposeResources()
        {
            if(id is "alphahunt" or "alphatame")Scribe_Values.Look(ref visitingAlpha,"visitingAlpha");
        }
    }

    internal static partial class Hooks
    {
        internal static void InstallOdysseyResources(Harmony h)
        {
            // Keep Harmony's per-declaring-type state separate from the Architect and mining hooks.
            void Watch(Type type,string method,string after,string before=null)
            {
                try
                {
                    h.Patch(AccessTools.Method(type,method),
                        before==null ? null : new HarmonyMethod(typeof(ResourceHooks),before),
                        new HarmonyMethod(typeof(ResourceHooks),after));
                }
                catch(Exception e){Log.Error("[Rim Rogue] Cannot observe "+type.Name+"."+method+" — "+e);}
            }
            Watch(typeof(FishingUtility),"GetCatchesFor",nameof(ResourceHooks.Caught));
            Watch(typeof(GenRecipe),"PostProcessProduct",nameof(ResourceHooks.Produced));
            Watch(typeof(CompHasGatherableBodyResource),"Gathered",nameof(ResourceHooks.Gathered),nameof(ResourceHooks.BeforeGather));
            Watch(typeof(CompSpawner),"TryDoSpawn",nameof(ResourceHooks.SpawnedFuel));
            Watch(typeof(Frame),"CompleteConstruction",nameof(ResourceHooks.CompletedDeck),nameof(ResourceHooks.BeforeDeck));
            Watch(typeof(Mineable),"DestroyMined",nameof(ResourceHooks.Mined),nameof(ResourceHooks.BeforeRock));
            Watch(typeof(RecruitUtility),"Recruit",nameof(ResourceHooks.Tamed));
            Watch(typeof(Pawn),"PostApplyDamage",nameof(ResourceHooks.Wounded));
            Watch(typeof(Pawn),"ButcherProducts",nameof(ResourceHooks.Butchered));
        }

        private static class ResourceHooks
        {
            internal static void Caught(Pawn __0,IntVec3 __1,List<Thing> __result)
            {
                if(__0?.Faction!=Faction.OfPlayer || __result.NullOrEmpty() || RogueRun.Live is not RogueRun run ||
                    (run.Running("fishcatch")==null && run.Running("fishspecies")==null))return;
                var water=__0.Map?.waterBodyTracker?.WaterBodyAt(__1);
                foreach(var item in __result)
                {
                    // A rare catch can be a weapon or other treasure. Also recognize fish supplied
                    // by the water body when a mod leaves the Fish category off its products.
                    var d=item?.def;
                    if(d==null || !(d.IsWithinCategory(ThingCategoryDefOf.Fish) || d==ThingDefOf.Fish_Toxfish ||
                        water?.CommonFishIncludingExtras.Contains(d)==true || water?.UncommonFish.Contains(d)==true))continue;
                    run.TrialCount("fishcatch",item.stackCount);
                    run.MarkDistinct("fishspecies",d,"This species already counted.");
                }
            }

            internal static void Produced(Thing __result,Pawn __2)
            {
                if(__result==null || __2?.Faction!=Faction.OfPlayer)return;
                if(ExpandedGravships.IsFuel(__result.def))RogueRun.Live?.TrialCount("fuelstock",__result.stackCount);
                if(__result.def==ThingDefOf.GravlitePanel)RogueRun.Live?.TrialCount("panelforge",__result.stackCount);
            }

            internal static void BeforeGather(CompHasGatherableBodyResource __instance,Pawn __0,out (Map map,ThingDef fuel,int stock) __state)
            {
                __state=default;
                if(__0?.Faction==Faction.OfPlayer && __instance.parent?.Faction==Faction.OfPlayer &&
                    __instance.parent.Map is Map map && __instance.props is CompProperties_Milkable milk &&
                    ExpandedGravships.IsFuel(milk.milkDef) && RogueRun.Live?.Running("fuelstock")!=null)
                    __state=(map,milk.milkDef,Stock(map,milk.milkDef));
            }

            internal static void Gathered((Map map,ThingDef fuel,int stock) __state)
            {
                if(__state.map!=null)RogueRun.Live?.TrialCount("fuelstock",Stock(__state.map,__state.fuel)-__state.stock);
            }

            internal static void SpawnedFuel(CompSpawner __instance,bool __result)
            {
                if(__result && __instance.parent?.Faction==Faction.OfPlayer && __instance.props is CompProperties_Spawner spawner &&
                    ExpandedGravships.IsFuel(spawner.thingToSpawn))RogueRun.Live?.TrialCount("fuelstock",spawner.spawnCount);
            }

            internal static void BeforeDeck(Frame __instance,Pawn __0,out (Map map,IntVec3 pos) __state)
            {
                __state=default;
                if(__0?.Faction==Faction.OfPlayer && __instance.def.entityDefToBuild is TerrainDef {IsSubstructure:true} &&
                    RogueRun.Live?.Running("shipwright")!=null)__state=(__instance.Map,__instance.Position);
            }

            internal static void CompletedDeck(Frame __instance,(Map map,IntVec3 pos) __state)
            {
                var (map,pos)=__state;
                if(map==null || !__instance.Destroyed)return;
                var grid=map.terrainGrid;
                if((grid.FoundationAt(pos)==__instance.def.entityDefToBuild || grid.TopTerrainAt(pos)==__instance.def.entityDefToBuild)
                    && GravshipUtility.InsideFootprint(pos,map))
                    RogueRun.Live?.MarkTrial("shipwright",map.uniqueID+"/"+map.cellIndices.CellToIndex(pos));
            }

            internal static void BeforeRock(Mineable __instance,Pawn __0,out (Map map,ThingDef drop,int blocks,int stock) __state)
            {
                __state=default;
                if(__0?.Faction!=Faction.OfPlayer || RogueRun.Live?.Running("vacstone")==null)return;
                var map=__instance.Map;
                if(map==null || !map.Tile.LayerDef.isSpace)return;
                var drop=__instance.def.building?.mineableThing;
                int blocks=RogueRun.VacstoneYield(drop);
                if(blocks>0)__state=(map,drop,blocks,Stock(map,drop));
            }

            internal static void Mined((Map map,ThingDef drop,int blocks,int stock) __state)
            {
                var (map,drop,blocks,stock)=__state;
                if(map!=null)RogueRun.Live?.TrialCount("vacstone",(Stock(map,drop)-stock)*blocks);
            }

            internal static void Tamed(Pawn __0,Faction __1,Pawn __2)
            {
                if(__1==Faction.OfPlayer && __2?.Faction==Faction.OfPlayer && __0.Faction==__1 &&
                    RogueRun.IsAlpha(__0) && RogueRun.Live is RogueRun run && !run.ResolvingInstantMiracle)
                    run.TrialCount("alphatame",1);
            }

            internal static void Wounded(Pawn __instance,DamageInfo __0,float __1)
            {
                if(__1<=0 || __instance.Faction!=null || __0.Instigator?.Faction!=Faction.OfPlayer ||
                    !RogueRun.IsAlpha(__instance) || RogueRun.Live?.Running("alphahunt") is not TrialState hunt)return;
                if(!hunt.recruits.Contains(__instance.thingIDNumber))hunt.recruits.Add(__instance.thingIDNumber);
            }

            internal static void Butchered(Pawn __instance,Pawn __0,ref IEnumerable<Thing> __result)
            {
                if(__0?.Faction!=Faction.OfPlayer || __instance.Faction==Faction.OfPlayer ||
                    RogueRun.Live?.Running("alphahunt") is not TrialState hunt ||
                    !hunt.recruits.Contains(__instance.thingIDNumber))return;
                __result=TrackHorn(__result,hunt,__instance.thingIDNumber);
            }

            private static IEnumerable<Thing> TrackHorn(IEnumerable<Thing> products,TrialState hunt,int id)
            {
                foreach(var product in products)
                {
                    if(product.def.defName=="AlphaThrumboHorn" && RogueRun.Live is RogueRun run &&
                        run.Running("alphahunt")==hunt && hunt.recruits.Remove(id))
                        run.TrialCount("alphahunt",1);
                    yield return product;
                }
            }
        }
    }

    public sealed partial class RogueRun
    {
        // A vacstone chunk represents its current stonecutting yield (20 in vanilla).
        internal static int VacstoneYield(ThingDef drop)
        {
            if(drop==null)return 0;
            if(drop.defName=="BlocksVacstone")return 1;
            return drop.butcherProducts?.FirstOrDefault(p=>p.thingDef?.defName=="BlocksVacstone")?.count ?? 0;
        }

        private static string FishingRequirement(Map map,int species)
        {
            if(ResearchProjectDefOf.Fishing?.IsFinished!=true)return "Requires fishing research";
            var fishers=WorkshopWorkers(map).Where(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Fishing) &&
                !p.skills.GetSkill(SkillDefOf.Animals).TotallyDisabled).ToList();
            if(fishers.Count==0)return "Requires a colonist who can fish";
            if(map.waterBodyTracker==null)return "Requires fishable water";
            var available=new HashSet<ThingDef>();
            foreach(var body in map.waterBodyTracker.Bodies)
            {
                if(!body.HasFish || body.TotallyFrozen || body.Population<FishingUtility.MinFishPopulationForFishing ||
                    !body.cells.Any(c=>!c.Fogged(map) && c.GetTerrain(map).IsWater &&
                        fishers.Any(p=>p.CanReach(c,PathEndMode.Touch,Danger.Some))))continue;
                available.UnionWith(body.CommonFishIncludingExtras);
                available.UnionWith(body.UncommonFish);
                if(available.Count>=species)return null;
            }
            return species>1 ? "Requires "+species+" fish species in reachable water" : "Requires reachable, stocked water";
        }

        private static bool CanExpandDeck(Map map,int count)
        {
            if(!map.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>().Any())return false;
            // Tags, footprints and construction requirements also cover added substructures and extenders.
            var floors=DefDatabase<TerrainDef>.AllDefsListForReading.Where(d=>d.IsSubstructure && d.BuildableByPlayer &&
                d.IsResearchFinished && (!d.requireInspectedGravEngine || Find.ResearchManager.gravEngineInspected) &&
                WorkshopWorkers(map).Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Construction) &&
                    p.skills.GetSkill(SkillDefOf.Construction).Level>=d.constructionSkillPrerequisite)).ToList();
            if(floors.Count==0)return false;
            var checkedCells=new HashSet<IntVec3>();
            foreach(var b in map.listerBuildings.allBuildingsColonist)
            {
                var area=b.TryGetComp<CompSubstructureFootprint>();
                if(area==null || !area.Valid)continue;
                foreach(var c in GenRadial.RadialCellsAround(b.Position,area.Props.radius,true))
                {
                    if(!c.InBounds(map) || !checkedCells.Add(c) || c.Fogged(map) ||
                        map.terrainGrid.FoundationAt(c)?.IsSubstructure==true)continue;
                    if(floors.Any(d=>GenConstruct.CanPlaceBlueprintAt(d,c,Rot4.North,map).Accepted) && --count<=0)return true;
                }
            }
            return false;
        }

        private static bool VacstoneAvailable(Map map,int blocks)
        {
            // Use the actual layer and rock drops, including orbital sites and ores from mods.
            if(!map.Tile.LayerDef.isSpace || !WorkshopWorkers(map).Any(p=>!p.HarmedByVacuum &&
                !p.WorkTypeIsDisabled(WorkTypeDefOf.Mining) && !p.skills.GetSkill(SkillDefOf.Mining).TotallyDisabled))return false;
            double expected=0;
            foreach(var d in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if(!d.mineable || d.building?.mineableThing==null)continue;
                int size=VacstoneYield(d.building.mineableThing);
                if(size==0)continue;
                expected+=map.listerThings.ThingsOfDef(d).Count*size*d.building.mineableDropChance*d.building.EffectiveMineableYield;
                if(expected>=blocks)return true;
            }
            return false;
        }

        internal static bool IsAlpha(Pawn animal) => animal?.RaceProps.Animal==true &&
            (animal.def==PawnKindDefOf.AlphaThrumbo?.race || animal.ageTracker?.CurKindLifeStage?.butcherBodyPart?.thing?.defName=="AlphaThrumboHorn");

        private static Pawn WildAlpha(Map map) => map.mapPawns.AllPawnsSpawned.FirstOrDefault(p=>
            p.Faction==null && !p.Downed && !p.InMentalState && IsAlpha(p) && p.ageTracker.CurKindLifeStage?.butcherBodyPart!=null);

        private static bool AlphaEntry(Map map,out IntVec3 entry) =>
            RCellFinder.TryFindRandomPawnEntryCell(out entry,map,0,false,c=>!c.Fogged(map) && c.Standable(map) &&
                map.mapPawns.FreeColonistsSpawned.Any(p=>p.CanReach(c,PathEndMode.Touch,Danger.Deadly)));

        private string AlphaRequirement(Map map,bool tame)
        {
            if(Running(tame ? "alphahunt" : "alphatame")!=null)return "Another alpha thrumbo trial is active";
            var def=PawnKindDefOf.AlphaThrumbo?.race;
            if(def==null || map.Tile.Layer!=Find.WorldGrid.Surface || !map.mapTemperature.OutdoorTemperatureAcceptableFor(def))
                return "Requires a surface habitat suitable for alpha thrumbos";
            if(tame)
            {
                int min=(int)Math.Round(def.GetStatValueAbstract(StatDefOf.MinimumHandlingSkill));
                if(!WorkshopWorkers(map).Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Handling) &&
                    p.skills.GetSkill(SkillDefOf.Animals).Level>=min && p.GetStatValue(StatDefOf.TameAnimalChance)>0))
                    return "Requires an animal handler with Animals "+min;
            }
            else
            {
                if(!WorkshopWorkers(map).Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Hunting) && WorkGiver_HunterHunt.HasHuntingWeapon(p)))
                    return "Requires a hunter with a hunting weapon";
                if(!CanWork(SkillDefOf.Cooking) || !map.listerBuildings.allBuildingsColonist.Any(b=>b is IBillGiver giver &&
                    giver.CurrentlyUsableForBills() && b.def.AllRecipes.Any(r=>r.AvailableNow &&
                        r.specialProducts?.Contains(SpecialProductType.Butchery)==true)))return "Requires a working butcher spot or table";
            }
            if(WildAlpha(map)!=null)return null;
            Rand.PushState();
            try{return AlphaEntry(map,out _) ? null : "No suitable entry for an alpha thrumbo";}
            finally{Rand.PopState();}
        }

        private string ResourceRequirement(Trial t,Map map)
        {
            switch(t.id)
            {
                case "fishcatch":case "fishspecies":return FishingRequirement(map,t.id=="fishspecies"?TrialTarget(t):1);
                case "shipwright":return CanExpandDeck(map,TrialTarget(t)) ? null : "Requires a builder and room to expand the gravship";
                case "vacstone":return VacstoneAvailable(map,TrialTarget(t)) ? null : "Requires orbital vacstone and a vacuum-protected miner";
                case "panelforge":return CraftableProducts(map,d=>d==ThingDefOf.GravlitePanel,SkillDefOf.Crafting).Any()
                    ? null : "Requires an available gravlite panel recipe and a qualified crafter";
                case "fuelstock":
                    if(map.listerBuildings.allBuildingsColonist.Any(b=>b.AllComps.OfType<CompSpawner>().Any(c=>
                        c.props is CompProperties_Spawner sp && ExpandedGravships.IsFuel(sp.thingToSpawn) &&
                        (!sp.requiresPower || b.TryGetComp<CompPowerTrader>()?.PowerOn==true))))return null;
                    if(WorkshopWorkers(map).Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Handling)) &&
                        map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p=>
                            p.TryGetComp<CompMilkable>()?.props is CompProperties_Milkable milk &&
                            ExpandedGravships.IsFuel(milk.milkDef) && p.ageTracker.CurLifeStage.milkable &&
                            (!milk.milkFemaleOnly || p.gender==Gender.Female) && !p.IsShambler))return null;
                    return CraftableProducts(map,ExpandedGravships.IsFuel,SkillDefOf.Crafting).Any()
                        ? null : ExpandedGravships.Active ? "Requires chemfuel or astrofuel production" : "Requires a usable source of chemfuel production";
                case "alphahunt":case "alphatame":return AlphaRequirement(map,t.id=="alphatame");
                default:return "Unsupported Odyssey trial";
            }
        }

        private bool StartResourceTrial(TrialState state,Map map)
        {
            if(state.id is not ("alphatame" or "alphahunt"))return true;
            var animal=WildAlpha(map);
            if(animal==null)
            {
                if(!AlphaEntry(map,out var entry))return false;
                var kind=PawnKindDefOf.AlphaThrumbo;
                var age=kind.race.race.lifeStageAges.Last().minAge+5f;
                animal=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,tile:map.Tile,forceGenerateNewPawn:true,
                    fixedBiologicalAge:age,allowAddictions:false));
                GenSpawn.Spawn(animal,entry,map);
                state.visitingAlpha=animal.thingIDNumber;
            }
            string task=state.id=="alphahunt" ? "Hunt a wild alpha thrumbo and butcher its body to recover the horn." :
                "Send an animal handler to tame a wild alpha thrumbo.";
            Find.LetterStack.ReceiveLetter(Trial.Get(state.id).title,task+" An adult has been sighted nearby.",LetterDefOf.NeutralEvent,animal);
            return true;
        }

        private static void EndResourceTrial(TrialState state)
        {
            if(state.visitingAlpha==0)return;
            // Only send away the wild visitor we supplied. A successfully tamed animal stays.
            var animal=TrialMap(state)?.mapPawns.AllPawnsSpawned.FirstOrDefault(p=>p.thingIDNumber==state.visitingAlpha);
            if(animal!=null && animal.Faction==null && !animal.Downed)animal.mindState.exitMapAfterTick=Find.TickManager.TicksGame+1;
        }
    }
}
