using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly:AssemblyTitle("Codex 숫자 모니터")]
[assembly:AssemblyProduct("Codex Digits")]
[assembly:AssemblyDescription("작업 표시줄에 Codex 사용률을 숫자로 표시합니다.")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]

namespace CodexDigits
{
    internal static class Program
    {
        private const string Key=@"Local\CodexDigits.85ea04b0.";
        private static readonly string ModePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"display.txt");
        private static bool remaining;
        private static Reading previous;
        private static Task<Reading> reading;
        private static DateTimeOffset due=DateTimeOffset.MinValue;
        private static DateTimeOffset lastRequest=DateTimeOffset.MinValue;
        private static int failures;
        private static string problem;
        private static Tray tray;
        private static UsageClient client;
        private static bool quitting;
        private static readonly DateTimeOffset loadingUntil=DateTimeOffset.UtcNow.AddSeconds(4);
        private static int verify;

        private static void UpdateDisplay()
        {
            DateTimeOffset now=DateTimeOffset.UtcNow;
            if (previous!=null && previous.IsCurrent(now)) {
                string tip=previous.Tooltip(remaining);
                if (problem!=null) tip+="\n연결 재시도 중 · 최근 값";
                tray.ShowNumber(previous.Display(remaining),previous.Used,remaining,tip);
            } else if (problem!=null || now>=loadingUntil) {
                tray.ShowNumber(null,0,remaining,"Codex · " + (problem ?? "사용량 확인 중"));
            }
        }

        private static void SetMode(bool left)
        {
            remaining=left;
            UpdateDisplay();
            try { File.WriteAllText(ModePath,remaining ? "left" : "used"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void Request()
        {
            if (reading==null && DateTimeOffset.UtcNow-lastRequest>=TimeSpan.FromSeconds(3))
                due=DateTimeOffset.MinValue;
        }

        private static void Tick()
        {
            var now=DateTimeOffset.UtcNow;
            bool finished=reading!=null && reading.IsCompleted;
            if (finished) {
                if (reading.IsFaulted) {
                    var ex=reading.Exception.GetBaseException();
                    problem=ex is FileNotFoundException ? "Codex 설치를 확인하세요" :
                        "연결 재시도 중 · Codex 로그인 및 네트워크 확인";
                } else {
                    previous=reading.Result;
                    problem=previous==null ? "표시할 한도 정보 없음 · 다시 확인 중" : null;
                }
                reading=null;
                failures=problem==null ? 0 : Math.Min(4,failures+1);
                int interval=failures==0 ? 15 : 15 << (failures-1);
                due=(failures==0 ? lastRequest : now).AddSeconds(interval);
                if (failures==0 && previous.Reset.HasValue && previous.Reset.Value<due)
                    due=previous.Reset.Value.AddSeconds(1);
            }
            if (reading==null && (now>=due || now<lastRequest.AddSeconds(-2))) {
                lastRequest=now;
                reading=Task.Run<Reading>(() => client.Poll());
            }
            UpdateDisplay();
            // Explicit installation check only. No log or usage history is written.
            if (verify>0 && finished) {
                bool ok = problem==null && tray.Published==previous.Display(remaining);
                Console.WriteLine("{0:HH:mm:ss} Published={1} Minutes={2} OK={3}",
                    now.ToLocalTime(),tray.Published,previous==null ? 0 : previous.Minutes,ok);
                Console.Out.Flush();
                if (!ok) Environment.ExitCode=1;
                if (--verify==0 || !ok) quitting=true;
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            bool first;
            using (var single=new Mutex(true,Key+"Instance",out first))
            using (var stop=new EventWaitHandle(false,EventResetMode.AutoReset,Key+"Stop"))
            using (var refresh=new EventWaitHandle(false,EventResetMode.AutoReset,Key+"Refresh")) {
                bool quit=args.Length==1 && args[0]=="--quit";
                if (!first) { (quit ? stop : refresh).Set(); return; }
                if (quit) return;
                if (args.Length==1 && args[0]=="--verify") verify=2;
                try { if (File.Exists(ModePath)) remaining=File.ReadAllText(ModePath).Trim()=="left"; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Application.EnableVisualStyles();
                using (client=new UsageClient())
                using (tray=new Tray())
                using (var timer=new System.Windows.Forms.Timer { Interval=500 }) {
                    tray.RefreshRequested=Request;
                    tray.ModeChanged=SetMode;
                    tray.QuitRequested=delegate {quitting=true;};
                    timer.Tick+=delegate {
                        if (quitting || stop.WaitOne(0)) {timer.Stop();Application.ExitThread();return;}
                        if (refresh.WaitOne(0)) Request();
                        Tick();
                    };
                    Tick();
                    timer.Start();
                    Application.Run();
                }
                single.ReleaseMutex();
            }
        }
    }
}
