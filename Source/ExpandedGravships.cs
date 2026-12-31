using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    // Both chapters use Chapter 1's components. Keep those assemblies optional.
    internal static class ExpandedGravships
    {
        internal static readonly bool Active=ModsConfig.OdysseyActive && ModsConfig.IsActive("vanillaexpanded.gravship");
        private static Type FindType(string name) => Active ? AccessTools.TypeByName("VanillaGravshipExpanded."+name) : null;
        private static readonly Type Provider=FindType("IGravshipFuelProvider");
        private static readonly MethodInfo CurrentFuel=Provider?.GetMethod("CurrentFuel"),
            MaxFuel=Provider?.GetMethod("MaxFuel"), AddFuel=Provider?.GetMethod("AddFuelAmount");
        private static readonly Type Pusher=FindType("CompResourceTrader_OxygenPusher");
        private static readonly MethodInfo ExtendedInfo=FindType("LaunchInfo_ExposeData_Patch")?.GetMethod("ExtendedInfo");

        // VGE replaces the normal route quote with 20 units for a vertical launch.
        internal static bool HasGravlift(Building_GravEngine engine)=>Active &&
            engine.MapHeld?.Tile.LayerDef.isSpace==false &&
            engine.GravshipComponents.Any(c=>c.parent?.def.defName=="VGE_Gravlift" &&
                c.parent.TryGetComp<CompPowerTrader>()?.PowerOn!=false);
        internal static float FumesMinimum(Building_GravEngine engine)=>HasGravlift(engine)?60f:150f;
        internal static bool IsFuel(ThingDef d) => d==ThingDefOf.Chemfuel || (Active && d?.defName=="VGE_Astrofuel");
        internal static string FumesRequirement => Active ?
            "Requires 150 fuel for normal launches or 60 with an active surface gravlift. Astrofuel counts double." : "Requires at least 150 chemfuel";

        // A completely dry network disables its thrusters and reports zero range.
        // Fill the linked tanks directly through VGE, even in that state.
        internal static bool Fill(Building_GravEngine engine,CompGravshipFacility facility)
        {
            if(AddFuel==null || CurrentFuel==null || MaxFuel==null || facility.parent.Faction!=Faction.OfPlayer)return false;
            object source=Provider.IsInstanceOfType(facility.parent) ? (object)facility.parent : facility;
            if(!Provider.IsInstanceOfType(source))return false;
            try
            {
                object[] args={engine};
                float before=(float)CurrentFuel.Invoke(source,args);
                float missing=(float)MaxFuel.Invoke(source,args)-before;
                if(!(missing>0))return false;
                AddFuel.Invoke(source,new object[]{engine,missing});
                return (float)CurrentFuel.Invoke(source,args)>before;
            }
            catch(Exception ex)
            {
                Log.WarningOnce("[Rim Rogue] Could not refill "+facility.parent.def.defName+". "+ex.GetBaseException().Message,7180341);
                return false;
            }
        }

        // VGE replaces the vanilla pump component, including on the original OxygenPump.
        // Test the outlet room and the same available oxygen balance used by the pump.
        internal static bool OxygenOutlet(Building building,out IntVec3 cell)
        {
            cell=building.Position;
            if(Pusher==null)return false;
            var comp=building.AllComps.FirstOrDefault(c=>Pusher.IsInstanceOfType(c));
            if(comp==null)return false;
            try
            {
                var props=comp.props.GetType();
                if(props.GetField("requiresPower")?.GetValue(comp.props) is true &&
                    building.TryGetComp<CompPowerTrader>()?.PowerOn!=true)return false;
                var net=Pusher.GetProperty("PipeNet")?.GetValue(comp);
                if(net==null || Pusher.GetProperty("ResourceOn")?.GetValue(comp) is not true)return false;
                float Read(string name) => (float)net.GetType().GetProperty(name).GetValue(net);
                if(Read("Stored")+Read("TotalProductionThisTick")<=Read("TotalConsumptionThisTick"))return false;
                if(props.GetField("oxygenCellOffset")?.GetValue(comp.props) is IntVec3 offset)
                    cell+=offset.RotatedBy(building.Rotation);
                return cell.InBounds(building.Map);
            }
            catch(Exception ex)
            {
                Log.WarningOnce("[Rim Rogue] Could not check gravship oxygen. "+ex.GetBaseException().Message,7180342);
                return false;
            }
        }

        internal static bool LaunchFlag(Building_GravEngine engine,string name)
        {
            if(ExtendedInfo==null || engine.launchInfo==null)return false;
            try
            {
                var info=ExtendedInfo.Invoke(null,new object[]{engine.launchInfo,false});
                var value=info?.GetType().GetField(name)?.GetValue(info);
                return value is true || value is LandingOutcomeDef {weight:>0};
            }
            catch(Exception ex)
            {
                Log.WarningOnce("[Rim Rogue] Could not check expanded launch data. "+ex.GetBaseException().Message,7180343);
                return false;
            }
        }

        internal static void Install(Harmony h)
        {
            if(ExtendedInfo==null)return;
            try
            {
                // A gravlift replaces the route's fuel quote with a fixed cost.
                // Only that override needs a second hook. Regular trips are already scaled.
                var method=FindType("Building_GravEngine_ConsumeFuel_Patch")?.GetMethod("OverrideFuelCostIfGravlift",
                    BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
                if(method!=null)h.Patch(method,postfix:new HarmonyMethod(typeof(ExpandedGravships),nameof(GravliftCost)));
            }
            catch(Exception ex)
            {
                Log.Warning("[Rim Rogue] Could not apply trial costs to gravlifts. "+ex.GetBaseException().Message);
            }
        }

        private static void GravliftCost(Building_GravEngine __0,ref float __1)
        {
            if(__0.Faction==Faction.OfPlayer && RogueRun.Live?.HorizonsActive==true){__1=0f;return;}
            float factor=Hooks.VoyageFuelFactor;
            if(factor!=1f && __0.Faction==Faction.OfPlayer && LaunchFlag(__0,"isGravliftLaunch"))__1*=factor;
        }
    }
}
