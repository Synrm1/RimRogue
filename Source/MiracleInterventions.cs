using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private bool InvokeIntervention(Miracle power,Map map) => power switch
        {
            Miracle.DivineArchitecture => CompletePlans(map),
            Miracle.MastersTouch => RaiseEquipmentQuality(map),
            Miracle.Reconstruction => RepairColony(map),
            Miracle.JudgementDay => StrikeHostiles(map),
            Miracle.DivineDisarmament => DisarmHostiles(map),
            Miracle.Purification => CleanseMap(map),
            _ => false
        };

        private bool CompletePlans(Map map)
        {
            // Vanilla requires a pawn for ownership, quality, styles, records and quest signals.
            var builder=map.mapPawns.FreeAdultColonistsSpawned.FirstOrDefault(p=>p.Faction==Faction.OfPlayer && !p.Downed) ?? hero;
            // Complete supporting terrain before the floors and buildings that depend on it.
            var plans=map.listerThings.AllThings.Where(t=>(t is Blueprint_Build or Blueprint_Install or Frame) &&
                    t.Faction==Faction.OfPlayer)
                .OrderBy(t=>t.def.entityDefToBuild is TerrainDef terrain ? terrain.isFoundation ? 0 : 1 : 2)
                .ToList();
            bool changed=false;
            foreach(var plan in plans)
            {
                if(plan.Map!=map || plan.def.entityDefToBuild is not BuildableDef target ||
                    GenConstruct.FirstBlockingThing(plan,null)!=null)continue;
                if(plan is Blueprint_Install install && install.MiniToInstallOrBuildingToReinstall?.Map!=map)continue;
                if(plan is Blueprint_Build && target.frameDef==null)continue;
                var stuff=plan is Blueprint bp ? bp.EntityToBuildStuff() : plan.Stuff;
                if(!GenConstruct.CanBuildOnTerrain(target,plan.Position,map,plan.Rotation,plan,stuff))continue;

                var result=plan;
                if(plan is Blueprint blueprint && !blueprint.TryReplaceWithSolidThing(builder,out result,out _))continue;
                if(result is Frame frame)
                {
                    // CompleteConstruction consumes anything still in the frame. Return deliveries
                    // outside its footprint so a new wall cannot wipe the refunded stacks.
                    var footprint=frame.OccupiedRect();
                    if(frame.resourceContainer.Count>0 && !frame.resourceContainer.TryDropAll(frame.Position,map,
                        ThingPlaceMode.Near,nearPlaceValidator:c=>!footprint.Contains(c),playDropSound:false))continue;
                    frame.CompleteConstruction(builder);
                    changed|=frame.Destroyed;
                }
                else changed|=result?.Map==map;
            }
            return changed;
        }

        private static bool RaiseEquipmentQuality(Map map)
        {
            bool changed=false;
            void Improve(Thing item)
            {
                var quality=item.TryGetComp<CompQuality>();
                if(quality==null || quality.Quality>=QualityCategory.Legendary)return;
                // Do not overwrite an existing engraving or maker.
                quality.SetQuality(quality.Quality+1,item.TryGetComp<CompArt>()?.Active==true
                    ? (ArtGenerationContext?)null : ArtGenerationContext.Outsider);
                changed=true;
            }
            foreach(var pawn in Colonists())
            {
                if(pawn.MapHeld!=map)continue;
                if(pawn.equipment!=null)
                    foreach(var item in pawn.equipment.AllEquipmentListForReading)
                        if(item.def.IsWeapon)Improve(item);
                if(pawn.apparel!=null)
                    foreach(var item in pawn.apparel.WornApparel)Improve(item);
            }
            return changed;
        }

        private static bool RepairColony(Map map)
        {
            bool changed=false;
            void Repair(Thing thing)
            {
                if(!thing.def.useHitPoints || thing.HitPoints>=thing.MaxHitPoints)return;
                thing.HitPoints=thing.MaxHitPoints;
                changed=true;
            }
            foreach(var building in map.listerBuildings.allBuildingsColonist)
                if(building is not Frame)Repair(building);
            // Reach equipment, inventories, hauling jobs and modded storage, excluding traders.
            var items=new List<Thing>();
            foreach(var group in new[]{ThingRequestGroup.Weapon,ThingRequestGroup.Apparel})
            {
                ThingOwnerUtility.GetAllThingsRecursively(map,ThingRequest.ForGroup(group),items,false,
                    holder=>holder is not PassingShip &&
                        (holder is not Thing t || t.Faction==Faction.OfPlayer || (t is not Pawn && t.Faction==null)));
                foreach(var item in items)
                    if(!item.Destroyed && (!item.Spawned || !item.Position.Fogged(map)))Repair(item);
            }
            return changed;
        }

        private static bool MiracleEnemy(Pawn p) => !p.Dead && !p.IsPrisoner &&
            p.Faction!=Faction.OfPlayer && p.HostileTo(Faction.OfPlayer);

        private static bool DisarmHostiles(Map map)
        {
            bool changed=false;
            foreach(var pawn in map.mapPawns.AllPawnsSpawned.Where(MiracleEnemy).ToList())
            {
                if(pawn.equipment==null)continue;
                foreach(var item in pawn.equipment.AllEquipmentListForReading.ToList())
                {
                    if(!item.def.IsWeapon || !item.def.destroyable)continue;
                    pawn.equipment.DestroyEquipment(item);
                    changed=true;
                }
            }
            return changed;
        }

        private static bool StrikeHostiles(Map map)
        {
            var targets=map.mapPawns.AllPawnsSpawned.Where(MiracleEnemy).ToList();
            if(targets.Count==0)return false;
            map.weatherManager.eventHandler.AddEvent(new JudgementStorm(map,targets));
            // Use direct hits instead of the vanilla lightning explosion. Nearby allies,
            // dropped weapons and buildings are outside the area of effect.
            var burn=ModsConfig.AnomalyActive ? DamageDefOf.ElectricalBurn : DamageDefOf.Burn;
            foreach(var pawn in targets)
                for(int hit=0;hit<3 && pawn.Map==map && !pawn.Dead;hit++)
                    pawn.TakeDamage(new DamageInfo(burn,30f,0.5f));
            return true;
        }

        // One sky flash and thunder sound for the entire storm, even for large raids.
        private sealed class JudgementStorm : WeatherEvent_LightningFlash
        {
            private readonly List<(Vector3 location,Mesh bolt)> bolts=new List<(Vector3,Mesh)>();
            private readonly Material lightning;

            internal JudgementStorm(Map map,List<Pawn> targets) : base(map)
            {
                lightning=MatLoader.LoadMat("Weather/LightningBolt");
                foreach(var pawn in targets)
                {
                    var cell=pawn.Position;
                    if(cell.Fogged(map))continue;
                    bolts.Add((cell.ToVector3ShiftedWithAltitude(AltitudeLayer.Weather),LightningBoltMeshPool.RandomBoltMesh));
                    FleckMaker.ThrowMicroSparks(cell.ToVector3Shifted(),map);
                    FleckMaker.ThrowLightningGlow(cell.ToVector3Shifted(),map,1.5f);
                }
            }

            public override void WeatherEventDraw()
            {
                var mat=FadedMaterialPool.FadedVersionOf(lightning,LightningBrightness);
                foreach(var bolt in bolts)Graphics.DrawMesh(bolt.bolt,bolt.location,Quaternion.identity,mat,0);
            }
        }

        private static bool CleanseMap(Map map)
        {
            if(!ModsConfig.BiotechActive)return false;
            bool changed=false;
            var packs=new List<Thing>();
            ThingOwnerUtility.GetAllThingsRecursively(map,ThingRequest.ForDef(ThingDefOf.Wastepack),packs,false,
                holder=>holder is not PassingShip);
            foreach(var pack in packs)
            {
                if(pack.Destroyed)continue;
                pack.Destroy(DestroyMode.Vanish);
                changed=true;
            }
            foreach(var cell in map.AllCells)
            {
                if(!map.pollutionGrid.IsPolluted(cell))continue;
                map.pollutionGrid.SetPolluted(cell,false,true);
                changed=true;
            }
            foreach(var pawn in map.mapPawns.AllPawns.ToList())
            {
                if(pawn.Dead || pawn.health==null)continue;
                foreach(var buildup in pawn.health.hediffSet.hediffs.Where(h=>h.def==HediffDefOf.ToxicBuildup).ToList())
                {
                    pawn.health.RemoveHediff(buildup);
                    changed=true;
                }
            }
            return changed;
        }
    }
}
