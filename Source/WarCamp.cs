using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace RimRogue
{
    // Only the trial's own sites carry these callbacks. Ordinary bandit camps
    // and settlements never advance a campaign or get swept up in its cleanup.
    public sealed class WarCamp : Site
    {
        internal WarEcho duplicate;
        internal Pawn rival;
        internal bool defended;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref duplicate,"usurperLoadout");
            Scribe_References.Look(ref rival,"usurper");
            Scribe_Values.Look(ref defended,"defended");
        }

        public override void PostMapGenerate()
        {
            base.PostMapGenerate();
            var map=Map;
            if(duplicate!=null)
            {
                try
                {
                    rival=duplicate.Create(map,Faction,true);
                    var guard=map.mapPawns.AllPawnsSpawned.FirstOrDefault(p=>p.Faction==Faction && !p.Downed);
                    var position=CellFinder.RandomClosewalkCellNear(guard?.Position ?? map.Center,map,6);
                    GenSpawn.Spawn(rival,position,map);
                    LordMaker.MakeNewLord(Faction,new LordJob_DefendBase(Faction,position,0),map,new[]{rival});
                    duplicate=null;
                }
                catch(System.Exception e)
                {
                    Log.Warning("[Rim Rogue] Unable to deploy the Usurper. "+e);
                }
            }
            defended=GenHostility.AnyHostileActiveThreatToPlayer(map,true,true);
            Current.Game?.GetComponent<RogueRun>()?.PrepareTrialSite(this);
        }

        public override void Notify_MyMapAboutToBeRemoved()
        {
            // The caravan can depart between two trial polls.
            RogueRun.Live?.CheckWarExit(this);
            RogueRun.Live?.BioSiteExit(this);
            RogueRun.Live?.CheckEmperorExit(this);
            RogueRun.Live?.CheckRebelExit(this);
            RogueRun.Live?.CheckCrusadeExit(this);
            base.Notify_MyMapAboutToBeRemoved();
        }
    }

    internal sealed partial class TrialState
    {
        internal List<int> warSites=new List<int>();
        internal List<Faction> warFactions=new List<Faction>();
        internal List<WarEcho> echoes=new List<WarEcho>();

        internal void ExposeWar()
        {
            Scribe_Collections.Look(ref warSites,"warSites",LookMode.Value);
            Scribe_Collections.Look(ref warFactions,"warFactions",LookMode.Reference);
            Scribe_Collections.Look(ref echoes,"warEchoes",LookMode.Deep);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                warSites??=new List<int>();
                warFactions??=new List<Faction>();
                echoes??=new List<WarEcho>();
            }
        }
    }
}
