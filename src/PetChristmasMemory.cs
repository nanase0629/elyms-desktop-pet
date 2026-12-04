using System;
using System.Collections.Generic;
using System.Linq;

internal enum ChristmasPart { Together, Strand, Tree, Photo }
internal enum ChristmasStage { Off, Pull, Dress, Wait, Parked, Light, Portrait, Leave }

internal sealed partial class CompanionMemory
{
    public sealed class ChristmasPhoto {
        public string Id,Day,Jpeg;public int Color;
        public override string ToString(){return Day+"　·　"+ChristmasArt.ColorName(Color)+"灯串";}
    }
    internal event Action ChristmasPhotosChanged;
    public sealed class ChristmasBook {
        public string Run,LastLitDay;
        public int Stage,Part,Color,LastLitColor,InviteYear;
        public bool Invites=true;
        public List<ChristmasPhoto> Photos=new List<ChristmasPhoto>();
        internal ChristmasBook Copy(){
            var copy=(ChristmasBook)MemberwiseClone();
            copy.Photos=new List<ChristmasPhoto>(Photos??new List<ChristmasPhoto>());return copy;
        }
    }
    internal ChristmasBook Holiday {get{return journal.Christmas??(journal.Christmas=new ChristmasBook());}}
    internal bool HasChristmas {get{return (OwnedGear & PetGear.Christmas)!=0;}}
    internal bool SaveChristmas(Action<ChristmasBook> change){
        if(!CanEdit || !HasChristmas)return false;
        var old=Holiday;bool oldDirty=dirty;
        var next=old.Copy();change(next);
        journal.Christmas=next;dirty=true;
        if(Save()){
            if(next.Photos.Count!=old.Photos.Count && ChristmasPhotosChanged!=null)ChristmasPhotosChanged();
            return true;
        }
        journal.Christmas=old;dirty=oldDirty;return false;
    }
    internal bool CanInviteChristmas(DateTime local){
        return HasChristmas && Holiday.Invites && local.Month==12 && (local.Day==24 || local.Day==25) &&
            Holiday.InviteYear!=local.Year && Holiday.Stage==0 && Holiday.LastLitDay!=local.ToString("yyyy-MM-dd");
    }
    internal string ChristmasRecall(string text){
        if(!TrackTopics || !HasChristmas || String.IsNullOrEmpty(text) ||
            !System.Text.RegularExpressions.Regex.IsMatch(text,"圣诞|平安夜|点灯|点亮|灯色|灯串|小树|合影|拍立得|那张照"))return "";
        var book=Holiday;string facts="";
        if(!String.IsNullOrEmpty(book.LastLitDay))facts+="\n"+book.LastLitDay+" 鉴定师亲手点亮了"+ChristmasArt.ColorName(book.LastLitColor)+"的小树。";
        var photo=book.Photos.LastOrDefault();
        if(photo!=null)facts+="\n手记里的圣诞双格合影："+photo.Day+"，"+ChristmasArt.ColorName(photo.Color)+"色灯串。";
        if(book.Stage==(int)ChristmasStage.Parked || book.Stage==(int)ChristmasStage.Wait)facts+="\n小树的最后一盏灯还在等鉴定师来点。";
        return facts;
    }
}
