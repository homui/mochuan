using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;
using InkBar;
namespace InkBar {
internal sealed partial class Explorer {
    int assertions;
    void CheckTrade(bool value,string name){
        if(!value)throw new Exception(name+" "+tradeError);
        assertions++;Console.WriteLine("OK "+name);
    }
    void PressTrade(string key){
        Refresh();var r=buttons[key];var ev=new MouseEventArgs(MouseButtons.Left,1,r.Left+r.Width/2,r.Top+r.Height/2,0);
        OnMouseDown(ev);OnMouseUp(ev);
    }
    async Task WaitTrade(Func<bool> ok){
        for(int i=0;i<320&&!ok();i++)await Task.Delay(60);
        if(!ok())throw new Exception("timed out: "+tradeError+" "+chartMessage);
    }
    void SaveTrade(string name){
        Refresh();using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(name+".png");}
    }
    TradeTape Example(params string[] values){
        var root=new Dictionary<string,object>{{"rc",0},{"data",new Dictionary<string,object>{{"code","000001"},{"market",0},{"details",values}}}};
        return TradeTape.Parse("0.000001","2026-01-05",root);
    }
    internal async Task RunTrades(){
        string a="09:30:00,12.31,96,3,2",b="09:30:03,12.30,14,1,1",c="09:30:06,12.31,11,0,0";
        CheckTrade(TradePrint.Parse("10:00:03,12.00,1,1,-").Direction=="未明","no invented buy/sell flag");
        var first=Example("09:15:00,12.31,6,0,4","09:25:00,12.30,500,15,2",a,b,b);
        CheckTrade(first.Rows.Count==4&&first.Rows[0].Direction=="竞价"&&TradePrint.Parse("14:58:00,12.31,12,9,4")==null,"auction indications excluded");
        CheckTrade(first.Rows[1].Direction=="主动买入"&&first.Rows[2].Direction=="主动卖出"&&first.Rows[1].Lots==96&&first.Rows[1].Count==3,"side, lots, count");
        var tail=Example(a,b,b,c);var joined=TradeTape.Merge(first,tail);
        CheckTrade(joined.Rows.Count==5&&joined.Rows[2].Time==joined.Rows[3].Time&&joined.Rows[4].Count==0&&joined.Rows[4].Direction=="中性","duplicates preserved, no missing count inferred");
        CheckTrade(TradeTape.Merge(joined,tail).Rows.Count==5,"rolling overlap idempotent");
        CheckTrade(TradeTape.Merge(joined,Example("09:33:00,13,1,1,2"))==null,"gap requires resync");
        try{TradeTape.Merge(joined,Example(a,b));throw new Exception("accepted older data");}catch(InvalidDataException){CheckTrade(true,"reject out of order");}
        sheet.feeds.showDepth=false;sheet.feeds.period=3;source=minuteSource=2;
        var sz=Personal.Search("000001",null).Single();var sh=Personal.Search("600519",null).Single();var bj=Personal.Search("920092",null).Single();
        SetPage(0,sz);int baseWidth=Width;
        CheckTrade(!tapeOpen&&tradeRequest==null,"opt in");
        PressTrade("tape");await WaitTrade(()=>tradeRequest==null&&day!=null);
        CheckTrade(tapeOpen&&Width>baseWidth&&trades!=null&&trades.Rows.Count>0,"live SZ");
        CheckTrade(trades.Symbol==sz.Id&&trades.Day!=""&&SourceSettings.Load(sheet.feedsFile).showTrades,"code, date + saved preference");
        Console.WriteLine(trades.Day+" "+trades.Last+" records "+tradeRows.Count);
        SaveTrade("trades-minute");
        PressTrade("tapeBuy");CheckTrade(tradeRows.All(r=>r.Side==2),"buy");
        PressTrade("tapeSell");CheckTrade(tradeRows.All(r=>r.Side==1),"sell");
        PressTrade("tapeOne");CheckTrade(tradeRows.All(r=>r.Count==1),"single");
        PressTrade("tapeAll");PressTrade("tapeOlder");
        var held=tradeRows;var live=trades;
        CheckTrade(tradeOffset==TradeCount,"page 2");
        PressTrade("tapeRefresh");await WaitTrade(()=>tradeRequest==null);
        CheckTrade(tradeOffset==0&&trades!=live,"refresh");
        int limitBefore=limit;
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,P(TradeX+44),P(175),-120));
        held=tradeRows;live=trades;
        if(Session.Trading(Session.Now,true))await WaitTrade(()=>trades!=live);
        CheckTrade(held==tradeRows&&tradeOffset==TradeCount&&limitBefore==limit,"history stays pinned on refresh");
        PressTrade("tapeLive");CheckTrade(tradeOffset==0&&tradeRows[0].Time==trades.Last,"latest");
        PressTrade("depth");await WaitTrade(()=>depthQuote!=null);
        CheckTrade(expanded&&tapeOpen&&Width==P(1210),"both panels");
        PressTrade("time0");await WaitTrade(()=>bars.Count>0);
        CheckTrade(period==0&&tapeOpen&&trades.Symbol==sz.Id,"day K");
        SaveTrade("trades-both");
        PressTrade("foldDepth");CheckTrade(!expanded&&tapeOpen&&Width==P(982),"independent controls");
        SetPage(0,sh);CheckTrade(trades==null&&!UpdateTrades(live),"clear on switch + reject wrong ticker");
        await WaitTrade(()=>tradeRequest==null);CheckTrade(trades!=null&&trades.Symbol==sh.Id&&tradeRows.Count>0,"live SH");
        SetPage(0,bj);await WaitTrade(()=>tradeRequest==null);
        CheckTrade(trades!=null&&trades.Symbol==bj.Id&&tradeRows.Count>0,"live BJ");
        PressTrade("tapeRefresh");PressTrade("p2");
        CheckTrade(tradeRequest==null&&trades==null&&!tapeOpen&&Width==baseWidth,"cancel and restore size");
        PressTrade("back");await WaitTrade(()=>trades!=null);
        CheckTrade(tapeOpen&&trades.Symbol==bj.Id,"restore");
        minuteTimer.Stop();TickTrades(liveClock.ElapsedMilliseconds+5000,new DateTime(2026,12,30,12,0,0));
        CheckTrade(tradeRequest==null,"no lunch requests");
        PressTrade("tapeFold");CheckTrade(!tapeOpen&&Width==baseWidth&&!SourceSettings.Load(sheet.feedsFile).showTrades,"persist collapse");
        sheet.feeds.showTrades=true;sheet.ApplyProvider(0);CheckTrade(!sheet.feeds.showTrades,"offline resets");
        Console.WriteLine("ALL PASS "+assertions);
    }
}}
class TradesTest {
    [STAThread]static void Main(){
        System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
        Application.EnableVisualStyles();
        var root=Path.Combine(Path.GetTempPath(),"InkBarTape-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var s=new Sheet(true);s.pref.top=false;s.pref.percent=100;s.FitSheet();s.Opacity=0;s.feedsFile=Path.Combine(root,"sources.json");
        s.Shown+=async delegate{
            var e=new Explorer(s);e.Opacity=0;e.Show(s);
            try{await e.RunTrades();}catch(Exception err){Console.WriteLine(err);Environment.ExitCode=1;}
            finally{e.Close();s.Close();}
        };
        try{Application.Run(s);}finally{Directory.Delete(root,true);}
    }
}
