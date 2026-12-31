using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private string biomeNotice;
        private bool BiomesUnlocked => wallet!=null && wallet.shipLaunches>0;
        private static bool SettlementBiome(BiomeDef biome) => biome!=null && biome.implemented &&
            biome.canBuildBase && !biome.impassable && !biome.inVacuum && !biome.isBackgroundBiome;

        private static string BiomeName(BiomeDef biome) =>
            string.IsNullOrEmpty(biome.label) ? biome.defName : biome.LabelCap.ToString();

        private static List<BiomeDef> LandingBiomes()
        {
            var surface=Find.WorldGrid.Surface;
            // Some mods paint biomes directly, bypassing natural biome generation.
            // Also include natural biomes that happen to be absent from this world.
            var present=new HashSet<BiomeDef>();
            for(int i=0;i<surface.TilesCount;i++) present.Add(surface[i].PrimaryBiome);
            var choices=new List<BiomeDef>();
            foreach(var biome in DefDatabase<BiomeDef>.AllDefs.Where(SettlementBiome))
            {
                try
                {
                    if(present.Contains(biome) || (biome.generatesNaturally && biome.Worker.CanPlaceOnLayer(biome,surface)))
                        choices.Add(biome);
                }
                catch(Exception ex)
                {
                    Log.WarningOnce("[Rim Rogue] Could not check surface generation for "+biome.defName+". "+ex,
                        GenText.StableStringHash("RimRogueBiome"+biome.defName));
                }
            }
            return choices.OrderBy(BiomeName).ThenBy(b=>b.defName).ToList();
        }

        private string LandingSummary
        {
            get
            {
                var b=DefDatabase<BiomeDef>.GetNamedSilentFail(wallet.biome??"");
                return (SettlementBiome(b) ? BiomeName(b) : "Random location")+(wallet.preferCaves ? "  ·  Caves" : "");
            }
        }

        private void ChooseBiome(BiomeDef biome)
        {
            if(!Between || !BiomesUnlocked || (biome!=null && !SettlementBiome(biome))) return;
            wallet.biome=biome?.defName;
        }

        private void ToggleCaves()
        {
            if(Between && BiomesUnlocked) wallet.preferCaves=!wallet.preferCaves;
        }

        // Biomes! Caverns marks whole biomes as caves instead of adding a tile mutator.
        private static bool CavernBiome(BiomeDef biome) =>
            biome.modExtensions?.Any(e=>e?.GetType().FullName=="BiomesCore.DefModExtensions.BiomesMap" &&
                e.GetType().GetField("isCavern")?.GetValue(e) is true)==true;

        // Geological Landforms allows some otherwise impassable tiles only during
        // player selection. Scope its picker context to the normal settlement check.
        private static class GeologicalPicker
        {
            private static readonly Type Context=AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a=>a.GetName().Name=="GeologicalLandforms")
                ?.GetType("GeologicalLandforms.Patches.Patch_RimWorld_TileFinder+PlayerSelectingTileContext");
            private static MethodInfo Step(string name) => Context?.GetMethod(name,
                BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null);
            private static readonly MethodInfo Enter=Step("Prefix"), Exit=Step("Finalizer");

            internal static bool Valid(PlanetTile tile)
            {
                if(tile.Tile.hilliness!=Hilliness.Impassable || Enter==null || Exit==null)
                    return TileFinder.IsValidTileForNewSettlement(tile,null,false);
                Enter.Invoke(null,null);
                try { return TileFinder.IsValidTileForNewSettlement(tile,null,false); }
                finally { Exit.Invoke(null,null); }
            }
        }

        // Randomize within each preference without replacement. Sampling the entire
        // planet at random can miss a rare biome with only a handful of valid sites.
        private static PlanetTile PickSite(BiomeDef biome,bool caves)
        {
            var surface=Find.WorldGrid.Surface;
            var caverns=caves ? new HashSet<BiomeDef>(DefDatabase<BiomeDef>.AllDefs.Where(CavernBiome)) : null;
            var mountains=new List<int>();
            var otherCaves=new List<int>();
            var ordinary=new List<int>();
            for(int i=0;i<surface.TilesCount;i++)
            {
                var t=surface[i];
                if(biome!=null ? t.PrimaryBiome!=biome : !SettlementBiome(t.PrimaryBiome)) continue;
                if(caves && (caverns.Contains(t.PrimaryBiome) || Find.World.HasCaves(t.tile)))
                {
                    if(t.hilliness==Hilliness.Mountainous) mountains.Add(i);
                    else otherCaves.Add(i);
                }
                else if(biome!=null) ordinary.Add(i);
            }
            foreach(var candidates in new[]{mountains,otherCaves,ordinary})
            {
                while(candidates.Count>0)
                {
                    int index=Rand.Range(0,candidates.Count);
                    var tile=surface[candidates[index]].tile;
                    candidates[index]=candidates[candidates.Count-1];
                    candidates.RemoveAt(candidates.Count-1);
                    if(GeologicalPicker.Valid(tile)) return tile;
                }
            }
            return PlanetTile.Invalid;
        }

        private static string ChooseLanding(GameInitData data,Wallet w)
        {
            string choice=w.shipLaunches>0 ? w.biome : null;
            bool caves=w.shipLaunches>0 && w.preferCaves;
            w.biome=null;
            w.preferCaves=false;
            // PostWorldGenerate may already have paired a tile with a scenario map
            // generator. Replacing it with a surface tile breaks orbital starts.
            if(data.startingTile.Valid && (data.mapGeneratorDef!=null || Find.Scenario.AllParts.Any(p=>p is ScenPart_ForcedMap)))
                return choice!=null || caves ? "This scenario determines the landing site. Landing preferences skipped." : null;

            var biome=choice==null ? null : DefDatabase<BiomeDef>.GetNamedSilentFail(choice);
            var site=SettlementBiome(biome) ? PickSite(biome,caves) : PlanetTile.Invalid;
            string notice=choice!=null && !site.Valid ? "Chosen biome unavailable. " : "";
            if(!site.Valid && caves) site=PickSite(null,true);
            if(site.Valid)
            {
                data.startingTile=site;
                var landed=site.Tile.PrimaryBiome;
                notice+="Landing biome  ·  "+BiomeName(landed);
                if(caves) notice+=CavernBiome(landed) || Find.World.HasCaves(site) ? "  ·  Caves" : "  ·  No valid cave site in this biome.";
                return notice;
            }
            data.ChooseRandomStartingTile();
            if(caves) notice+="No valid cave site. ";
            return notice.Length>0 ? notice+"Random landing selected for free." : null;
        }

        private sealed partial class BoundaryWindow
        {
            private List<BiomeDef> landings;
            private void Biomes(Rect area)
            {
                if(landings==null) landings=LandingBiomes();
                bool caves=run.wallet.preferCaves;
                var random=new Rect(area.x,area.y,176,42);
                if(RogueUI.Button(random,"Random location",true,run.wallet.biome==null))
                    run.ChooseBiome(null);
                var toggle=new Rect(random.xMax+8,area.y,132,42);
                if(RogueUI.Button(toggle,caves ? "Caves  ·  On" : "Caves  ·  Off",true,caves,
                    "Prefer mountainous caves, then other cave sites. If none fit, keep your chosen biome. Works with Random location."))
                    run.ToggleCaves();
                RogueUI.Label(new Rect(toggle.xMax+14,area.y,area.xMax-toggle.xMax-14,42),
                    caves ? "Prefers mountain caves, then other caves. Your chosen biome takes priority." :
                    "All biomes are free. If a biome is unavailable, you’ll land at a random location.",RogueUI.Muted);
                var list=new Rect(area.x,area.y+56,area.width,area.height-56);
                int cols=list.width>=700 ? 2 : 1;
                int rows=(landings.Count+cols-1)/cols;
                float gap=8, step=Mathf.Clamp(Mathf.Floor(list.height/Math.Max(1,rows)),39,50);
                var view=new Rect(0,0,list.width-(rows*step>list.height?18:0),Math.Max(list.height,step*rows));
                float width=(view.width-(cols-1)*gap)/cols;
                Widgets.BeginScrollView(list,ref scroll,view);
                for(int i=0;i<landings.Count;i++)
                {
                    var b=landings[i];
                    bool selected=run.wallet.biome==b.defName;
                    var row=new Rect((i%cols)*(width+gap),(i/cols)*step,width,step-5);
                    Widgets.DrawBoxSolid(row,selected ? new Color32(45,83,83,255) : RogueUI.Panel);
                    if(selected) Widgets.DrawBoxSolid(new Rect(row.x,row.y,4,row.height),RogueUI.Cyan);
                    else Widgets.DrawHighlightIfMouseover(row);
                    string name=BiomeName(b);
                    string source=b.modContentPack?.IsOfficialMod==false ? b.modContentPack.Name : null;
                    string tag=selected ? "Selected" : source;
                    float tagWidth=selected ? 80 : (string.IsNullOrEmpty(tag) ? 0 : Mathf.Min(width*0.36f,140));
                    float labelWidth=width-24-(tagWidth>0 ? tagWidth+8 : 0);
                    RogueUI.Label(new Rect(row.x+12,row.y,labelWidth,row.height),name.Truncate(labelWidth),
                        selected ? RogueUI.Cyan : Color.white);
                    if(tagWidth>0) RogueUI.Label(new Rect(row.xMax-tagWidth-12,row.y,tagWidth,row.height),
                        tag.Truncate(tagWidth),selected ? RogueUI.Cyan : RogueUI.Muted,GameFont.Small,TextAnchor.MiddleRight);
                    TooltipHandler.TipRegion(row,name+(source==null ? "" : "  ·  "+source)+"\n\n"+b.description);
                    if(!selected && Widgets.ButtonInvisible(row)) run.ChooseBiome(b);
                }
                Widgets.EndScrollView();
            }
        }
    }
}
