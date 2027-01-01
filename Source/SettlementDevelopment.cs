using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // One fresh, colony-wide snapshot. A landed ship on a home map is
        // already represented by that map. Away from home, count only its deck.
        private double SettlementScore(List<Pawn> people)
        {
            var survey=new SettlementSurvey();
            foreach(var map in Find.Maps)
            {
                HashSet<IntVec3> deck=null;
                // Odyssey also marks a visited site as a home while the ship is there.
                bool settledHere=map.ParentFaction==Faction.OfPlayer && map.Parent?.def.canBePlayerHome==true;
                if(!map.IsPlayerHome || (ModsConfig.OdysseyActive && !settledHere))
                {
                    if(!ModsConfig.OdysseyActive)continue;
                    foreach(var engine in map.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>())
                    {
                        if(!engine.Spawned)continue;
                        deck??=new HashSet<IntVec3>();
                        deck.UnionWith(engine.ValidSubstructureNoRegen);
                        deck.Add(engine.Position);
                    }
                    if(deck==null)continue;
                }
                survey.Inspect(map,deck);
            }
            return survey.Score(Math.Max(1,people.Count),out settlementBreakdown);
        }

        private sealed class SettlementSurvey
        {
            private readonly HashSet<ThingDef> workshops=new HashSet<ThingDef>();
            private readonly Dictionary<Room,double> rooms=new Dictionary<Room,double>();
            private double construction,watts,stored,nutrition,fortifications,weapons,cover,research;
            private double sleeping,dining,recreation,hospital;
            private int beds;

            internal void Inspect(Map map,HashSet<IntVec3> deck)
            {
                if(deck==null)
                {
                    // RimWorld includes floors and foundations in building wealth.
                    construction+=map.wealthWatcher.WealthBuildings;
                    nutrition+=map.resourceCounter.TotalHumanEdibleNutrition;
                }
                else
                {
                    // A visited site's buildings, floors and stockpiles belong to the site.
                    var terrainValues=new Dictionary<TerrainDef,float>();
                    float Value(TerrainDef terrain)
                    {
                        if(terrain==null)return 0;
                        if(!terrainValues.TryGetValue(terrain,out var value))
                            terrainValues[terrain]=value=terrain.GetStatValueAbstract(StatDefOf.MarketValue);
                        return value;
                    }
                    foreach(var cell in deck)
                    {
                        construction+=Value(map.terrainGrid.TopTerrainAt(cell));
                        construction+=Value(map.terrainGrid.FoundationAt(cell));
                    }
                    foreach(var food in map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree))
                        if(food.def.category==ThingCategory.Item && food is not Corpse && food.def.IsNutritionGivingIngestible &&
                            food.def.ingestible.HumanEdible && deck.Contains(food.Position))
                            nutrition+=food.stackCount*food.def.GetStatValueAbstract(StatDefOf.Nutrition);
                }

                foreach(var b in map.listerBuildings.allBuildingsColonist)
                {
                    if(!b.Spawned || (deck!=null && !deck.Contains(b.Position)))continue;
                    if(deck!=null)construction+=b.GetStatValue(StatDefOf.MarketValueIgnoreHp);
                    var def=b.def;
                    if(def.building==null)continue;
                    if(def.IsWall || def.IsDoor)
                    {
                        fortifications+=Math.Min(900,b.HitPoints);
                        continue;
                    }
                    if(b.TryGetComp<CompBreakdownable>()?.BrokenDown==true)continue;
                    var trader=b.TryGetComp<CompPowerTrader>();
                    if(trader?.PowerOn==false || b.TryGetComp<CompRefuelable>()?.HasFuel==false)continue;
                    if(trader!=null && trader.PowerOutput>0)watts+=trader.PowerOutput;
                    if(b.TryGetComp<CompPowerBattery>() is CompPowerBattery battery)stored+=battery.StoredEnergy;

                    if(b is Building_Turret || def.building.IsTurret)weapons++;
                    else if(def.building.isTrap)weapons+=.25;
                    else if(def==ThingDefOf.Sandbags || def==ThingDefOf.Barricade ||
                        (def.designationCategory?.defName=="Security" && def.fillPercent>0))cover++;

                    if(b is Building_ResearchBench)
                        research+=b.GetStatValue(StatDefOf.ResearchSpeedFactor);
                    else if(def.IsWorkTable || def.designationCategory==DesignationCategoryDefOf.Production)
                        workshops.Add(def);

                    if(b is Building_Bed bed && def.building.bed_humanlike && !bed.ForPrisoners && !bed.ForSlaves)
                    {
                        double quality=RoomQuality(b);
                        if(bed.Medical)hospital=Math.Max(hospital,quality);
                        else if(quality>0)
                        {
                            beds+=bed.SleepingSlotsCount;
                            sleeping+=quality*bed.SleepingSlotsCount;
                        }
                    }
                    if(def.IsTable)dining=Math.Max(dining,RoomQuality(b));
                    if(def.building.joyKind!=null)recreation=Math.Max(recreation,RoomQuality(b));
                }
            }

            // The vanilla room wealth stat includes every item in the room.
            // Use installed furnishings alongside room space, beauty and cleanliness
            // so a silver stockpile cannot turn a bunk room into a palace.
            private double RoomQuality(Building fixture)
            {
                var room=fixture.GetRoom();
                if(room==null || !room.ProperRoom || room.PsychologicallyOutdoors)return 0;
                if(rooms.TryGetValue(room,out var quality))return quality;
                double fittings=0;
                foreach(var item in room.ContainedAndAdjacentThings)
                    if(item is Building b && b.Faction==Faction.OfPlayer && !b.def.IsWall && !b.def.IsDoor)
                        fittings+=b.MarketValue;
                double space=Scale(room.GetStat(RoomStatDefOf.Space),70);
                double beauty=Scale(room.GetStat(RoomStatDefOf.Beauty),3);
                double clean=Math.Clamp(1+room.GetStat(RoomStatDefOf.Cleanliness)/2d,0,1.2);
                return rooms[room]=space*.25+beauty*.35+clean*.20+Scale(fittings,1500)*.20;
            }

            // Diminishing returns up to the benchmark, then a slower approach to 125%.
            private static double Scale(double value,double target)
            {
                if(!double.IsFinite(value) || value<=0)return 0;
                return value<=target ? Math.Sqrt(value/target) : 1+.25*(1-target/value);
            }

            internal double Score(int population,out string detail)
            {
                double structures=25*Scale(construction,150000);
                double quality=10*sleeping/Math.Max(population,beds)+5*(dining+recreation+hospital);
                double production=10*Scale(workshops.Count,10)+4*Scale(research,2)+
                    4*Scale(watts,5000)+2*Scale(stored,1200);
                double living=7*Math.Min(1,beds/(double)population)+8*Math.Clamp(nutrition/(population*1.6*7),0,1);
                double defense=5*Scale(fortifications,36000)+7*Scale(weapons,8)+3*Scale(cover,24);
                detail=$"Buildings and floors  {structures:0.#} / 25  ·  {construction:N0} silver"+
                    $"\nRoom quality  {quality:0.#} / 25  ·  Sleeping, dining, recreation and medical care"+
                    $"\nProduction  {production:0.#} / 20  ·  {workshops.Count} workshop types, research and power"+
                    $"\nLiving conditions  {living:0.#} / 15  ·  {beds} indoor bed spaces, {nutrition:N1} nutrition"+
                    $"\nDefenses  {defense:0.#} / 15  ·  Walls, turrets, traps and cover";
                return structures+quality+production+living+defense;
            }
        }
    }
}
