using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using InkBar;
namespace InkBar {
internal sealed partial class Explorer {
    void VerifyReturn(bool ok,string name){
        if(!ok)throw new Exception(name+" "+marketMessage);
        Console.WriteLine("OK "+name);
    }
    void ClickZone(string key){
        Refresh();
        var area=buttons[key];
        var ev=new MouseEventArgs(MouseButtons.Left,1,area.Left+area.Width/2,area.Top+area.Height/2,0);
        OnMouseDown(ev);OnMouseUp(ev);
    }
    void Stroke(Keys key){var msg=new Message();ProcessCmdKey(ref msg,key);}
    void CapturePage(string name){
        using(var b=new Bitmap(Width,Height)){
            DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(name+".png");
        }
    }
    async Task Loaded(){
        for(int i=0;i<600&&(busyMarket||chart!=null);i++)await Task.Delay(60);
        if(chart!=null||busyMarket||page!=0&&U.QuoteAt=="")throw new Exception("data "+marketMessage);
    }
    internal async Task TestNavigation(){
        minuteTimer.Stop();sheet.marketAllowed=true;
        SetPage(1);await Loaded();ClickZone("tier2");await Loaded();
        ClickZone("sort4");ClickZone("sort4");ClickZone("next");
        VerifyReturn(offset==12&&rankHeld&&level2&&asc,"level 2 page 2");
        int idx=offset+groups.Skip(offset).Take(12).Select((b,i)=>new{b.Size,i}).OrderByDescending(x=>x.Size).First().i;
        var parent=groups[idx];var sectors=groups.Select(x=>x.Id).ToArray();
        ClickZone("row"+idx);await Loaded();
        VerifyReturn(board==parent&&page==3,"open members");
        ClickZone("sort5");ClickZone("sort5");
        if(rows.Count>12)ClickZone("next");
        int before=offset;
        var order=rows.Select(x=>x.Id).ToArray();
        var item=rows[before];
        ClickZone("row"+before);await Loaded();
        VerifyReturn(page==0&&current==item&&buttons.ContainsKey("back"),"chart back visible");
        VerifyReturn(period==3&&day!=null,"minute chart");
        ClickZone("p1");await Loaded();
        VerifyReturn(page==1&&kind==0&&groups.Count>0&&current==item,"stock related boards");
        SearchFor(groups[0].Name);string related=filter.Text;
        ClickZone("row0");ClickZone("back");
        VerifyReturn(page==1&&filter.Text==related&&current==item,"nested board search");
        Stroke(Keys.Escape);
        VerifyReturn(page==0&&current==item&&period==3&&day!=null,"nested return to minute");
        ClickZone("time0");await Loaded();VerifyReturn(bars.Count>1,"daily chart");Zoom(-10);Shift(-1);
        int oldSkip=skip,oldLimit=limit;CapturePage("return-chart");
        ClickZone("p2");await Loaded();
        CapturePage("return-market");
        Stroke(Keys.Alt|Keys.Left);
        VerifyReturn(page==0&&current==item&&period==0&&skip==oldSkip&&limit==oldLimit,"chart from market, scale and position");
        ClickZone("back");
        VerifyReturn(page==3&&current==null&&board==parent&&offset==before&&asc&&sortCol==5&&selectedRow==item.Id&&order.SequenceEqual(rows.Select(x=>x.Id)),"same members, sort, row");
        CapturePage("return-members");
        SearchFor(item.Code);ClickZone("row0");Stroke(Keys.Escape);
        VerifyReturn(page==3&&filter.Text==item.Code&&rows.Count==1&&chart==null,"Esc while chart loading restores search");
        await Task.Delay(350);
        VerifyReturn(page==3&&rows[0].Id==item.Id&&current==null,"cancelled response ignored");
        ClickZone("back");
        VerifyReturn(page==1&&offset==12&&rankHeld&&level2&&sortCol==4&&asc&&sectors.SequenceEqual(groups.Select(x=>x.Id))&&selectedRow==parent.Id,"boards exact snapshot");
        CapturePage("return-sectors");
        ClickZone("row"+idx);ClickZone("p1");
        VerifyReturn(page==1&&level2&&offset==12&&!CanReturn,"boards tab returns from loading members");
        ClickZone("p2");await Loaded();ClickZone("filter3");ClickZone("sort5");ClickZone("next");
        var prices=U.Prices;var first=rows[12];var initial=U.QuoteAt;
        Market(true);await Loaded();VerifyReturn(pendingRank!=null,"new snapshot waiting");
        ClickZone("row12");ClickZone("p2");await Loaded();ClickZone("back");
        OnMouseUp(new MouseEventArgs(MouseButtons.XButton1,1,70,70,0));
        VerifyReturn(page==2&&offset==12&&trend==3&&sortCol==5&&rankHeld&&rows[12].Id==first.Id&&U.Prices==prices&&U.QuoteAt==initial,"market snapshot across a second market visit");
        ClickZone("latestRank");VerifyReturn(!rankHeld&&offset==0&&U.Prices!=prices,"latest market restored");
        ClickZone("filter0");SearchFor("600519");ClickZone("row0");
        OnMouseUp(new MouseEventArgs(MouseButtons.Right,1,120,130,0));
        VerifyReturn(page==2&&filter.Text=="600519"&&rows.Count==1&&current==null,"right click returns to market search");
        ClickZone("p2");VerifyReturn(filter.Text=="600519","same tab preserves state");
        Stroke(Keys.Escape);VerifyReturn(page==1&&offset==12&&!CanReturn,"return to root");
        Stroke(Keys.Escape);VerifyReturn(IsDisposed,"Esc on root closes details");
        Console.WriteLine("ALL PASS");
    }
}}
class NavigationTest {
 [STAThread]static void Main(){
    System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
    var s=new Sheet(true);s.pref.percent=125;s.FitSheet();s.Opacity=0;
    s.Shown+=async delegate{
        var e=new Explorer(s);e.Opacity=0;e.Show(s);
        try{await e.TestNavigation();}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
        finally{if(!e.IsDisposed)e.Close();s.Close();}
    };Application.Run(s);
 }
}
