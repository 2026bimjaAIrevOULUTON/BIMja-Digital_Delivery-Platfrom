// Agent Control: lets the BIMja server of a chat on this PC reach the open app. Off until the person turns it on.
// It is a Windows named pipe that only this Windows user can open, with a key that changes each time; there is no network port,
// so nothing outside this PC and no web page can reach it. One JSON object a line: {id, key, method, params} -> {id, result | error}.
// Modes: read (nothing can be changed), ask (each change is shown first), auto (changes run; deleting, files and app commands
// are still shown first).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace BIMja.Agent
{
    public sealed class Job
    {
        public string Id, Title, Kind, State = "queued", Error; public object Result; public DateTime Made = DateTime.UtcNow, Ended; public volatile bool Cancel; public int Steps;
        public readonly ManualResetEventSlim Finished = new ManualResetEventSlim();
        public bool Over => State == "done" || State == "failed" || State == "cancelled" || State == "refused";
        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object> { ["job"] = Id, ["title"] = Title, ["state"] = State }; if (Error != null) d["error"] = Error; if (Over && Result != null) d["result"] = Result;
            if (State == "queued" && (DateTime.UtcNow - Made).TotalSeconds > 5) d["note"] = "The app has not taken it yet: a window or a command is probably open in it. The person closes that, and it runs by itself.";
            if (State == "waiting_for_person") d["note"] = "The app is showing the person what this would change, with Allow and Refuse. Tell them to look at the app.";
            return d;
        }
    }

    public sealed class AgentLink : IDisposable
    {
        public static readonly string[] Modes = { "off", "read", "ask", "auto" };
        public const int Protocol = 1, MaxLine = 8 * 1024 * 1024;
        readonly IHost _host; readonly Catalogue _cat; readonly Dictionary<string, Job> _jobs = new Dictionary<string, Job>(); readonly List<string> _order = new List<string>(); readonly CancellationTokenSource _stop = new CancellationTokenSource();
        readonly string _key, _pipe, _file; volatile string _mode; int _clients; public string Client; public DateTime? LastRequest; public event Action Changed;

        public AgentLink(IHost host, Catalogue cat, string mode, Dictionary<string, object> hello)
        {
            if (!Modes.Contains(mode) || mode == "off") throw new AgentException("Agent Control needs a mode: read, ask or auto.");
            _host = host; _cat = cat; _mode = mode; _key = Secret(32); _pipe = $"bimja-agent-{host.App}-{Process.GetCurrentProcess().Id}-{Secret(8)}"; _file = Path.Combine(Folders.Links, $"{host.App}-{Process.GetCurrentProcess().Id}.json");
            Listen(Pipe()); WriteFile(hello); // the pipe first: whoever finds the file can connect
        }
        static string Secret(int bytes) { var b = new byte[bytes]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return string.Concat(b.Select(x => x.ToString("x2"))); }

        public string Mode { get => _mode; set { if (!Modes.Contains(value) || value == "off") throw new AgentException("Unknown mode."); _mode = value; Tell(); } }
        public int Clients => _clients;
        void Tell() { try { Changed?.Invoke(); } catch (Exception) { } }

        /// <summary>The file the chat's server finds this app with. In the person's own profile; removed when Agent Control goes off.</summary>
        void WriteFile(Dictionary<string, object> hello)
        {
            var d = new Dictionary<string, object>(hello) { ["app"] = _host.App, ["protocol"] = (long)Protocol, ["pid"] = (long)Process.GetCurrentProcess().Id, ["pipe"] = _pipe, ["key"] = _key, ["since"] = DateTime.Now };
            File.WriteAllText(_file, Json.Write(d, true));
        }

        NamedPipeServerStream Pipe()
        {
            const int most = 8;
#if NETFRAMEWORK
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User; var sec = new PipeSecurity();
            sec.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            sec.AddAccessRule(new PipeAccessRule(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Deny));
            return new NamedPipeServerStream(_pipe, PipeDirection.InOut, most, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, sec);
#else
            return new NamedPipeServerStream(_pipe, PipeDirection.InOut, most, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 65536, 65536);
#endif
        }

        void Listen(NamedPipeServerStream first)
        {
            var t = new Thread(() =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    NamedPipeServerStream p = null;
                    try { p = first ?? Pipe(); first = null; p.WaitForConnectionAsync(_stop.Token).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { p?.Dispose(); return; }
                    catch (IOException) { p?.Dispose(); if (_stop.Token.WaitHandle.WaitOne(500)) return; continue; } // all places taken, or the other side left at once
                    catch (ObjectDisposedException) { return; }
                    var c = p; new Thread(() => Serve(c)) { IsBackground = true, Name = "BIMja agent" }.Start();
                }
            }) { IsBackground = true, Name = "BIMja agent link" }; t.Start();
        }

        void Serve(NamedPipeServerStream p)
        {
            Interlocked.Increment(ref _clients); Tell();
            try
            {
                using (p) using (_stop.Token.Register(() => p.Dispose()))
                {
                    var buf = new byte[65536]; var line = new MemoryStream();
                    while (true)
                    {
                        int n; try { n = p.Read(buf, 0, buf.Length); } catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is OperationCanceledException || e is InvalidOperationException) { return; }
                        if (n <= 0) return;
                        for (int i = 0, from = 0; i <= n; i++)
                        {
                            if (i < n && buf[i] != (byte)'\n') continue;
                            line.Write(buf, from, i - from); from = i + 1; if (line.Length > MaxLine) return; if (i == n) break;
                            var text = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length); line.SetLength(0); if (text.Trim().Length == 0) continue;
                            var a = Answer(text, out var hangUp); var o = Encoding.UTF8.GetBytes(Json.Write(a) + "\n");
                            try { p.Write(o, 0, o.Length); p.Flush(); } catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is InvalidOperationException) { return; }
                            if (hangUp) return;
                        }
                    }
                }
            }
            finally { Interlocked.Decrement(ref _clients); Tell(); }
        }

        Dictionary<string, object> Answer(string text, out bool hangUp)
        {
            object id = null; hangUp = false;
            try
            {
                var q = new Args(Json.ParseObject(text, "A request")); id = q["id"];
                if (!Same(q.Str("key"), _key)) { hangUp = true; throw new AgentException("Wrong key."); }
                LastRequest = DateTime.Now; var r = Do(q.Str("method"), q.Obj("params") ?? new Args(null)); Tell();
                return new Dictionary<string, object> { ["id"] = id, ["result"] = r };
            }
            catch (Exception e) when (!(e is OutOfMemoryException)) { return new Dictionary<string, object> { ["id"] = id, ["error"] = Runner.Plain(e) }; }
        }
        static bool Same(string a, string b) { if (a == null || a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }

        object Do(string method, Args p)
        {
            switch (method)
            {
                case "hello": Client = p.Str("client", Client); return Finish(Start("Status", "hello", 0, j => { var h = _host.Hello(); h["mode"] = _mode; h["protocol"] = (long)Protocol; h["app"] = _host.App; return h; }), Math.Min(p.Num("wait_s", 3), 5));
                case "context": return Finish(Start("Read the open file", "context", 0, j => ContextFile.Build(_host, _cat, p, new RunState { StepId = "context", Cancelled = () => j.Cancel })), Wait(p));
                case "run":
                    {
                        var task = p.Obj("task") != null ? TaskFile.Read(p.Obj("task").D, _cat) : Runner.FromSteps(p.Str("title"), p.List("steps") ?? new List<object>(), _cat);
                        if (!task.Good) throw new AgentException("Nothing ran. " + string.Join(" ", task.Problems));
                        var attempt = p.Bool("try"); var dry = attempt || p.Bool("check_only"); void Permitted() { if ((!dry || attempt) && _mode == "read" && task.Steps.Any(s => !s.Spec.Reads)) throw new AgentException($"Agent Control is on for reading only, and \"{task.Steps.First(s => !s.Spec.Reads).Id}\" changes something. The person can change that with Agent Control on the BIMja tab."); }
                        Permitted(); // and again when it runs, by the mode chosen by then
                        var expect = p.Str("expect_document");
                        return Finish(Start(task.Title, "run", task.Steps.Count, j =>
                        {
                            var h = _host.Hello(); if (!(h.TryGetValue("document", out var dn) && dn is string)) throw new AgentException($"No file is open in {TaskFile.AppName(_host.App)}.");
                            if (expect != null && !(h.TryGetValue("document_id", out var di) && di as string == expect)) throw new AgentException($"The open file is now \"{dn}\", not the one this was made for. Nothing ran. Read the context again.");
                            Permitted(); var esc = _host.Escape(); Func<bool> stop = () => j.Cancel || _stop.IsCancellationRequested || esc(); var why = Why(task);
                            if (attempt && task.Steps.All(s => TaskFile.Code(s) == null)) why.Clear(); // a trial leaves nothing behind; a script is read all the same
                            if ((!dry || attempt) && why.Count > 0) { See(task, Runner.Run(_host, task, true, stop)); if (stop()) { j.State = "cancelled"; throw new AgentException("Stopped. Nothing was changed."); } j.State = "waiting_for_person"; if (!_host.Approve(task, Client ?? "the chat", why)) { j.State = "refused"; throw new AgentException("The person refused this. Nothing was changed. Ask them what they want instead of sending it again."); } j.State = "running"; }
                            if (_stop.IsCancellationRequested) throw new AgentException("Agent Control was turned off. Nothing was changed."); var rep = Runner.Run(_host, task, dry, attempt, stop); if (!dry) Activity.Add(_host.App, Client ?? "chat", task.Title, rep.State, task.Steps.Count);
                            var o = rep.ToJson(); o["in_words"] = rep.Words(); if (rep.State == "cancelled") j.State = "cancelled"; return o;
                        }), Wait(p));
                    }
                case "job": return Finish(Find(p), Wait(p));
                case "cancel": { var j = Find(p); j.Cancel = true; return j.ToJson(); }
                default: throw new AgentException($"Unknown method {method}.");
            }
        }
        static double Wait(Args p) => Math.Max(0, Math.Min(50, p.Num("wait_s", 25)));
        Job Find(Args p) { lock (_jobs) return _jobs.TryGetValue(p.Need("job"), out var j) ? j : throw new AgentException("There is no such job in this app (it may have been closed since)."); }

        /// <summary>What the person has to agree to, by the mode they chose. Empty: nothing.</summary>
        List<string> Why(TaskFile t) => t.Steps.Where(s => !s.Spec.Reads && (_mode == "ask" || s.Level != "write")).Select(s => s.Level).Distinct().Select(ActionSpec.LevelWords).ToList();

        /// <summary>What a check says each step would do ("212 elements to delete"), so that the person sees it before they agree.</summary>
        static void See(TaskFile t, RunReport check) { for (int i = 0; i < t.Steps.Count; i++) { var r = check.Steps[i]; var d = r.Result as Dictionary<string, object>; t.Steps[i].Sees = r.State == "done" && d != null ? d.TryGetValue("in_words", out var w) && w is string s ? s : d.TryGetValue("count", out var n) ? $"{n} found" : null : r.State == "failed" ? "The check says: " + r.Error : r.State == "waits" ? "Depends on an earlier step" : null; } }

        Job Start(string title, string kind, int steps, Func<Job, object> work)
        {
            var j = new Job { Id = Secret(6), Title = title, Kind = kind, Steps = steps };
            lock (_jobs) { _jobs[j.Id] = j; _order.Add(j.Id); while (_order.Count > 200) { var old = _jobs[_order[0]]; if (!old.Over) break; _jobs.Remove(_order[0]); _order.RemoveAt(0); } }
            _host.Post(() =>
            {
                if (j.Cancel || _stop.IsCancellationRequested) { j.State = "cancelled"; j.Ended = DateTime.UtcNow; j.Finished.Set(); return; }
                j.State = "running";
                try { var r = work(j); j.Result = r; if (j.State == "running") j.State = "done"; }
                catch (Exception e) when (!(e is OutOfMemoryException)) { j.Error = Runner.Plain(e); if (j.State != "refused" && j.State != "cancelled") j.State = "failed"; }
                finally { j.Ended = DateTime.UtcNow; j.Finished.Set(); }
            });
            return j;
        }
        static Dictionary<string, object> Finish(Job j, double waitSeconds) { j.Finished.Wait(TimeSpan.FromSeconds(waitSeconds)); return j.ToJson(); }

        public void Dispose()
        {
            if (_stop.IsCancellationRequested) return; _stop.Cancel();
            try { File.Delete(_file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Tell();
        }
    }
}
