using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static string DarkWeather(int n)=>n switch {
            70=>"SolarFlare",75=>"BloodRain",76 or 83=>"DeathPall",77 or 80 or 115=>"UnnaturalDarkness",_=>null
        };
        private static GameConditionDef NightDef(int n)=>DarkWeather(n) is string id ? DefDatabase<GameConditionDef>.GetNamedSilentFail(id) : null;
        private static bool DarkWeatherOn(Map map,int n)=>NightDef(n) is GameConditionDef def && map.gameConditionManager.ConditionIsActive(def);
        private static void Nightfall(TrialState s,Map map,int n)
        {
            if(NightDef(n) is GameConditionDef def && !DarkWeatherOn(map,n))
                BioCondition(s,map,def,Math.Max(500,s.start+s.duration*Day-Find.TickManager.TicksGame+500));
        }
        private bool StartNight(int n,TrialState s,Map map)
        {
            Nightfall(s,map,n);
            if(n==67)
            {
                if(map.listerThings.ThingsOfDef(DarkDef("PitGate")).Any())return false;
                if(!DarkIncident(map,"PitGate",s.raidPoints))return false;
                if(map.mapPawns.FreeColonistsSpawned.Count==1)DarkGuest(s,map,SkillDefOf.Shooting);
                return true;
            }
            if(n==61)
            {
                s.subjects.AddRange(map.mapPawns.SpawnedColonyAnimals.Where(p=>!p.Downed).Take(DarkCount(s.scale,2,5)));
                while(s.subjects.Count<DarkCount(s.scale,2,5))
                {
                    var p=PawnGenerator.GeneratePawn(DarkKind("Sheep"),Faction.OfPlayer);
                    TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(DarkCenter(map),map,6),map);
                    s.subjects.Add(p);s.bioGuests.Add(p);
                }
                Find.LetterStack.ReceiveLetter("Protect the herd","All marked animals must survive.",LetterDefOf.NeutralEvent,new LookTargets(s.subjects.Cast<Thing>()));
            }
            if(n==69 || n==76)
            {
                int total=n==76 ? s.goal : s.goal+2;
                for(int i=0;i<total;i++)
                {
                    var p=PawnGenerator.GeneratePawn(PawnKindDefOf.SpaceRefugee,Faction.OfAncients);
                    TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(DarkCenter(map),map,7),map);
                    p.Kill(null);
                    if(p.Corpse==null)return false;
                    s.recruits.Add(p.thingIDNumber);
                    s.evidence.Add(p.Corpse);
                }
                if(n==69)
                {
                    BioSupply(map,DarkDef("Apparel_DeadlifePack"),1);
                    s.bioNext=Now+Day;
                    DarkLetter(s,"A deadlife pack and bodies have arrived. The first marked attackers arrive tomorrow.");
                }
                return true;
            }
            if(n==80)
            {
                foreach(var node in map.listerThings.ThingsOfDef(DarkDef("Noctolith")).Where(x=>x.Spawned).Take(s.goal))s.evidence.Add(node);
                while(s.evidence.Count<s.goal)
                {
                    var node=DarkObject(map,"Noctolith");
                    if(node==null)return false;
                    s.evidence.Add(node);
                }
                Find.LetterStack.ReceiveLetter("Noctoliths","Destroy these marked structures.",LetterDefOf.ThreatBig,new LookTargets(s.evidence));
            }
            if(n is 75 or 77 or 78)return true;
            if(n==83)s.bioNext=Now+s.goal*Day/3;
            if(n==60)s.bioNext=Now+Day;
            if(n==59)
            {
                var device=BioBuildings(map).OfType<Building_ProximityDetector>().First();
                DarkWave(s,map,n,s.raidPoints,CellFinder.RandomSpawnCellForPawnNear(device.Position,map,14));
            }
            else DarkWave(s,map,n,s.raidPoints);
            if(n==65)
                foreach(var p in s.raiders)
                    if(p.TryGetComp<CompRevenant>() is CompRevenant marked)s.steps.Add("spine/"+marked.biosignature);
            return true;
        }
        private static bool DarkEnemies(TrialState s)=>s.raiders.Any(p=>DarkAlive(p) && p.Spawned && !p.Downed &&
            (p.HostileTo(Faction.OfPlayer) || p.InAggroMentalState));
        private void TickNight(int n,TrialState s,Map map)
        {
            int elapsed=Now-s.start;
            if(n is 70 or 75 or 76 or 77 or 83 && !DarkWeatherOn(map,n) && TrialTime(s)>0)Nightfall(s,map,n);
            bool hostile=DarkEnemies(s);
            switch(n)
            {
                case 57:
                    if(!hostile && s.hurt)s.progress=1;
                    break;
                case 59:
                    if(!hostile)
                    {
                        if(s.fought)s.progress=1;
                        else if(Now>=s.bioNext){DarkWave(s,map,n,s.raidPoints);s.bioNext=Now+Day;}
                    }
                    break;
                case 60:
                    if(!hostile)
                    {
                        s.progress=s.wave;
                        if(s.wave<s.goal && Now>=s.bioNext){DarkWave(s,map,n,s.raidPoints);s.bioNext=Now+Day;}
                    }
                    break;
                case 61:
                    if(s.hurt || s.subjects.Count<DarkCount(s.scale,2,5) || s.subjects.Any(p=>!DarkAlive(p) || p.MapHeld!=map))
                    {FinishTrial(s,false,"a protected animal was lost");return;}
                    if(!hostile)s.progress=1;
                    break;
                case 65:
                    BioHold(s,s.hurt && DarkPlatforms(map).Any(c=>c.HeldPawn is Pawn p && DarkAlive(p) &&
                        p.TryGetComp<CompRevenant>() is CompRevenant revenant &&
                        (s.steps.Contains("spine/"+revenant.biosignature) ||
                         // Already killed before this save started tracking signatures.
                         s.steps.Count==0 && !s.recruits.Contains(p.thingIDNumber))));
                    break;
                case 67:
                    var gate=map.listerThings.ThingsOfDef(DarkDef("PitGate")).OfType<PitGate>().FirstOrDefault();
                    if(gate!=null && s.evidence.Count==0)s.evidence.Add(gate);
                    if(gate?.PocketMap is Map deep)
                    {
                        foreach(var p in deep.mapPawns.FreeColonistsSpawned)if(!s.subjects.Contains(p))s.subjects.Add(p);
                        foreach(var p in deep.mapPawns.AllPawnsSpawned.Where(p=>DarkNamed(p.kindDef,"Dreadmeld")))
                            if(!s.raiders.Contains(p))s.raiders.Add(p);
                    }
                    if(s.hurt || s.subjects.Any(p=>!DarkAlive(p))){FinishTrial(s,false,"the expedition suffered a loss");return;}
                    if(s.fought && s.subjects.Count>0 && s.subjects.All(p=>p.MapHeld==map))s.progress=1;
                    break;
                case 69:
                    if(Now>=s.bioNext && !hostile && s.progress<s.goal)
                    {DarkWave(s,map,n,s.raidPoints);s.bioNext=Now+2*Day;}
                    break;
                case 70:if(s.hurt && !hostile)s.progress=1;break;
                case 73:
                    if(elapsed>=GenDate.TicksPerHour && !s.raiders.Any(p=>!s.subjects.Contains(p) && p?.Spawned==true && !p.DeadOrDowned && p.HostileTo(Faction.OfPlayer)) &&
                        s.subjects.All(p=>!DarkAlive(p) || !p.Spawned || p.TryGetComp<CompActivity>()?.IsActive!=true))s.progress=1;
                    break;
                case 75:
                    if(s.hurt || map.mapPawns.FreeColonistsSpawned.Any(p=>p.MentalStateDef?.defName=="MurderousRage"))
                    {FinishTrial(s,false,"a colonist entered a murderous rage");return;}
                    s.progress=elapsed/(float)Day;
                    break;
                case 76:
                    int outstanding=Find.Maps.Sum(m=>m.mapPawns.AllPawns.Count(p=>s.recruits.Contains(p.thingIDNumber))+
                        m.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>().Count(c=>s.recruits.Contains(c.InnerPawn.thingIDNumber)));
                    s.progress=s.goal-Math.Max(outstanding,s.evidence.Count(x=>x!=null && !x.Destroyed));
                    break;
                case 77:
                    var occupants=map.mapPawns.AllPawnsSpawned.Where(p=>p.RaceProps.Humanlike && !p.Dead &&
                        (p.Faction==Faction.OfPlayer || p.guest?.HostFaction==Faction.OfPlayer) &&
                        p.GetRoom()?.PsychologicallyOutdoors==false).ToList();
                    BioHold(s,occupants.Count>0 && occupants.All(p=>map.glowGrid.PsychGlowAt(p.Position)!=PsychGlow.Dark));
                    break;
                case 78:break;
                case 80:
                    s.progress=Math.Min(s.goal-(hostile?1:0),s.goal-s.evidence.Count(x=>x!=null && !x.Destroyed));
                    break;
                case 83:
                    if(s.hurt || map.mapPawns.AllPawns.Any(p=>p.IsShambler && s.recruits.Contains(p.thingIDNumber)))
                    {FinishTrial(s,false,"a fallen ally rose again");return;}
                    if(s.wave<3 && Now>=s.bioNext && !hostile)
                    {DarkWave(s,map,n,s.raidPoints);s.bioNext=Now+s.goal*Day/3;}
                    s.progress=Math.Min(elapsed/(float)Day,s.wave==3 && !DarkEnemies(s)?s.goal:s.goal-.01f);
                    break;
                default:if(!hostile)s.progress=1;break;
            }
        }

        internal void DarkKill(Pawn p,DamageInfo? damage)
        {
            foreach(var s in board.active)
            {
                if(Trial.Get(s.id)?.Dark!=true)continue;
                if(s.id is "an005" or "an008" or "an009" or "an012" or "an045" or "an056" or "an057" or "an061" or "an067" or "an090" or "an092" or "an096" or "an105" or "an110" or "an112" && s.subjects.Contains(p))s.hurt=true;
                if(s.id=="an053" && (p.Faction==Faction.OfPlayer || s.subjects.Contains(p)))s.hurt=true;
                if(s.id=="an083" && (p.Faction==Faction.OfPlayer || p.guest?.HostFaction==Faction.OfPlayer))s.recruits.Add(p.thingIDNumber);
                if(!s.raiders.Contains(p))continue;
                // The original revenant, its spine and the reformed captive share this signature.
                if(s.id=="an065" && p.TryGetComp<CompRevenant>() is CompRevenant revenant)
                    s.steps=new List<string>{"spine/"+revenant.biosignature};
                if(s.id=="an069" && damage?.Instigator is Pawn killer && killer.IsShambler &&
                    (killer.Faction==Faction.OfPlayer || killer.DeadlifeDustFaction==Faction.OfPlayer))s.progress++;
                if(s.id is "an065" or "an070" && DarkNamed(p.kindDef,"Revenant") || s.id=="an037")s.hurt=true;
                if(s.id=="an067" && DarkNamed(p.kindDef,"Dreadmeld"))s.fought=true;
            }
        }
    }
}
