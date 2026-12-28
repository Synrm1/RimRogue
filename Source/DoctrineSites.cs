using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        internal Ideo rivalDoctrine;
        internal Pawn zealot;
        internal int sermonTick, ceremonyTick=-1;

        internal void ExposeDoctrine()
        {
            if(id=="im67")return;
            Scribe_References.Look(ref belief,"originalFaith");
            Scribe_References.Look(ref rivalDoctrine,"rivalDoctrine");
            Scribe_References.Look(ref zealot,"centralFigure");
            Scribe_Values.Look(ref sermonTick,"sermonTick");
            Scribe_Values.Look(ref ceremonyTick,"ascensionTick",-1);
            if(id!="im74"){ExposeWar();ExposeFleet();}
            if(id!="im66")ExposeGuests();
        }
    }

    public sealed partial class RogueRun
    {
        private static IEnumerable<Pawn> Congregation()=>People.Where(p=>p.Ideo!=null && !p.IsQuestLodger() &&
            p.RaceProps.Humanlike && !p.DevelopmentalStage.Baby());

        private static IEnumerable<Ideo> RivalBeliefs(Ideo original)
        {
            var represented=Congregation().Select(p=>p.Ideo).ToHashSet();
            return Find.IdeoManager.IdeosListForReading.Where(i=>i!=original && !i.hidden && !represented.Contains(i));
        }

        private string DoctrineRequirement(Trial t,Map map)
        {
            if(t.id=="im67")return ScripturePlan(map).Count>=6 ? null : "Requires six compatible commandments";
            if(map.Tile.Layer!=Find.WorldGrid.Surface)return "Requires a surface settlement";
            if(!WarForces(map).Any(WarCampFaction))return "Requires a hostile human faction";
            if(t.id is "im71" or "im74")
            {
                if(MindVisitorsAvailable(map,1) is string why)return why;
                if(!CanRaid(map))return "No attackers can reach the colony";
                if(SpecialistKind("industrial")==null || Faction.OfAncientsHostile==null)return "No hostile fighters available";
            }
            if(t.id=="im74")return AscensionRequirement(map);
            if(!RivalBeliefs(hero.Ideo).Any())return "Requires a distinct rival ideology";
            if(!map.mapPawns.FreeColonistsSpawned.Any(p=>!p.IsQuestLodger() && !p.Downed && !p.WorkTagIsDisabled(WorkTags.Violent) &&
                p.health.capacities.CapableOf(PawnCapacityDefOf.Moving)))return "Needs an able expedition member";
            if(WarCampDef==null || SitePartDefOf.BanditCamp==null || FleetDef(DoctrineNode(t.id))==null)return "Missing site definition";
            return RecoveryTiles(map,3).Count==3 ? null : "Requires three reachable sites";
        }

        private static string DoctrineNode(string id)=>id=="im66" ? "ApostasyRelay" : "ProphetEvidence";

        private bool BeginDoctrine(TrialState s,Map map)
        {
            if(s.id=="im67")return BeginScripture(s,map);
            s.belief=hero.Ideo;
            if(s.id=="im74")return BeginAscension(s,map);
            var tiles=RecoveryTiles(map,3);
            if(tiles.Count<3 || !WarForces(map).Where(WarCampFaction).TryRandomElement(out var faction) ||
                !RivalBeliefs(s.belief).TryRandomElement(out s.rivalDoctrine))return false;
            var look=new List<WorldObject>();
            for(int i=0;i<3;i++)
            {
                float strength=Math.Max(300,s.raidPoints*(.6f+.15f*i));
                var camp=SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tiles[i],faction,true,strength,WarCampDef) as WarCamp;
                if(camp==null)return false;
                camp.customLabel=FleetDef(DoctrineNode(s.id)).LabelCap+" · "+(i+1);
                s.warSites.Add(camp.ID);
                Find.WorldObjects.Add(camp);
                look.Add(camp);
            }
            s.sermonTick=Now+Day/4;
            string notice;
            if(s.id=="im71")
            {
                if(!ReceiveMindGuests(s,map,1))return false;
                s.zealot=s.Guests.First();
                s.zealot.ideo.SetIdeo(s.rivalDoctrine);
                notice=s.zealot.LabelShortCap+" is spreading "+s.rivalDoctrine.name+" among your colonists. Keep the prophet alive. "+
                    "If a majority converts, you lose. Killing the prophet brings an armed uprising. Break open the three marked caches to expose the deception.";
            }
            else notice="A signal weakens the certainty of your colonists every six hours. Protect the last follower of "+s.belief.name+
                ". Destroy or deconstruct the three marked transmitters. Each one silenced reduces the signal by a third.";
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,notice,LetterDefOf.ThreatBig,new LookTargets(look));
            return true;
        }

        private bool ClaimDoctrineNode(WarCamp camp,int thing)
        {
            var s=Running("im66") ?? Running("im71");
            if(s==null || !s.nodes.TryGetValue(camp.ID,out int id) || thing!=id)return false;
            if(TrialTime(s)>0 && camp.Map.mapPawns.FreeColonistsSpawned.Any(p=>!p.IsQuestLodger()))
                CompleteSite(s,camp);
            return true;
        }

        private void TickDoctrine(TrialState s,Map map)
        {
            if(s.id=="im67"){TickScripture(s);return;}
            if(s.id=="im74"){TickAscension(s,map);return;}
            if(s.id=="im71" && (s.zealot==null || s.zealot.Dead || s.zealot.Destroyed || s.zealot.Faction!=Faction.OfPlayer))
            {
                if(s.zealot?.Dead==true && Now<s.nextWave)return;
                if(s.zealot?.Dead==true && !RoyalAttack(s,map,SpecialistKind("industrial"),s.raidPoints,"The prophet's followers rise up"))
                {
                    s.nextWave=Now+GenDate.TicksPerHour;
                    return;
                }
                FinishTrial(s,false,"the prophet was lost");return;
            }
            var faithful=Congregation().ToList();
            if(s.rivalDoctrine==null || s.belief==null){FinishTrial(s,false,"ideology unavailable");return;}
            if(Now>=s.sermonTick && s.progress<s.goal)
            {
                s.sermonTick=Now+Day/4;
                float pressure=s.id=="im66" ? (.028f+.009f*(float)s.scale)*(3-s.rescued.Count)/3f : .024f+.008f*(float)s.scale;
                foreach(var p in faithful)
                    if(p.Ideo!=s.rivalDoctrine)p.ideo.IdeoConversionAttempt(pressure,s.rivalDoctrine,false);
            }
            if(s.id=="im66" && !faithful.Any(p=>p.Ideo==s.belief))
            {FinishTrial(s,false,"the last believer converted");return;}
            if(s.id=="im71" && faithful.Count(p=>p.Ideo==s.rivalDoctrine)*2>faithful.Count)
            {FinishTrial(s,false,"the prophet won a majority");return;}
            foreach(int id in s.warSites)
            {
                if(s.rescued.Contains(id))continue;
                var camp=WarSite(id);
                if(camp==null){FinishTrial(s,false,"a marked site was lost");return;}
                if(!camp.HasMap)continue;
                var p=camp.Map.mapPawns.FreeColonistsSpawned.FirstOrDefault(x=>!x.Downed && !x.IsQuestLodger());
                if(p==null)continue;
                if(!s.nodes.TryGetValue(id,out int n) || !camp.Map.listerThings.AllThings.OfType<FleetObjective>().Any(o=>o.thingIDNumber==n))
                    InstallNode(s,camp,p,DoctrineNode(s.id));
            }
        }

        private string DoctrineDetail(TrialState s)
        {
            if(s.id=="im67")return ScriptureDetail(s);
            if(s.id=="im74")return AscensionDetail(s);
            string tiles=string.Join(", ",s.warSites.Where(id=>!s.rescued.Contains(id)).Select(id=>WarSite(id)?.Tile.tileId.ToString()??"?"));
            string risk=s.id=="im66" ? s.belief?.name+"  ·  "+Congregation().Count(p=>p.Ideo==s.belief)+" believers" :
                "Prophet "+s.zealot?.LabelShort+"  ·  "+Congregation().Count(p=>p.Ideo==s.rivalDoctrine)+" of "+Congregation().Count()+" converted";
            return risk+"  ·  Tiles "+tiles;
        }

        private void EndDoctrine(TrialState s)
        {
            if(s.id is "im66" or "im71")
            {
                foreach(int id in s.warSites)
                {
                    var camp=WarSite(id);
                    if(camp?.HasMap==true && s.nodes.TryGetValue(id,out int n))
                        camp.Map.listerThings.AllThings.OfType<FleetObjective>().FirstOrDefault(o=>o.thingIDNumber==n)?.Destroy();
                }
                EndWar(s);
            }
            if(s.guestQuest!=null)EndGuests(s);
        }
    }
}
