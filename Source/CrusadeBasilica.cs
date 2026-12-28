using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed class BasilicaStone : Building
    {
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach(var gizmo in base.GetGizmos())yield return gizmo;
            var run=RogueRun.Live;
            var s=run?.Running("ic18");
            if(!Spawned || s?.sacredObject!=this || s.mapId!=Map.uniqueID)yield break;
            var plan=RogueRun.BasilicaPlan(Position,RogueRun.BasilicaRadius(s)).ToList();
            yield return new Command_Action{
                defaultLabel="Plan basilica",
                defaultDesc="Choose a building material for the marked walls and columns. Existing walls and columns count.",
                icon=def.uiIcon,
                onHover=()=>GenDraw.DrawFieldEdges(plan.Select(pair=>pair.cell).Where(c=>c.InBounds(Map)).ToList()),
                action=()=>{
                    var materials=RogueRun.BasilicaMaterials().OrderByDescending(d=>Map.resourceCounter.GetCount(d));
                    var choices=materials.Select(stuff=>new FloatMenuOption(stuff.LabelCap+"  ·  "+Map.resourceCounter.GetCount(stuff)+
                        " in stock",()=>PlacePlan(s,stuff))).ToList();
                    Find.WindowStack.Add(new FloatMenu(choices));
                }
            };
        }

        internal void PlacePlan(TrialState s,ThingDef stuff)
        {
            if(!Spawned || s.sacredObject!=this || Map.uniqueID!=s.mapId)return;
            int placed=0;
            foreach(var (cell,piece) in RogueRun.BasilicaPlan(Position,RogueRun.BasilicaRadius(s)))
            {
                if(!cell.InBounds(Map) || cell.GetEdifice(Map)!=null ||
                    !GenConstruct.CanPlaceBlueprintAt(piece,cell,Rot4.North,Map,false,null,null,stuff))continue;
                GenConstruct.PlaceBlueprintForBuild(piece,cell,Map,Rot4.North,Faction.OfPlayer,stuff);
                placed++;
            }
            Messages.Message(placed+" blueprints placed. Clear any blocked positions and issue the plan again if needed.",this,
                MessageTypeDefOf.NeutralEvent,false);
        }
    }

    public sealed partial class RogueRun
    {
        internal static int BasilicaRadius(TrialState s)=>7+TrialWealth.Round(4*s.scale*s.scale);
        internal static IEnumerable<ThingDef> BasilicaMaterials()=>GenStuff.AllowedStuffsFor(ThingDefOf.Wall)
            .Intersect(GenStuff.AllowedStuffsFor(ThingDefOf.Column)).Where(d=>d.EverHaulable);

        // Corner chapels, four open doors and twin colonnades along the nave.
        internal static IEnumerable<(IntVec3 cell,ThingDef piece)> BasilicaPlan(IntVec3 center,int r)
        {
            for(int x=-r;x<=r;x++)
            for(int z=-r;z<=r;z++)
            {
                int a=Math.Abs(x),b=Math.Abs(z);
                if(a==0 || b==0)continue;
                if((a==r && b<=3) || (b==r && a<=3) || (a==3 && b>3) || (b==3 && a>3))
                    yield return (center+new IntVec3(x,0,z),ThingDefOf.Wall);
                else if((a==2 && b%3==1 && b<r-1) || (b==2 && a%3==1 && a>3 && a<r-1))
                    yield return (center+new IntVec3(x,0,z),ThingDefOf.Column);
            }
        }

        private string BasilicaRequirement(Map map,List<Pawn> team)
        {
            if(ThingDefOf.Column?.IsResearchFinished!=true || ThingDefOf.Wall?.IsResearchFinished!=true || !BasilicaMaterials().Any())
                return "Requires walls, columns and building materials";
            int level=Math.Max(ThingDefOf.Column.constructionSkillPrerequisite,ThingDefOf.Wall.constructionSkillPrerequisite);
            if(!team.Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Construction) &&
                p.skills?.GetSkill(SkillDefOf.Construction).Level>=level))return "Requires an able builder";
            int r=7+TrialWealth.Round(4*TrialScale*TrialScale);
            foreach(var center in GenRadial.RadialCellsAround(team[0].Position,54f,true).Where(c=>c.x%4==0 && c.z%4==0))
            {
                if(!center.InBounds(map) || center.Fogged(map) || !center.Standable(map))continue;
                if(BasilicaPlan(center,r).All(pair=>pair.cell.InBounds(map) && !pair.cell.Fogged(map) &&
                    pair.cell.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Heavy) &&
                    (pair.cell.GetEdifice(map)==null || pair.cell.GetEdifice(map).def==pair.piece)))return null;
            }
            return "Requires a clear, buildable area for the basilica";
        }

        private bool CheckBasilica(TrialState s,Map map)
        {
            var stone=s.sacredObject;
            if(stone==null || stone.Destroyed || s.holdSince>=0 && (stone.Map!=map || stone.Position!=s.basilicaCenter))
            {FinishTrial(s,false,"basilica altar lost or moved");return false;}
            if(!stone.Spawned || stone.Map!=map)return false;
            var plan=BasilicaPlan(stone.Position,BasilicaRadius(s));
            bool complete=plan.All(pair=>pair.cell.InBounds(map) && pair.cell.GetEdifice(map)?.def==pair.piece);
            if(s.holdSince<0)
            {
                if(!complete)return false;
                s.holdSince=Now;
                s.basilicaCenter=stone.Position;
                s.nextWave=Now+Day;
                Find.LetterStack.ReceiveLetter("The Grand Basilica","Construction is complete. Leave the altar in place and prepare for the first attack tomorrow.",LetterDefOf.ThreatBig,stone);
            }
            if(s.wave==s.goal && !complete && !AttackersRemain(map,s)){s.raiders.Clear();return false;}
            return true;
        }
    }
}
