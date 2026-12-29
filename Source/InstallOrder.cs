using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    // Resolve a saved list against this life. Never store a pawn, a body part or a price in the list.
    internal sealed class InstallOrder
    {
        internal sealed class Line
        {
            internal ShoppingEntry entry;
            internal List<InstallTarget> options;
            internal InstallTarget target;
            internal bool owned;
            internal decimal price;
            internal List<Hediff> displaced;

            internal void SetTarget(InstallTarget choice,Pawn pawn)
            {
                target=choice;
                displaced=owned ? new List<Hediff>() : choice.Displaced(pawn).ToList();
            }
        }

        internal readonly ShoppingList list;
        internal readonly Pawn pawn;
        internal readonly List<Line> lines=new List<Line>();
        internal decimal Total => lines.Sum(l=>l.price);
        internal int Count => lines.Count(l=>!l.owned);

        private InstallOrder(ShoppingList list,Pawn pawn)
        {
            this.list=list;
            this.pawn=pawn;
        }

        internal static InstallOrder Review(RogueRun run,ShoppingList list,out string error)
        {
            var order=new InstallOrder(list,run.Hero);
            try { error=order.Prepare(run); }
            catch(Exception ex)
            {
                Log.Warning("[Rim Rogue] Could not review installation. "+ex);
                error="Unable to check an installation recipe. No RP spent.";
            }
            return error==null ? order : null;
        }

        private string Prepare(RogueRun run)
        {
            if(!run.Here || run.TrialShopLocked)return "Open the shop on the protagonist’s map.";
            var installed=pawn.health.hediffSet.hediffs.Where(h=>h.Part!=null).ToList();
            foreach(var entry in list.goods)
            {
                var item=entry.Item;
                var stuff=entry.Material;
                if(!entry.Available(item,stuff))return "Unavailable item or material · "+entry.Summary;
                var recipes=InstallTarget.Recipes(pawn,item);
                if(recipes.Count==0)return "No installation recipe for "+item.label+".";
                var sites=InstallTarget.Choices(pawn,recipes).ToList();
                var existing=installed.Where(h=>recipes.Any(r=>r.addsHediff==h.def)).Take(entry.quantity).ToList();
                if(entry.quantity>existing.Count+sites.Count)return "Too few compatible sites for "+entry.Summary+".";
                foreach(var h in existing)
                {
                    installed.Remove(h);
                    var line=new Line{entry=entry,owned=true};
                    line.SetTarget(new InstallTarget(recipes.First(r=>r.addsHediff==h.def),h.Part),pawn);
                    lines.Add(line);
                }
                if(entry.quantity==existing.Count)continue;
                var value=StatDefOf.MarketValue.Worker.GetValue(StatRequest.For(item,stuff,entry.quality),true);
                var price=InstallTarget.Price((decimal)value);
                if(price<=0)return "No valid price for "+item.label+".";
                sites=sites.OrderBy(s=>s.Displaced(pawn).Any())
                    .ThenByDescending(s=>pawn.health.hediffSet.PartIsMissing(s.part)).ToList();
                for(int i=existing.Count;i<entry.quantity;i++)
                    lines.Add(new Line{entry=entry,options=sites,price=price});
            }
            if(Count==0)return "Everything on this list is already installed.";

            // Reserve the most limited sites first. Keep the displayed order identical to the list.
            foreach(var line in lines.Where(l=>!l.owned).OrderBy(l=>l.options.Count))
            {
                var site=line.options.FirstOrDefault(s=>!lines.Any(l=>l.target!=null && s.Conflicts(l.target)));
                if(site==null)return "Conflicting installation sites or incompatible implants · "+line.entry.Item.label+".";
                line.SetTarget(site,pawn);
            }
            return null;
        }

        // If a paired site is occupied, offer to swap the two assignments together.
        internal bool Select(Line line,InstallTarget site,bool apply)
        {
            var conflicts=lines.Where(l=>l!=line && site.Conflicts(l.target)).ToList();
            if(conflicts.Count>1 || conflicts.Any(l=>l.owned))return false;
            var other=conflicts.FirstOrDefault();
            if(other!=null)
            {
                var swap=other.options.FirstOrDefault(s=>!site.Conflicts(s) &&
                    !lines.Any(l=>l!=line && l!=other && s.Conflicts(l.target)));
                if(swap==null)return false;
                if(apply)other.SetTarget(swap,pawn);
            }
            if(apply)line.SetTarget(site,pawn);
            return true;
        }

        internal bool Valid(RogueRun run)
        {
            if(!run.Here || run.Hero!=pawn || run.TrialShopLocked || !run.ShoppingLists.Contains(list) ||
                Count==0 || Total>run.RP)return false;
            foreach(var line in lines)
            {
                var entry=line.entry;
                if(!entry.Available(entry.Item,entry.Material))return false;
                if(line.owned)
                {
                    if(!pawn.health.hediffSet.HasHediff(line.target.recipe.addsHediff,line.target.part))return false;
                    continue;
                }
                if(line.price<=0 || !line.target.Available(pawn,entry.Item) ||
                    lines.Any(l=>l!=line && line.target.Conflicts(l.target)))return false;
                if(!line.target.Displaced(pawn).SequenceEqual(line.displaced))return false;
            }
            return true;
        }
    }

    public sealed partial class RogueRun
    {
        internal bool BuyInstallOrder(InstallOrder order,out string report)
        {
            report="The order changed or is unavailable. Review it again. No RP spent.";
            int count=0,spent=0;
            var units=new List<Thing>();
            try
            {
                if(order==null || !order.Valid(this))return false;
                var pending=order.lines.Where(l=>!l.owned).ToList();
                // Generate and verify every unit before the first surgery, including modded stat values.
                foreach(var line in pending)
                {
                    var e=line.entry;
                    var unit=ShopCart.Make(e.Item,e.Material,e.quality);
                    units.Add(unit);
                    if(InstallTarget.Price((decimal)unit.MarketValue)!=line.price)return false;
                }
                foreach(var line in pending)
                {
                    // A modded worker can change anatomy or reject surgery. Never charge for a failed part.
                    var item=line.entry.Item;
                    if(!Here || TrialShopLocked || RP<line.price || !line.target.Available(hero,item) ||
                        !InstallUnit(item,units[count],line.target,line.price))break;
                    spent+=(int)line.price;
                    count++;
                }
            }
            catch(Exception ex)
            {
                Log.Warning("[Rim Rogue] Could not complete installation. "+ex);
            }
            finally { foreach(var unit in units)ReleaseUnit(unit); }
            report="Installed "+count+" of "+order.Count+" · "+spent+" RP spent.";
            if(count!=order.Count)report+=" Installation stopped. Review the remaining parts.";
            return count==order.Count;
        }
    }
}
