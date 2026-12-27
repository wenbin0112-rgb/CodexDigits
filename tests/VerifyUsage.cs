using System;
using System.Web.Script.Serialization;
using Json=System.Collections.Generic.Dictionary<string, object>;
using CodexDigits;

class VerifyUsage
{
    static void Check(bool pass, string message)
    {
        if (!pass) throw new Exception("Failed: " + message);
        Console.WriteLine("OK " + message);
    }
    static Reading Parse(string body)
    {
        var data = (Json)new JavaScriptSerializer().DeserializeObject(body);
        return Reading.Parse(data, DateTimeOffset.UtcNow);
    }
    public static int Main(string[] args)
    {
        try {
            string weekly = @"{""usedPercent"":5,""windowDurationMins"":10080,""resetsAt"":2150000000}";
            string five = @"{""usedPercent"":35,""windowDurationMins"":300}";
            string legacy = @"{""rateLimits"":{""primary"":" + weekly + @",""secondary"":null}}";
            Reading a = Parse(legacy);
            Check(a.Display(false)==5 && a.Display(true)==95 && a.Minutes==10080,"weekly only");
            Check(a.IsCurrent(a.At) && !a.IsCurrent(a.At.AddSeconds(70)),"staleness");
            Check(!a.IsCurrent(a.Reset.Value.AddSeconds(1)), "past reset");
            Check(Parse(@"{""rateLimits"":{""primary"":"+five+@",""secondary"":"+weekly+"}}").Used==5,"weekly priority");
            Check(Parse(@"{""rateLimits"":{""primary"":"+five+"}}").Minutes==300,"5-hour fallback");
            Check(Parse(@"{""rateLimitsByLimitId"":{""codex"":{""secondary"":"+weekly+@"}},""rateLimits"":{""primary"":"+five+"}}").Used==5,"codex bucket priority");
            Check(Parse(@"{""rateLimits"":{""limitId"":""other"",""primary"":"+weekly+"}}")==null,"unrelated meter");
            Check(Parse(legacy.Replace("2150000000","1500000000"))==null,"expired");
            Check(Parse(legacy.Replace(":5,",":null,"))==null && Parse("{}")==null,"missing");
            Check(Parse(legacy.Replace(":5,",":0,")).Used==0 && Parse(legacy.Replace(":5,",":100,")).Used==100,"both edges");
            Check(Parse(legacy.Replace(":5,",":101,"))==null && Parse(legacy.Replace(":5,",":-1,"))==null,"invalid readings");
            if (args.Length>0 && args[0]=="--live") {
                Console.WriteLine("Codex: " + ClientLocation.Find());
                using (var client = new UsageClient()) {
                    Reading r = client.Poll();
                    Check(r!=null, "live reading");
                    Console.WriteLine(r.Tooltip(false));
                }
            }
            return 0;
        } catch (Exception e) {Console.WriteLine(e.GetType().Name + " " + e.Message); return 1;}
    }
}
