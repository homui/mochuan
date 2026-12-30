using System;
using System.Linq;
using System.Threading;
using System.Drawing;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using InkBar;
namespace InkBar {
internal sealed partial class Explorer{
    int checks;
    void Check(bool value,string msg){checks++;if(!value)throw new Exception(msg+" "+marketMessage);}
    void Picture(string stem){
        using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));bmp.Save(stem+".png");}
    }
    List<string> Ids(){
        return (page==1?groups.Select(b=>b.Id):rows.Select(s=>s.Id)).ToList();
    }
    void TestOrder(){
        if(page==1){
            for(int i=1;i<groups.Count;i++)Check(!(groups[i].Rate>groups[i-1].Rate),"sector order");return;
        }
        decimal? last=null;bool missing=false;
        foreach(var s in rows){
            var q=ScreenQuote(s);
            Check(q==QuoteOf(s),"display matches sort");
            var metric=Quote.Metric(q,sortCol);
            if(!metric.HasValue){missing=true;continue;}
            Check(!missing&&(!last.HasValue||(asc?last<=metric:last>=metric)),"monotone metric "+sortCol);
            last=metric;
        }
    }
    async Task Wait(){
        int steps=0;
        while(busyMarket&&steps++<600)await Task.Delay(70);
        Console.WriteLine("Page "+page+" "+kind+" source "+U.Origin+" total "+Total+" valid "+U.Prices.Count+" "+U.QuoteAt+" "+marketMessage+" ms "+lastFullDuration);
        Check(!busyMarket&&U.QuoteAt!=""&&marketMessage=="","fetch");
    }
    void WheelDown(){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,130,250,-120));}
    async Task Walk(string name,bool live){
        var original=Ids();TestOrder();
        var sequence=original.Take(Count).ToList();var old=U.Prices;
        var oldFlow=U.Flow;string stamp=U.QuoteAt;
        int pages=(Total+11)/12;
        for(int n=1;n<pages;n++){
            WheelDown();Check(rankHeld&&offset==n*Count,"position");
            if(n==1&&live){
                Market(true);await Wait();Check(pendingRank!=null,"background pending");
                if(page==2)Picture("rank-held");
                var sample=new Result();
                foreach(string id in VisibleCodes())sample.Items[id]=new Quote{Price=1,Time=stamp.Substring(0,10)+" 15:59:59",Change=-90};
                RememberPreview(sample,1000);TestOrder();
            }
            Check(U.Flow==oldFlow&&U.Prices==old&&U.QuoteAt==stamp,"stable round");
            sequence.AddRange(Ids().Skip(offset).Take(Count));
        }
        Check(sequence.SequenceEqual(original)&&sequence.Distinct().Count()==sequence.Count,"no missing or repeated rows");
        for(int n=pages-1;n>0;n--)Shift(-1);
        Check(Ids().Take(12).SequenceEqual(original.Take(12))&&(pages==1||rankHeld),"back");
        Act("latestRank");Check(!rankHeld&&offset==0&&(!live||U.Prices!=old),"resume");
        TestOrder();Console.WriteLine(name+" pages "+pages+" unique "+sequence.Count);
    }
    internal async Task Exercise(){
        minuteTimer.Stop();Check(sheet.book==null,"without db");sheet.marketAllowed=true;SetPage(2);await Wait();
        Check(rows.Count>5000&&rows.Count(x=>x.Code.StartsWith("92"))>300,"market A shares");
        for(int k=0;k<100&&flowFetch!=null;k++)await Task.Delay(80);
        Check(U.Flow!=null&&U.Flow.Current>0&&U.Flow.Prior>0,"online comparison");
        Console.WriteLine("Flow "+U.QuoteAt+" "+U.All.Amount+" "+U.Flow.Date+" "+U.Flow.Current+" "+U.Flow.Previous+" "+U.Flow.Prior+" "+U.Flow.Change);
        var oldTop=rows[0];var deflate=new Result();
        deflate.Items[oldTop.Id]=new Quote{Price=1,Change=-80,Time=U.Date+" 17:30:00",Turnover=0,Amount=0};
        var oldData=U.Prices;RememberPreview(deflate,99);
        Check(rows[0].Id!=oldTop.Id&&U.Prices[oldTop.Id].Change==-80,"preview rerank");TestOrder();
        U.Prices=oldData;U.Recount();ListRows();Picture("all");
        await Walk("All stocks",true);
        Act("filter1");await Walk("Up",false);Check(rows.Count==U.All.Up,"filter count");Act("filter0");
        foreach(int sort in new[]{2,3,4,5}){
            Act("sort"+sort);TestOrder();WheelDown();Act("sort"+sort);Check(!rankHeld&&offset==0,"sort resets");TestOrder();
        }
        WheelDown();SearchFor("600519");Check(!rankHeld&&offset==0&&rows.Count==1,"search resets");SearchFor("gzmt");Check(rows.Any(x=>x.Code=="600519"),"pinyin");SearchFor("");
        SetPage(1);await Wait();Check(groups.Count>20,"sector");Picture("boards");await Walk("industries",true);
        var largest=groups.OrderByDescending(b=>b.Size).First();int i=groups.IndexOf(largest);Act("row"+i);await Wait();
        Check(page==3&&rows.Count>100,"members");Picture("members");await Walk("members",true);
        Act("back");await Wait();Act("tier2");await Wait();Check(groups.Count>=100,"secondary");
        Act("type2");await Wait();Check(groups.Count>100,"concept");await Walk("concept",false);
        Act("type3");await Wait();Check(groups.Count>20,"region");
        Act("type4");await Wait();Check(groups.Count>0,"styles");
        current=sheet.universe.Names["1.600519"];Act("type0");await Wait();Check(groups.Count>3,"related");Picture("related");
        Act("type2");SetPage(2);await Task.Delay(400);Check(page==2&&rows.Count>5000,"cancel and return");
        Console.WriteLine("ALL PASS "+checks);
    }
}}
class RankTest{
 [STAThread]static void Main(){
  System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
  var s=new Sheet(true);s.pref.percent=125;s.FitSheet();s.Opacity=0;
  s.Shown+=async delegate{
    var e=new Explorer(s);e.Opacity=0;e.Show(s);
    try{await e.Exercise();}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    finally{e.Close();s.Close();}
  };Application.Run(s);
 }
}
