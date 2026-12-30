using System;
using System.Linq;
using System.Windows.Forms;
using InkBar;
namespace InkBar {
internal sealed partial class Sheet {
    internal static int checks;
    static void Check(bool ok,string test){if(!ok)throw new Exception(test);checks++;}
    string Ids(){return String.Join(",",view.Skip(first).Take(N).Select(s=>s.Id));}
    void FillTest(int step){
        quotes=new Result();
        foreach(var s in Active.Rows){
            var value=step%2==0?s.Index+1:8-s.Index;
            quotes.Items[s.Id]=new Quote{Price=value,Change=value,Turnover=value,Amount=value};
        }
        Refilter();
    }
    static Group TestGroup(string key,string order){
        var g=new Group{Title="Sample",Key=key};
        foreach(var c in order)g.Rows.Add(new Stock("1.60000"+c,g.Rows.Count){Name="Sample "+c});
        return g;
    }
    internal void RunPin(int col,int slots,int pos){
        Opacity=0;pref.slots=slots;pref.rows=3;pref.rotate=0;FitSheet();
        book=new Book();provider=2;
        book.Groups.Add(TestGroup("a","01234567"));book.Groups.Add(TestGroup("b","98"));
        FillTest(0);SortBy(col);
        selectedId=Active.Rows[pos].Id;Compact();
        var chosen=selectedId;var before=Ids();
        Check(before.Contains("1.60000"+pos),"selected on entry");
        for(int t=1;t<=20;t++){
            FillTest(t);
            Check(Ids()==before&&selectedId==chosen,"quote rank reversal");
            Check(quotes.Items[chosen].Price==(t%2==0?pos+1:8-pos),"price updated");
        }
        quotes.Items.Remove(chosen);Refilter();Check(Ids()==before,"partial response");
        StopNet(true);Refilter();Check(Ids()==before,"cleared");
        FillTest(1);Check(Ids()==before,"restored");
        SortBy(col);Check(Ids()==before,"sort while compact");
        Compact();Check(!pref.mini&&view.First().Index==7&&Ids().Contains(chosen),"expand ascending");
        FillTest(0);Check(view.First().Index==0,"table sorts live");
        Compact();Check(Ids().Contains(chosen),"reenter");
        var prior=Ids();MoveRows(first==0?1:-1);var manual=Ids();Check(manual!=prior,"navigate");
        FillTest(1);Check(Ids()==manual&&selectedId==view[first].Id,"manual pin");
        var old=view[first];book.Groups[0]=TestGroup("a","876543210");Refilter();
        Check(Ids()==manual&&view[first]!=old,"group reload by id");
        book.Groups[0]=TestGroup("a","9");Refilter();Check(Ids()=="1.600009","removed");
        ChangeGroup(1);Check(view.Count==2&&view.First().Code=="600009","new group");
        Mark(1);Isolate();Check(Ids()=="1.600008","only marked");
        FillTest(0);Check(Ids()=="1.600008","only marked pin");
        ClearMarks();Check(view.Count==2,"clear");
        book.Groups[1]=TestGroup("b","");Refilter();Check(Ids()==""&&selectedId=="","empty");
    }
}}
class MiniRegression {
    [STAThread]static int Main(){
        try {
            for(int col=2;col<=5;col++)for(int n=1;n<=4;n++)
                foreach(int pos in new[]{0,5,7})using(var s=new Sheet(true))s.RunPin(col,n,pos);
            Console.WriteLine("PASS "+Sheet.checks);return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}

