using InkBar;
using System;
using System.Collections.Generic;
using System.IO;
class FlowTest {
    static int checks;
    static void Assert(bool ok,string message){
        if(!ok)throw new Exception(message);
        checks++;Console.WriteLine("OK "+message);
    }
    static Dictionary<string,object> Day(string date,params string[] rows){
        return new Dictionary<string,object>{{"date",date},{"data",rows}};
    }
    static FlowSeries Sample(string key){
        var qt=new object[31];qt[30]="20260407103139";
        var d=new Dictionary<string,object>{
            {"data",new object[]{
                Day("20260407","0929 2 3 123","0930 1 2 10","0931 1 2 50","1030 1 2 100000000","1031 1 2 250000000","1032 1 2 550000000"),
                Day("20260403","0930 1 2 10","0931 1 2 30","1030 1 2 200000000","1031 1 2 200000000","1032 1 2 500000000","1033 1 999999999","1034 1 2 -1","1035 1 2 90","1500 1 2 1234000000")
            }},
            {"qt",new Dictionary<string,object>{{key,qt}}}
        };
        return FlowSeries.Read(new Dictionary<string,object>{{"data",new Dictionary<string,object>{{key,d}}}},key);
    }
    static void Main(){
        var sh=Sample("sh000002");var sz=Sample("sz399107");var both=FlowSeries.Merge(sh,sz);
        var today=new DateTime(2026,4,7,10,31,59);var prev=today.AddDays(-4);
        var p=both.Match(today);
        Assert(p.Current==500000000m&&p.Prior==400000000m&&p.Previous.Day==3,"sum cumulative amount on previous trading day");
        Assert(p.Change=="放量  1.00 亿   +25.00%","expansion");
        Assert(both.Match(today.AddMinutes(-1)).Change=="缩量  2.00 亿   -50.00%","contraction");
        Assert(both.Match(today.Date.AddMinutes(570)).Change.Contains("持平"),"flat");
        Assert(new FlowPair{Prior=0}.Change=="—","no denominator");
        Assert(!both.Points.ContainsKey(today.Date.AddMinutes(632)),"partial last minute");
        Assert(!both.Points.ContainsKey(prev.Date.AddMinutes(633)),"never use volume as amount");
        Assert(!both.Points.ContainsKey(prev.Date.AddMinutes(634))&&!both.Points.ContainsKey(prev.Date.AddMinutes(635)),"negative or decreasing cumulative point");
        Assert(both.Match(today.AddMinutes(3))==null&&both.Match(today.AddDays(1))==null,"stale dates and times");
        Assert(both.Match(today.Date.AddMinutes(565))==null,"auction");
        Assert(FlowSeries.Minute(today.Date.AddHours(12)).TimeOfDay==new TimeSpan(11,30,0),"lunch");
        Assert(FlowSeries.Minute(today.Date.AddHours(18)).TimeOfDay==new TimeSpan(15,0,0),"closing print");
        sz.Previous=sz.Previous.AddDays(-1);
        bool rejected=false;try{FlowSeries.Merge(sh,sz);}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"mismatched sessions");
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".txt");
        try{
            var h=new FlowHistory(file);
            h.Sample(prev.AddSeconds(-57),500000000);h.Sample(today,700000000);
            Assert(!h.Compare(both,today).All,"no unaligned sample");
            h.Sample(today.AddSeconds(-56),600000000);
            h=new FlowHistory(file);
            var all=h.Compare(both,today);
            Assert(all.All&&all.Prior==500000000&&all.Current==600000000&&all.Change.Contains("+20.00%"),"complete three-market sample on restart");
            Assert(h.Compare(both,today.AddMinutes(3))==null,"do not use stale samples");
            for(int i=1;i<=6;i++)h.Sample(today.AddDays(i).AddSeconds(-56),700000000);
            Assert(File.ReadAllLines(file).Length==5,"bounded retention");
        }finally{File.Delete(file);File.Delete(file+".tmp");}
        Console.WriteLine("ALL PASS "+checks);
    }
}
