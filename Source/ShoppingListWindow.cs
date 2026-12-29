using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    internal sealed class ShoppingListWindow : Window
    {
        private readonly RogueRun run;
        private List<ShoppingList> results;
        private ShoppingList selected;
        private string title="",search="",notice;
        private bool installable;
        private Vector2 scroll,previewScroll,installScroll;
        private InstallOrder order;
        public override Vector2 InitialSize=>new Vector2(Math.Min(880,UI.screenWidth-24),Math.Min(556,UI.screenHeight-30));

        internal ShoppingListWindow(RogueRun run)
        {
            this.run=run;
            forcePause=true;
            absorbInputAroundWindow=true;
            doCloseX=true;
            closeOnAccept=false;
            closeOnClickedOutside=true;
            Filter("");
        }

        private void Choose(ShoppingList list)
        {
            selected=list;
            previewScroll=Vector2.zero;
            string term=search.Trim();
            if(list!=null && term.Length>0)
                previewScroll.y=42*Math.Max(0,list.goods.FindIndex(g=>g.Description.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0));
            notice=null;
            installable=list!=null && list.goods.All(g=>InstallTarget.Recipes(run.Hero,g.Item).Count>0);
        }

        private void Filter(string text)
        {
            search=text;
            string term=text.Trim();
            results=run.ShoppingLists.Where(l=>l.Matches(term)).ToList();
            scroll=Vector2.zero;
            Choose(results.FirstOrDefault());
        }

        private void Save(ShoppingList existing)
        {
            var replacement=ShoppingList.From(existing?.name??title.Trim(),run.Cart);
            void Store()
            {
                if(existing==null)run.ShoppingLists.Add(replacement);
                else
                {
                    int index=run.ShoppingLists.IndexOf(existing);
                    if(index<0)return;
                    run.ShoppingLists[index]=replacement;
                }
                UI.UnfocusCurrentTextField();
                title="";
                Filter("");
                Choose(replacement);
                scroll.y=results.IndexOf(replacement)*72;
                notice="Saved “"+replacement.name+"”. Your cart is unchanged.";
            }
            if(existing==null){ Store(); return; }
            string contents=string.Join("\n",replacement.goods.Select(g=>g.Summary));
            var dialog=Dialog_MessageBox.CreateConfirmation(
                "Replace “"+existing.name+"” with your current cart? Your cart will stay as it is.\n\n"+contents,
                Store,true,"Overwrite shopping list");
            dialog.buttonAText="Overwrite";
            Find.WindowStack.Add(dialog);
        }

        private static void ItemIcon(Rect rect,ShoppingEntry entry)
        {
            if(entry.Item is ThingDef item)Widgets.ThingIcon(rect,item,entry.Material);
            else RogueUI.Label(rect,"?",RogueUI.Crimson,GameFont.Medium,TextAnchor.MiddleCenter);
        }

        private void Saved(Rect view)
        {
            const int step=72;
            var inner=new Rect(0,0,view.width-18,Math.Max(view.height,results.Count*step));
            scroll.y=Mathf.Clamp(scroll.y,0,inner.height-view.height);
            Widgets.BeginScrollView(view,ref scroll,inner);
            if(results.Count==0)RogueUI.Label(new Rect(8,0,inner.width-12,52),
                run.ShoppingLists.Count==0 ? "Save your first cart to see it here." : "No matching lists.",RogueUI.Muted);
            int first=(int)(scroll.y/step);
            for(int i=first;i<results.Count && i*step<scroll.y+view.height;i++)
            {
                var list=results[i];
                var row=new Rect(0,i*step,inner.width,step-5);
                bool current=list==selected;
                Widgets.DrawBoxSolid(row,current ? RogueUI.Surface : RogueUI.Panel);
                Widgets.DrawHighlightIfMouseover(row);
                if(current)RogueUI.Frame(row,RogueUI.Cyan,.68f,10);
                var titleRect=new Rect(10,row.y+3,row.width-20,25);
                RogueUI.Label(titleRect,list.name.Truncate(titleRect.width),current ? RogueUI.Cyan : Color.white);
                int shown=Math.Min(list.goods.Count,Mathf.Clamp((int)((row.width-60)/39),1,5));
                for(int j=0;j<shown;j++)
                {
                    var icon=new Rect(10+j*39,row.y+30,30,30);
                    Widgets.DrawBoxSolid(icon.ExpandedBy(1),RogueUI.Surface);
                    ItemIcon(icon,list.goods[j]);
                }
                if(list.goods.Count>shown)
                    RogueUI.Label(new Rect(10+shown*39,row.y+30,48,30),"+"+(list.goods.Count-shown),RogueUI.Muted);
                TooltipHandler.TipRegion(row,()=>list.name+"\n"+string.Join("\n",list.goods.Select(g=>g.Summary)),list.GetHashCode());
                if(Widgets.ButtonInvisible(row))Choose(list);
            }
            Widgets.EndScrollView();
        }

        private void Preview(Rect pane,bool canSave)
        {
            if(selected==null)
            {
                RogueUI.Label(pane,results.Count==0 && run.ShoppingLists.Count>0 ? "Try another list name, item or material." :
                    "Add items to the cart, enter a name and choose Save cart.\nSave just bionics and implants to install them together.",
                    RogueUI.Muted,GameFont.Small,TextAnchor.MiddleCenter);
                return;
            }
            var list=selected;
            var head=new Rect(pane.x,pane.y,pane.width-108,32);
            RogueUI.Label(head,list.name.Truncate(head.width),RogueUI.Cyan);
            TooltipHandler.TipRegion(head,list.name);
            string total=list.goods.Sum(g=>(long)g.quantity).ToString("N0");
            RogueUI.Label(new Rect(pane.xMax-106,head.y,106,32),"Qty  "+total,RogueUI.Muted,GameFont.Small,TextAnchor.MiddleRight);
            var view=new Rect(pane.x,head.yMax+4,pane.width,pane.height-80);
            var inner=new Rect(0,0,view.width-18,Math.Max(view.height,list.goods.Count*42));
            previewScroll.y=Mathf.Clamp(previewScroll.y,0,inner.height-view.height);
            Widgets.BeginScrollView(view,ref previewScroll,inner);
            int first=(int)(previewScroll.y/42);
            string term=search.Trim();
            for(int i=first;i<list.goods.Count && i*42<previewScroll.y+view.height;i++)
            {
                var entry=list.goods[i];
                var row=new Rect(0,i*42,inner.width,39);
                Widgets.DrawBoxSolid(row,i%2==0 ? RogueUI.Panel : RogueUI.Surface);
                ItemIcon(new Rect(6,row.y+4,31,31),entry);
                bool match=term.Length>0 && entry.Description.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
                var label=new Rect(46,row.y,row.width-54,39);
                RogueUI.Label(label,entry.Summary.Truncate(label.width),entry.Item==null ? RogueUI.Crimson : match ? RogueUI.Gold : Color.white);
                TooltipHandler.TipRegion(row,entry.Summary);
            }
            Widgets.EndScrollView();
            float y=pane.yMax-36;
            if(RogueUI.Button(new Rect(pane.x,y,36,36),"×",hint:"Delete this saved list",accent:RogueUI.Crimson))
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("Delete saved list “"+list.name+"”?",()=>{
                    run.ShoppingLists.Remove(list);
                    Filter(search);
                }));
            if(RogueUI.Button(new Rect(pane.x+41,y,94,36),"Overwrite",canSave,
                hint:canSave ? "Replace this list with your current cart." : "Add available items to your cart first."))Save(list);
            float width=(pane.width-140-(installable ? 5 : 0))/(installable ? 2 : 1);
            if(RogueUI.Button(new Rect(pane.x+140,y,width,36),"Add to cart",selected:!installable,
                hint:"Add this list to your cart at current prices."))
            {
                if(run.Cart.AddList(list,run.RP,out notice))Close();
            }
            if(installable && RogueUI.Button(new Rect(pane.xMax-width,y,width,36),"Install all…",run.Here,true,
                run.Here ? "Review body parts and RP cost for the protagonist. Already installed parts count toward the list." :
                    "Open the protagonist’s map to install these parts."))
            {
                UI.UnfocusCurrentTextField();
                order=InstallOrder.Review(run,list,out notice);
                installScroll=Vector2.zero;
            }
        }

        public override void DoWindowContents(Rect area)
        {
            RogueUI.Backdrop(area,RogueUI.Sky.Items);
            var body=area.ContractedBy(12);
            RogueUI.Icon(new Rect(body.x,body.y,29,29),RogueUI.Glyph.Items,RogueUI.Cyan);
            RogueUI.Label(new Rect(body.x+37,body.y,body.width-231,32),
                order==null ? "Shopping lists" : "Review installation",RogueUI.Cyan,GameFont.Medium);
            RogueUI.Label(new Rect(body.xMax-185,body.y,153,32),run.RP.ToString("N0")+" RP",RogueUI.Cyan,GameFont.Small,TextAnchor.MiddleRight);
            body.yMin+=44;
            if(order!=null){ Review(body); return; }

            float split=Mathf.Floor(body.width*.39f);
            var input=new Rect(body.x,body.y,split-35,32);
            string text=Widgets.TextField(input,search,70);
            if(text.Length==0)RogueUI.Label(input.ContractedBy(5),"Search lists or items…",RogueUI.Muted);
            if(RogueUI.Button(new Rect(input.xMax+4,body.y,31,32),"×",text.Length>0,hint:"Clear search"))
            {
                UI.UnfocusCurrentTextField();
                text="";
            }
            if(text!=search)Filter(text);
            float right=body.x+split+14;
            var field=new Rect(right,body.y,body.xMax-right-118,32);
            title=Widgets.TextField(field,title,40);
            if(title.Length==0)RogueUI.Label(field.ContractedBy(5),"Name your current cart…",RogueUI.Muted);
            string name=title.Trim();
            var existing=run.ShoppingLists.FirstOrDefault(l=>string.Equals(l.name,name,StringComparison.OrdinalIgnoreCase));
            bool canSave=run.Cart.Count>0 && run.Cart.Valid;
            if(RogueUI.Button(new Rect(field.xMax+5,field.y,113,32),existing==null ? "Save cart" : "Overwrite",canSave && name!="",
                hint:canSave ? "Save a copy of your current cart across lives." : "Add available items to your cart first."))Save(existing);
            Saved(new Rect(body.x,input.yMax+12,split,body.height-92));
            Preview(new Rect(right,input.yMax+12,body.xMax-right,body.height-92),canSave);
            var footer=new Rect(body.x,body.yMax-43,body.width,43);
            RogueUI.Label(footer,notice??(installable ? "Install all lets you review and buy the missing parts separately. Your cart stays unchanged." :
                "Lists carry across lives. Save a list of just bionics and implants to install them together."),notice==null ? RogueUI.Muted : RogueUI.Gold);
        }

        private void Review(Rect pane)
        {
            var head=new Rect(pane.x,pane.y,pane.width,30);
            string title=order.list.name+"  /  "+run.ProtagonistName;
            RogueUI.Label(head,title.Truncate(head.width),RogueUI.Gold);
            RogueUI.Label(new Rect(pane.x,head.yMax,pane.width,45),
                "Choose a site for each part. The 20% installation fee is included. Your cart will stay unchanged.",RogueUI.Muted);
            var view=new Rect(pane.x,pane.y+82,pane.width,pane.height-176);
            var inner=new Rect(0,0,view.width-18,Math.Max(view.height,order.lines.Count*52));
            Widgets.BeginScrollView(view,ref installScroll,inner);
            for(int i=0;i<order.lines.Count;i++)
            {
                var line=order.lines[i];
                var row=new Rect(0,52*i,inner.width,48);
                Widgets.DrawBoxSolid(row,i%2==0 ? RogueUI.Panel : RogueUI.Surface);
                ItemIcon(new Rect(7,row.y+6,36,36),line.entry);
                var place=new Rect(row.width*.48f,row.y+6,row.width*.52f-100,36);
                var label=new Rect(51,row.y,place.x-57,48);
                string name=line.entry.Description.CapitalizeFirst();
                bool replaces=line.displaced.Count>0;
                if(replaces)
                {
                    label.height=24;
                    string loss="Replaces "+string.Join(", ",line.displaced.Select(h=>h.LabelCap));
                    var warning=new Rect(label.x,row.y+22,label.width,23);
                    RogueUI.Label(warning,loss.Truncate(warning.width),RogueUI.Crimson);
                    TooltipHandler.TipRegion(warning,loss);
                }
                RogueUI.Label(label,name.Truncate(label.width),line.owned ? RogueUI.Muted : Color.white);
                TooltipHandler.TipRegion(label,name+" · "+line.target.recipe.LabelCap);
                string site=line.target.part.LabelCap;
                if(!line.owned && line.options.Count>1)
                {
                    if(RogueUI.Button(place,site.Truncate(place.width-30)+"  ▾",hint:"Choose an installation site. Paired assignments may swap."))
                    {
                        var plan=order;
                        var options=line.options.Select(s=>{
                            string text=s.Label(plan.pawn);
                            if(line.options.Any(t=>t.recipe!=s.recipe))text+=" · "+s.recipe.LabelCap;
                            return new FloatMenuOption(text,plan.Select(line,s,false) ? ()=>plan.Select(line,s,true) : (Action)null);
                        }).ToList();
                        Find.WindowStack.Add(new FloatMenu(options));
                    }
                }
                else RogueUI.Label(place,site.Truncate(place.width),RogueUI.Muted,GameFont.Small,TextAnchor.MiddleCenter);
                RogueUI.Label(new Rect(row.width-96,row.y,88,48),line.owned ? "Installed" : line.price+" RP",
                    line.owned ? RogueUI.Muted : RogueUI.Cyan,GameFont.Small,TextAnchor.MiddleRight);
            }
            Widgets.EndScrollView();

            bool enough=order.Total<=run.RP;
            int lost=order.lines.Sum(l=>l.displaced.Count);
            string note=!enough ? "You need "+(order.Total-run.RP)+" more RP." :
                lost>0 ? "Existing implants to be removed · "+lost+". Check the highlighted replacements before confirming." :
                order.lines.Any(l=>!l.owned && l.target.Replaces(l.target.part)) ?
                "Replacing a body part removes its attached parts. Check the selected sites before confirming." :
                "Only new implants are charged.";
            RogueUI.Label(new Rect(pane.x,pane.yMax-90,pane.width,43),note,enough ? RogueUI.Gold : RogueUI.Crimson);
            float y=pane.yMax-38;
            var confirm=new Rect(pane.xMax-244,y,244,38);
            if(RogueUI.Button(confirm,"Install "+order.Count+" · "+order.Total+" RP",enough,true))
            {
                run.BuyInstallOrder(order,out notice);
                order=null;
            }
            if(RogueUI.Button(new Rect(pane.x,y,110,38),"Back"))order=null;
        }
    }
}
