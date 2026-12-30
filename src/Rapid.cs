using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;

namespace InkBar {
internal partial class Universe {
    // A complete round is built off the UI thread. Only a validated snapshot replaces the ranking.
    internal sealed class Snapshot {
        internal Universe data;
        internal int batches;
    }
    static readonly SemaphoreSlim lanes=new SemaphoreSlim(2);
    static async Task<Result> FetchPart(string[] ids,CancellationToken token){
        await lanes.WaitAsync(token).ConfigureAwait(false);
        try{
            return await Task.Run(()=>Feed.Fetch(ids,2,token,300),token).ConfigureAwait(false);
        }finally{lanes.Release();}
    }
    internal async Task<Snapshot> Scan(string[] ids,Action<int,Result> progress,CancellationToken token,IProgress<Result> collect=null){
        var merged=new Result();
        var running=new List<Task<Result>>();
        int completed=0,batches=0;
        var pace=Stopwatch.StartNew();
        long nextStart=0;
        Task<Result> priority=null;
        using(var linked=CancellationTokenSource.CreateLinkedTokenSource(token)){
            var ct=linked.Token;
            try{
                for(int offset=0;offset<ids.Length||running.Count!=0;){
                    ct.ThrowIfCancellationRequested();
                    if(offset<ids.Length&&running.Count<2){
                        var batch=ids.Skip(offset).Take(300).ToArray();
                        // Space launches rather than delaying delivery of already completed work.
                        int wait=(int)(nextStart-pace.ElapsedMilliseconds);
                        if(wait>0&&running.Count!=0){
                            await Task.WhenAny(running[0],Task.Delay(wait,ct)).ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();
                            if(!running[0].IsCompleted)continue;
                        }else{
                            if(wait>0)await Task.Delay(wait,ct).ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();
                            nextStart=pace.ElapsedMilliseconds+55;
                            var task=FetchPart(batch,ct);
                            if(batches==0)priority=task;
                            running.Add(task);offset+=batch.Length;batches++;
                            continue;
                        }
                    }
                    if(running.Count==0)break;
                    var ready=await Task.WhenAny(running).ConfigureAwait(false);running.Remove(ready);
                    var r=await ready.ConfigureAwait(false);
                    if(r.Failed!=0||r.Items.Count==0)throw new IOException("行情批次不完整");
                    if(collect!=null)collect.Report(r);
                    foreach(var pair in r.Items)merged.Items[pair.Key]=pair.Value;
                    completed+=r.Items.Count;
                    if(progress!=null)progress(completed,ready==priority?r:null);
                }
            }finally{
                linked.Cancel();
                if(running.Count>0)try{Task.WaitAll(running.ToArray());}catch{}
            }
        }
        token.ThrowIfCancellationRequested();
        if(merged.Items.Count<All.Rows.Count*0.9)throw new InvalidDataException();
        var next=new Universe{All=new Board{Rows=All.Rows,Name=All.Name,Id=All.Id},Names=Names,Date=Date,QuoteAt=QuoteAt,CatalogAt=CatalogAt};
        merged.GuardOrder(Prices);
        merged.GuardOrder(Indexes);
        next.Apply(merged);
        return new Snapshot{data=next,batches=batches};
    }
    internal void Accept(Snapshot result){
        var next=result.data;
        // A live page refresh may finish after the background scan read the previous round.
        var r=new Result{Items=next.Prices};
        if(r.GuardOrder(Prices))next.Recount();
        new Result{Items=next.Indexes}.GuardOrder(Indexes);
        Prices=next.Prices;Indexes=next.Indexes;Date=next.Date;Checked=next.Checked;QuoteAt=next.QuoteAt;
        Flow=next.Flow;Incomplete=next.Incomplete;
        Origin=next.Origin;Boards=next.Boards;Names=next.Names;All=next.All;CatalogAt=next.CatalogAt;
    }
}
internal sealed partial class Explorer {
    CancellationTokenSource localFetch,quoteFetch;
    long visibleDue,quoteDue,visibleChangedAt,lastPreview;
    string pageKey="",quoteKey="";
    readonly Dictionary<string,string> paintedRows=new Dictionary<string,string>();
    internal bool rankHeld,level2;
    Universe.Snapshot pendingRank;
    void HoldRank(){
        if(rankHeld)return;
        rankHeld=true;StopVisible();
    }
    void ReleaseRank(){
        rankHeld=false;
        if(pendingRank!=null){U.Accept(pendingRank);pendingRank=null;}
    }
    void RestartRank(){
        ReleaseRank();offset=0;hot=selectedRow="";ListRows();
    }
    internal void PublishRank(Universe.Snapshot next){
        if(rankHeld){
            if(pendingRank==null||String.CompareOrdinal(next.data.QuoteAt,pendingRank.data.QuoteAt)>=0)pendingRank=next;
            Invalidate();return;
        }
        U.Accept(next);ListRows();
    }
    Quote single;
    int visibleFailures,quoteFailures;
    internal int previewCount,scanCount,quoteCount,minuteCount;
    internal long lastFullDuration;
    static bool Valid(Quote q){return q!=null&&q.Price.HasValue&&q.Change.HasValue&&q.Time!=null&&q.Time.Length==19;}
    static Quote Newer(Quote a,Quote b){
        if(!Valid(b))return a;
        return !Valid(a)||String.CompareOrdinal(b.Time,a.Time)>0?b:a;
    }
    static Quote NewerFocus(Quote a,Quote b){
        if(b==null||b.Time==null||b.Time.Length!=19||(!Valid(b)&&b.AuctionPrice<=0&&b.PreviousPrice<=0))return a;
        return a==null||String.CompareOrdinal(b.Time,a.Time)>0?b:a;
    }
    Quote FocusQuote(){
        if(current==null)return null;
        Quote q=sheet.provider==minuteSource?sheet.Q(current):null;
        if(minuteSource==2&&DepthId==current.Id)q=NewerFocus(q,depthQuote);
        return NewerFocus(q,quoteKey==minuteSource+"|"+current.Id?single:null);
    }
    internal void StopFocus(){
        if(quoteFetch!=null){var old=quoteFetch;quoteFetch=null;old.Cancel();}
        single=null;quoteKey="";quoteDue=0;quoteFailures=0;
    }
    internal void StopVisible(){
        if(localFetch!=null){var old=localFetch;localFetch=null;old.Cancel();}
        pageKey="";visibleDue=0;visibleFailures=0;lastPreview=0;
    }
    internal string[] VisibleCodes(){
        if(page!=2&&page!=3)return new string[0];
        return rows.Skip(offset).Take(Count).Select(s=>s.Id).ToArray();
    }
    internal void RememberPreview(Result data,long now){
        if(rankHeld||U==null||U.Prices.Count==0)return;
        sheet.auctionBook.Collect(2,data,Session.Now);
        // Publish the prices and their new positions together on the UI thread.
        // Replace dictionaries instead of mutating ones that a scan might still read.
        var prices=new Dictionary<string,Quote>(U.Prices);
        var indices=new Dictionary<string,Quote>(U.Indexes);
        bool changed=false;
        foreach(var id in VisibleCodes().Concat(Universe.IndexCodes)){
            Quote q,prior;
            if(!data.Items.TryGetValue(id,out q)||!Valid(q)||!q.Time.StartsWith(U.Date))continue;
            bool index=Universe.IndexCodes.Contains(id);
            var target=index?indices:prices;
            if(!target.TryGetValue(id,out prior)||Newer(prior,q)==prior)continue;
            target[id]=q;
            if(!index)changed=true;
        }
        U.Indexes=indices;
        if(changed){U.Prices=prices;U.Recount();ListRows();}
        pageKey=PageSignature();
        lastPreview=now;visibleDue=now+950;previewCount++;Invalidate();
    }
    string PageSignature(){return page+"|"+String.Join(",",VisibleCodes());}
    internal Quote ScreenQuote(Stock stock){return QuoteOf(stock);}
    Quote ScreenIndex(string id){Quote q;U.Indexes.TryGetValue(id,out q);return q;}
    void RefreshVisible(long ms){
        if(rankHeld||U.Prices.Count==0||localFetch!=null||marketFailures!=0||page==1&&current!=null)return;
        string key=PageSignature();
        if(key!=pageKey){
            pageKey=key;visibleChangedAt=ms;
            if(visibleFailures==0)visibleDue=ms+220;
            return;
        }
        if(ms<visibleDue||ms-visibleChangedAt<200||ms-lastPreview<400)return;
        var ids=VisibleCodes();
        if(busyMarket&&lastPreview==0&&U.Prices.Count==0)return;
        RequestVisible(ids,key,ms);
    }
    async void RequestVisible(string[] ids,string key,long start){
        var c=new CancellationTokenSource();localFetch=c;
        visibleDue=start+1000;
        try{
            var data=await Task.Run(()=>Feed.Fetch(ids.Concat(Universe.IndexCodes),2,c.Token));
            if(disposed||c!=localFetch||page==0||sheet.marketPaused)return;
            if(data.Failed>0||data.Items.Count==0)throw new IOException();
            visibleFailures=0;
            if(key==PageSignature()){
                RememberPreview(data,liveClock.ElapsedMilliseconds);
                visibleDue=Math.Max(start+1000,lastPreview+500);
            }
        }catch{
            if(localFetch==c&&!disposed){
                visibleFailures=Math.Min(4,visibleFailures+1);
                visibleDue=liveClock.ElapsedMilliseconds+(2000<<visibleFailures);
            }
        }finally{if(localFetch==c)localFetch=null;c.Dispose();}
    }
    void RefreshFocused(long ms){
        if(current==null||minuteSource==0||period!=3||page!=0||quoteFetch!=null||ms<quoteDue)return;
        if(!current.Id.StartsWith("0.")&&!current.Id.StartsWith("1."))return;
        if((expanded&&minuteSource==2)||sheet.Covers(current.Id,minuteSource))return;
        var id=current.Id;int pr=minuteSource;
        quoteKey=pr+"|"+id;quoteDue=ms+1000;
        RequestQuote(id,pr);
    }
    async void RequestQuote(string id,int pr){
        var c=new CancellationTokenSource();quoteFetch=c;
        try{
            var r=await Task.Run(()=>Feed.Fetch(new[]{id},pr,c.Token));
            if(disposed||quoteFetch!=c||page!=0||current==null||current.Id!=id||minuteSource!=pr)return;
            Quote q;
            if(r.Failed>0||!r.Items.TryGetValue(id,out q))throw new IOException();
            sheet.auctionBook.Add(pr,id,q,Session.Now);
            if(!Valid(q)&&q.AuctionPrice<=0&&!(Session.PreOpen(Session.Now)&&q.PreviousPrice>0))throw new IOException();
            single=NewerFocus(single,q);quoteFailures=0;quoteCount++;Invalidate();
        }catch{
            if(quoteFetch==c&&!disposed){
                quoteFailures=Math.Min(4,quoteFailures+1);
                quoteDue=liveClock.ElapsedMilliseconds+(2000<<quoteFailures);
            }
        }finally{if(quoteFetch==c)quoteFetch=null;c.Dispose();}
    }
}
internal sealed partial class Sheet {
    int slowCount;
    internal bool Covers(string id,int pr){
        return provider==pr&&!slowing&&WaitSeconds==1&&Active!=null&&Active.Rows.Any(s=>s.Id==id);
    }
    void Backoff(){
        slowing=true;slowCount=Math.Min(4,slowCount+1);
        nextOnline=clock.ElapsedMilliseconds+Math.Max(WaitSeconds*1000,2000<<slowCount);
    }
}
}

