using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using InkBar;
namespace InkBar {
internal sealed partial class Explorer {
    int tests;
    void AssertDepth(bool ok,string name){
        if(!ok)throw new Exception(name);tests++;Console.WriteLine("OK "+name);
    }
    void PressDepth(string key){
        Refresh();var r=buttons[key];
        var e=new MouseEventArgs(MouseButtons.Left,1,r.X+r.Width/2,r.Y+r.Height/2,0);
        OnMouseDown(e);OnMouseUp(e);
    }
    void CaptureDepth(string name){
        Refresh();
        using(var b=new Bitmap(Width,Height)){
            DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(name+".png");
        }
    }
    async Task AwaitDepth(Func<bool> condition){
        for(int i=0;i<250&&!condition();i++)await Task.Delay(60);
        if(!condition())throw new Exception("timeout "+chartMessage+" "+DepthStatus(Session.Now));
    }
    internal async Task TestDepth(){
        var fields=Enumerable.Repeat("0",33).ToArray();fields[2]="600519";fields[30]="20261230100505";
        fields[9]="100.01";fields[10]="12";fields[11]="99.99";fields[12]="30";fields[17]="98";fields[18]="250";
        fields[19]="100.02";fields[20]="18";fields[27]="101.9";fields[28]="88";
        var sample=DepthSnapshot.Read("1.600519",fields);
        AssertDepth(sample.prices[4]==98&&sample.prices[5]==100.02m&&sample.lots[9]==88&&sample.Gap==0.01m,"best and fifth pairs");
        AssertDepth(!sample.prices[3].HasValue&&!sample.lots[3].HasValue&&sample.Total(0)=="292"&&sample.Total(5)=="106","empty levels not zero");
        fields[10]="-";AssertDepth(DepthSnapshot.Read("1.600519",fields).Total(0)=="—","missing size");
        AssertDepth(DepthSnapshot.Read("0.000001",fields)==null&&!DepthSnapshot.Supported("116.00700")&&!DepthSnapshot.Supported("1.000001"),"reject wrong ticker or non-mainland");
        var sh=Personal.Search("600519",null).Single();var sz=Personal.Search("000001",null).Single();var bj=Personal.Search("920092",null).Single();
        minuteSource=2;source=2;sheet.feeds.period=3;SetPage(0,sz);
        var compactWidth=P(660);
        AssertDepth(expanded&&sheet.feeds.showDepth,"default open");
        PressDepth("depth");AssertDepth(!expanded&&depthRequest==null,"immediate collapse");
        PressDepth("depth");await AwaitDepth(()=>depthQuote!=null&&day!=null&&trades!=null);
        AssertDepth(Width>compactWidth&&depthQuote.Depth.id==sz.Id&&depthQuote.Depth.prices.All(v=>v.HasValue),"live SZ five bids and asks");
        AssertDepth(SourceSettings.Load(sheet.feedsFile).showDepth,"persist opt-in");
        var initial=depthQuote;
        Console.WriteLine("SZ snapshot "+initial.Time+" "+initial.Depth.prices[0]+" "+initial.Depth.prices[5]);
        CaptureDepth("depth-minute");
        if(Session.Trading(Session.Now,true)){
            await AwaitDepth(()=>depthQuote.Time!=initial.Time);
            Console.WriteLine("SZ updated "+depthQuote.Time+" "+depthQuote.Depth.prices[0]+" "+depthQuote.Depth.prices[5]);
            AssertDepth(!AcceptDepth(initial,0),"refuse timestamp rollback");
        }
        SetPage(0,sh);AssertDepth(depthQuote==null&&DepthId==sh.Id&&!AcceptDepth(initial,0),"clear before switching ticker");
        PressDepth("time0");await AwaitDepth(()=>depthQuote!=null&&bars.Count>0&&trades!=null);
        AssertDepth(depthQuote.Depth.prices[0]<depthQuote.Depth.prices[5]&&period==0,"SH candles and depth");
        CaptureDepth("depth-day");
        SetPage(0,bj);await AwaitDepth(()=>depthQuote!=null);
        AssertDepth(depthQuote.Depth.id==bj.Id&&depthQuote.Depth.prices.Any(x=>x.HasValue),"BJ snapshot");
        PressDepth("depthRefresh");PressDepth("p2");
        AssertDepth(depthRequest==null&&depthQuote==null&&Width==compactWidth,"cancel when leaving");
        PressDepth("back");await AwaitDepth(()=>depthQuote!=null);
        AssertDepth(expanded&&DepthId==bj.Id,"reopen latest on back");
        var gg=Personal.Search("002045",null).Single();
        sheet.feeds.period=3;SetPage(0,gg);
        if(period!=3)PressDepth("time3");
        AssertDepth(!tapeOpen&&expanded&&WantsTrades&&trades==null,"default preview, clear old data");
        await AwaitDepth(()=>depthQuote!=null&&day!=null&&trades!=null&&trades.Rows.Count>=4);
        AssertDepth(trades.Symbol==gg.Id&&trades.Rows.Count<=12,"compact SZ 002045");
        var first=trades;
        foreach(var r in first.Rows.Skip(first.Rows.Count-4))Console.WriteLine(r.Time+" "+r.Price+" "+r.Lots+" "+r.Direction);
        CaptureDepth("time-sales");
        if(Session.Trading(Session.Now,true)){
            await AwaitDepth(()=>trades!=first);
            AssertDepth(String.CompareOrdinal(trades.Last,first.Last)>=0,"preview timer "+trades.Last);
        }
        PressDepth("tapePreview");await AwaitDepth(()=>trades.Rows.Count>12);
        PressDepth("tapeSell");
        AssertDepth(tapeOpen&&tradeRows.All(x=>x.Side==1)&&trades.Rows.Count>12,"expand, filter separately");
        PressDepth("tapeFold");
        AssertDepth(!tapeOpen&&expanded&&WantsTrades&&trades!=null,"retain preview on fold");
        PressDepth("depthRefresh");await AwaitDepth(()=>trades.Rows.Count<=12);
        PressDepth("foldDepth");
        AssertDepth(!WantsTrades&&tradeRequest==null&&trades==null,"both folded, no polling");
        PressDepth("depth");PressDepth("tapePreview");
        await AwaitDepth(()=>trades!=null&&trades.Rows.Count>12);
        PressDepth("tapePreview");SetPage(0,bj);
        await AwaitDepth(()=>depthQuote!=null&&trades!=null);
        AssertDepth(!tapeOpen&&trades.Symbol==bj.Id,"switch while fetching, BJ preview");
        minuteTimer.Stop();await AwaitDepth(()=>depthRequest==null&&tradeRequest==null);
        var ms=liveClock.ElapsedMilliseconds;
        TickDepth(ms+5000,new DateTime(2026,12,30,12,0,0));
        AssertDepth(depthRequest==null&&DepthStatus(new DateTime(2026,12,30,12,0,0)).Contains("休市"),"no lunch polling");
        var batch=await Task.Run(()=>Feed.Fetch(new[]{sh.Id,bj.Id,sz.Id},2,CancellationToken.None,250,bj.Id));
        AssertDepth(batch.Items[bj.Id].Depth!=null&&batch.Items[sz.Id].Depth==null&&batch.Items[sh.Id].Depth==null,"bulk only decodes focused stock");
        SharedDepth(batch.Items[bj.Id]);
        AssertDepth(depthQuote==batch.Items[bj.Id],"reuse watchlist snapshot");
        PressDepth("foldDepth");
        AssertDepth(Width==compactWidth&&depthRequest==null&&depthQuote==null&&!SourceSettings.Load(sheet.feedsFile).showDepth,"collapse and persist");
        sheet.ApplyProvider(0);AssertDepth(!sheet.feeds.showDepth,"offline resets consent");
        Console.WriteLine("ALL PASS "+tests);
    }
}}
class DepthTest {
    [STAThread]static void Main(){
        System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
        Application.EnableVisualStyles();
        var root=Path.Combine(Path.GetTempPath(),"DepthTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var s=new Sheet(true);s.pref.top=false;s.pref.percent=100;s.FitSheet();s.Opacity=0;s.feedsFile=Path.Combine(root,"sources.json");
        s.Shown+=async delegate{
            var e=new Explorer(s);e.Opacity=0;e.Show(s);
            try{await e.TestDepth();}catch(Exception err){Console.WriteLine(err);Environment.ExitCode=1;}
            finally{e.Close();s.Close();}
        };
        try{Application.Run(s);}finally{Directory.Delete(root,true);}
    }
}
