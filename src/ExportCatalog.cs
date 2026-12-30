using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using InkBar;
class ExportCatalog {
    static void Main(){
        System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
        var u=OnlineMarket.Stocks(null,CancellationToken.None,null);
        var rows=u.All.Rows.OrderBy(x=>x.Id,StringComparer.Ordinal).ToList();
        if(rows.Count<5000||rows.Any(s=>!Regex.IsMatch(s.Id,@"^[01]\.[0-9]{6}$")||s.Name.Length>40||s.Name.Any(Char.IsControl)))throw new InvalidDataException();
        File.WriteAllLines("A-Shares.tsv",rows.Select(s=>s.Id+"\t"+s.Name),new UTF8Encoding(false));
        Console.WriteLine("catalog "+rows.Count);
    }
}
