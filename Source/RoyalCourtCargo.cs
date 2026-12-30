using System;
using System.Linq;
using RimWorld;
using RimWorld.SketchGen;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static bool PlaceCourtMarker(TrialState s,Map map)
        {
            int side=7+2*TrialWealth.Round(4*s.scale*s.scale);
            var filter=new ThingFilter();
            filter.SetAllowAll(null,true);
            filter.SetAllow(ThingDefOf.Urn,false);
            var plan=new SketchResolveParams{sketch=new Sketch(),monumentSize=new IntVec2(side,side),
                onlyBuildableByPlayer=true,useOnlyStonesAvailableOnMap=map,allowedMonumentThings=filter,allowWood=true};
            SketchResolverDefOf.Monument.Resolve(plan);
            if(plan.sketch.Things.NullOrEmpty())return false;
            foreach(var item in plan.sketch.Things)item.stuff=null;
            foreach(var tile in plan.sketch.Terrain)tile.treatSimilarAsSame=true;
            var marker=(MonumentMarker)ThingMaker.MakeThing(ThingDefOf.MonumentMarker);
            s.courtMarker=marker;
            marker.sketch=plan.sketch;
            var host=map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            var package=marker.TryMakeMinified();
            if(host==null || !GenPlace.TryPlaceThing(package,host.Position,map,ThingPlaceMode.Near))return false;
            TrialArrivals.Land(package.Position,map);
            Find.LetterStack.ReceiveLetter("Imperial Architect","Install the monument marker on open ground. Place its blueprints and construct the monument. Protect the completed structure for "+s.goal+" days.",LetterDefOf.NeutralEvent,package);
            return true;
        }

        private static ThingDef TreasuryCargo(bool gold)=>DefDatabase<ThingDef>.GetNamedSilentFail(
            gold ? "RimRogue_RoyalGold" : "RimRogue_RoyalSilver");
        private static int ShipmentSize(TrialState s)=>20+2*TrialWealth.Round(20*s.scale*s.scale);
        private static int MinimumCargo(TrialState s)=>ShipmentSize(s)-ShipmentSize(s)/20;
        private static int TreasuryWaves(TrialState s)=>3+TrialWealth.Round(2*s.scale*s.scale);

        private static bool DeliverTreasury(TrialState s,Map map)
        {
            var host=map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            if(host==null)return false;
            for(int i=0;i<ShipmentSize(s);i++)
            {
                var parcel=ThingMaker.MakeThing(TreasuryCargo(i%2==0));
                if(!GenPlace.TryPlaceThing(parcel,host.Position,map,ThingPlaceMode.Near))
                {
                    parcel.Destroy();
                    return false;
                }
                s.courtShipment.Add(parcel);
            }
            // Keep all tracked parcels immediately accessible, with one arrival for the shipment.
            TrialArrivals.Land(s.courtShipment[0].Position,map);
            s.nextWave=s.start+Day*s.duration/(TreasuryWaves(s)+1);
            Find.LetterStack.ReceiveLetter("The Royal Treasury",s.courtShipment.Count+" sealed bullion shipments have arrived. Their value counts toward settlement wealth. Defend against "+
                TreasuryWaves(s)+" raids and return at least "+MinimumCargo(s)+" shipments on day "+s.duration+". Keep them on the ground in this settlement for automatic collection.",
                LetterDefOf.NeutralEvent,s.courtShipment[0]);
            return true;
        }

        private static string TreasuryDetail(TrialState s)=>s.courtShipment.Count(t=>t?.Spawned==true && t.Map.uniqueID==s.courtMap)+
            " in storage  ·  "+MinimumCargo(s)+" required  ·  "+s.wave+" / "+TreasuryWaves(s)+" raids";

        private void TickTreasury(TrialState s,Map map)
        {
            if(s.courtShipment.Count(t=>t!=null && !t.Destroyed)<MinimumCargo(s))
            {FinishTrial(s,false,"too much bullion lost");return;}
            if(TrialTime(s)==0)
            {
                if(s.courtShipment.Count(t=>t?.Spawned==true && t.Map==map)<MinimumCargo(s))
                    FinishTrial(s,false,"less than 95% of the shipment returned");
                else if(s.wave<TreasuryWaves(s) || AttackersRemain(map,s))FinishTrial(s,false,"shipment defenses incomplete");
                return;
            }
            if(s.wave>=TreasuryWaves(s) || s.nextWave>Now)return;
            s.nextWave=Now+GenDate.TicksPerHour;
            if(!CanRaid(map))return;
            var armies=WarForces(map).Where(WarCampFaction).ToList();
            armies.Shuffle();
            foreach(var faction in armies)
            {
                s.raiders.RemoveAll(p=>p==null || p.DeadOrDowned || p.MapHeld!=map);
                int before=s.raiders.Count;
                if(!LaunchWarRaid(s,map,faction,WavePoints(s.raidPoints,s.wave),true) && before==s.raiders.Count)continue;
                s.wave++;
                s.nextWave=Math.Max(s.nextWave,s.start+(s.wave+1)*Day*s.duration/(TreasuryWaves(s)+1));
                break;
            }
        }
    }
}
