using System;

[Flags]
internal enum PetGear { None=0, Call=2, Pixel=4, Collection=Call|Pixel, Christmas=8 }

internal sealed partial class CompanionMemory
{
    internal event Action WardrobeChanged;
    private const PetGear Catalog=PetGear.Collection|PetGear.Christmas;
    internal PetGear OwnedGear{get{return (PetGear)Wallet.OwnedStyles & Catalog;}}
    internal PetGear WornGear{get{return (PetGear)Wallet.WornStyles & OwnedGear;}}
    private static bool ValidPiece(PetGear item){return item==PetGear.Call || item==PetGear.Pixel || item==PetGear.Collection || item==PetGear.Christmas;}
    internal int GearPrice(PetGear items){
        return GearListPrice(items & ~OwnedGear);
    }
    internal static int GearListPrice(PetGear items){
        return ((items & PetGear.Call)!=0?120:0)+((items & PetGear.Pixel)!=0?180:0)+((items & PetGear.Christmas)!=0?240:0);
    }
    private bool SaveGear(Action<FonsBook> change){
        if(!SaveWallet(change))return false;
        var changed=WardrobeChanged;if(changed!=null)changed();return true;
    }
    internal bool BuyGear(PetGear items){
        if(!ValidPiece(items))return false;
        int cost=GearPrice(items);
        return cost>0 && Wallet.Balance>=cost && SaveGear(w=>{w.Balance-=cost;w.OwnedStyles|=(int)items;});
    }
    internal bool WearGear(PetGear items,bool wear){
        if(!ValidPiece(items) || (OwnedGear & items)!=items)return false;
        return SaveGear(w=>w.WornStyles=wear?w.WornStyles|(int)items:w.WornStyles & ~(int)items);
    }
    internal bool AllowCall(bool allow){
        return (OwnedGear & PetGear.Call)!=0 && SaveGear(w=>w.AutoCall=allow);
    }
}
