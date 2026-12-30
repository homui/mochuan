using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using InkBar;

namespace InkBar {
internal sealed partial class Explorer {
    void CheckHistory(bool ok,string description){
        if(!ok)throw new Exception(description+" "+reviewMessage);
        Console.WriteLine("OK "+description);
    }
    void HistoryClick(Point p){
        var ev=new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0);
        OnMouseMove(ev);OnMouseDown(ev);OnMouseUp(ev);
    }
    void ClickHistoryButton(string key){
        Refresh();var r=buttons[key];HistoryClick(new Point(r.Left+r.Width/2,r.Top+r.Height/2));
    }
    void HistoryKey(Keys key){var m=new Message();ProcessCmdKey(ref m,key);}
    async Task WaitHistory(){
        for(int i=0;i<600&&chart!=null;i++)await Task.Delay(60);
        CheckHistory(chart==null,"request finished");
    }
    void Screenshot(string f){
        OnMouseLeave(EventArgs.Empty);Refresh();
        using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(f+".png");}
    }
    Point AtBar(int fromEnd,bool volume){
        return new Point(P(20+(Math.Min(limit,bars.Count-skip)-fromEnd-.5)*545/Math.Min(limit,bars.Count-skip)),P(volume?447:310));
    }
    internal async Task RunHistory(){
        minuteSource=source=2;
        sheet.feeds.period=0;
        var sz=Personal.Search("002045",null).Single();
        var bj=Personal.Search("920092",null).Single();
        SetPage(0,sz);await WaitHistory();
        CheckHistory(bars.Count>120&&expanded&&CanReview,chartMessage+" daily");
        Zoom(-10);int w=Width;var original=bars;
        var expected=bars[bars.Count-2].Date;
        var prior=bars[bars.Count-3].Date;
        var reference=await Task.Run(()=>HistoryData.Recent(sz.Id,expected,1,CancellationToken.None));
        CheckHistory(reference!=null&&reference.Day.Date==expected,"Eastmoney exact date");
        HistoryClick(AtBar(1,false));await WaitHistory();
        CheckHistory(Reviewing&&!WantsTrades&&depthRequest==null&&!expanded&&review!=null&&review.Day.Date==expected,"candle to "+expected);
        var list=review.Day.Ticks;
        Console.WriteLine(review.Source+" "+review.Interval+" "+list.Count+" "+review.Day.Previous+" "+list.Last().Price+" "+list.Last().TotalAmount);
        CheckHistory(review.Interval==1&&review.Source=="腾讯"&&list.Count>=240&&list.Last().Time=="15:00"&&
           Math.Abs(list.Last().Price-reference.Day.Ticks.Last().Price)<0.001&&Math.Abs(review.Day.Previous-reference.Day.Previous)<0.001,"cross check prev close + closing price");
        Screenshot("historical");
        ClickHistoryButton("amountBars");
        CheckHistory(sheet.feeds.amountBars&&!sheet.feeds.candleAmountBars,"independent amount switch");
        HistoryKey(Keys.Left);await WaitHistory();
        CheckHistory(review.Day.Date==prior,"left key");
        ClickHistoryButton("reviewNext");
        CheckHistory(review.Day.Date==expected,"cached next day");
        var saved=review;
        TickLive(Session.Now);CheckHistory(chart==null&&review==saved&&depthRequest==null,"live updates excluded");
        HistoryKey(Keys.Escape);
        CheckHistory(!Reviewing&&period==0&&limit==55&&skip==0&&bars==original&&Width==w&&expanded,"Esc restores position and depth");
        Shift(-1);int old=skip;
        HistoryClick(AtBar(1,true));await WaitHistory();
        CheckHistory(review!=null&&review.Day.Date==bars[bars.Count-old-2].Date&&review.Interval==5&&review.Day.Ticks.Count==49&&review.Day.Ticks.Last().TotalAmount>0,"older volume clicked "+bars[bars.Count-old-2].Date);
        Screenshot("historical-five");
        ClickHistoryButton("back");
        CheckHistory(skip==old&&limit==55&&bars==original,"back to scrolled K");
        ReviewCandle(30);await WaitHistory();
        CheckHistory(review!=null&&review.Interval==15&&review.Day.Ticks.Count==17&&review.Day.Date==bars[30].Date,"older than five-minute coverage");
        Screenshot("historical-fifteen");
        HistoryKey(Keys.Right);HistoryKey(Keys.Right);
        OnMouseUp(new MouseEventArgs(MouseButtons.Right,1,35,100,0));
        await Task.Delay(350);
        CheckHistory(!Reviewing&&review==null&&chart==null&&skip==old&&bars==original,"cancel stale responses");
        ClickHistoryButton("time1");await WaitHistory();
        HistoryClick(AtBar(1,false));await WaitHistory();
        CheckHistory(review!=null&&review.Day.Date==bars[bars.Count-2].Date,"week close");
        ClickHistoryButton("back");ClickHistoryButton("time2");await WaitHistory();
        HistoryClick(AtBar(1,false));await WaitHistory();
        CheckHistory(review!=null&&review.Day.Date==bars[bars.Count-2].Date,"month close");
        ReviewCandle(0);await WaitHistory();
        CheckHistory(review==null&&reviewMessage.Contains("没有提供"),"unavailable never replaced with today");
        ClickHistoryButton("reviewLive");await WaitHistory();
        CheckHistory(!Reviewing&&expanded&&day!=null&&period==3,"live restored");
        ClickHistoryButton("time0");await WaitHistory();
        ReviewCandle(90);SetPage(0,bj);await WaitHistory();
        CheckHistory(!Reviewing&&current.Id==bj.Id&&review==null&&period==0,"switch stock while pending");
        ReviewCandle(bars.Count-2);await WaitHistory();
        CheckHistory(review!=null&&review.Day.Date==bars[bars.Count-2].Date&&review.Interval==1,"BJ exact date");
        Console.WriteLine("ALL PASS");
    }
}}
class HistoryTest {
    [STAThread]static void Main(){
        System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
        Application.EnableVisualStyles();
        var root=Path.Combine(Path.GetTempPath(),"HistoryTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var s=new Sheet(true);s.pref.top=false;s.pref.percent=100;s.FitSheet();s.Opacity=0;s.feedsFile=Path.Combine(root,"sources.json");
        s.Shown+=async delegate{
            var e=new Explorer(s);e.Opacity=0;e.Show(s);
            try{await e.RunHistory();}catch(Exception err){Console.WriteLine(err);Environment.ExitCode=1;}
            finally{e.Close();s.Close();}
        };
        try{Application.Run(s);}finally{Directory.Delete(root,true);}
    }
}
