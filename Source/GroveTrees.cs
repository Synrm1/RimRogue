using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // Caste mods can replace the race, product and tree. Follow native components.
        private static ThingDef[] groveTrees, groveSeeds;
        private static IEnumerable<CompTreeConnection> GroveTrees(Map map)
        {
            groveTrees??=DefDatabase<ThingDef>.AllDefsListForReading.Where(d=>d.GetCompProperties<CompProperties_TreeConnection>()!=null).ToArray();
            return groveTrees.SelectMany(d=>map.listerThings.ThingsOfDef(d)).Select(t=>t.TryGetComp<CompTreeConnection>()).Where(c=>c!=null);
        }
        private static IEnumerable<Thing> GroveSeeds(Map map)
        {
            groveSeeds??=DefDatabase<ThingDef>.AllDefsListForReading.Where(d=>
                d.GetCompProperties<CompProperties_Plantable>()?.plantDefToSpawn?.GetCompProperties<CompProperties_TreeConnection>()!=null).ToArray();
            return groveSeeds.SelectMany(d=>map.listerThings.ThingsOfDef(d)).Where(t=>!t.IsForbidden(Faction.OfPlayer));
        }
        private static bool ConnectedToColony(CompTreeConnection c)=>c.Connected && c.ConnectedPawn?.IsFreeColonist==true &&
            !c.ConnectedPawn.IsQuestLodger();
        private static readonly AccessTools.FieldRef<CompTreeConnection,List<Pawn>> TreeDryads=
            AccessTools.FieldRefAccess<CompTreeConnection,List<Pawn>>("dryads");
        private static int LivingDryads(CompTreeConnection c)=>TreeDryads(c).Count(p=>p!=null && !p.Dead);
        private static int PotentialDryads(CompTreeConnection c)=>(int)c.Props.maxDryadsPerConnectionStrengthCurve.Evaluate(1f);
        private static bool CanPrune(Pawn p)=>p.connections!=null && p.skills?.GetSkill(SkillDefOf.Plants)?.TotallyDisabled==false &&
            !p.WorkTypeIsDisabled(WorkTypeDefOf.PlantCutting);
        private static bool CanReachTree(Pawn p,Thing t)=>p.CanReach(t,PathEndMode.Touch,Danger.Some);
        private static IntVec3 GroveSpot(Map map,ThingDef plant,bool exposed)
        {
            var planter=map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.Downed && !p.IsQuestLodger() && (exposed || CanPrune(p)));
            if(planter==null || plant==null)return IntVec3.Invalid;
            foreach(var cell in GenRadial.RadialCellsAround(planter.Position,exposed?48:28,false))
            {
                if(!cell.InBounds(map) || cell.Fogged(map) || cell.Roofed(map) || cell.GetPlant(map)!=null ||
                    !cell.Standable(map) || cell.GetThingList(map).Count!=0 || !PlantUtility.CanEverPlantAt(plant,cell,map) ||
                    exposed && (cell.DistanceToSquared(planter.Position)<24*24 || !map.reachability.CanReachMapEdge(cell,TraverseParms.For(TraverseMode.PassDoors))) ||
                    !planter.CanReach(cell,PathEndMode.Touch,Danger.Some))continue;
                return cell;
            }
            return IntVec3.Invalid;
        }

        private string TreeRequirement(Trial t,Map map,List<Pawn> crew,int goal)
        {
            if(t.id=="ig26")
                return RaidsEnabled && Faction.OfAncientsHostile!=null && SpecialistKind("shieldwall")!=null &&
                    GroveSpot(map,ThingDefOf.Plant_TreeGauranlen,true).IsValid ? null : "Requires raids and reachable outdoor soil";
            if(t.id=="ig19")
            {
                if(!GroveSpot(map,ThingDefOf.Plant_TreeGauranlen,false).IsValid)return "Requires a grower and fertile soil";
                return GroveSeeds(map).Any(x=>crew.Any(p=>CanReachTree(p,x))) ||
                    GroveSpot(map,ThingDefOf.Plant_PodGauranlen,false).IsValid ? null : "No space for a Gauranlen pod";
            }
            var trees=GroveTrees(map).Where(c=>crew.Any(p=>CanReachTree(p,c.parent))).ToList();
            if(t.id=="ig20")return trees.Any(c=>!c.Connected && !c.ConnectionTorn && crew.Any(p=>CanPrune(p) && CanReachTree(p,c.parent))) ?
                null : "Requires an unconnected tree and a colonist capable of pruning";
            var linked=trees.Where(ConnectedToColony).ToList();
            if(linked.Count==0)return "Requires a connected Gauranlen tree";
            if(t.id=="ig21")
            {
                int births=linked.Sum(c=>Math.Min(Math.Max(0,PotentialDryads(c)-LivingDryads(c)),
                    (int)(t.Days(TrialScale)/Math.Max(.1f,c.Props.spawnDays))));
                return births>=goal ? null : "Not enough room to raise new dryads";
            }
            if(t.id=="ig22")
            {
                bool Produces(PawnKindDef kind)=>kind?.race?.comps?.OfType<CompProperties_Spawner>().Any(p=>
                    p.thingToSpawn?.category==ThingCategory.Item && p.spawnCount>0)==true;
                return linked.Any(c=>Produces(c.DryadKind) || TreeDryads(c).Any(p=>p!=null && Produces(p.kindDef))) ||
                    DefDatabase<GauranlenTreeModeDef>.AllDefsListForReading.Any(mode=>Produces(mode.pawnKindDef) &&
                        (mode.requiredMemes==null || linked.Any(c=>mode.requiredMemes.All(m=>c.ConnectedPawn.Ideo?.HasMeme(m)==true)))) ?
                    null : "No available resource-producing dryad caste";
            }
            var established=Find.Maps.SelectMany(GroveTrees).Where(ConnectedToColony).ToList();
            if(established.Count>=3 && established.Sum(LivingDryads)>=goal)return "Grove already established";
            var possible=trees.Where(c=>ConnectedToColony(c) || !c.Connected && !c.ConnectionTorn && crew.Any(CanPrune)).ToList();
            return possible.Count>=3 && possible.Sum(PotentialDryads)>=goal ? null : "Requires enough trees to support "+goal+" dryads";
        }

        private static bool ProvidePod(Map map)
        {
            if(GroveSeeds(map).Any(x=>map.mapPawns.FreeColonistsSpawned.Any(p=>CanPrune(p) && CanReachTree(p,x))))return true;
            var cell=GroveSpot(map,ThingDefOf.Plant_PodGauranlen,false);
            if(!cell.IsValid)return false;
            var pod=(Plant)GenSpawn.Spawn(ThingDefOf.Plant_PodGauranlen,cell,map);
            pod.Growth=1f;
            Find.LetterStack.ReceiveLetter("Roots of Faith","Harvest this pod for a seed, then plant the seed to grow a Gauranlen tree.",
                LetterDefOf.NeutralEvent,pod);
            return true;
        }

        private bool BeginWorldTree(TrialState s,Map map)
        {
            var cell=GroveSpot(map,ThingDefOf.Plant_TreeGauranlen,true);
            if(!cell.IsValid)return false;
            var tree=(Plant)GenSpawn.Spawn(ThingDefOf.Plant_TreeGauranlen,cell,map);
            tree.Growth=1f;
            s.worldTree=tree.thingIDNumber;
            s.nextWave=Now+3*Day;
            Find.LetterStack.ReceiveLetter("The World Tree","Keep this tree alive for "+s.duration+
                " days. Defeat three waves of attackers and watch the surrounding plants for signs of fire or blight.",
                LetterDefOf.NeutralEvent,tree);
            return true;
        }
        private static Plant WorldTree(TrialState s)=>TrialMap(s)?.listerThings.ThingsOfDef(ThingDefOf.Plant_TreeGauranlen)
            .FirstOrDefault(p=>p.thingIDNumber==s.worldTree) as Plant;

        private void TreeHazard(TrialState s,Map map,Plant tree)
        {
            var cells=GenRadial.RadialCellsAround(tree.Position,8f,false).Where(c=>c.InBounds(map) && !c.Roofed(map)).ToList();
            if(s.groveRotUntil>=0 && Now>=s.groveRotUntil)
            {
                if(cells.Any(c=>c.GetPlant(map)?.Blighted==true))
                    tree.TakeDamage(new DamageInfo(DamageDefOf.Rotting,tree.MaxHitPoints*(.18f+.1f*(float)s.scale)));
                s.groveRotUntil=-1;
            }
            if(s.groveSeason>=4 || Now<s.start+(6+s.groveSeason*(s.duration/5))*Day || tree.Destroyed)return;
            int count=3+TrialWealth.Round(5*s.scale);
            cells.Shuffle();
            if(++s.groveSeason%2==0)
            {
                int lit=0;
                foreach(var c in cells)
                    if(c.DistanceToSquared(tree.Position)>9 && FireUtility.TryStartFireIn(c,map,.45f,null) && ++lit>=count)break;
                if(lit>0)Find.LetterStack.ReceiveLetter("The World Tree","Fires have broken out near the tree. Stop them from spreading.",
                    LetterDefOf.ThreatBig,tree);
                return;
            }
            // Supply blight hosts on bare maps. Never replace existing plants or buildings.
            var crop=DefDatabase<ThingDef>.GetNamedSilentFail("Plant_Rice");
            if(crop!=null && (crop.plant?.Blightable!=true || map.wildPlantSpawner.AllWildPlants.Contains(crop)))crop=null;
            int blighted=0;
            foreach(var c in cells)
            {
                var plant=c.GetPlant(map);
                if(plant==null && crop!=null && c.GetThingList(map).Count==0 && PlantUtility.CanEverPlantAt(crop,c,map))
                {
                    plant=(Plant)GenSpawn.Spawn(crop,c,map);
                    plant.Growth=.55f;
                    plant.sown=true;
                    if(!plant.BlightableNow){plant.Destroy();continue;}
                }
                if(plant?.BlightableNow!=true)continue;
                plant.CropBlighted();
                if(++blighted>=count)break;
            }
            if(blighted==0)return;
            s.groveRotUntil=Now+Day;
            Find.LetterStack.ReceiveLetter("The World Tree","Cut every blighted plant within eight cells of the World Tree within one day or the tree will take damage.",
                LetterDefOf.ThreatBig,tree);
        }

        private void TickWorldTree(TrialState s,Map map)
        {
            var tree=WorldTree(s);
            if(tree==null || tree.Map!=map){FinishTrial(s,false,"the World Tree was lost");return;}
            PruneRoyalAttack(s,map);
            if(s.wave<3 && Now>=s.nextWave && TrialTime(s)>0)
            {
                s.nextWave=Now+GenDate.TicksPerHour;
                if(RoyalAttack(s,map,SpecialistKind("shieldwall"),s.raidPoints*(.6f+.25f*s.wave),"Attackers are targeting the World Tree."))
                {
                    s.wave++;
                    s.nextWave=s.start+(3+s.wave*(s.duration/3))*Day;
                }
            }
            Pursue(s,map,tree);
            TreeHazard(s,map,tree);
            if(tree.Destroyed){FinishTrial(s,false,"the World Tree was lost");return;}
            if(TrialTime(s)>0)return;
            if(s.wave!=3 || s.raiders.Count!=0)FinishTrial(s,false,"the World Tree is still under siege");
            else s.fought=true;
        }
    }
}
