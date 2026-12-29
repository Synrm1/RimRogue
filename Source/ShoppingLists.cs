using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    // Templates remember the order, never a price or an actual item from a different world.
    internal sealed class ShoppingEntry : IExposable
    {
        internal string item, material;
        internal int quantity;
        internal QualityCategory quality;
        public void ExposeData()
        {
            Scribe_Values.Look(ref item,"item");
            Scribe_Values.Look(ref material,"material");
            Scribe_Values.Look(ref quantity,"quantity");
            Scribe_Values.Look(ref quality,"quality",QualityCategory.Normal);
        }

        internal ThingDef Item => DefDatabase<ThingDef>.GetNamedSilentFail(item);
        internal ThingDef Material => material==null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(material);

        internal bool Available(ThingDef def,ThingDef stuff) =>
            quantity>0 && def!=null && ShopCart.Listed(def) && (material==null || stuff!=null) &&
            def.MadeFromStuff==(stuff!=null) &&
            (stuff==null || GenStuff.AllowedStuffsFor(def,TechLevel.Archotech,false).Contains(stuff));

        internal string Description
        {
            get
            {
                var def=Item;
                string grade=def?.HasComp(typeof(CompQuality))==true ? " ("+quality.GetLabel()+")" : "";
                string stuff=material==null ? "" : (Material?.label??material)+" ";
                return stuff+(def?.label??item)+grade;
            }
        }
        internal string Summary => quantity+" × "+Description;
    }

    internal sealed class ShoppingList : IExposable
    {
        internal string name;
        internal List<ShoppingEntry> goods=new List<ShoppingEntry>();
        public void ExposeData()
        {
            Scribe_Values.Look(ref name,"name");
            Scribe_Collections.Look(ref goods,"goods",LookMode.Deep);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)goods??=new List<ShoppingEntry>();
        }

        internal bool Matches(string term) => term.Length==0 ||
            name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 ||
            goods.Any(g=>g.Description.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);

        internal static ShoppingList From(string name,ShopCart cart) => new ShoppingList{
            name=name,
            goods=cart.rows.Select(row=>new ShoppingEntry{
                item=row.item.defName,material=row.material?.defName,quality=row.quality,quantity=row.quantity
            }).ToList()
        };
    }

    public sealed partial class Wallet
    {
        internal HashSet<string> eventFavorites=new HashSet<string>();
        internal HashSet<string> favorites=new HashSet<string>();
        internal List<string> recentPurchases=new List<string>();
        internal List<ShoppingList> shoppingLists=new List<ShoppingList>();
        internal List<GeneList> geneLists=new List<GeneList>();

        private void SaveShopLists()
        {
            Scribe_Collections.Look(ref eventFavorites,"favoriteEvents",LookMode.Value);
            Scribe_Collections.Look(ref favorites,"favoriteItems",LookMode.Value);
            Scribe_Collections.Look(ref recentPurchases,"recentItems",LookMode.Value);
            Scribe_Collections.Look(ref shoppingLists,"shoppingLists",LookMode.Deep);
            Scribe_Collections.Look(ref geneLists,"geneLists",LookMode.Deep);
            if(Scribe.mode!=LoadSaveMode.PostLoadInit)return;
            eventFavorites??=new HashSet<string>();
            favorites??=new HashSet<string>();
            recentPurchases??=new List<string>();
            shoppingLists??=new List<ShoppingList>();
            shoppingLists.RemoveAll(l=>l==null || string.IsNullOrWhiteSpace(l.name) ||
                l.goods.NullOrEmpty() || l.goods.Any(g=>string.IsNullOrEmpty(g?.item)));
            geneLists??=new List<GeneList>();
            geneLists.RemoveAll(l=>l==null || string.IsNullOrWhiteSpace(l.name));
        }
    }

    public sealed partial class RogueRun
    {
        internal readonly ShopCart Cart=new ShopCart();
        internal HashSet<string> Favorites=>wallet.favorites;
        internal List<string> RecentPurchases=>wallet.recentPurchases;
        internal List<ShoppingList> ShoppingLists=>wallet.shoppingLists;

        private void RememberPurchase(ThingDef item)
        {
            var recent=RecentPurchases;
            recent.Remove(item.defName);
            recent.Insert(0,item.defName);
            if(recent.Count>20)recent.RemoveRange(20,recent.Count-20);
        }

        // Keep the exact unpurchased stacks in this run, including rolled variants and quality.
        private void SaveShopCart()
        {
            Scribe_Collections.Look(ref Cart.rows,"shopCart",LookMode.Deep);
            if(Scribe.mode!=LoadSaveMode.PostLoadInit)return;
            Cart.rows??=new List<CartRow>();
            Cart.rows.RemoveAll(r=>r?.item==null || r.stacks.NullOrEmpty() ||
                r.stacks.Any(t=>t==null || t.Destroyed || t.Spawned || t.stackCount<=0));
            foreach(var row in Cart.rows)row.Reprice();
        }
    }
}
