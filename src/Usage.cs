using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace CodexDigits
{
    internal sealed class Reading
    {
        public int Used;
        public int Minutes;
        public DateTimeOffset? Reset;
        public DateTimeOffset At;
        public int Display(bool remaining) { return remaining ? 100 - Used : Used; }
        public string Period { get { return Minutes == 10080 ? "주간" : "5시간"; } }

        public string Tooltip(bool remaining)
        {
            string text = "Codex " + Period + " · " + (remaining
                ? "남음 " + (100 - Used) + "%  /  사용 " + Used + "%"
                : "사용 " + Used + "%  /  남음 " + (100 - Used) + "%");
            return text + "\n" + (Reset.HasValue ? Reset.Value.ToLocalTime().ToString("M월 d일 HH:mm") + " 초기화  ·  " : "")
                + At.ToLocalTime().ToString("HH:mm:ss") + " 갱신";
        }

        public bool IsCurrent(DateTimeOffset now)
        {
            return At <= now.AddSeconds(2) && At > now.AddSeconds(-65) &&
                (!Reset.HasValue || Reset.Value > now);
        }

        public static object Get(Json obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key, out value) ? value : null;
        }

        static decimal? Number(object value)
        {
            if (value is int || value is long || value is decimal || value is double)
                return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            return null;
        }

        public static Reading Parse(Json result, DateTimeOffset now)
        {
            var buckets = Get(result, "rateLimitsByLimitId") as Json;
            var bucket = Get(buckets, "codex") as Json;
            if (bucket == null) {
                bucket = Get(result, "rateLimits") as Json;
                string id = Get(bucket, "limitId") as string;
                if (!String.IsNullOrEmpty(id) && id != "codex") return null;
            }
            // Weekly can be primary or secondary. A missing period must never become 0%.
            foreach (int minutes in new [] { 10080, 300 }) {
                foreach (string key in new [] { "primary", "secondary" }) {
                    var limit = Get(bucket, key) as Json;
                    if (Number(Get(limit, "windowDurationMins")) != minutes) continue;
                    var used = Number(Get(limit, "usedPercent"));
                    if (!used.HasValue || used < 0 || used > 100) continue;
                    var t = Number(Get(limit, "resetsAt"));
                    DateTimeOffset? reset = null;
                    if (t.HasValue) {
                        if (t < 0 || t > 253402300799m) continue;
                        reset = DateTimeOffset.FromUnixTimeSeconds((long)t.Value);
                        if (reset <= now) continue;
                    }
                    return new Reading { Used = (int)Decimal.Round(used.Value, 0, MidpointRounding.AwayFromZero),
                        Minutes = minutes, Reset = reset, At = now };
                }
            }
            return null;
        }
    }

    internal static class ClientLocation
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetPackagesByPackageFamily(string family, ref uint count,
            [Out] IntPtr[] names, ref uint length, IntPtr buffer);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetPackagePathByFullName(string name, ref uint length, StringBuilder path);

        public static string Find()
        {
            // Resolve the current Store package every time we reconnect after a Codex update.
            const string family = "OpenAI.Codex_2p2nqsd0c76g0";
            uint n = 0, len = 0;
            if (GetPackagesByPackageFamily(family, ref n, null, ref len, IntPtr.Zero) == 122 &&
                n > 0 && n <= 128 && len <= 65536) {
                IntPtr buffer = Marshal.AllocHGlobal(checked((int)len * 2));
                try {
                    var names = new IntPtr[n];
                    if (GetPackagesByPackageFamily(family, ref n, names, ref len, buffer) == 0) {
                        for (int i = 0; i < n; i++) {
                            string name = Marshal.PtrToStringUni(names[i]);
                            uint size = 0;
                            if (GetPackagePathByFullName(name, ref size, null) != 122 || size > 32768) continue;
                            var path = new StringBuilder((int)size);
                            if (GetPackagePathByFullName(name, ref size, path) != 0) continue;
                            string exe = Path.Combine(path.ToString(), @"app\resources\codex.exe");
                            if (File.Exists(exe)) return exe;
                        }
                    }
                } finally { Marshal.FreeHGlobal(buffer); }
            }
            string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"OpenAI\Codex\bin\codex.exe");
            if (File.Exists(fallback)) return fallback;
            throw new FileNotFoundException("Codex 설치 확인 필요");
        }
    }

    internal sealed class UsageClient : IDisposable
    {
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private Process server;
        private int next;
        private bool disposed;
        private readonly object sync = new object();

        private static Process Start()
        {
            var info = new ProcessStartInfo(ClientLocation.Find(), "app-server") {
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false)
            };
            info.EnvironmentVariables.Remove("OPENAI_API_KEY");
            info.EnvironmentVariables.Remove("CODEX_THREAD_ID");
            var p = Process.Start(info);
            p.ErrorDataReceived += delegate { }; // Drain but never log private diagnostics.
            p.BeginErrorReadLine();
            p.StandardInput.AutoFlush = true;
            return p;
        }

        private Json Call(Process p, string method, object args)
        {
            int id = ++next;
            var request = new Json { { "id", id }, { "method", method } };
            if (args != null) request["params"] = args;
            p.StandardInput.WriteLine(json.Serialize(request));
            var timer = Stopwatch.StartNew();
            while (true) {
                int budget = 12000 - (int)timer.ElapsedMilliseconds;
                if (budget <= 0) throw new TimeoutException();
                Task<string> line = p.StandardOutput.ReadLineAsync();
                if (!line.Wait(budget)) throw new TimeoutException();
                if (line.Result == null) throw new EndOfStreamException();
                var message = json.DeserializeObject(line.Result) as Json;
                if (!Object.Equals(Reading.Get(message, "id"), id)) continue;
                var result = Reading.Get(message, "result") as Json;
                if (result == null) throw new InvalidDataException("사용량을 가져올 수 없음");
                return result;
            }
        }

        public Reading Poll()
        {
            Process p;
            bool first;
            lock (sync) {
                if (disposed) throw new ObjectDisposedException("UsageClient");
                first = server == null;
                if (first) server = Start();
                p = server;
            }
            try {
                if (first) {
                    Call(p, "initialize", new { clientInfo = new {name="codex_digits", title="Codex Digits", version="1.0.0"} });
                    p.StandardInput.WriteLine(@"{""method"":""initialized"",""params"":{}}");
                }
                Json result = Call(p, "account/rateLimits/read", null);
                return Reading.Parse(result, DateTimeOffset.UtcNow);
            } catch {
                lock (sync) {
                    if (server == p) CloseServer();
                }
                throw;
            }
        }

        private void CloseServer()
        {
            var old = server;
            server = null;
            if (old == null) return;
            try {
                try { old.StandardInput.Close(); } catch (IOException) { }
                if (!old.WaitForExit(1200)) old.Kill();
            } catch (InvalidOperationException) { }
              catch (System.ComponentModel.Win32Exception) { }
            finally { old.Dispose(); }
        }

        public void Dispose()
        {
            lock (sync) { disposed = true; CloseServer(); }
        }
    }
}
