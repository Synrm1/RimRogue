using System;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static bool EncounterCombat(string id) => id is not ("hospital" or "eye" or "sun" or "exodus");

        internal static string EncounterNotice(string id) => (id switch {
            "exodus" => "Reach orbit before the seventh day ends. The surface grows colder, but you can return for supplies.",
            "eater" => "Destroy the three marked controllers. Infested regions attract escalating assaults.",
            "blackbox" => "Each fragment causes another malfunction aboard your ship. Board the final wreck in vacuum gear.",
            "leviathan" => "Each platform you destroy weakens the flagship. Hunter drones will pursue you until the reactor falls.",
            "sleeper" => "The protagonist falls unconscious immediately. Keep them fed at home. Return both artifacts with companions to trigger the final raid. Ending the trial wakes the protagonist.",
            "hospital" => "Five wounded patients arrive every seven days. Keep them here. Recovered patients leave automatically. Treat all six groups or hold the hospital until day 45.",
            "sanctuary" => "Refugees arrive every ten days and stay for nine. Keep them here and defend against pursuers on days 11, 31 and 51.",
            "exile" => "An assassination attempt and an imperial attack precede extraction. Keep all four visitors alive and take them to the marked rendezvous by caravan.",
            "usurper" => "A rival copies your protagonist and takes half your future RP recovery until the trial ends.",
            "totalwar" => "Prepare to defend your home while sending forces to the three marked bases.",
            "undying" => "Dead attackers reinforce later waves. Downing or capturing an enemy keeps them out of the next wave.",
            "eye" => "The marked area shrinks every five days. Move people to safety before each contraction.",
            "sun" => "Prepare food, heat and non-solar power. The Paradise miracle is unavailable here during the trial.",
            "silence" => "Vital implants retain basic function. Expect attacks on days 5, 15, 25 and 35. Enemy equipment remains functional.",
            "harbor" => "The fleet attacks after five days on a map and every two days thereafter. Clear the three marked camps by gravship, then board the orbital flagship. Bring fuel and vacuum protection.",
            _ => ""
        })+(id is "eye" or "sun" or "silence" ? "\nLeaving the settlement empty for 24 hours fails the trial." : "")+
            (id is "harbor" or "exodus" or "eater" or "leviathan" or "blackbox" ? "" : "\nProtect the original settlement. Losing it fails the trial.");

        // Developer mode only. Seed an offer, never bypass eligibility or grant a reward.
        internal void MythicalEncounterMenu()
        {
            if(!Prefs.DevMode || !Here)return;
            var choices=Trial.All.Where(t=>t.Encounter && (t.group!=TrialGroup.Odyssey || ModsConfig.OdysseyActive)
                && (!t.IdeologyOrder || ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode)
                && (t.group!=TrialGroup.Royalty || ModsConfig.RoyaltyActive)).Select((t,index)=>
            {
                string reason=board.offers.Contains(t.id) ? "Already offered" : TrialRequirement(t,hero.Map);
                return new FloatMenuOption("Unknown encounter "+(index+1)+(reason==null ? "" : "  ·  Unavailable"),reason!=null ? null : ()=>
                {
                    if(!Prefs.DevMode || !Here || board.offers.Contains(t.id) || TrialRequirement(t,hero.Map)!=null)return;
                    board.offers.Insert(0,t.id);
                    Messages.Message("A Mythical trial has been added to the board.",MessageTypeDefOf.NeutralEvent,false);
                });
            }).ToList();
            Find.WindowStack.Add(new FloatMenu(choices));
        }

        private string EncounterRequirement(Trial t,Map map)
        {
            if(board.active.Any(s=>Trial.Get(s.id)?.Encounter==true))return "Another Mythical encounter is active";
            if(t.id=="exile" && !ModsConfig.RoyaltyActive)return "Requires Royalty";
            if(t.id=="harbor" && !ModsConfig.OdysseyActive)return "Requires Odyssey";
            if(EncounterCombat(t.id) && !RaidsEnabled)return "Raids are disabled";
            if(t.Fleet)return FleetRequirement(t,map);
            if(t.id=="exodus")return ExodusRequirement(map);
            if(t.id is "eye" or "sun" or "silence" && HasCalamity)return "Another calamity is active";
            return t.id switch {
                "hospital" or "sanctuary" or "exile" => GuestRequirement(t,map),
                "usurper" or "totalwar" or "undying" => WarRequirement(t,map),
                "eye" or "sun" or "silence" => DisasterRequirement(t,map),
                _ => ExpeditionRequirement(t,map)
            };
        }

        private bool BeginEncounter(TrialState s,Map map)
        {
            try
            {
                bool ok=s.id switch {
                    "exodus" => StartExodus(s,map),
                    "leviathan" or "eater" or "blackbox" => StartFleet(s,map),
                    "hospital" or "sanctuary" or "exile" => StartGuests(s,map),
                    "usurper" or "totalwar" or "undying" => StartWar(s,map),
                    "eye" or "sun" or "silence" => StartDisaster(s,map),
                    _ => StartExpedition(s,map)
                };
                if(ok)return true;
            }
            catch(Exception e){Log.Error("[Rim Rogue] Cannot begin "+s.id+": "+e);}
            EndEncounter(s);
            Messages.Message("Could not start this Mythical trial. The offer remains available.",MessageTypeDefOf.RejectInput,false);
            return false;
        }

        private void CheckEncounter(Trial t,TrialState s,Map map)
        {
            if(s.id=="harbor" && GravshipInFlight)
            {
                if(TrialTime(s)==0)FinishTrial(s,false,"time expired in flight");
                return;
            }
            bool mobile=t.Fleet || s.id=="exodus";
            if(!mobile && (map==null || (s.id!="harbor" && !map.IsPlayerHome)))
            { FinishTrial(s,false,"settlement lost");return; }
            try
            {
                switch(s.id)
                {
                    case "exodus":TickExodus(s,hero.MapHeld??map);break;
                    case "leviathan":case "eater":case "blackbox":TickFleet(s);break;
                    case "hospital":case "sanctuary":case "exile":TickGuests(s,map);break;
                    case "usurper":case "totalwar":case "undying":TickWar(s,map);break;
                    case "eye":case "sun":case "silence":TickDisaster(s,map);break;
                    default:TickExpedition(s,map);break;
                }
                if(!board.active.Contains(s))return;
                // Five perfect cohorts should not skip the last five patients.
                if(s.id=="hospital" && TrialTime(s)>0 && s.guestSaved>=s.goal &&
                   (s.guestArrived<30 || s.Guests.Count>0))return;
                EvaluateTrial(t,s);
            }
            catch(Exception e)
            {
                Log.Error("[Rim Rogue] Encounter stopped for "+s.id+": "+e);
                FinishTrial(s,false,"encounter unavailable");
            }
        }

        private void EndEncounter(TrialState s)
        {
            try
            {
                switch(s.id)
                {
                    case "exodus":EndExodus(s);break;
                    case "leviathan":case "eater":case "blackbox":EndFleet(s);break;
                    case "hospital":case "sanctuary":case "exile":EndGuests(s);break;
                    case "usurper":case "totalwar":case "undying":EndWar(s);break;
                    case "eye":case "sun":case "silence":EndDisaster(s);break;
                    default:EndExpedition(s);break;
                }
            }
            catch(Exception e){Log.Error("[Rim Rogue] Cleaning up "+s.id+": "+e);}
        }

        private string EncounterDetail(TrialState s) => s.id switch {
            "exodus" => ExodusDetail(s),
            "leviathan" or "eater" or "blackbox" => FleetDetail(s),
            "hospital" or "sanctuary" or "exile" => GuestDetail(s),
            "usurper" or "totalwar" or "undying" => WarDetail(s),
            "eye" or "sun" or "silence" => DisasterDetail(s),
            _ => ExpeditionDetail(s)
        };
    }
}
