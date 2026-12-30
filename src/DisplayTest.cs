using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using InkBar;
namespace InkBar {
internal sealed partial class Sheet {
    int checkedModes;
    void CheckDisplay(bool value,string text){
        if(!value)throw new Exception(text);
        Console.WriteLine("OK "+text);checkedModes++;
    }
    void CaptureNames(string name){
        Refresh();
        using(var bmp=new Bitmap(Width,Height)){
            DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));bmp.Save(name+".png");
        }
    }
    internal void TestModes(string root){
        feedsFile=Path.Combine(root,"sources.json");
        CheckDisplay(feeds.showDepth&&!pref.stockInitials,"fresh defaults");
        File.WriteAllText(feedsFile,"{\"format\":1,\"showDepth\":false,\"minutes\":2,\"market\":2}");
        LoadSources(feedsFile);
        CheckDisplay(feeds.showDepth&&feeds.minutes==2&&marketPaused,"upgrade without losing preferences");
        feeds.showDepth=false;SaveSources();LoadSources(feedsFile);
        CheckDisplay(!feeds.showDepth,"honor explicit collapse");
        var d=Personal.Load(MyPath);d.Groups[0].Title="观察名单";
        foreach(var code in new[]{"920092","600519","000001","600036","600900"})d.Groups[0].Rows.Add(Personal.Search(code,null).First());
        Personal.Save(d,MyPath);UsePersonal(d,0);
        var stock=view[0];
        CheckDisplay(ShortName(stock)=="汉鑫科技"&&stock.Matches("hxkj",Label(stock)),"default name + initials search");
        CheckDisplay(StockSpelling.Get("重庆银行")=="CQYH"&&StockSpelling.Get("长江电力")=="CJDL"&&StockSpelling.Get("平安银行")=="PAYH","multi-pronunciation");
        CheckDisplay(Personal.Search("HXKJ",null).Any(r=>r.Code=="920092"),"offline master data");
        hint="";CaptureNames("name-normal");
        var box=hits["spelling"];var e=new MouseEventArgs(MouseButtons.Left,1,box.X+box.Width/2,box.Y+box.Height/2,0);
        OnMouseDown(e);OnMouseUp(e);
        CheckDisplay(pref.stockInitials&&ShortName(stock)=="HXKJ"&&Label(stock)=="汉鑫科技"&&TabTitle(0)=="观察名单","toggle keeps original data and group names");
        CheckDisplay(!Tip("r:0").Contains("汉鑫科技"),"tooltip");
        hint="";CaptureNames("name-initials");
        var js=new JavaScriptSerializer();CheckDisplay(js.Deserialize<Prefs>(js.Serialize(pref)).stockInitials,"preference persisted");
        Message m=new Message();ProcessCmdKey(ref m,Keys.F2);CheckDisplay(pref.office&&ShortName(stock)=="HXKJ","independent F2");
        ProcessCmdKey(ref m,Keys.F2);Compact();var id=selectedId;
        ProcessCmdKey(ref m,Keys.F3);CheckDisplay(!pref.stockInitials&&selectedId==id,"F3 preserves mini selection");
        ProcessCmdKey(ref m,Keys.F3);Compact();search.Text="汉鑫";
        CheckDisplay(view.Count==1&&ShortName(view[0])=="HXKJ","original name search");
        search.Text="hxkj";CheckDisplay(view.Single().Id==stock.Id,"case insensitive");
        search.Clear();CheckDisplay(Personal.Load(MyPath).Groups[0].Rows[0].Name=="汉鑫科技","storage preserves full name");
        var noName=new Stock("0.920092",0);quotes.Items[noName.Id]=new Quote{Name="汉鑫科技"};
        CheckDisplay(ShortName(noName)=="HXKJ","online fallback");
        explorer=new Explorer(this);explorer.Opacity=0;explorer.Show(this);marketAllowed=false;
        universe.All.Rows.AddRange(view);explorer.SetPage(2);explorer.SearchFor("HXKJ");
        CheckDisplay(explorer.rows.Single().Id==stock.Id,"market search");
        explorer.Act("spelling");CheckDisplay(!pref.stockInitials,"market toggle");
        explorer.Close();explorer=null;
        SetProvider(2);CheckDisplay(provider==2&&feeds.Provider(MyPath)==2,"provider direct");
        SetProvider(0);CheckDisplay(!feeds.showDepth&&provider==0,"offline stops depth");
        Console.WriteLine("ALL PASS "+checkedModes);
    }
}}
class DisplayTest {
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        var root=Path.Combine(Path.GetTempPath(),"Display-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try{
            using(var s=new Sheet(true)){s.Opacity=0;s.pref.top=false;s.FitSheet();s.Show();s.TestModes(root);s.Close();}
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{Directory.Delete(root,true);}
    }
}
