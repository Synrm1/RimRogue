using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void TrialBeer(Building_FermentingBarrel __instance,Thing __result)
        {
            if(__instance.Faction==Faction.OfPlayer && __result!=null)
                RogueRun.Live?.TrialCount("brew",__result.stackCount);
        }
    }

    public sealed partial class RogueRun
    {
        private static bool IndustrialGun(ThingDef d)=>d.IsRangedWeapon && d.techLevel>=TechLevel.Industrial;
        private static bool IsBionic(ThingDef d)=>d.thingCategories?.Any(c=>c.defName=="BodyPartsBionic" ||
            c.Parents.Any(p=>p.defName=="BodyPartsBionic"))==true;
        private static bool Alcoholic(ThingDef d)=>d==ThingDefOf.Beer ||
            d.ingestible!=null && d.GetCompProperties<CompProperties_Drug>()?.chemical==ChemicalDefOf.Alcohol;
        private static bool Furniture(ThingDef d)=>d.category==ThingCategory.Building &&
            (d.designationCategory?.defName=="Furniture" || d.thingCategories?.Any(c=>c.defName=="BuildingsFurniture")==true);
        private static bool PoweredArmor(ThingDef d)=>IsArmorPiece(d) && d.techLevel>=TechLevel.Spacer;
        private static bool Helmet(ThingDef d)=>d.IsWithinCategory(ThingCategoryDefOf.ArmorHeadgear) ||
            d.apparel?.bodyPartGroups?.Contains(BodyPartGroupDefOf.FullHead)==true;
        // Marine, recon, cataphract and modded sets commonly share a defName stem.
        private static string SuitKey(ThingDef d)=>d.defName.ToLowerInvariant().Replace("helmet","").Replace("helm","")
            .Replace("headgear","").Replace("suit","").Replace("_","");
        private static string SetPiece(ThingDef d)=>IsArtwork(d) ? "art" : IsArmorPiece(d) ? "armor" :
            d.IsWeapon ? "weapon" : Furniture(d) ? "furniture" : null;
        private static readonly string[] SetPieces={"weapon","armor","art","furniture"};

        private static bool ValuableEnough(ThingDef d,int target)
        {
            if(d.category!=ThingCategory.Item && d.category!=ThingCategory.Building)return false;
            if(!d.HasComp<CompQuality>())return d.BaseMarketValue>=target;
            bool Worth(ThingDef stuff)=>StatDefOf.MarketValue.Worker.GetValue(StatRequest.For(d,stuff,QualityCategory.Excellent),true)>=target;
            return d.MadeFromStuff ? GenStuff.AllowedStuffsFor(d).Any(Worth) : Worth(null);
        }

        private string WorkshopRequirement(Trial t,Map map)
        {
            int goal=t.Target(TrialScale);
            IEnumerable<ThingDef> Makes(Func<ThingDef,bool> match)=>CraftableProducts(map,match,SkillDefOf.Crafting,
                t.id=="golden",t.id=="masterall").Distinct();
            switch(t.id)
            {
                case "wararms":return Makes(IndustrialGun).Take(goal).Count()==goal ? null : "Unlock "+goal+" craftable industrial or better guns";
                case "powersuit":
                    var pieces=Makes(PoweredArmor).ToList();
                    return pieces.GroupBy(SuitKey).Any(g=>g.Any(Helmet) && g.Any(d=>!Helmet(d))) ? null :
                        "Requires a craftable powered armor set with helmet";
                case "bionics":return Makes(IsBionic).Any() ? null : "Requires a craftable bionic part";
                case "brew":
                    if(Makes(Alcoholic).Any())return null;
                    return map.listerBuildings.AllBuildingsColonistOfClass<Building_FermentingBarrel>().Any(b=>!b.IsForbidden(Faction.OfPlayer))
                        && Makes(d=>d==ThingDefOf.Wort).Any() ? null : "Requires an available drink recipe or wort production and a barrel";
                case "treasure":
                    return Makes(d=>d.category==ThingCategory.Item || d.IsBuildingArtificial).Any(d=>ValuableEnough(d,goal)) ? null :
                        "Requires an unlocked recipe capable of reaching the target value";
                case "golden":case "masterall":
                    var types=Makes(d=>d.HasComp<CompQuality>() && SetPiece(d)!=null).Select(SetPiece).ToHashSet();
                    if(!types.Contains("furniture") && WorkshopWorkers(map).Any(p=>!p.skills.GetSkill(SkillDefOf.Construction).TotallyDisabled &&
                        (t.id=="golden" ? p.skills.GetSkill(SkillDefOf.Construction).Level>=12 : SkilledArtisan(p,true,SkillDefOf.Construction))) &&
                        DefDatabase<ThingDef>.AllDefsListForReading.Any(d=>Furniture(d) && d.IsResearchFinished && d.HasComp<CompQuality>() && d.BuildableByPlayer))
                        types.Add("furniture");
                    return SetPieces.All(types.Contains) ? null : "Requires skilled workers and available designs for all four categories";
            }
            return null;
        }

        internal void WorkshopProduct(Thing item)
        {
            if(item==null || ActiveCount==0)return;
            BeliefProduct(item);
            var d=item.def;
            if(Running("wararms") is TrialState arms && d.IsWeapon)
            {
                if(IndustrialGun(d))MarkDistinct(arms.id,d,"This weapon type already counted. Craft a different type.");
                else Rejected(arms,d.label,d.IsRangedWeapon ? "Requires Industrial technology or higher." :
                    "Requires a ranged weapon of Industrial technology or higher.");
            }
            if(Running("bionics") is TrialState parts)
            {
                if(IsBionic(d))TrialCount(parts.id,item.stackCount);
                else if(d.IsWithinCategory(ThingCategoryDefOf.BodyParts))Rejected(parts,d.label,"Requires the bionic body parts category.");
            }
            if(Running("brew")!=null && Alcoholic(d))TrialCount("brew",item.stackCount);
            if(Running("treasure") is TrialState best && TrialTime(best)>0)
            {
                float value=item.MarketValue;
                if(value>best.progress){best.progress=value;best.lastRejected=null;}
                else Rejected(best,d.label,$"Worth {value:N0} silver each. Best single item so far is {best.progress:N0}.");
            }
            if(Running("powersuit") is TrialState suit && TrialTime(suit)>0 && IsArmorPiece(d))
            {
                if(!PoweredArmor(d))Rejected(suit,d.label,"Requires Spacer armor or higher.");
                else RecordSuitPiece(suit,d);
            }
            if(Running("golden")==null && Running("masterall")==null)return;
            var piece=SetPiece(d);
            if(piece==null)return;
            foreach(var order in board.active)
            {
                if(order.id is not ("golden" or "masterall"))continue;
                if(order.milestones.Contains(piece))Rejected(order,d.label,"Already counted the "+piece+" category.");
                else if(MeetsGrade(order,item,order.id=="golden" ? QualityCategory.Masterwork : QualityCategory.Legendary))
                    MarkTrial(order.id,piece);
            }
        }

        private void RecordSuitPiece(TrialState suit,ThingDef d)
        {
                string key=SuitKey(d);
                bool head=Helmet(d);
                string record=(head?"head/":"body/")+key;
                if(!suit.milestones.Contains(record))suit.milestones.Add(record);
                float before=suit.progress;
                suit.progress=Math.Max(before,suit.milestones.Contains((head?"body/":"head/")+key) ? 2 : 1);
                if(suit.progress>before)suit.lastRejected=null;
                else Rejected(suit,d.label,"Make the matching "+(head ? "suit." : "helmet."));
        }

        private static string WorkshopRemaining(TrialState state)
        {
            switch(state.id)
            {
                case "golden":case "masterall":return "Still needed  ·  "+string.Join(", ",SetPieces.Except(state.milestones));
                case "powersuit":return state.progress==0 ? "Craft a matching suit and helmet" : "Complete a matching pair";
                case "wararms":return state.milestones.Count==0 ? "Each weapon type counts once." :
                    "Distinct weapons  ·  "+string.Join(", ",state.milestones.Select(k=>DefDatabase<ThingDef>.GetNamedSilentFail(k)?.label ?? k));
                default:return null;
            }
        }
    }
}
