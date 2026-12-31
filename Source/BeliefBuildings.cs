using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static bool FaithAltar(ThingDef d)=>d!=null && (d.isAltar || d==ThingDefOf.Ideogram);

        private static bool SacredBuilding(Thing thing,Ideo faith)
        {
            if(thing?.def==null || faith==null)return false;
            if(thing.StyleSourcePrecept!=null)return thing.StyleSourcePrecept.ideo==faith;
            return faith.HasPreceptForBuilding(thing.def) || (thing.StyleDef!=null && thing.StyleDef==faith.GetStyleFor(thing.def));
        }

        private static IEnumerable<Room> FaithTemples(Map map,Ideo faith)
        {
            if(map==null || faith==null)yield break;
            foreach(var room in map.regionGrid.AllRooms)
            {
                if(!room.ProperRoom || room.PsychologicallyOutdoors || room.Role!=RoomRoleDefOf.WorshipRoom &&
                    room.Role?.Worker is not RoomRoleWorker_WorshipRoom)continue;
                if(room.ContainedAndAdjacentThings.Any(b=>b.Faction==Faction.OfPlayer && FaithAltar(b.def) && SacredBuilding(b,faith)))
                    yield return room;
            }
        }
        private static bool GrandFaithTemple(Map map,Ideo ideo) =>
            FaithTemples(map,ideo).Any(room=>room.GetStat(RoomStatDefOf.Impressiveness)>=120);

        private static int TempleFurniture(Room room)=>room.ContainedAndAdjacentThings.Count(b=>b is Building &&
            b.Faction==Faction.OfPlayer && b.GetRoom()==room && b.TryGetQuality(out var q) && q>=QualityCategory.Masterwork);

        private static bool MasterTempleBuilder(Pawn p)=>p.InspirationDef==InspirationDefOf.Inspired_Creativity ||
            p.skills.GetSkill(SkillDefOf.Construction).Level>=12;

        private string FaithBuildingRequirement(Trial t,Map map,Ideo faith,int count)
        {
            var workers=WorkshopWorkers(map).Where(p=>p.Ideo==faith && !p.WorkTypeIsDisabled(WorkTypeDefOf.Construction)).ToList();
            if(t.id=="if14")
            {
                bool master=t.MinimumQuality(TrialScale)>=QualityCategory.Masterwork;
                bool craft=CraftableProducts(map,d=>IsArtwork(d) && d.HasComp<CompQuality>() &&
                    (faith.HasPreceptForBuilding(d) || faith.GetStyleFor(d)!=null),SkillDefOf.Artistic,master).Any();
                if(craft)return null;
                return workers.Any(p=>(!master || MasterTempleBuilder(p)) &&
                    DefDatabase<ThingDef>.AllDefsListForReading.Any(d=>d.category==ThingCategory.Building &&
                        d.designationCategory!=null && d.IsResearchFinished && d.HasComp<CompQuality>() &&
                        d.constructionSkillPrerequisite<=p.skills.GetSkill(SkillDefOf.Construction).Level &&
                        (d==faith.RitualSeatDef || faith.HasPreceptForBuilding(d) || d.ritualFocus!=null))) ?
                    null : "Requires a qualified builder or a usable styled artwork recipe";
            }
            if(workers.Count==0)return "Requires a builder of your faith";
            var temples=Find.Maps.Where(m=>m.IsPlayerHome).SelectMany(m=>FaithTemples(m,faith)).ToList();
            if((t.id=="if11" || temples.Count==0) && !faith.GetAllPreceptsOfType<Precept_Building>().Any(p=>
                FaithAltar(p.ThingDef) && p.ThingDef.IsResearchFinished &&
                workers.Any(w=>w.skills.GetSkill(SkillDefOf.Construction).Level>=p.ThingDef.constructionSkillPrerequisite)))
                return "Requires a buildable altar or ideogram of your faith";
            if(t.id=="if16" && !workers.Any(MasterTempleBuilder) &&
                !CraftableProducts(map,IsArtwork,SkillDefOf.Artistic,true).Any())return "Requires a masterwork builder or artist";
            if(t.id=="if12" && temples.Any(r=>r.GetStat(RoomStatDefOf.Impressiveness)>=count) ||
               t.id=="if16" && temples.Any(r=>r.GetStat(RoomStatDefOf.Impressiveness)>=170 && TempleFurniture(r)>=count))
                return "Your temple already qualifies";
            return null;
        }

        private void BeliefProduct(Thing item)
        {
            if(Running("if11") is TrialState shrine && FaithAltar(item.def))
            {
                if(SacredBuilding(item,shrine.belief))MarkTrial(shrine.id,item.thingIDNumber.ToString());
                else Rejected(shrine,item.def.label,"Requires an altar or ideogram of the trial’s faith.");
            }
            if(Running("if14") is not TrialState order)return;
            var faith=order.belief;
            if(faith==null)return;
            if(item.def==faith.RitualSeatDef || item.def.ritualFocus!=null || (IsArtwork(item.def) ||
                faith.HasPreceptForBuilding(item.def)) && SacredBuilding(item,faith))
            {
                if(MeetsGrade(order,item,order.minQuality))MarkTrial(order.id,item.thingIDNumber.ToString());
            }
            else if(IsArtwork(item.def))Rejected(order,item.def.label,"Requires sacred art of the trial’s faith.");
        }

        private static void CheckTemple(TrialState s)
        {
            int best=0,items=0;
            foreach(var map in Find.Maps.Where(m=>m.IsPlayerHome))
            foreach(var room in FaithTemples(map,s.belief))
            {
                int stat=(int)Math.Floor(room.GetStat(RoomStatDefOf.Impressiveness));
                best=Math.Max(best,stat);
                if(s.id=="if16" && stat>=170)items=Math.Max(items,TempleFurniture(room));
            }
            s.linkBaseline=best;
            s.progress=s.id=="if16" ? items : best;
        }
    }
}
