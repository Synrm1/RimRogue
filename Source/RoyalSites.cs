using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        internal Apparel curse;
        internal List<Pawn> afflicted=new List<Pawn>();
        internal float curePoints;
        internal void ExposePsychicSites()
        {
            ExposeWar();
            ExposeFleet();
            if(id=="rpLinked")ExposeGuests();
            Scribe_References.Look(ref curse,"cursedCrown");
            Scribe_Collections.Look(ref afflicted,"psychicCarriers",LookMode.Reference);
            Scribe_Values.Look(ref curePoints,"cureWork");
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                afflicted??=new List<Pawn>();
                afflicted.RemoveAll(p=>p==null);
            }
        }
    }

    public sealed partial class RogueRun
    {
        private static readonly string[] suppression={"PsychicSuppression","ToxicSpewer","EMIField","SunBlocker"};
        private static readonly string[] machines={"RoyalSuppressor","RoyalSpewer","RoyalDynamo","RoyalBlocker"};
        private static readonly string[] commanders={"the Hand","the Eye","the Voice","the God Emperor"};
        private static GameConditionDef MachineCondition(int index)=>DefDatabase<GameConditionDef>.GetNamedSilentFail(suppression[index]);
        private static string PsychicNode(string id,int i)=>id switch {
            "rpStorm"=>"RoyalEmitter","rpLinked"=>"RoyalAnchor","rpCrown"=>"RoyalShrine",
            "rpPlague"=>"RoyalSample","rpSuppress"=>machines[i],_=>null
        };
        private static int SiteCount(string id)=>id=="rpCrown"?1:id is "rpSuppress" or "rpEmperor"?4:3;
        private static HediffDef PlagueDef=>DefDatabase<HediffDef>.GetNamedSilentFail("RimRogue_PsyPlague");
        private static ThingDef CrownDef=>DefDatabase<ThingDef>.GetNamedSilentFail("RimRogue_CursedCrown");
        private static int CureTarget(TrialState s)=>500+TrialWealth.Round(2000*s.scale*s.scale);
        private static bool CanBearCrown(Pawn p)=>p.Spawned && !p.DeadOrDowned && p.apparel!=null &&
            !p.IsQuestLodger() && ApparelUtility.HasPartsToWear(p,CrownDef) &&
            p.apparel.LockedApparel.All(a=>ApparelUtility.CanWearTogether(a.def,CrownDef,p.RaceProps.body));
        private string PsychicSiteRequirement(Trial t,Map map)
        {
            if(map.Tile.Layer!=Find.WorldGrid.Surface || WarCampDef==null || SitePartDefOf.BanditCamp==null)
                return "Requires a surface settlement";
            var crew=map.mapPawns.FreeColonistsSpawned.Where(p=>!p.Downed && !p.IsQuestLodger()).ToList();
            if(!crew.Any(p=>!p.WorkTagIsDisabled(WorkTags.Violent) && p.health.capacities.CapableOf(PawnCapacityDefOf.Moving)))
                return "Needs an able expedition member";
            if(!WarForces(map).Any(WarCampFaction))return "No hostile human faction";
            if(t.id=="rpEmperor" && (!CanRaid(map) || SpecialistKind("industrial")==null))return "No viable invasion force";
            if(t.id=="rpSuppress")
            {
                var present=new List<GameCondition>();
                map.gameConditionManager.GetAllGameConditionsAffectingMap(map,present);
                for(int i=0;i<4;i++)
                {
                    var d=MachineCondition(i);
                    if(d==null || FleetDef(machines[i])==null || FleetDef(machines[i]+"Site")==null)return "Missing suppression equipment";
                    if(present.Any(c=>c.def==d || !c.def.CanCoexistWith(d) || !d.CanCoexistWith(c.def)))return "Conflicting map condition";
                }
            }
            if(t.id=="rpCrown" && (CrownDef==null || !crew.Any(CanBearCrown)))return "No eligible bearer";
            if(t.id=="rpPlague")
            {
                if(PlagueDef==null || !crew.Any(p=>p.GetPsylinkLevel()>0))return "Requires a psycaster";
                if(!crew.Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Research) && p.skills?.GetSkill(SkillDefOf.Intellectual).TotallyDisabled==false)
                    || !map.listerBuildings.AllBuildingsColonistOfClass<Building_ResearchBench>().Any(b=>b.TryGetComp<CompPowerTrader>()?.PowerOn!=false))
                    return "Requires a researcher and working bench";
            }
            if(t.id=="rpLinked" && crew.Count==1 && Faction.OfAncients==null)return "No visitors available";
            int count=SiteCount(t.id);
            return RecoveryTiles(map,count).Count==count?null:"Not enough reachable sites";
        }

        private bool StartPsychicSites(TrialState s,Map map)
        {
            int count=SiteCount(s.id);
            var tiles=RecoveryTiles(map,count);
            if(tiles.Count!=count || !WarForces(map).Where(WarCampFaction).TryRandomElement(out var enemy))return false;
            s.warFactions.Add(enemy);
            var targets=new List<WorldObject>();
            for(int i=0;i<count;i++)
            {
                var key=PsychicNode(s.id,i);
                var def=key==null?null:FleetDef(key);
                if(key!=null && def==null)return false;
                var points=s.raidPoints*(s.id=="rpEmperor" && i==3?1.25f:.65f);
                var camp=SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tiles[i],enemy,true,Math.Max(300,points),WarCampDef) as WarCamp;
                if(camp==null)return false;
                camp.customLabel=(key==null?"Fortress of "+commanders[i]:def.LabelCap.ToString())+" · "+(i+1);
                s.warSites.Add(camp.ID);
                Find.WorldObjects.Add(camp);
                targets.Add(camp);
                if(s.id!="rpSuppress")continue;
                var field=GameConditionMaker.MakeCondition(MachineCondition(i),TrialTime(s)+251);
                if(field is GameCondition_PsychicSuppression psy)psy.gender=hero.gender;
                s.conditions.Add(field.uniqueID);
                map.gameConditionManager.RegisterCondition(field);
                if(!map.gameConditionManager.ActiveConditions.Contains(field))return false;
            }
            s.nextWave=Now+3*Day;
            if(s.id=="rpCrown" && !PassCrown(s,map))return false;
            if(s.id=="rpLinked" && map.mapPawns.FreeColonistsSpawned.Count(p=>!p.IsQuestLodger() && !p.Downed)<2)
                AddLinkedGuest(s,map);
            if(s.id=="rpPlague")
                foreach(var p in map.mapPawns.FreeColonistsSpawned.Where(p=>p.GetPsylinkLevel()>0 && !p.IsQuestLodger()))Infect(s,p);
            string text=s.id switch {
                "rpStorm"=>"The storm doubles neural heat. Sensitive minds suffer most. Break each marked emitter to reduce the strain and stop the disturbances.",
                "rpSuppress"=>"Each site powers a different condition at home. Destroy or deconstruct the marked machines to shut them down individually.",
                "rpCrown"=>"The crown chooses a new host if removed. Its whispers grow stronger near the wearer. Take the wearer within five cells of the shrine of silence.",
                "rpPlague"=>"Psychic exertion accelerates the illness. Keep carriers away from healthy colonists. Break open the three sample caches, then earn "+CureTarget(s)+" research points to cure everyone. A bench can also study the samples directly.",
                "rpEmperor"=>"The Emperor sends enthralled soldiers after your colony. His lieutenants sustain his powers. Defeat all four commanders at their marked fortresses. Each lieutenant you defeat first removes one of his powers.",
                _=>"Your colonists share pain and neural heat. A death or mental break sends a shock through the group. Destroy the three marked anchors to sever the link."
            };
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,text,LetterDefOf.ThreatBig,new LookTargets(targets));
            return true;
        }

        // Generate the objective with its camp, before caravan or pod passengers spawn.
        // The trial already owns one condition per machine on the original home map.
        internal void PrepareSuppressionSite(WarCamp camp)
        {
            var s=Running("rpSuppress");
            if(s==null || !camp.HasMap || s.rescued.Contains(camp.ID))return;
            int index=s.warSites.IndexOf(camp.ID);
            if(index>=0 && index<machines.Length)EnsureMachine(s,camp,index);
        }

        private void RestoreSuppressionSites()
        {
            var s=Running("rpSuppress");
            if(s==null)return;
            foreach(int id in s.warSites)
                if(WarSite(id) is WarCamp camp)PrepareSuppressionSite(camp);
        }

        private static IntVec3 MachinePosition(Map map,ThingDef def)
        {
            bool compact=def.size.x==1;
            var bounds=new CellRect(2,2,map.Size.x-4,map.Size.z-4);
            bool Clear(IntVec3 cell)=>NodeCell(cell,map) && !cell.GetTerrain(map).IsSubstructure &&
                map.terrainGrid.FoundationAt(cell)?.IsSubstructure!=true && !cell.Fogged(map) &&
                (compact || !cell.Roofed(map));
            var candidates=GenRadial.RadialCellsAround(map.Center,60f,true);
            if(compact)candidates=candidates.Concat(map.AllCells);
            foreach(var cell in candidates)
            {
                if(!Clear(cell))continue;
                var rect=GenAdj.OccupiedRect(cell,Rot4.North,def.size);
                if(!rect.FullyContainedWithin(bounds) || !rect.All(Clear))continue;
                // Leave an approach outside the footprint, even for an enclosed camp.
                if(rect.AdjacentCellsCardinal.Any(c=>c.Standable(map) && !c.Fogged(map) &&
                    map.reachability.CanReachMapEdge(c,TraverseParms.For(TraverseMode.PassDoors))))return cell;
            }
            return IntVec3.Invalid;
        }

        private static void EnsureMachine(TrialState s,WarCamp camp,int index)
        {
            var map=camp.Map;
            var compact=FleetDef(machines[index]);
            var full=FleetDef(machines[index]+"Site");
            if(compact==null || full==null)return;
            // Reconnect existing targets even if the save is missing its node ID.
            var node=map.listerThings.ThingsOfDef(full).FirstOrDefault() ?? map.listerThings.ThingsOfDef(compact).FirstOrDefault();
            if(node!=null)
            {
                s.nodes[camp.ID]=node.thingIDNumber;
                return;
            }
            // Preserve existing buildings and cargo on crowded or modded maps.
            var def=full;
            var cell=MachinePosition(map,def);
            if(!cell.IsValid)
            {
                def=compact;
                cell=MachinePosition(map,def);
            }
            if(!cell.IsValid)return;
            node=GenSpawn.Spawn(def,cell,map);
            s.nodes[camp.ID]=node.thingIDNumber;
            LongEventHandler.ExecuteWhenFinished(()=>{
                if(node.Spawned)Find.LetterStack.ReceiveLetter("The Great Suppression · "+node.LabelCap,
                    "Destroy or deconstruct the marked "+node.Label+" while your expedition is here to end its effect at home.",
                    LetterDefOf.NeutralEvent,node);
            });
        }

        internal bool ClaimPsychicNode(WarCamp camp,int thing)
        {
            var s=board.active.FirstOrDefault(x=>x.id.StartsWith("rp",StringComparison.Ordinal) && x.warSites.Contains(camp.ID));
            if(s==null || !s.nodes.TryGetValue(camp.ID,out int node) || node!=thing)return false;
            if(s.id!="rpCrown" && TrialTime(s)>0 && camp.Map.mapPawns.FreeColonistsSpawned.Any(p=>!p.IsQuestLodger()))
                CompleteSite(s,camp);
            return true;
        }

        private void CompleteSite(TrialState s,WarCamp camp)
        {
            if(s.rescued.Contains(camp.ID))return;
            s.rescued.Add(camp.ID);
            s.progress=s.rescued.Count;
            camp.forceRemoveWorldObjectWhenMapRemoved=true;
            if(s.id=="rpSuppress")FieldFor(s,s.warSites.IndexOf(camp.ID))?.End();
            if(s.id=="rpPlague" && s.progress==3)
                Find.LetterStack.ReceiveLetter("Psychic samples collected","Earn "+CureTarget(s)+" research points to administer the cure. Select a research bench to assign someone to research the samples directly.",LetterDefOf.NeutralEvent);
            Messages.Message(camp.LabelCap+" neutralized.",camp,MessageTypeDefOf.PositiveEvent,false);
        }
        private static GameCondition FieldFor(TrialState s,int i)=>TrialMap(s)?.gameConditionManager.ActiveConditions
            .FirstOrDefault(c=>!c.Expired && c.uniqueID==s.conditions[i]);

        private void TickPsychicSites(TrialState s,Map map)
        {
            for(int i=0;i<s.warSites.Count;i++)
            {
                int id=s.warSites[i];
                if(s.rescued.Contains(id))continue;
                if(s.id=="rpSuppress" && FieldFor(s,i)==null)
                {FinishTrial(s,false,"a required condition ended early");return;}
                var camp=WarSite(id);
                if(camp==null){FinishTrial(s,false,"a marked site was lost");return;}
                if(!camp.HasMap)continue;
                if(s.id=="rpSuppress"){EnsureMachine(s,camp,i);continue;}
                var visitor=camp.Map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.Downed && !p.IsQuestLodger());
                if(visitor==null)continue;
                if(s.id=="rpEmperor"){TickCommander(s,camp,i);continue;}
                var node=s.nodes.TryGetValue(id,out int target)?camp.Map.listerThings.AllThings.OfType<FleetObjective>()
                    .FirstOrDefault(n=>n.thingIDNumber==target):null;
                if(node==null)
                {
                    // A new arrival or cleared path can make placement possible on a later poll.
                    InstallNode(s,camp,visitor,PsychicNode(s.id,i));
                }
                else if(s.id=="rpCrown" && s.curse?.Wearer is Pawn bearer && bearer.MapHeld==camp.Map &&
                    bearer.IsFreeColonist && bearer.PositionHeld.InHorDistOf(node.Position,5f))CompleteSite(s,camp);
            }
            if(s.progress>=s.goal)return;
            if(s.id=="rpCrown" && (s.curse?.Wearer==null || !s.curse.Wearer.IsFreeColonist) && !PassCrown(s,map))
            {FinishTrial(s,false,"no crown bearer remains");return;}
            if(s.id=="rpSuppress")return;
            if(Now<s.holdSince)return;
            s.holdSince=Now+GenDate.TicksPerHour;
            switch(s.id)
            {
                case "rpPlague":TickPlague(s);break;
                case "rpEmperor":EmperorAssault(s,map);break;
                case "rpLinked":UpdateLink(s);break;
                default:PsychicPressure(s);break;
            }
        }
        private string PsychicSiteDetail(TrialState s)=>s.id switch {
            "rpCrown"=>"Bearer · "+(s.curse?.Wearer?.LabelShort ?? "Passing the curse")+" · Approach within five cells of the shrine",
            "rpPlague" when s.rescued.Count==3=>"Cure research · "+(int)s.curePoints+" / "+CureTarget(s),
            "rpPlague"=>s.afflicted.Count(p=>p!=null && !p.Dead)+" infected · "+s.rescued.Count+" / 3 samples",
            "rpEmperor"=>s.wave+" assaults · "+(3-s.warSites.Take(3).Count(s.rescued.Contains))+" lieutenants remain",
            "rpStorm"=>"Double neural heat · Next disturbance in "+TrialClock(s.nextWave-Now),
            "rpLinked"=>"Linked colonists share heat, pain and distress",
            _=>string.Join(" · ",s.warSites.Where(id=>!s.rescued.Contains(id)).Select(id=>WarSite(id)?.Label ?? "?"))
        };
        private void EndPsychicSites(TrialState s)
        {
            EndConditions(s);
            foreach(int id in s.warSites)
            {
                var camp=WarSite(id);
                if(camp?.HasMap==true && s.nodes.TryGetValue(id,out int target))
                    camp.Map.listerThings.AllThings.OfType<FleetObjective>().FirstOrDefault(n=>n.thingIDNumber==target)?.Destroy();
            }
            EndWar(s);
            if(s.id=="rpCrown")RemoveCrown(s);
            if(s.id=="rpLinked")EndGuests(s);
            ClearPsychicEffects(s);
        }
    }
}
