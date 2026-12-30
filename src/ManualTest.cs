using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;
using InkBar;

class ManualTest {
    static int checks;
    static void Check(bool value,string message){
        if(!value)throw new Exception(message);
        checks++;
    }
    static void Boot(Sheet s,List<string> paths){
        s.discoverBooks=delegate{return paths;};
        s.Reload(true);
        for(int i=0;i<250&&s.book==null;i++){Application.DoEvents();System.Threading.Thread.Sleep(10);}
        Check(s.IsMine,"actual reload");
    }
    static void Picture(Form f,string name){
        Application.DoEvents();
        using(var b=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Add(ManualEditor editor,string q,string code){
        editor.query.Text=q;
        Check(editor.results.Items.Count>0&&((Stock)editor.results.Items[0]).Code==code,"lookup "+q);
        editor.AddStock();
    }
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        var root=Path.Combine(Path.GetTempPath(),"InkBarTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string feeds=Path.Combine(root,"sources.json"),east=Path.Combine(root,"self_stock.db"),ths=Path.Combine(root,"ths");
            var none=new List<string>();var both=new List<string>{east,ths};
            using(var s=new Sheet(true)){
                s.feedsFile=feeds;s.Opacity=0;s.pref.top=false;s.FitSheet();s.Show();
                string path=s.DefaultBook(none);
                Check(path==s.MyPath&&TongHua.Present(path)&&!File.Exists(path),"no clients");
                Check(s.DefaultBook(new List<string>{east})==east&&s.DefaultBook(new List<string>{ths})==ths&&s.DefaultBook(both)==null,"existing clients");
                Boot(s,none);
                Check(s.IsMine&&s.book.Groups.Count==1&&s.view.Count==0,"first launch");
                Picture(s,"manual-empty");
                var draft=Book.Load(path);
                using(var e=new ManualEditor(s,draft,0,false)){
                    e.Opacity=0;e.Show();Application.DoEvents();
                    Add(e,"贵州茅台","600519");e.AddStock();
                    Check(e.members.Items.Count==1&&s.view.Count==0,"dedup and isolate");
                    e.BeginName(false);e.titleBox.Text="  ";e.CommitName();Check(e.titleBox.Visible,"blank title");
                    e.titleBox.Text="自选股";e.CommitName();Check(e.titleBox.Visible,"duplicate title");
                    e.titleBox.Text="示例分组";e.CommitName();
                    Check(e.SelectedGroup==1&&e.members.Items.Count==0,"create");
                    Add(e,"GZMT","600519");Add(e,"000001","000001");Add(e,"920092","920092");
                    Check(draft.Groups[1].Rows[2].Id=="0.920092","BJ");
                    e.MoveStock(-1);Check(draft.Groups[1].Rows[1].Name=="汉鑫科技","move");
                    e.RemoveStock();Check(e.members.Items.Count==2,"drop stock");
                    Add(e,"汉鑫科技","920092");
                    e.BeginName(true);e.titleBox.Text="观察名单";e.CommitName();Check(draft.Groups[1].Title=="观察名单","rename");
                    e.query.Text="银行";e.query.SelectionStart=2;e.results.SelectedIndex=1;
                    Picture(e,"manual");
                    e.SaveChanges();Check(e.DialogResult==DialogResult.OK,"save");
                    s.UsePersonal(draft,1);Check(s.view.Count==3&&s.TabTitle(1)=="观察名单","apply");
                    s.ApplyProvider(2);
                }
                Check(s.DefaultBook(both)==path&&s.feeds.locations.Count==0,"manual wins when explicitly selected");
                s.feeds.SelectBook(east);Check(s.DefaultBook(both)==east,"east");
                s.feeds.SelectBook(ths);Check(s.DefaultBook(both)==ths,"ths");
                Check(s.DefaultBook(none)==path,"missing client fallback");
                using(var e=new ManualEditor(s,Book.Load(path),1,false)){
                    e.Opacity=0;e.Show();
                    e.Controls.OfType<Button>().Single(button=>button.Text=="删除组").PerformClick();
                    Check(e.groups.Items.Count==1,"one click group removal");
                    var key=typeof(ManualEditor).GetMethod("ProcessCmdKey",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    key.Invoke(e,new object[]{new Message(),Keys.Control|Keys.Z});
                    Check(e.groups.Items.Count==2&&e.groups.Text=="观察名单"&&e.members.Items.Cast<Stock>().Select(x=>x.Code).SequenceEqual(new[]{"600519","000001","920092"}),"undo restores group and row order");
                    e.DropGroup();e.DropGroup();Check(e.groups.Items.Count==1,"protect last");
                    e.DialogResult=DialogResult.Cancel;e.Close();
                }
                s.Close();
            }
            using(var s=new Sheet(true)){
                s.feedsFile=feeds;s.feeds=SourceSettings.Load(feeds);s.FitSheet();
                var path=s.DefaultBook(both);Check(path==s.MyPath,"remember path");
                Boot(s,both);Check(s.group==1,"active group after restart");
                Check(s.provider==2&&s.feeds.Provider(east)==0,"provider separate");
                Check(s.book.Groups.Count==2&&s.book.Groups[1].Rows.Count==3,"restart and cancel");
                s.ChangeGroup(0);s.ChangeGroup(1);Check(s.view[0].Id=="1.600519"&&s.view[1].Id=="0.000001"&&s.view[2].Name=="汉鑫科技","names and order");
                Check(Personal.Search("920999 测试名称",null).Single().Name=="测试名称"&&Personal.Search("wrongcode",null).Count==0,"manual fallback");
                var old=File.ReadAllText(path);
                s.book.Groups.RemoveAt(1);Personal.Save(s.book,path);
                Check(File.ReadAllText(path+".bak")==old,"backup");
                Personal.Save(s.book,path);Check(Book.Load(path).Groups.Count==1,"multiple saves");
                File.WriteAllText(path,"invalid");File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddMinutes(-1));
                try{Personal.Save(s.book,path);throw new Exception("overwrite");}catch(IOException){}
                try{Book.Load(path);throw new Exception("corrupt accepted");}catch(IOException){}
                Check(File.ReadAllText(path)=="invalid","corrupt protected");
                try{Personal.Save(s.book,east);throw new Exception("wrote external");}catch(InvalidDataException){}
            }
            Console.WriteLine("Personal watchlist PASS: "+checks);return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{Directory.Delete(root,true);}
    }
}
