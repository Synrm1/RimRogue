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
        private static bool RitualGarb(ThingDef d)=>DarkNamed(d,"CultistMask") || d.equippedStatOffsets?.Any(v=>
            v.value>0 && DarkNamed(v.stat,"PsychicRitualQuality"))==true;
        private static IEnumerable<PsychicRitualDef> DarkCircles(Map map)=>DefDatabase<PsychicRitualDef>.AllDefs.Where(d=>
            d.playerCastable && (d.researchPrerequisite==null || d.researchPrerequisite.IsFinished) &&
            (d.layerWhitelist.NullOrEmpty() || d.layerWhitelist.Contains(map.Tile.LayerDef)) &&
            (!DarkNamed(d,"monolith") || Find.Anomaly.MonolithSpawned) &&
            d.minThreatPoints<=TrialThreatAt(map));
        private static bool SequenceRitual(PsychicRitualDef def,Map map)
        {
            if(def is not PsychicRitualDef_InvocationCircle inv || inv.TargetRole!=null ||
                def.defName=="SummonPitGate" || !def.Visible)return false;
            if(def.defName=="SkipAbductionPlayer" && !Find.FactionManager.AllFactionsVisible.Any(f=>
                f.def.humanlikeFaction && !f.defeated && f.HostileTo(Faction.OfPlayer)))return false;
            var crew=map.mapPawns.FreeColonistsSpawned.Where(p=>!p.Downed && !p.IsGhoul && p.ageTracker.Adult).ToList();
            if(def.Roles.Sum(r=>r.MinCount)>crew.Count)return false;
            foreach(var spot in BioBuildings(map).Where(b=>DarkNamed(b.def,"PsychicRitualSpot")))
            {
                var roles=def.BuildRoleAssignments(spot);
                roles.TryAssignAnyUnassigned(crew.ToList());
                if(!def.BlockingIssues(roles,map).Any())return true;
            }
            return false;
        }
        private static string CircleName(int n)=>n switch {
            33=>"Philophagy",34=>"Chronophagy",35=>"SkipAbductionPlayer",36=>"ImbueDeathRefusal",37=>"VoidProvocation",_=>null
        };
        private static bool PrisonerBed(Map map)=>BioBuildings(map).OfType<Building_Bed>().Any(b=>b.ForPrisoners && b.SleepingSlotsCount>b.CurOccupants.Count());
        private string CircleCheck(int n,Map map,int goal)
        {
            if(!BioBuildings(map).Any(b=>DarkNamed(b.def,"PsychicRitualSpot")))return "Requires a psychic ritual spot";
            if(!map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed && p.ageTracker.Adult && !p.IsGhoul && p.GetStatValue(StatDefOf.PsychicSensitivity)>0))
                return "Requires a psychically sensitive adult invoker";
            var choices=DarkCircles(map).ToList();
            if(choices.Count==0 || CircleName(n) is string required && !choices.Any(d=>d.defName==required))return "Requires an available, researched psychic ritual";
            if(n==44 && choices.Where(d=>SequenceRitual(d,map)).Take(5).Count()<5)return "Requires five available rituals with valid participants and offerings";
            if(n==32 && (!Tech("VoidSculptures") || DarkDef("ShardBeacon").researchPrerequisites?.Any(r=>!r.IsFinished)==true))return "Requires shard beacons and void sculptures";
            if(n==29 && !map.listerThings.AllThings.Any(x=>x.def.IsApparel && RitualGarb(x.def)) &&
                !map.mapPawns.FreeColonistsSpawned.Any(WearsGarb) && !CraftableProducts(map,RitualGarb,SkillDefOf.Crafting).Any())return "Requires ritual apparel";
            if(n==41 && !Tech("VoidSculptures") && !BioBuildings(map).Any(b=>DarkNamed(b.def,"ShardBeacon")))return "Requires quality-enhancing facilities";
            if(n is 33 or 34 or 35 && !PrisonerBed(map))return "Requires an empty prisoner bed";
            if(n==35 && !Find.FactionManager.AllFactionsVisible.Any(f=>f.def.humanlikeFaction && f.HostileTo(Faction.OfPlayer) && !f.defeated))return "Requires an eligible hostile faction";
            if(n==43 && !DarkIncidentReady(map,"PsychicRitualSiege",DarkBudget(map,TrialScale)))return "A Horaxian siege cannot occur here";
            if(n==37 && !Find.Anomaly.AmbientHorrorMode && !Find.Anomaly.MonolithSpawned)return "Requires an available monolith";
            return null;
        }
        private static bool WearsGarb(Pawn p)=>p.apparel?.WornApparel.Any(a=>RitualGarb(a.def))==true;
        private bool StartCircle(int n,TrialState s,Map map)
        {
            if(n is 33 or 34)
            {
                var prisoner=DarkGuest(s,map);
                Train(prisoner,SkillDefOf.Artistic,19);
                prisoner.SetFaction(Faction.OfAncients);
                prisoner.guest.SetGuestStatus(Faction.OfPlayer,GuestStatus.Prisoner);
                BioSupply(map,DarkDef("Shard"),1);
                DarkLetter(s,"A prisoner and a physical shard have arrived for the ritual.",prisoner);
            }
            if(n==36)
            {
                if(map.mapPawns.FreeColonistsSpawned.Count<2)DarkGuest(s,map);
                BioSupply(map,DarkDef("Shard"),1);
            }
            if(n is 43 or 44)
            {
                DarkGuest(s,map,SkillDefOf.Intellectual);
                if(n==44)
                {
                    s.steps=DarkCircles(map).Where(d=>SequenceRitual(d,map)).InRandomOrder().Take(5).Select(d=>d.defName).ToList();
                    if(s.steps.Count<5)return false;
                    DarkLetter(s,"Complete these rituals in order. Each opening of the circle draws attackers.\n\n"+
                        string.Join(" → ",s.steps.Select(x=>DefDatabase<PsychicRitualDef>.GetNamed(x).LabelCap.ToString())));
                }
                else if(!BeginSiege(s,map))return false;
            }
            return true;
        }

        private bool BeginSiege(TrialState s,Map map)
        {
            var old=map.mapPawns.AllPawnsSpawned.ToList();
            if(!DarkIncident(map,"PsychicRitualSiege",s.raidPoints))return false;
            var added=map.mapPawns.AllPawnsSpawned.Where(p=>!old.Contains(p) && p.HostileTo(Faction.OfPlayer)).ToList();
            if(added.Count==0)return false;
            s.raiders.AddRange(added);
            s.wave++;
            s.fought=false;
            DarkLetter(s,"Perform a psychic ritual before defeating the cultists. If you miss the window, another siege will follow.",added[0]);
            return true;
        }
        private static Pawn CircleInvoker(PsychicRitual ritual)=>ritual.def is PsychicRitualDef_InvocationCircle circle &&
            circle.InvokerRole!=null ? ritual.assignments.FirstAssignedPawn(circle.InvokerRole):null;
        private static float CircleMeasure(Pawn p,TrialState s)=>s.id=="an034" ? p.ageTracker.AgeBiologicalYearsFloat :
            p.skills?.skills.FirstOrDefault(k=>k.def.defName==s.steps.FirstOrDefault())?.XpTotalEarned??0;

        internal void OpenCircle(PsychicRitual ritual)
        {
            if(ritual?.assignments==null || ritual.lord?.faction!=Faction.OfPlayer)return;
            var invoker=CircleInvoker(ritual);
            foreach(var s in board.active.Where(a=>a.id is "an033" or "an034" or "an035" or "an037" or "an044"))
            {
                var map=TrialMap(s);
                if(map==null || ritual.Map!=map)continue;
                if(s.id=="an044")
                {
                    if(s.bioStage<s.steps.Count && s.steps[s.bioStage]==ritual.def.defName && s.wave<=s.bioStage)
                        DarkWave(s,map,44,s.raidPoints*(.6f+.1f*s.bioStage));
                    continue;
                }
                if(CircleName(Trial.Get(s.id).DarkNo)!=ritual.def.defName)continue;
                if(s.id is "an035" or "an037")
                {
                    s.recruits=map.mapPawns.AllPawns.Select(p=>p.thingIDNumber).ToList();
                    continue;
                }
                if(invoker==null)continue;
                if(s.id=="an033" && ritual.def is PsychicRitualDef_InvocationCircle circle && circle.TargetRole!=null)
                {
                    var target=ritual.assignments.FirstAssignedPawn(circle.TargetRole);
                    if(target?.skills==null)continue;
                    var skill=PsychicRitualUtility.GetPhilophagySkillAndXpTransfer(invoker,target,1f,out _);
                    if(skill==null)continue;
                    s.steps=new List<string>{skill.defName};
                }
                s.darkAmount=CircleMeasure(invoker,s);
                s.bioStage=invoker.thingIDNumber;
            }
        }

        internal void DarkRitual(PsychicRitual ritual)
        {
            if(ritual.canceled || !ritual.succeeded)return;
            string id=ritual.def.defName;
            var invoker=CircleInvoker(ritual);
            foreach(var s in board.active.Where(a=>Trial.Get(a.id)?.Dark==true).ToList())
            {
                int n=Trial.Get(s.id).DarkNo;
                if((n<28 || n>44) && n!=105 || ritual.Map!=TrialMap(s))continue;
                if(CircleName(n) is string name && name!=id)continue;
                switch(n)
                {
                    case 28:s.progress=1;break;
                    case 29:
                        var crew=ritual.assignments.AllAssignedPawns.Where(p=>p==invoker || ritual.assignments.IsChanter(p)).ToList();
                        if(crew.Count>0 && crew.All(WearsGarb))s.progress=1;
                        break;
                    case 31:case 41:s.progress=Math.Max(s.progress,Mathf.FloorToInt(ritual.PowerPercent*100+.001f));break;
                    case 33:case 34:
                        if(invoker!=null && s.bioStage==invoker.thingIDNumber)
                            s.progress+=Math.Max(0,(n==33?1:-1)*(CircleMeasure(invoker,s)-s.darkAmount));
                        break;
                    case 35:
                        s.subjects=ritual.Map.mapPawns.AllPawnsSpawned.Where(p=>p.RaceProps.Humanlike && p.Faction!=Faction.OfPlayer &&
                            !s.recruits.Contains(p.thingIDNumber)).OrderBy(p=>p.Position.DistanceToSquared(invoker?.Position??ritual.Map.Center)).Take(1).ToList();
                        break;
                    case 36:
                        if(ritual.assignments.AllAssignedPawns.Any(p=>p.Faction==Faction.OfPlayer && p.health.hediffSet.hediffs.Any(h=>DarkNamed(h.def,"DeathRefusal") && !DarkNamed(h.def,"Sickness"))))s.progress=1;
                        break;
                    case 37:
                        s.fought=true;
                        float delay=ritual.def is PsychicRitualDef_VoidProvocation provocation ?
                            provocation.incidentDelayHoursRange.max : 0f;
                        s.stageDue=Now+Mathf.CeilToInt(Math.Max(6f,delay+1f)*GenDate.TicksPerHour);
                        break;
                    case 43:if(s.wave>0 && AttackersRemain(ritual.Map,s))s.fought=true;break;
                    case 44:
                        if(s.bioStage<s.steps.Count && s.steps[s.bioStage]==id)
                        {
                            if(s.wave<=s.bioStage)DarkWave(s,ritual.Map,44,s.raidPoints*(.6f+.1f*s.bioStage));
                            s.bioStage++;
                        }
                        break;
                    case 105:
                        if(s.subjects.All(p=>StudiedCorpse(s,p)))s.fought=true;
                        break;
                }
            }
        }
        private void TickCircle(int n,TrialState s,Map map)
        {
            if(n==32)s.progress=BioBuildings(map).Where(b=>DarkNamed(b.def,"PsychicRitualSpot") && b.GetRoom()?.PsychologicallyOutdoors==false)
                .Select(b=>DarkLinks(b).Where(x=>DarkNamed(x.def,"VoidSculpture") || DarkNamed(x.def,"ShardBeacon")).ToList())
                .Where(l=>l.Any(x=>DarkNamed(x.def,"ShardBeacon")) && l.Any(x=>DarkNamed(x.def,"VoidSculpture"))).Select(l=>l.Count).DefaultIfEmpty().Max();
            if(n==35 && s.subjects.Any(p=>DarkAlive(p) && p.IsPrisonerOfColony))s.progress=1;
            if(n==37 && s.fought)
            {
                foreach(var p in map.mapPawns.AllPawnsSpawned.Where(p=>p.HostileTo(Faction.OfPlayer) && p.RaceProps.IsAnomalyEntity &&
                    !s.recruits.Contains(p.thingIDNumber) && !s.raiders.Contains(p)))s.raiders.Add(p);
                if(Now<s.stageDue)return;
                if(s.raiders.Count==0 && !s.hurt && s.wave==0)DarkWave(s,map,37,s.raidPoints);
                if(!AttackersRemain(map,s) && (s.hurt || s.raiders.Count>0 || s.wave>0))s.progress=1;
            }
            if(n==43 && !AttackersRemain(map,s))
            {
                if(s.wave!=0)
                {
                    if(s.fought)s.progress++;
                    s.fought=false;s.wave=0;s.bioNext=Now+2*Day;
                }
                if(s.progress<s.goal && Now>=s.bioNext && !BeginSiege(s,map))s.bioNext=Now+GenDate.TicksPerHour;
            }
            if(n==44)s.progress=AttackersRemain(map,s)?Math.Min(s.bioStage,4):s.bioStage;
        }
    }
}
