using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal static QualityCategory CourtQuality(double scale) =>
            (QualityCategory)((int)QualityCategory.Normal+TrialWealth.Round(2*scale));

        internal static IEnumerable<Trial> CourtTrials()
        {
            const TrialGroup court=TrialGroup.Royalty;
            yield return new Trial(court,TrialRule.Quantity,TrialTier.Uncommon,"rcattire","Noble Attire","Make {0} pieces of royal clothing ({2}).",15,3,20,8);
            yield return new Trial(court,TrialRule.Deadline,TrialTier.Uncommon,"rcroom","The Royal Court","Build a throne room meeting Acolyte requirements.",20,1,20);
            yield return new Trial(court,TrialRule.Deadline,TrialTier.Uncommon,"rcmusic","The Royal Orchestra","Craft a harp, a harpsichord and a piano ({2}).",24,3,30);
            yield return new Trial(court,TrialRule.Hold,TrialTier.Rare,"rchost","Royal Hospitality","Meet a visiting noble’s bedroom, throne and clothing needs for {0} consecutive days.",45,10,20,15);
            yield return new Trial(court,TrialRule.Hold,TrialTier.Rare,"rcmarker","Imperial Architect","Build the marked monument. Protect it for {0} days.",45,10,30,15);
            yield return new Trial(court,TrialRule.Quantity,TrialTier.Epic,"rcguard","The Praetorian Guard","Equip {0} colonists at once with matching prestige armor and helmets.",75,3,45,5);
            yield return new Trial(court,TrialRule.Deadline,TrialTier.Epic,"rccommission","The Emperor’s Commission","Make a matching Excellent+ prestige suit and helmet, and a Masterwork+ royal garment.",85,3,60);
            yield return new Trial(court,TrialRule.Survive,TrialTier.Legendary,"rcbanquet","The Imperial Banquet","Prepare an extremely impressive dining room, beds and lavish meals by day 15. Host guests without deaths, starvation or mental breaks.",125,0,20,27);
            yield return new Trial(court,TrialRule.Survive,TrialTier.Legendary,"rctreasury","The Royal Treasury","Defend an imperial gold and silver shipment against thieves. Return at least 95% after {1} days.",125,0,30,45);
            yield return new Trial(court,TrialRule.Encounter,TrialTier.Mythical,"rcchosen","The Divine Right","Protect the chosen noble. Meet rising demands every 10 days. Keep mood above 70% for the last 15 days.",300,1,60);
        }
    }

    internal sealed partial class TrialState
    {
        internal int courtMap, courtMeals;
        internal Pawn courtNoble;
        internal MonumentMarker courtMarker;
        internal List<Thing> courtShipment=new List<Thing>();
        internal void ExposeCourt()
        {
            Scribe_Values.Look(ref courtMap,"courtMap");
            if(id=="rcmarker")Scribe_References.Look(ref courtMarker,"courtMarker");
            if(id=="rctreasury")
            {
                Scribe_Collections.Look(ref courtShipment,"courtShipment",LookMode.Reference);
                if(Scribe.mode==LoadSaveMode.PostLoadInit) courtShipment??=new List<Thing>();
            }
            if(id is "rchost" or "rcbanquet" or "rcchosen" or "rcguard")
            {
                ExposeGuests();
                Scribe_Values.Look(ref courtMeals,"courtMeals");
                Scribe_References.Look(ref courtNoble,"courtNoble");
            }
        }
    }

    internal static partial class Hooks
    {
        internal static void InstallRoyalCourt(Harmony h)
        {
            void Post(Type type,string method,string hook)
            {
                try { h.Patch(AccessTools.Method(type,method),postfix:new HarmonyMethod(typeof(Hooks),hook)); }
                catch(Exception e){Log.Warning("[Rim Rogue] Unable to observe "+method+" for court trials. "+e);}
            }
            Post(typeof(GenRecipe),"PostProcessProduct",nameof(CourtCrafted));
            Post(typeof(Pawn_WorkSettings),"WorkIsActive",nameof(CourtWork));
            Post(typeof(Pawn),"WorkTypeIsDisabled",nameof(CourtDisabled));
        }

        private static void CourtCrafted(Thing __result,Pawn __2)
        {
            if(__result!=null && __2?.Faction==Faction.OfPlayer)RogueRun.Live?.CourtProduct(__result is MinifiedThing packed ? packed.InnerThing : __result);
        }
        // Override availability only. Preserve the pawn's priorities and original work restrictions.
        private static void CourtWork(Pawn ___pawn,ref bool __result)
        {
            if(__result && ___pawn!=null && RogueRun.Live?.Running("rcchosen")?.courtNoble==___pawn)__result=false;
        }
        private static void CourtDisabled(Pawn __instance,ref bool __result)
        {
            if(!__result && RogueRun.Live?.Running("rcchosen")?.courtNoble==__instance)__result=true;
        }
    }

    public sealed partial class RogueRun
    {
        private static bool PrestigePiece(ThingDef d)=>d.IsApparel && (d.apparel.tags?.Contains("PrestigeCombatGear")==true ||
            (IsArmorPiece(d) && d.defName.IndexOf("prestige",StringComparison.OrdinalIgnoreCase)>=0));
        private static bool CourtClothes(ThingDef d)=>d.IsApparel && !PrestigePiece(d) &&
            (d.apparel.tags?.Any(k=>k=="Royal" || k.StartsWith("RoyalTier",StringComparison.Ordinal))==true ||
            CourtTitles().Any(t=>t.requiredApparel?.Any(a=>a.requiredTags?.Any(k=>d.apparel.tags?.Contains(k)==true)==true ||
                a.requiredDefs?.Contains(d)==true)==true));
        private static bool CourtInstrument(ThingDef d)=>d==ThingDefOf.Harp || d==ThingDefOf.Harpsichord || d==ThingDefOf.Piano;
        private static bool CourtMeal(ThingDef d)=>IsMeal(d) && d.ingestible.preferability>=FoodPreferability.MealLavish;
        private static bool CourtSuit(IEnumerable<ThingDef> defs)=>defs.Where(PrestigePiece).GroupBy(SuitKey)
            .Any(g=>g.Any(Helmet) && g.Any(d=>!Helmet(d)));
        private static IEnumerable<Pawn> Guards(Map map)=>map.mapPawns.FreeColonistsSpawned
            .Where(p=>!p.IsQuestLodger() && p.DevelopmentalStage.Adult() && p.apparel!=null);
        private static bool InUniform(Pawn p)=>CourtSuit(p.apparel.WornApparel.Select(a=>a.def));

        internal void CourtProduct(Thing item)
        {
            if(ActiveCount==0 || item==null)return;
            var d=item.def;
            if(Running("rcbanquet") is TrialState meal && IsMeal(d) && TrialTime(meal)>0)
            {
                if(CourtMeal(d)){meal.courtMeals+=item.stackCount;meal.lastRejected=null;}
                else Rejected(meal,d.label,"Requires Lavish meals.");
            }
            if(Running("rcmusic") is TrialState music && CourtInstrument(d) && MeetsGrade(music,item,music.minQuality))
                MarkDistinct(music.id,d,"This instrument already counted.");
            if(!d.IsApparel)return;
            if(Running("rcattire") is TrialState attire)
            {
                if(!CourtClothes(d))Rejected(attire,d.label,"Requires royal clothing recognized by a title or royal apparel tag.");
                else if(MeetsGrade(attire,item,attire.minQuality))TrialCount(attire.id,item.stackCount);
            }
            if(Running("rccommission") is not TrialState order || TrialTime(order)==0)return;
            bool prestige=PrestigePiece(d);
            if(!prestige && !CourtClothes(d))return;
            if(!MeetsGrade(order,item,prestige ? QualityCategory.Excellent : QualityCategory.Masterwork))return;
            float before=order.progress;
            if(prestige)
            {
                string key=SuitKey(d);
                string part=(Helmet(d)?"helm/":"suit/")+key;
                if(!order.milestones.Contains(part))order.milestones.Add(part);
                if(order.milestones.Contains("helm/"+key) && order.milestones.Contains("suit/"+key))order.fought=true;
            }
            else order.hurt=true;
            order.progress=(order.fought ? 2 : order.milestones.Count>0 ? 1 : 0)+(order.hurt ? 1 : 0);
            if(order.progress>before)order.lastRejected=null;
            else Rejected(order,d.label,!prestige ? "Royal garment already counted." :
                order.fought ? "Matching set already counted." : "Requires a matching suit and helmet.");
        }

        private string CourtRequirement(Trial t,Map map)
        {
            if(!ModsConfig.RoyaltyActive || map==null || !map.IsPlayerHome)return "Requires a home with Royalty";
            IEnumerable<ThingDef> Recipes(Func<ThingDef,bool> match,bool master=false)=>
                CraftableProducts(map,d=>d.HasComp<CompQuality>() && match(d),SkillDefOf.Crafting,master).Distinct();
            bool builder=WorkshopWorkers(map).Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Construction));
            bool diplomatic=Faction.OfEmpire is Faction empire && !empire.defeated && !empire.HostileTo(Faction.OfPlayer);
            switch(t.id)
            {
                case "rcattire":return Recipes(CourtClothes).Any() ? null : "Requires a usable royal tailoring recipe";
                case "rcmusic":return Recipes(CourtInstrument).Count()==3 ? null : "Requires all three instrument recipes, a smithy and skilled workers";
                case "rcroom":
                    var title=CourtRank(0);
                    if(!builder || !CourtBuildable(title,false))return "Requires throne room construction research";
                    return CourtThrone(map,title,null) ? "Throne room already complete" : null;
                case "rcguard":
                    int count=TrialTarget(t);
                    var soldiers=Guards(map).ToList();
                    if(MindVisitorsAvailable(map,count-soldiers.Count) is string why)return why;
                    if(soldiers.Count(InUniform)>=count)return "Already equipped";
                    var gear=map.listerThings.AllThings.Where(i=>i.def.IsApparel && !i.Fogged()).Select(i=>i.def)
                        .Concat(soldiers.SelectMany(p=>p.apparel.WornApparel.Select(a=>a.def)));
                    bool enough=gear.Where(PrestigePiece).GroupBy(SuitKey).Sum(g=>Math.Min(g.Count(Helmet),g.Count(d=>!Helmet(d))))>=count;
                    return enough || CourtSuit(Recipes(PrestigePiece)) ? null : "Requires available or craftable prestige armor sets";
                case "rccommission":
                    if(!diplomatic)return "Requires peaceful imperial relations";
                    return CourtSuit(Recipes(PrestigePiece)) && Recipes(CourtClothes,true).Any() ? null :
                        "Requires prestige armor and garment recipes and a master tailor";
            }
            if(!diplomatic)return "Requires peaceful imperial relations";
            if(map.Tile.LayerDef.isSpace || map.Biome.inVacuum)return "Requires a habitable surface settlement";
            if(t.id=="rcmarker")return builder && ThingDefOf.MonumentMarker!=null ? null : "Requires a builder";
            if(t.id=="rctreasury")return RaidsEnabled && CanRaid(map) && WarForces(map).Any(WarCampFaction) &&
                TreasuryCargo(true)!=null && TreasuryCargo(false)!=null ? null : "Requires hostile raiders and a valid shipment";
            if(Running("solo")!=null || Running("last")!=null)return "Solo trial active";
            if(!builder || Faction.OfAncients==null || PawnKindDefOf.Empire_Royal_NobleWimp==null ||
                PawnKindDefOf.SpaceRefugee==null)return "Requires a builder and available visitors";
            if(t.id=="rcbanquet")return CraftableProducts(map,CourtMeal,SkillDefOf.Cooking,cooking:8).Any() ?
                null : "Requires a lavish meal recipe, working stove and cook";
            return CourtBuildable(CourtRank(t.id=="rcchosen" ? 4 : 0),true) ? null : "Requires royal room construction research";
        }

        private bool StartCourt(TrialState s,Map map)
        {
            s.courtMap=map.uniqueID;
            switch(s.id)
            {
                case "rcmarker":return PlaceCourtMarker(s,map);
                case "rcguard":return ReceiveMindGuests(s,map,s.goal-Guards(map).Count());
                case "rctreasury":return DeliverTreasury(s,map);
                case "rcbanquet":
                    Find.LetterStack.ReceiveLetter("Imperial banquet","Before day 15, prepare "+BanquetMeals(s)+
                        " lavish meals, an extremely impressive dining room (120+) and "+BanquetGuests(s)+
                        " free indoor beds. Protect the visitors until day "+s.duration+".",LetterDefOf.NeutralEvent);
                    break;
                case "rchost":case "rcchosen":return StartNoble(s,map);
            }
            return true;
        }

        private void TickCourt(TrialState s,Map map)
        {
            if(s.id is "rcattire" or "rcmusic" or "rccommission")return;
            if(s.id is "rcmarker" or "rchost" or "rcchosen" or "rctreasury" or "rcbanquet")
                map=Find.Maps.FirstOrDefault(m=>m.uniqueID==s.courtMap);
            if(map==null || !map.IsPlayerHome){FinishTrial(s,false,"settlement lost");return;}
            switch(s.id)
            {
                case "rcroom":if(CourtThrone(map,CourtRank(0),null))s.progress=1;break;
                case "rcguard":
                    var guests=s.Guests??new List<Pawn>();
                    s.progress=Guards(map).Concat(guests.Where(p=>p!=null && p.Map==map && !p.Dead && p.IsFreeColonist))
                        .Distinct().Count(InUniform);
                    break;
                case "rcmarker":
                    if(s.courtMarker==null || s.courtMarker.Destroyed){FinishTrial(s,false,"monument lost");return;}
                    if(s.courtMarker.Spawned && s.courtMarker.AllDone)
                    {
                        if(s.holdSince<0)s.holdSince=Now;
                        s.progress=(Now-s.holdSince)/(float)Day;
                    }
                    else if(s.holdSince>=0)FinishTrial(s,false,"monument damaged");
                    break;
                case "rctreasury":TickTreasury(s,map);break;
                case "rcbanquet":TickBanquet(s,map);break;
                case "rchost":case "rcchosen":TickNoble(s,map);break;
            }
        }

        private void EndCourt(TrialState s)
        {
            if(s.courtMarker!=null && !s.courtMarker.Destroyed)
            {
                if(s.courtMarker.ParentHolder is MinifiedThing package)package.Destroy();
                else s.courtMarker.Destroy();
            }
            if(s.courtShipment!=null)
                foreach(var cargo in s.courtShipment)
                    if(cargo!=null && !cargo.Destroyed)cargo.Destroy();
            if(s.id=="rcguard" && s.Guests!=null)
                foreach(var p in s.Guests.Where(p=>p?.Spawned==true && p.apparel!=null))
                    foreach(var a in p.apparel.WornApparel.Where(a=>PrestigePiece(a.def)).ToArray())
                        p.apparel.TryDrop(a);
            if(s.guestQuest!=null)EndGuests(s);
            s.courtNoble=null;
        }

        private string CourtDetail(TrialState s)
        {
            switch(s.id)
            {
                case "rcmusic":return "Still needed  ·  "+string.Join(", ",new[]{ThingDefOf.Harp,ThingDefOf.Harpsichord,ThingDefOf.Piano}
                    .Where(d=>!s.milestones.Contains(d.defName)).Select(d=>d.label));
                case "rccommission":return (s.fought ? "Armor complete" : "Matching suit and helmet needed")+"  ·  "+
                    (s.hurt ? "Garment complete" : "Masterwork garment needed");
                case "rcmarker":return s.holdSince<0 ? "Install the supplied marker and build its blueprints" : "Keep the monument intact";
                case "rctreasury":return TreasuryDetail(s);
                case "rcbanquet":return s.wave==0 ? "By day 15  ·  "+s.courtMeals+" / "+BanquetMeals(s)+" meals  ·  "+BanquetGuests(s)+
                    " beds  ·  Dining room 120+" : "Protect "+BanquetGuests(s)+" visitors";
                case "rchost":case "rcchosen":return NobleDetail(s);
                default:return null;
            }
        }
    }
}
