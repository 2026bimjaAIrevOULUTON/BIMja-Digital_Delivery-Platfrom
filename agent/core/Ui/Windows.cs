// The four buttons' windows: Task Context, Task Run, Agent Control and MCP Control Centre. The same in all three apps.
// Each is opened by a command of the app and closed again before anything runs in it, so a task never runs under an open window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace BIMja.Agent.Ui
{
    public sealed class AgentUi
    {
        public readonly IHost Host; public readonly Catalogue Cat; readonly Func<IntPtr> _main; AgentLink _link; ProgressWindow _progress; volatile bool _escaped;
        public static readonly string[,] Buttons = {
            { "context", "Task\nContext", "Save what is open as a context file, so a chat knows this file before it writes a task." },
            { "run", "Task\nRun", "Open or paste a task a chat wrote, check it, and run it here." },
            { "agent", "Agent\nControl", "Let the chat on this PC work in this app directly. Off until you turn it on." },
            { "centre", "MCP Control\nCentre", "Connections, servers and chat plugins of BIMja on this PC." } };

        public AgentUi(IHost host, Catalogue cat, Func<IntPtr> mainWindow) { Host = host; Cat = cat; _main = mainWindow; }
        internal IWin32Window Owner { get { try { return new Owner(_main()); } catch (Exception) { return null; } } }
        string App => TaskFile.AppName(Host.App);

        /// <summary>Called by the app's command for a button.</summary>
        public void Press(string button)
        {
            Look.Try(Owner, () =>
            {
                switch (button) { case "context": Context(); break; case "run": Run(); break; case "agent": Agent(); break; default: new ControlCentre(this).Show(Owner); break; }
            });
        }
        /// <summary>When the app starts: Agent Control as the person set it (off unless they chose otherwise).</summary>
        public void Start() { Folders.Remember(); try { var m = Settings.ModeAtStart(Host.App); if (m != "off") TurnOn(m); } catch (Exception) { /* never stop the app from starting */ } }
        public void Stop() { _link?.Dispose(); _link = null; }

        internal AgentLink Link => _link;
        internal void TurnOn(string mode) { if (_link == null) _link = new AgentLink(Host, Cat, mode, Host.Hello()); else _link.Mode = mode; }
        internal void TurnOff() { _link?.Dispose(); _link = null; }

        // ------------------------------------------------------------------ Task Context
        void Context()
        {
            string act = null; var chosen = new List<object>(); bool fits = false;
            using (var f = Look.Window("Task Context", $"What the chat should know about the open file. Nothing is sent: you give the file to the chat yourself.", 560, 470, out var body, out var bar))
            {
                var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false }; foreach (var s in Host.Sections) list.Items.Add(s.Words, s.On);
                var small = new CheckBox { Dock = DockStyle.Bottom, Height = 28, Text = "Short version (for a chat with little room: action names without their arguments)" };
                body.Controls.Add(list); body.Controls.Add(small); body.Controls.Add(Look.Words("The name of the file goes in, the folder it is in does not. For work under NDA, read the file before you upload it.", DockStyle.Bottom, 38, Look.Soft));
                void Go(string what) { act = what; for (int i = 0; i < list.Items.Count; i++) if (list.GetItemChecked(i)) chosen.Add(Host.Sections[i].Key); fits = small.Checked; f.Close(); }
                bar.Controls.Add(Look.Button("Save file", (o, e) => Go("save"), true)); bar.Controls.Add(Look.Button("Copy text", (o, e) => Go("copy"))); var no = Look.Button("Close", (o, e) => f.Close()); bar.Controls.Add(no); f.CancelButton = no;
                f.ShowDialog(Owner);
            }
            if (act == null) return; _escaped = false;
            Dictionary<string, object> c; Host.Progress("Reading the open file", 0); try { c = ContextFile.Build(Host, Cat, new Args(new Dictionary<string, object> { ["sections"] = chosen, ["short_actions"] = fits }), new RunState { StepId = "context", Cancelled = Escaped }); } finally { Host.Progress(null, 1); }
            var text = Json.Write(c, true); var not = ContextFile.NotRead(Host, c); var but = not.Count == 0 ? "" : $"\n\nNot read: {string.Join("; ", not)}. The reason is in the file, in the place of that part. Everything else is there.";
            if (act == "copy") { Look.Copy(text); Look.Say(Owner, $"Copied ({text.Length / 1024 + 1} KB). Paste it into the chat and say what you want done." + but); return; }
            var file = Folders.Free(Folders.Context, Folders.SafeName(Path.GetFileNameWithoutExtension((string)c["document"])) + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm"), ".bimjacontext.json"); File.WriteAllText(file, text, new UTF8Encoding(false));
            if (MessageBox.Show(Owner, $"Saved ({text.Length / 1024 + 1} KB):\n{file}{but}\n\nUpload it to the chat with the BIMja plugin and say what you want done. The chat gives you a task file back: open that with Task Run.\n\nOpen the folder now?", "BIMja", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Look.Open(Folders.Context);
        }

        // ------------------------------------------------------------------ Task Run
        void Run()
        {
            var task = new TaskRunWindow(this).Choose(Owner); if (task == null || !ReadScripts(task, "You")) return;
            var rep = Runner.Run(Host, task, false, Escape()); Activity.Add(Host.App, "task file", task.Title, rep.State, task.Steps.Count);
            Results(rep);
        }
        public Func<bool> Escape() { _escaped = false; return Escaped; }
        internal bool Escaped() { if (!_escaped && Native.EscapeHeld()) _escaped = true; return _escaped; }

        internal void Results(RunReport rep)
        {
            var text = Json.Write(rep.ToJson(), true); string saved = null;
            if (!rep.Dry || rep.Tried) try { saved = Folders.Free(Folders.Results, Folders.SafeName(rep.Title) + (rep.Tried ? " tried " : " ") + rep.Ended.ToString("yyyy-MM-dd HHmm"), ".bimjaresult.json"); File.WriteAllText(saved, text, new UTF8Encoding(false)); } catch (IOException) { saved = null; }
            var pictures = rep.Steps.Where(s => s.Do == "view.picture" && s.State == "done").Select(s => (s.Result as Dictionary<string, object>)?.TryGetValue("file", out var pf) == true ? pf as string : null).Where(x => x != null).ToList();
            using (var f = Look.Window(rep.Tried ? "Tried and taken back" : rep.Dry ? "Check" : rep.State == "done" ? "Done" : rep.State == "cancelled" ? "Stopped" : "Not finished", rep.Words(), 760, 480, out var body, out var bar))
            {
                var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 60 }; var list = Look.List("Step", 150, "Action", 170, "", 80, "Answer", 320); var box = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White };
                foreach (var s in rep.Steps)
                {
                    var words = s.Error ?? (s.Result == null ? "" : s.Result as string ?? Json.Write(s.Result)); var it = new ListViewItem(new[] { s.Id, s.Do, s.State == "not_run" ? "not run" : s.State, words.Length > 200 ? words.Substring(0, 200) : words }) { ForeColor = s.State == "failed" ? Look.Red : s.State == "done" ? Look.Good : Look.Soft, Tag = s }; list.Items.Add(it);
                }
                list.SelectedIndexChanged += (o, e) => { if (list.SelectedItems.Count == 1) box.Text = Json.Write(((StepResult)list.SelectedItems[0].Tag).ToJson(), true).Replace("\n", "\r\n"); };
                split.Panel1.Controls.Add(list); split.Panel2.Controls.Add(box); body.Controls.Add(split); if (saved != null) body.Controls.Add(Look.Words($"Give this to the chat{(pictures.Count > 0 ? $", with {(pictures.Count == 1 ? "the picture" : $"the {pictures.Count} pictures")} beside it" : "")}: " + saved, DockStyle.Bottom, 24, Look.Soft));
                var close = Look.Button("Close", (o, e) => f.Close(), true); bar.Controls.Add(close); bar.Controls.Add(Look.Button("Copy result for the chat", (o, e) => Look.Try(f, () => Look.Copy(text)))); f.CancelButton = close; if (saved != null) bar.Controls.Add(Look.Button("Open the folder", (o, e) => Look.Open(Folders.Results)));
                f.Shown += (o, e) => { split.SplitterDistance = Math.Max(80, split.Height * 6 / 10); var i = rep.Steps.FindIndex(s => s.State == "failed"); if (list.Items.Count > 0) list.Items[Math.Max(0, i)].Selected = true; };
                f.ShowDialog(Owner);
            }
        }

        // ------------------------------------------------------------------ Agent Control
        void Agent()
        {
            using (var f = Look.Window("Agent Control", $"Lets the chat on this PC (Claude or ChatGPT desktop, with the BIMja plugin) work in {App} directly.", 580, 440, out var body, out var bar))
            {
                var now = Look.Words("", DockStyle.Top, 44); now.Font = Look.Text(10f, FontStyle.Bold);
                RadioButton Mode(string words) => new RadioButton { Dock = DockStyle.Top, Height = 44, Text = words };
                var read = Mode("Read only: it can look at the model and nothing else."); var ask = Mode("Ask me: every change is shown here first, and runs only when you press Allow."); var auto = Mode("Let it work: changes run at once. Deleting, files and app commands are still shown first.");
                var start = new CheckBox { Dock = DockStyle.Bottom, Height = 30, Text = $"Turn this on by itself when {App} starts", Checked = Settings.ModeAtStart(Host.App) != "off" };
                body.Controls.Add(start); body.Controls.Add(auto); body.Controls.Add(ask); body.Controls.Add(read); body.Controls.Add(now);
                body.Controls.Add(Look.Words("Only programs of your own Windows sign-in on this PC can reach it: there is no network port. What the chat reads here goes to the company that runs the chat, so keep it off for work that must not leave this PC.", DockStyle.Bottom, 54, Look.Soft));
                string Chosen() => read.Checked ? "read" : auto.Checked ? "auto" : "ask";
                var on = Look.Button("Turn on", null, true); var off = Look.Button("Turn off", null);
                void Show()
                {
                    var l = _link; now.Text = l == null ? "Off. No chat can reach this app." : $"On ({(l.Mode == "read" ? "read only" : l.Mode == "ask" ? "asks you" : "lets it work")}). " + (l.LastRequest == null ? "No chat has connected yet." : $"Last request {l.LastRequest:HH:mm:ss} from {l.Client ?? "the chat"}."); now.ForeColor = l == null ? Look.Soft : Look.Good;
                    on.Text = l == null ? "Turn on" : "Apply"; off.Enabled = l != null;
                }
                var m = _link?.Mode ?? (Settings.ModeAtStart(Host.App) == "off" ? "ask" : Settings.ModeAtStart(Host.App)); read.Checked = m == "read"; ask.Checked = m == "ask"; auto.Checked = m == "auto";
                on.Click += (o, e) => Look.Try(f, () => { TurnOn(Chosen()); Settings.SetModeAtStart(Host.App, start.Checked ? Chosen() : "off"); Show(); });
                off.Click += (o, e) => Look.Try(f, () => { TurnOff(); if (!start.Checked) Settings.SetModeAtStart(Host.App, "off"); Show(); });
                var close = Look.Button("Close", (o, e) => f.Close()); bar.Controls.Add(on); bar.Controls.Add(off); bar.Controls.Add(close); f.CancelButton = close; Show();
                using (var t = new Timer { Interval = 1000 }) { t.Tick += (o, e) => Show(); t.Start(); f.ShowDialog(Owner); }
            }
        }

        /// <summary>A script is read by the person before it runs, in full, every time. True when there is none.</summary>
        internal bool ReadScripts(TaskFile task, string from)
        {
            foreach (var s in task.Steps)
            {
                var code = TaskFile.Code(s); if (code == null) continue; string says; try { var c = Runner.Run(Host, TaskFile.Only(task, s), true, null).Steps[0]; says = c.Error ?? ((c.Result as Dictionary<string, object>)?.TryGetValue("in_words", out var w) == true ? w as string : "") + ((c.Result as Dictionary<string, object>)?.TryGetValue("uses", out var u) == true && u is List<object> ul ? "\r\nIt uses: " + string.Join(", ", ul) : ""); if (c.Error != null) { Look.Say(Owner, $"The script in step \"{s.Id}\" cannot run, so the task did not start.\n\n{says}\n\nGive these words to the chat and ask it to correct the task."); return false; } } catch (AgentException e) { Look.Say(Owner, e.Message); return false; }
                using (var f = Look.Window("Read this script first", $"{(from == "You" ? "This task brings" : from + " sends")} its own C# script for {App}. BIMja checked it against a list (no files, network, other programs, saving). What it does to the model is for you to judge.", 860, 600, out var body, out var bar))
                {
                    var box = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10f), BackColor = Color.White, Text = string.Join("\r\n", code.Replace("\r", "").Split('\n').Select((l, i) => $"{i + 1,3}  {l}")) }; var why = new Args(s.With).Str("why"); f.TopMost = from != "You";
                    var given = new Args(s.With).Obj("inputs"); var foot = new TextBox { Dock = DockStyle.Bottom, Height = 96, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White, Text = says.Replace("\r\n", "\n").Replace("\n", "\r\n") + (given == null ? "" : "\r\nValues it gets: " + Json.Write(given.D)) }; body.Controls.Add(box); body.Controls.Add(foot); body.Controls.Add(Look.Words("What the chat says it is for: " + why, DockStyle.Top, 40, Look.Warn));
                    var yes = Look.Button("I have read it, go on", null, true); yes.DialogResult = DialogResult.Yes; var no = Look.Button("Do not run", null); no.DialogResult = DialogResult.No; bar.Controls.Add(yes); bar.Controls.Add(no); f.CancelButton = no; f.Shown += (o, e) => { box.Select(0, 0); no.Focus(); f.Activate(); };
                    if (f.ShowDialog(Owner) != DialogResult.Yes) return false;
                }
            }
            return true;
        }

        /// <summary>A change an agent asked for, shown before it runs.</summary>
        public bool Approve(TaskFile task, string from, IList<string> why)
        {
            if (!ReadScripts(task, from)) return false;
            using (var f = Look.Window("Allow this?", $"{from} wants to do this in {App}: {task.Title}", 720, 440, out var body, out var bar))
            {
                var list = Look.List("Step", 110, "What it does", 190, "", 110, "How much", 130, "With", 160); f.TopMost = true;
                foreach (var s in task.Steps) list.Items.Add(new ListViewItem(new[] { s.Id, s.Spec.About, ActionSpec.LevelWords(s.Level), s.Sees ?? "", Json.Write(s.With) + (s.Each != null ? "  for each of " + Json.Write(s.Each) : "") }) { ToolTipText = s.Note ?? s.Do, ForeColor = s.Level == "delete" ? Look.Red : s.Spec.Reads ? Look.Soft : s.Level == "write" ? SystemColors.WindowText : Look.Warn });
                var box = new TextBox { Dock = DockStyle.Bottom, Height = 110, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9f), BackColor = Color.White };
                list.SelectedIndexChanged += (o, e) => { if (list.SelectedIndices.Count == 1) box.Text = (task.Steps[list.SelectedIndices[0]].Sees is string x ? x + "\r\n" : "") + Json.Write(task.Steps[list.SelectedIndices[0]].With, true).Replace("\n", "\r\n"); };
                body.Controls.Add(list); body.Controls.Add(box); body.Controls.Add(Look.Words("This " + string.Join(", ", why) + ".", DockStyle.Top, 26, Look.Warn));
                var yes = Look.Button("Allow", null, true); yes.DialogResult = DialogResult.Yes; var no = Look.Button("Refuse", null); no.DialogResult = DialogResult.No; bar.Controls.Add(yes); bar.Controls.Add(no); f.CancelButton = no;
                if (list.Items.Count > 0) f.Shown += (o, e) => { list.Items[0].Selected = true; no.Focus(); f.Activate(); };
                return f.ShowDialog(Owner) == DialogResult.Yes;
            }
        }

        public void Progress(string words, double part)
        {
            if (words == null) { _progress?.Close(); _progress?.Dispose(); _progress = null; return; }
            if (_progress == null) { _progress = new ProgressWindow(); _progress.Show(Owner); }
            _progress.Say(words, part);
        }
    }

    /// <summary>Drawn while a task runs. The app's own thread is busy then, so it only repaints; holding Esc stops after the step.</summary>
    internal sealed class ProgressWindow : Form
    {
        readonly Label _words = new Label { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 0), AutoEllipsis = true }; readonly ProgressBar _bar = new ProgressBar { Dock = DockStyle.Bottom, Height = 8, Maximum = 1000 };
        public ProgressWindow() { Text = "BIMja: hold Esc to stop after this step"; Font = Look.Text(); FormBorderStyle = FormBorderStyle.FixedToolWindow; ControlBox = false; ClientSize = new Size(420, 62); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = false; BackColor = Color.White; Controls.Add(_words); Controls.Add(_bar); }
        protected override bool ShowWithoutActivation => true;
        public void Say(string words, double part) { _words.Text = words; _bar.Value = Math.Max(0, Math.Min(1000, (int)(part * 1000))); Refresh(); }
    }

    internal sealed class TaskRunWindow
    {
        readonly AgentUi _ui; public TaskRunWindow(AgentUi ui) { _ui = ui; }

        /// <summary>The task to run, or null.</summary>
        public TaskFile Choose(IWin32Window owner)
        {
            TaskFile task = null; bool go = false; var hello = _ui.Host.Hello(); var doc = hello.TryGetValue("document", out var dn) ? dn as string : null; var app = TaskFile.AppName(_ui.Host.App);
            using (var f = Look.Window("Task Run", $"Open a task the chat wrote for {app}, look at its steps, then run it.", 860, 560, out var body, out var bar))
            {
                var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 }; var files = Look.List("Tasks in Documents\\BIMja\\Tasks", 230); files.HeaderStyle = ColumnHeaderStyle.Nonclickable; var title = Look.Words("Choose a task on the left, open a file, or paste what the chat wrote.", DockStyle.Top, 46); title.Font = Look.Text(10f, FontStyle.Bold); var note = Look.Words("", DockStyle.Bottom, 62, Look.Soft); var steps = Look.List("Step", 110, "What it does", 270, "", 130, "With", 260);
                split.Panel1.Controls.Add(files); split.Panel2.Controls.Add(steps); split.Panel2.Controls.Add(title); split.Panel2.Controls.Add(note); body.Controls.Add(split);
                var run = Look.Button("Run", (o, e) => { go = true; f.Close(); }, true); var check = Look.Button("Check only", null); Button copy = null; run.Enabled = check.Enabled = false; var trial = _ui.Host is ITry ? Look.Button("Try and take back", null) : null; if (trial != null) trial.Enabled = false;
                void Show(string text)
                {
                    steps.Items.Clear(); task = null; run.Enabled = check.Enabled = false; if (trial != null) trial.Enabled = false;
                    try { task = TaskFile.Read(text, _ui.Cat); } catch (AgentException e) { title.Text = "This is not a task BIMja can read"; note.Text = e.Message; note.ForeColor = Look.Red; return; }
                    title.Text = task.Title ?? "Task";
                    foreach (var s in task.Steps) steps.Items.Add(new ListViewItem(new[] { s.Id, s.Note ?? s.Spec.About, ActionSpec.LevelWords(s.Spec.Level), Json.Write(s.With) + (s.Each != null ? "  for each of " + Json.Write(s.Each) : "") }) { ToolTipText = s.Spec.Name + ": " + Json.Write(s.With), ForeColor = s.Spec.Level == "delete" ? Look.Red : s.Spec.Reads ? Look.Soft : s.Spec.Level == "write" ? SystemColors.WindowText : Look.Warn });
                    if (!task.Good) { note.ForeColor = Look.Red; note.Text = "It cannot run yet. " + string.Join(" ", task.Problems.Take(3)) + (task.Problems.Count > 3 ? $" And {task.Problems.Count - 3} more." : "") + " Copy the problems and give them to the chat."; copy.Visible = true; return; }
                    copy.Visible = false; var other = task.ForDocument != null && doc != null && !string.Equals(task.ForDocument, doc, StringComparison.OrdinalIgnoreCase);
                    note.ForeColor = other || doc == null ? Look.Red : Look.Soft; note.Text = (doc == null ? $"No file is open in {app}. Open one first. " : other ? $"This was written for \"{task.ForDocument}\", and \"{doc}\" is open. " : $"It runs on \"{doc}\". ") + (task.About ?? "") + (task.Steps.Any(s => s.Spec.Level == "delete") ? " It deletes something (red)." : "");
                    run.Enabled = check.Enabled = doc != null; if (trial != null) { trial.Enabled = doc != null; if (task.Steps.Any(s => TaskFile.Code(s) != null)) { note.Text += " It brings its own script, which you read before it runs."; ((ITry)_ui.Host).GetReady(); } }
                }
                copy = Look.Button("Copy the problems", (o, e) => Look.Try(f, () => Look.Copy("BIMja could not run this task:\r\n- " + string.Join("\r\n- ", task?.Problems ?? new List<string>()) + "\r\nPlease correct the task file."))); copy.Visible = false;
                check.Click += (o, e) => Look.Try(f, () => _ui.Results(Runner.Run(_ui.Host, task, true, null)));
                var paste = Look.Button("Paste", (o, e) => Look.Try(f, () => { var t = Clipboard.GetText(); if (string.IsNullOrWhiteSpace(t)) throw new AgentException("There is no text to paste. Copy the task in the chat first."); files.SelectedItems.Clear(); Show(t); }));
                var open = Look.Button("Open file", (o, e) => Look.Try(f, () => { using (var d = new OpenFileDialog { Title = "Open a task", Filter = "BIMja tasks (*.bimjatask;*.json;*.txt)|*.bimjatask;*.json;*.txt|All files|*.*", InitialDirectory = Folders.Tasks }) if (d.ShowDialog(f) == DialogResult.OK) { if (new FileInfo(d.FileName).Length > TaskFile.MaxText) throw new AgentException("That file is larger than 5 MB, so it is not a task."); files.SelectedItems.Clear(); Show(File.ReadAllText(d.FileName)); } }));
                files.SelectedIndexChanged += (o, e) => { if (files.SelectedItems.Count == 1) Look.Try(f, () => Show(File.ReadAllText((string)files.SelectedItems[0].Tag))); };
                foreach (var t in Folders.TaskList()) files.Items.Add(new ListViewItem(t.Name.Replace(".bimjatask.json", "").Replace(".bimjatask", "")) { Tag = t.FullName, ToolTipText = t.LastWriteTime.ToString("g") });
                var no = Look.Button("Close", (o, e) => { task = null; f.Close(); }); if (trial != null) trial.Click += (o, e) => Look.Try(f, () => { if (_ui.ReadScripts(task, "You")) _ui.Results(Runner.Run(_ui.Host, task, true, true, _ui.Escape())); });
                foreach (var b in new[] { run, trial, check, no, copy, paste, open }) if (b != null) bar.Controls.Add(b); f.CancelButton = no;
                f.Shown += (o, e) => split.SplitterDistance = (int)(240 * Look.Dpi(f) / 96);
                f.ShowDialog(owner);
            }
            return go ? task : null;
        }
    }
}
