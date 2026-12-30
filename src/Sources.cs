using System;
using System.Text;
using System.IO;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Collections.Generic;
namespace InkBar {
internal sealed partial class SourceSettings {
    public int format=2;
    public bool showTrades=false,showDepth=true,showAuction=true,eastAuction=false,amountBars=false,candleAmountBars=false;
    public string lastProfile="";
    internal string Preferred(List<string> paths){
        if(!String.IsNullOrEmpty(activeBook)){
            foreach(var path in paths)if(Profile(path)==activeBook)return path;
            return null;
        }
        if(paths.Count==1)return paths[0];
        string found=null;
        foreach(var path in paths){
            if(Provider(path)==0)continue;
            if(lastProfile==Profile(path))return path;
            if(found==null)found=path;else found="";
        }
        return String.IsNullOrEmpty(found)?null:found;
    }
    public Dictionary<string,int> watch=new Dictionary<string,int>();
    public int candles=-1,minutes=-1,period=-1;
    public int market; // 0 disabled, 1 enabled, 2 paused
    internal static string DefaultPath {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"InkBar","sources.json");}
    }
    static string Profile(string db){
        if(String.IsNullOrWhiteSpace(db))return "";
        using(var hash=SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(db.ToUpperInvariant())));
    }
    internal int Provider(string db){
        int value;var key=Profile(db);
        return key!=""&&watch.TryGetValue(key,out value)&&(value==1||value==2)?value:0;
    }
    internal void Remember(string db,int provider){
        string key=Profile(db);if(key!=""&&(provider==1||provider==2)){watch[key]=provider;lastProfile=key;}
    }
    internal static SourceSettings Load(string file){
        try{
            if(file!=null&&File.Exists(file)&&new FileInfo(file).Length<65536){
                var item=new JavaScriptSerializer().Deserialize<SourceSettings>(File.ReadAllText(file));
                // Upgrade the former opt-in default once. Subsequent collapses are explicit preferences.
                if(item!=null&&item.format==1){item.showDepth=true;item.format=2;}
                if(item!=null&&item.format==2&&item.watch!=null&&item.candles>=-1&&item.candles<=3&&
                   item.minutes>=-1&&item.minutes<=2&&item.market>=0&&item.market<=2&&item.period>=-1&&item.period<=3)
                    return item;
            }
        }catch{}
        return new SourceSettings();
    }
    internal bool Save(string file){
        if(file==null)return true;
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this),Encoding.UTF8);
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            return true;
        }catch{
            try{File.Delete(temp);}catch{}
            return false;
        }
    }
}
internal sealed partial class Sheet {
    internal SourceSettings feeds;
    internal string feedsFile;
    void LoadSources(string file){
        feedsFile=file;feeds=SourceSettings.Load(file);
        marketAllowed=feeds.market!=0;marketPaused=feeds.market==2;
    }
    internal void SaveSources(){
        feeds.market=marketAllowed?(marketPaused?2:1):0;
        if(!feeds.Save(feedsFile))Flash("来源未能保存");
    }
    internal void ApplyProvider(int p){
        EndData();StopNet(true);provider=p;nextOnline=0;
        if(p==0){
            auctionBook.Clear();feeds=new SourceSettings{showDepth=false,showAuction=feeds.showAuction,amountBars=feeds.amountBars,activeBook=feeds.activeBook,personalGroup=feeds.personalGroup,locations=feeds.locations};marketAllowed=marketPaused=false;
            Flash("已清除来源，恢复离线");
        }else{
            feeds.Remember(DbPath,p);
            Flash("已记住"+ProviderName);
        }
        SaveSources();Refilter();Invalidate();
    }
    internal string SourceLabel {
        get {
            if(book==null)return String.IsNullOrEmpty(localError)?"读取设置…":"等待自选库";
            return provider==0?"启用行情":ProviderName;
        }
    }
    internal void RestoreProvider(){
        provider=feeds.Provider(DbPath);
        if(provider==0)return;
        nextOnline=0;
        if(!demo&&feeds.watch.Count>1){
            feeds.Remember(DbPath,provider);SaveSources();
        }
    }
    internal void ForgetMarket(){
        EndData();marketAllowed=marketPaused=false;universe=null;
        Flash("已关闭市场自动行情");SaveSources();Invalidate();
    }
}
internal sealed partial class Explorer {
    void RestoreChart(){
        var prefs=sheet.feeds;
        source=prefs.candles>0?prefs.candles:sheet.provider;
        minuteSource=prefs.minutes>0?prefs.minutes:sheet.provider!=0?sheet.provider:
                     source==1||source==2?source:0;
        period=PreferredPeriod();
    }
    int PreferredPeriod(){
        return sheet.feeds.period>=0?sheet.feeds.period:minuteSource!=0?3:0;
    }
    internal void PickSource(int choice){
        if(period==3){
            if(choice!=1&&choice!=2)return;
            minuteSource=choice;sheet.feeds.minutes=choice;
        }else{
            if(choice<1||choice>3)return;
            source=choice;sheet.feeds.candles=choice;
            if((choice==1||choice==2)&&sheet.feeds.minutes<1&&sheet.provider==0)
                minuteSource=choice;
        }
        sheet.feeds.period=period;sheet.SaveSources();
    }
}
}
namespace InkBar {
internal static class SearchHint {
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern System.IntPtr SendMessage(System.IntPtr h,int message,System.IntPtr w,string text);
    internal static void Set(System.Windows.Forms.TextBox box,string text){
        if(box.IsHandleCreated)SendMessage(box.Handle,0x1501,new System.IntPtr(1),text);
    }
    internal static void Bind(System.Windows.Forms.TextBox box,System.Func<string> text){
        box.HandleCreated+=delegate{Set(box,text());};Set(box,text());
    }
}
}
