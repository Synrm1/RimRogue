using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Glyph = RimRogue.RogueUI.Glyph;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private sealed partial class BoundaryWindow
        {
            private void ReviewNextLife()
            {
                if(run.Between && !Find.WindowStack.IsOpen<NextLifeReview>())
                    Find.WindowStack.Add(new NextLifeReview(this));
            }

            // The modal leaves setup intact. Read the pending choices once, without
            // generating a pawn, loading ideology files or changing the wallet.
            private sealed class NextLifeReview : Window
            {
                private readonly BoundaryWindow source;
                private readonly RogueRun run;
                private readonly List<(Glyph icon,string title,string text,Color ink)> rows=new();
                private Vector2 scroll;
                private float measuredWidth;
                private float[] heights;
                public override Vector2 InitialSize => new Vector2(Math.Min(760,UI.screenWidth-32),
                    Math.Min(Math.Min(620,232+52*rows.Count),UI.screenHeight-38));

                internal NextLifeReview(BoundaryWindow source)
                {
                    this.source=source;
                    run=source.run;
                    layer=WindowLayer.Dialog;
                    forcePause=absorbInputAroundWindow=true;
                    closeOnAccept=false;
                    Build();
                }

                private void Add(Glyph icon,string title,string text,Color? ink=null) =>
                    rows.Add((icon,title,text.NullOrEmpty() ? "None" : text,ink??RogueUI.Cyan));

                private static string Names(IEnumerable<string> names) =>
                    string.Join("  ·  ",names.Where(n=>!n.NullOrEmpty()));

                private IEnumerable<string> TraitNames(bool noAnomalyTraits,bool noPaidTraits)
                {
                    var w=run.wallet;
                    foreach(var t in w.innateTraits)
                        if(t?.Def!=null && (!noAnomalyTraits || !t.AnomalyBenefit)) yield return t.ReviewLabel;
                    foreach(var key in w.UpgradeKeys)
                    {
                        if(!key.StartsWith("t/") || (noAnomalyTraits && w.shardUpgrades.ContainsKey(key)) ||
                            (noPaidTraits && w.upgrades.TryGetValue(key,out int price) && price>0)) continue;
                        var parts=key.Split('/');
                        if(parts.Length!=3 || !int.TryParse(parts[2],out int degree)) continue;
                        var def=DefDatabase<TraitDef>.GetNamedSilentFail(parts[1]);
                        yield return def?.degreeDatas?.FirstOrDefault(d=>d.degree==degree)?.LabelCap.ToString()
                            ?? def?.label ?? parts[1]+" (unavailable)";
                    }
                }

                private void Build()
                {
                    var w=run.wallet;
                    if(run.MP==0)
                        Add(Glyph.Rogue,"Zero RP","Daily recovery starts once you have available MP. You can still earn permanent MP from trials.",RogueUI.Amber);
                    var scenario=DefDatabase<ScenarioDef>.GetNamedSilentFail(w.scenario??"RimRogue");
                    string start=w.scenario==null ? "Solo start" : scenario?.LabelCap.ToString()??"Unavailable. Using solo start.";
                    if(w.deposit>0 && scenario!=null) start+="  ·  "+w.deposit.ToString("N0")+" MP reserved for this life";
                    Add(Glyph.Scenario,"Scenario",start,scenario==null ? RogueUI.Amber : RogueUI.Cyan);
                    if(run.BiomesUnlocked)
                    {
                        bool forced=scenario?.scenario?.AllParts.Any(p=>p is ScenPart_ForcedMap)==true;
                        bool missing=w.biome!=null && !SettlementBiome(DefDatabase<BiomeDef>.GetNamedSilentFail(w.biome));
                        string site=run.LandingSummary+(w.preferCaves ? " preferred" : "  ·  Caves off");
                        if(forced) site="The scenario chooses your landing site.";
                        else if(missing) site+="  ·  Selected biome unavailable";
                        Add(Glyph.Biome,"Landing",site,forced || missing ? RogueUI.Amber : RogueUI.Cyan);
                    }
                    if(ModsConfig.IdeologyActive)
                        Add(Glyph.Legacy,"Ideology",!run.nextIdeoFile.NullOrEmpty() ? "Load "+(run.nextIdeoName??run.nextIdeoFile) :
                            run.CurrentIdeology!=null ? "Keep "+run.CurrentIdeology.name : "Scenario default");

                    var selected=run.SelectedChallenges(run.memory).ToList();
                    bool Paused(string id) => selected.Any(c=>c.id==id);
                    if(run.PrestigeFeaturesUnlocked)
                    {
                        string challenge=selected.Count==0 ? "None" :
                            "+"+Math.Min(run.SelectedRate,ChallengeCap)+"% permanent MP after 30 days\n"+
                            string.Join("\n",selected.Select(c=>c.name+"  ·  "+c.description));
                        if(w.nextChallenges.Count>selected.Count)
                            challenge+="\nSome choices no longer apply and will be skipped.";
                        Add(Glyph.Challenges,"Challenges",challenge,RogueUI.Amber);
                    }
                    if(ModsConfig.AnomalyActive && run.VoidShop)
                    {
                        var contracts=Contract.All.Where(run.Signed).ToList();
                        Add(Glyph.Contracts,"Contracts",contracts.Count==0 ? "None" :
                            "Colony-wide for "+Contract.Days+" days\n"+string.Join("\n",contracts.Select(c=>
                                c.name+"  ·  +"+run.NextContractReward(c.reward)+" permanent MP  ·  "+c.effect)),RogueUI.Crimson);
                    }

                    Add(Glyph.Traits,"Traits",Names(TraitNames(Paused("anomalyTraits"),Paused("traits"))));
                    var skills=RogueUI.OrderedSkills(run.memory.Skills,s=>s);
                    Add(Glyph.Passions,"Passions",Names(skills.Select(s=>(skill:s,tier:Paused("passions") ? run.Natural(s) : run.AppliedPassion(s,run.Natural(s))))
                        .Where(p=>p.tier!=Passion.None).Select(p=>p.skill.LabelCap+" ("+p.tier+")")));
                    if(ModsConfig.BiotechActive)
                    {
                        var genes=Paused("endo") ? run.memory.Genes : run.PermanentGenes();
                        Add(Glyph.Endogenes,"Endogenes",Names(genes.Where(g=>g!=null && !Filters.Astrogene(g)).Select(ShopFilters.GeneName)));
                    }
                    if(!Paused("psychic") && ModsConfig.RoyaltyActive && run.RoyalShop)
                    {
                        string psychic="Psylink level "+run.LinkLevel;
                        if(!Expanded && !Paused("casts")) psychic=Names(w.permanentCasts.Where(a=>a!=null && a.IsPsycast && a.level<=run.LinkLevel)
                            .Select(a=>a.LabelCap.ToString()).Prepend(psychic));
                        Add(Glyph.Imperial,"Imperial legacy",psychic,RogueUI.Gold);
                    }
                    if(ModsConfig.AnomalyActive)
                    {
                        var powers=Paused("abilities") ? new List<string>() : DefDatabase<AbilityDef>.AllDefs.Where(a=>run.memory.HasPower(a) ||
                            w.shardUpgrades.ContainsKey("a/"+a.defName) || w.upgrades.ContainsKey("a/"+a.defName))
                            .Select(a=>a.LabelCap.ToString()).ToList();
                        if(!Paused("void") && (run.memory.touched || w.UpgradeKeys.Contains("v/VoidTouched"))) powers.Insert(0,"Void touched");
                        if(powers.Count>0) Add(Glyph.Anomaly,"Anomaly powers",Names(powers),RogueUI.Shard);
                    }
                    if(run.MaximumMiraclePoints>0) Add(Glyph.Miracle,"Miracles",MiracleReward(run.MaximumMiraclePoints),RogueUI.Grace);
                    if(run.MechanitorUnlocked) Mechs(Paused("mechs"));
                    if(run.VaultOpen)
                    {
                        string storage=run.Stored.Count+" / "+run.VaultSlots+" slots";
                        if(run.Stored.Count>0) storage+="\n"+Names(run.Stored.Select(t=>t.LabelCap.ToString()));
                        Add(Glyph.Vault,"Sub Space Vault",storage,RogueUI.Shard);
                    }
                }

                private void Mechs(bool paused)
                {
                    var w=run.wallet;
                    string info=w.startWithMechlink ? "Starting mechlink" : "Starting mechlink off";
                    info+="  ·  +"+run.BandwidthBonus+" permanent bandwidth";
                    if(w.startingMechs.Count>0)
                    {
                        var catalog=StarterMech.Catalog().ToDictionary(m=>m.Id);
                        if(paused || !w.startWithMechlink) info+="  ·  Deployment paused";
                        info+="\n"+Names(w.startingMechs.GroupBy(o=>o.model).Select(g=>g.Count()+" × "+
                            (catalog.TryGetValue(g.Key,out var mech) ? mech.Name : g.Key+" (unavailable)")));
                    }
                    Add(Glyph.Mechanitor,"Mechanitor",info,RogueUI.Nano);
                }

                public override void DoWindowContents(Rect r)
                {
                    RogueUI.Backdrop(r,RogueUI.Sky.Between);
                    RogueUI.Banner(new Rect(0,0,r.width,70),RogueUI.Sky.Between);
                    RogueUI.Label(new Rect(14,7,r.width-28,20),"RIM ROGUE  /  NEXT LIFE",RogueUI.Shard,GameFont.Tiny);
                    RogueUI.Label(new Rect(14,27,r.width-28,33),"Life "+(run.Life+1)+"  ·  "+run.ProtagonistName,Color.white,GameFont.Medium);
                    var balance=new Rect(0,76,r.width,39);
                    Widgets.DrawBoxSolid(balance,RogueUI.Panel);
                    float col=r.width/3;
                    void Amount(int index,Glyph icon,string value,Color ink)
                    {
                        float x=index*col+10;
                        RogueUI.Icon(new Rect(x,balance.y+9,21,21),icon,ink);
                        RogueUI.Label(new Rect(x+27,balance.y,col-40,balance.height),value,ink);
                    }
                    Amount(0,Glyph.Rogue,run.RP.ToString("N0")+" starting RP",RogueUI.Cyan);
                    Amount(1,Glyph.Max,run.MP.ToString("N0")+" available MP",RogueUI.Gold);
                    Amount(2,Glyph.Rogue,run.DailyRP(run.MP).ToString("0.#####")+" RP per day",RogueUI.Muted);
                    if(Mouse.IsOver(balance)) TooltipHandler.TipRegion(balance,run.BalanceTooltip());

                    var area=new Rect(0,122,r.width,r.height-172);
                    float width=area.width-18,left=Math.Min(178,width*.34f),body=width-left-10;
                    if(heights==null || measuredWidth!=width)
                    {
                        measuredWidth=width;
                        var prior=Text.Font;
                        Text.Font=GameFont.Small;
                        try { heights=rows.Select(row=>Math.Max(42,Text.CalcHeight(row.text,body)+14)).ToArray(); }
                        finally { Text.Font=prior; }
                    }
                    var full=new Rect(0,0,width,Math.Max(area.height,heights.Sum()+4*rows.Count));
                    Widgets.BeginScrollView(area,ref scroll,full);
                    float y=0;
                    for(int i=0;i<rows.Count;i++)
                    {
                        var row=rows[i];
                        float h=heights[i];
                        Widgets.DrawBoxSolid(new Rect(0,y,width,h),RogueUI.Panel);
                        RogueUI.Icon(new Rect(10,y+11,20,20),row.icon,row.ink);
                        RogueUI.Label(new Rect(37,y+7,left-44,28),row.title,row.ink);
                        RogueUI.Label(new Rect(left,y+7,body,h-14),row.text,Color.white);
                        y+=h+4;
                    }
                    Widgets.EndScrollView();
                    if(RogueUI.Button(new Rect(0,r.yMax-38,182,38),"Back to setup")) Close();
                    if(RogueUI.Button(new Rect(r.xMax-190,r.yMax-38,190,38),"Begin life "+(run.Life+1),selected:true))
                    {
                        Close(false);
                        source.StartRebirth();
                    }
                }
            }
        }
    }
}
