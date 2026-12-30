using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using InkBar;
namespace InkBar {
internal sealed partial class Explorer {
    int checks;
    void Check(bool ok,string label){
        if(!ok)throw new Exception(label);
        checks++;Console.WriteLine("OK "+label);
    }
    MouseEventArgs MouseAt(string key){
        Refresh();var r=buttons[key];return new MouseEventArgs(MouseButtons.Left,1,r.Left+r.Width/2,r.Top+r.Height/2,0);
    }
    void ClickAt(string key){
        var mouse=MouseAt(key);OnMouseDown(mouse);OnMouseUp(mouse);
    }
    void SavePreview(string name){
        Refresh();
        using(var b=new Bitmap(Width,Height)){
            DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(name+".png");
        }
    }
    void AcceptTargets(){chooser.Controls.OfType<Button>().Single(b=>b.Text=="添加").PerformClick();}
    void MockStocks(){
        foreach(string code in new[]{"600519","000001","920092","600000","002594","300750","600036","000858","601318","600900","000333","000651","601398","600030","600276","000002"}){
            var s=Personal.Search(code,null).Single();U.All.Rows.Add(s);var i=U.All.Rows.Count;
            U.Prices[s.Id]=new Quote{Name=s.Name,Price=Decimal.Round(1300.56m/i,2),Change=9.91m-i,Turnover=i*1.3m,Amount=i*134070000m,Time="2026-12-30 10:30:00"};
        }
        U.QuoteAt="2026-12-30 10:30:00";U.Checked=DateTime.Now;U.Recount();ListRows();
    }
    internal void Exercise(){
        minuteTimer.Stop();sheet.marketAllowed=false;sheet.feeds.showDepth=false;
        string path=sheet.MyPath;
        SetPage(2);MockStocks();
        var evt=MouseAt("add0");OnMouseDown(evt);rows.Reverse();OnMouseUp(evt);
        Check(chooser==null&&!File.Exists(path),"reject reordered row during click");
        rows.Reverse();ClickAt("add0");var selected=adding.Id;rows.Reverse();
        Check(selected=="1.600519"&&adding.Name=="贵州茅台","stock identity captured");
        AcceptTargets();Check(chooser!=null&&!File.Exists(path),"no implicit group");
        choices.SetItemChecked(0,true);newTitle.Text="观察名单";AcceptTargets();
        var b=Book.Load(path);
        Check(b.Groups.Count==2&&b.Groups.All(g=>g.Rows.Single().Id==selected),"multi group + new group despite reorder");
        Check(sheet.book.Groups.Count==2&&sheet.view.Count==1&&sheet.IsMine&&page==2,"main list updated");
        rows.Reverse();ClickAt("add0");choices.SetItemChecked(0,false);
        Check(choices.GetItemChecked(0)&&already.Count==2,"existing memberships locked");
        newTitle.Text="观察名单";AcceptTargets();Check(chooser!=null&&feedback.Text.Contains("同名"),"duplicate group");
        newTitle.Text="取消测试";Message m=new Message();ProcessCmdKey(ref m,Keys.Escape);
        Check(chooser==null&&page==2&&Book.Load(path).Groups.Count==2,"escape discards");
        ClickAt("add1");choices.SetItemChecked(1,true);AcceptTargets();
        Check(sheet.group==0&&sheet.view.Count==1&&Book.Load(path).Groups[1].Rows.Count==2,"do not switch groups");
        savedNotice="";SavePreview("quick-market");
        ClickAt("next");Check(offset==12&&rankHeld,"pin page");
        var id=rows[12].Id;ClickAt("add12");choices.SetItemChecked(1,true);AcceptTargets();
        Check(offset==12&&rankHeld&&Book.Load(path).Groups[1].Rows.Last().Id==id,"page 2 retained");
        SetPage(3,null,new Board{Name="示例板块",Id="90.BK0001"});MockStocks();SearchFor("920092");
        ClickAt("add0");choices.SetItemChecked(0,true);newTitle.Text="北交所";AcceptTargets();
        Check(page==3&&filter.Text=="920092"&&rows.Single().Code=="920092"&&Book.Load(path).Groups[2].Rows.Single().Id=="0.920092","component search unchanged");
        ClickAt("row0");ClickAt("time3");ClickAt("favorite");
        Check(page==0&&period==3&&already.SetEquals(new[]{0,2}),"minute membership");
        choices.SetItemChecked(1,true);SavePreview("quick-groups");AcceptTargets();
        Check(chooser==null&&page==0&&period==3&&Book.Load(path).Groups.All(g=>g.Rows.Count(x=>x.Id=="0.920092")==1),"minute save + dedup");
        ClickAt("time0");limit=42;skip=5;ClickAt("favorite");
        newTitle.Text="日线跟踪";AcceptTargets();
        Check(period==0&&skip==5&&limit==42&&Book.Load(path).Groups[3].Title=="日线跟踪","K line position");
        ClickAt("back");Check(page==3&&filter.Text=="920092","history retained");
        sheet.book=new Book{FilePath=Path.Combine(Path.GetDirectoryName(path),"self_stock.db")};
        sheet.book.Groups.Add(new Group{Key="other",Title="其他来源"});sheet.group=0;sheet.provider=2;
        var external=sheet.book;
        var hk=Personal.Entry("116.00700","腾讯控股",0);SetPage(0,hk);ClickAt("favorite");choices.SetItemChecked(0,true);AcceptTargets();
        Check(sheet.book==external&&sheet.provider==2&&!File.Exists(sheet.DbPath)&&Book.Load(path).Groups[0].Rows.Last().Id==hk.Id,"external source untouched");
        ClickAt("favorite");newTitle.Text="冲突测试";var concurrent=Book.Load(path);
        concurrent.Groups[0].Title="新名称";Personal.Save(concurrent,path);File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(-5));AcceptTargets();
        Check(chooser!=null&&Book.Load(path).Groups[0].Title=="新名称"&&Book.Load(path).Groups.Count==4,"stale picker cannot overwrite");
        ClosePicker();Check(!Personal.CanAdd("90.BK0001")&&Personal.CanAdd("105.AAPL"),"only stock formats");
        Console.WriteLine("ALL PASS "+checks);
    }
}}
class QuickAddTest {
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        string root=Path.Combine(Path.GetTempPath(),"QuickAdd-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            using(var s=new Sheet(true)){
                s.feedsFile=Path.Combine(root,"sources.json");s.pref.top=false;s.Opacity=0;s.FitSheet();
                s.book=Book.Load(s.MyPath);s.Refilter();s.Show();
                using(var e=new Explorer(s)){e.Opacity=0;e.Show(s);e.Exercise();e.Close();}
                s.Close();
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{Directory.Delete(root,true);}
    }
}
