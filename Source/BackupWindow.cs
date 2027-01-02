using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        internal void ShowBackups()
        {
            if(!Find.WindowStack.IsOpen<BackupWindow>())Find.WindowStack.Add(new BackupWindow(this));
        }

        private sealed class BackupWindow : Window
        {
            private readonly RogueRun run;
            private List<FileInfo> files=new();
            private string selected,notice;
            private bool error,confirm,exportNotes;
            private BackupPlan preview;
            private Vector2 scroll;
            private readonly List<(string text,Color color)> notes=new();

            public override Vector2 InitialSize => new Vector2(Math.Min(790,UI.screenWidth-32),Math.Min(615,UI.screenHeight-36));

            internal BackupWindow(RogueRun run)
            {
                this.run=run;
                // The first-life guide itself sits on the Super layer.
                layer=WindowLayer.Super;
                forcePause=absorbInputAroundWindow=true;
                closeOnAccept=false;
                doCloseX=true;
                Refresh();
            }

            private void Error(Exception ex)
            {
                error=true;
                notice=ex is IOException || ex is InvalidDataException || ex is InvalidOperationException ?
                    ex.Message : "Could not read or write this backup. Check the file and game log.";
                Log.Warning("[Rim Rogue] Backup operation failed. "+ex);
            }

            private void Refresh()
            {
                preview=null;confirm=error=exportNotes=false;
                scroll=Vector2.zero;
                notice=null;notes.Clear();files.Clear();
                try
                {
                    var folder=Directory.CreateDirectory(BackupFolder);
                    files=folder.EnumerateFiles("*.xml",SearchOption.TopDirectoryOnly)
                        .OrderByDescending(f=>f.LastWriteTimeUtc).ToList();
                }
                catch(Exception ex){Error(ex);}
            }

            private void Export()
            {
                try
                {
                    var warnings=new List<string>();
                    string path=run.ExportBackup(warnings);
                    Refresh();
                    if(!error)notice="Exported  ·  "+Path.GetFileName(path);
                    if(warnings.Count>0)
                    {
                        exportNotes=true;
                        notes.Add(("Export completed. Review these limits before changing mods.",RogueUI.Gold));
                        foreach(string text in warnings)notes.Add((text,RogueUI.Muted));
                    }
                }
                catch(Exception ex){Error(ex);}
            }

            private void Preview(string path,bool keep)
            {
                confirm=error=false;notice=null;scroll=Vector2.zero;
                try
                {
                    var p=run.ReadBackup(path,keep);
                    selected=path;
                    preview=p;
                    var w=p.target;
                    notes.Clear();
                    void Row(string text,Color ink)=>notes.Add((text,ink));
                    Row(p.name+"  ·  Life "+p.sourceLife+"  ·  Prestige "+w.prestiges,RogueUI.Cyan);
                    Row(w.mp.ToString("N0")+" permanent MP   ·   "+p.available.ToString("N0")+" available MP   ·   "+
                        (keep ? w.rp.ToString("N0")+" RP" : StartingRP(p.available,w.nextChallenges).ToString("N0")+" starting RP"),RogueUI.Gold);
                    Row(w.maximumMiraclePoints+" maximum Miracle Points   ·   "+w.awakenings+" total Shards   ·   "+
                        w.mechhiveWins+" total NanoMachine Points",Color.white);
                    Row("Vault  "+BackupVault.Count(w)+" / "+w.shipLaunches+"   ·   "+w.shoppingLists.Count+" shopping lists   ·   "+
                        w.geneLists.Count+" gene lists   ·   "+w.history.Count+" history entries",Color.white);
                    Row(keep ? "Keep "+run.ProtagonistName+", this colony, skills and current trials. Imported purchases apply to the pawn on the next reincarnation." :
                        "Continue as "+p.name+" in life "+(p.sourceLife+1)+". Choose your setup between lives. The new world uses your active mods and its own ideology unless you load one.",RogueUI.Muted);
                    Row("Destination  ·  "+run.ProtagonistName+"  ·  "+run.wallet.mp.ToString("N0")+" permanent MP  ·  "+
                        run.Stored.Count+" stored stacks",RogueUI.Muted);
                    Row("This replaces progression, history and vault contents. Balances do not stack. A separate recovery save will be created first.",RogueUI.Gold);
                    if(p.warnings.Count==0)Row("No missing content detected.",RogueUI.Cyan);
                    else
                    {
                        Row("Compatibility notes  ·  "+p.warnings.Count,RogueUI.Amber);
                        foreach(var text in p.warnings)Row(text,RogueUI.Gold);
                    }
                }
                catch(Exception ex){Error(ex);}
            }

            private void Apply()
            {
                try
                {
                    string recovery=run.RestoreBackup(preview);
                    Find.MainTabsRoot.EscapeCurrentTab(false);
                    Close(false);
                    Messages.Message("Rim Rogue backup restored. Recovery save · "+recovery,MessageTypeDefOf.PositiveEvent,false);
                }
                catch(Exception ex){confirm=false;Error(ex);}
            }

            private void ListFiles(Rect r)
            {
                const float stride=56;
                float width=r.width-18;
                Widgets.BeginScrollView(r,ref scroll,new Rect(0,0,width,Math.Max(r.height,files.Count*stride)));
                if(files.Count==0)RogueUI.Label(new Rect(14,8,width-28,72),
                    "No backups found. Export your progress here or copy a backup into the folder and refresh.",RogueUI.Muted);
                string picked=null;
                for(int i=0;i<files.Count;i++)
                {
                    float y=i*stride;
                    if(y+stride<scroll.y || y>scroll.y+r.height)continue;
                    var file=files[i];
                    Widgets.DrawBoxSolid(new Rect(0,y,width,stride-4),i%2==0?RogueUI.Panel:RogueUI.Surface);
                    RogueUI.Label(new Rect(12,y+2,width-147,26),Path.GetFileNameWithoutExtension(file.Name).Truncate(width-148),Color.white);
                    RogueUI.Label(new Rect(12,y+27,width-147,19),file.LastWriteTime.ToString("g")+"  ·  "+Math.Ceiling(file.Length/1024d)+" KB",RogueUI.Muted,GameFont.Tiny);
                    if(RogueUI.Button(new Rect(width-118,y+8,110,35),"Review"))picked=file.FullName;
                }
                Widgets.EndScrollView();
                if(picked!=null)Preview(picked,false);
            }

            private void Review(Rect r)
            {
                float width=r.width-18;
                float height=notes.Sum(n=>Math.Max(32,Text.CalcHeight(n.text,width-26)+12)+3);
                Widgets.BeginScrollView(r,ref scroll,new Rect(0,0,width,Math.Max(r.height,height)));
                float y=0;
                foreach(var row in notes)
                {
                    float h=Math.Max(32,Text.CalcHeight(row.text,width-26)+12);
                    if(y+h>=scroll.y && y<=scroll.y+r.height)
                    {
                        Widgets.DrawBoxSolid(new Rect(0,y,width,h),RogueUI.Panel);
                        RogueUI.Label(new Rect(12,y,width-26,h),row.text,row.color);
                    }
                    y+=h+3;
                }
                Widgets.EndScrollView();
            }

            public override void DoWindowContents(Rect r)
            {
                RogueUI.Backdrop(r,RogueUI.Sky.Between);
                RogueUI.Banner(new Rect(0,0,r.width,66),RogueUI.Sky.Between);
                RogueUI.Label(new Rect(14,5,r.width-32,20),"RIM ROGUE  /  BACKUPS",RogueUI.Cyan,GameFont.Tiny);
                RogueUI.Label(new Rect(14,25,r.width-32,34),exportNotes?"Export notes":preview==null?"Portable progression":
                    confirm?"Confirm import":"Review import",Color.white,GameFont.Medium);
                float y=r.yMax-39;
                var status=new Rect(6,y-52,r.width-12,48);
                if(exportNotes)
                {
                    Review(new Rect(0,78,r.width,y-136));
                    RogueUI.Label(status,notice?.Truncate(status.width),RogueUI.Cyan);
                    if(RogueUI.Button(new Rect(0,y,160,38),"Back to files"))Refresh();
                    return;
                }
                if(preview==null)
                {
                    RogueUI.Label(new Rect(8,70,r.width-16,52),
                        "Export before changing mods. Your protagonist, progression, lists and supported vault items travel with you. Maps, companions and active quests stay in the original save.",RogueUI.Muted);
                    ListFiles(new Rect(0,128,r.width,y-184));
                    if(preview!=null)return;
                    var text=notice??BackupFolder;
                    RogueUI.Label(status,text.Truncate(status.width),error?RogueUI.Amber:RogueUI.Muted);
                    TooltipHandler.TipRegion(status,text);
                    if(RogueUI.Button(new Rect(0,y,138,38),"Open folder",hint:BackupFolder))
                        try {Application.OpenURL(new Uri(Directory.CreateDirectory(BackupFolder).FullName).AbsoluteUri);}
                        catch(Exception ex){Error(ex);}
                    if(RogueUI.Button(new Rect(146,y,100,38),"Refresh"))Refresh();
                    if(RogueUI.Button(new Rect(r.xMax-194,y,194,38),"Export backup",run.CanUseBackups,true))Export();
                    return;
                }
                float half=(r.width-6)/2;
                if(RogueUI.Button(new Rect(0,74,half,37),"Start next life",!confirm,!preview.keep))
                    Preview(selected,false);
                if(RogueUI.Button(new Rect(half+6,74,half,37),"Keep this colony",run.CanKeepColony && !confirm,preview.keep,
                    hint:run.CanKeepColony ? "Keep the destination pawn and world." : "Enter a live colony first to keep its pawn and world."))
                    Preview(selected,true);
                Review(new Rect(0,120,r.width,y-176));
                string info=notice??(confirm ? (preview.keep ? "Keep "+run.ProtagonistName+" and replace progression?" :
                    "Leave this colony and start life "+(preview.sourceLife+1)+" as "+preview.name+"?")+" A recovery save will be written first." :
                    preview.filename+"   ·   "+preview.warnings.Count+" compatibility notes");
                RogueUI.Label(status,info.Truncate(status.width),error || confirm ? RogueUI.Gold : RogueUI.Muted);
                TooltipHandler.TipRegion(status,info);
                if(confirm)
                {
                    // Move confirmation away from the import button so a double click cannot accept it.
                    if(RogueUI.Button(new Rect(0,y,210,38),"Confirm replacement",accent:RogueUI.Amber))Apply();
                    else if(RogueUI.Button(new Rect(r.xMax-210,y,210,38),"Cancel"))confirm=false;
                    return;
                }
                if(RogueUI.Button(new Rect(0,y,160,38),"Back to files"))Refresh();
                else if(RogueUI.Button(new Rect(r.xMax-210,y,210,38),"Import backup…",!error,true))confirm=true;
            }
        }
    }
}
