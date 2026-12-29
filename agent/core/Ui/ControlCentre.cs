// MCP Control Centre: what is connected, which chats know BIMja's server, which other servers it passes on, which chat plugins
// there are, and what ran. Changes to a chat's own settings go through agent/server/clients.mjs, which keeps a copy first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace BIMja.Agent.Ui
{
    internal sealed class ControlCentre
    {
        readonly AgentUi _ui; public ControlCentre(AgentUi ui) { _ui = ui; }

        // written by the installer: where the server, the plugin files and Node.js are
        static Args Installed { get { try { return new Args(Json.ParseObject(File.ReadAllText(Path.Combine(Folders.Data, "install.json")), "install.json")); } catch (Exception) { return new Args(null); } } }

        /// <summary>Runs a part of the server that answers with JSON and ends.</summary>
        static Args Tool(params string[] args)
        {
            var i = Installed; var root = i.Str("root"); if (root == null || !File.Exists(Path.Combine(root, "server", "clients.mjs"))) throw new AgentException("BIMja's server was not found on this PC. Run INSTALL-BIMJA.cmd from the BIMja package again.");
            var node = i.Str("node") ?? "node"; string Quote(string s) => "\"" + s.Replace("\"", "\\\"") + "\"";
            var p = new ProcessStartInfo(node, string.Join(" ", new[] { Path.Combine(root, "server", "clients.mjs") }.Concat(args).Select(Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8, WorkingDirectory = root };
            try
            {
                using (var x = Process.Start(p))
                {
                    var err = x.StandardError.ReadToEndAsync(); var read = x.StandardOutput.ReadToEndAsync(); if (!x.WaitForExit(20000)) { x.Kill(); throw new AgentException("BIMja's server did not answer in 20 seconds."); }
                    var a = new Args(Json.ParseObject(read.Result, "The answer")); if (a.Has("error")) throw new AgentException(a.Str("error")); return a;
                }
            }
            catch (System.ComponentModel.Win32Exception) { throw new AgentException("Node.js could not be started. It comes with the BIMja package: run INSTALL-BIMJA.cmd again."); }
        }

        public void Show(IWin32Window owner)
        {
            using (var f = Look.Window("MCP Control Centre", "BIMja on this PC: which apps the chat can reach, which chats know BIMja, and what ran.", 820, 540, out var body, out var bar))
            {
                var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 5) }; TabPage Page(string name) { var p = new TabPage(name) { BackColor = Color.White, Padding = new Padding(10) }; tabs.TabPages.Add(p); return p; }
                FlowLayoutPanel Row(TabPage p) { var r = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 0) }; p.Controls.Add(r); return r; }
                Action refresh = null;

                // 1. connections: the apps
                var apps = Page("Connections"); var al = Look.List("App", 130, "Agent Control", 170, "Open file", 250, "Since", 140); apps.Controls.Add(al); var ar = Row(apps); var mine = Look.Button("Agent Control for this app", (o, e) => { _ui.Press("agent"); refresh(); }); ar.Controls.Add(mine);
                apps.Controls.Add(Look.Words("Each app is reached only while its own Agent Control is on.", DockStyle.Top, 26, Look.Soft));

                // 2. chats that know the server
                var chats = Page("Chats"); var cl = Look.List("Chat", 190, "BIMja's server", 160, "Settings file", 400); chats.Controls.Add(cl); var cr = Row(chats);
                Button add = null, take = null; void Client(string what) => Look.Try(f, () => { if (cl.SelectedItems.Count != 1) throw new AgentException("Choose a chat in the list first."); var id = (string)cl.SelectedItems[0].Tag; var r = Tool(what, id); refresh(); Look.Say(f, r.Str("in_words")); });
                add = Look.Button("Add BIMja to this chat", (o, e) => Client("add")); take = Look.Button("Take BIMja out", (o, e) => Client("remove")); cr.Controls.Add(add); cr.Controls.Add(take);
                cr.Controls.Add(Look.Button("ChatGPT on the web", (o, e) => Look.Try(f, () => { var start = Path.Combine(Installed.Str("root") ?? "", "CONNECT-CHATGPT-WEB.cmd"); if (!File.Exists(start)) throw new AgentException("The start file was not found on this PC. Run INSTALL-BIMJA.cmd from the BIMja package again."); Process.Start(new ProcessStartInfo(start) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(start) }); })));
                chats.Controls.Add(Look.Words("Adding writes BIMja (bimjaagent) into that chat's own settings on this PC, for ChatGPT as a plugin, and keeps a copy of the earlier file. Restart the chat afterwards. ChatGPT on the web is connected in a window of its own, through OpenAI's tunnel, for as long as that window is open.", DockStyle.Top, 58, Look.Soft));

                // 3. other MCP servers passed on
                var servers = Page("Servers"); var sl = Look.List("Server", 160, "Used", 60, "Command", 520); servers.Controls.Add(sl); var sr = Row(servers);
                List<object> Servers() => Settings.Read().List("servers") ?? new List<object>();
                sr.Controls.Add(Look.Button("Add server", (o, e) => Look.Try(f, () =>
                {
                    var name = Look.AskText(f, "Add a server", "A short name for it: letters, digits and _."); if (string.IsNullOrEmpty(name)) return; if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-z][a-z0-9_]{0,19}$")) throw new AgentException("Use up to 20 small letters, digits and _, starting with a letter."); if (Servers().Any(x => Args.Of(x).Str("name") == name)) throw new AgentException("There is a server with that name.");
                    var command = Look.AskText(f, "Add a server", "The program that starts it, for example C:\\Tools\\node.exe. It runs with your Windows rights: add only what you trust."); if (string.IsNullOrEmpty(command)) return; var rest = Look.AskText(f, "Add a server", "Its arguments, separated by | (leave empty for none)."); if (rest == null) return;
                    var l = Servers(); l.Add(new Dictionary<string, object> { ["name"] = name, ["command"] = command, ["args"] = rest.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(x => (object)x.Trim()).ToList(), ["on"] = true }); Settings.Set("servers", l); refresh();
                })));
                sr.Controls.Add(Look.Button("Use / do not use", (o, e) => Look.Try(f, () => { if (sl.SelectedIndices.Count != 1) return; var l = Servers(); var d = (Dictionary<string, object>)l[sl.SelectedIndices[0]]; d["on"] = !(d.TryGetValue("on", out var on) && on is bool b && b); Settings.Set("servers", l); refresh(); })));
                sr.Controls.Add(Look.Button("Remove", (o, e) => Look.Try(f, () => { if (sl.SelectedIndices.Count != 1) return; var l = Servers(); l.RemoveAt(sl.SelectedIndices[0]); Settings.Set("servers", l); refresh(); })));
                servers.Controls.Add(Look.Words("Other MCP servers on this PC that BIMja passes on to the chat, such as the rendering studio. The BIMja app needs no entry here. Their tools show in the chat as <server>__<tool> after it restarts.", DockStyle.Top, 40, Look.Soft));

                // 4. plugin files
                var plugins = Page("Chat plugins"); var pl = Look.List("File or folder", 560, "", 180); plugins.Controls.Add(pl); var pr = Row(plugins);
                List<object> Paths() => Settings.Read().List("plugins") ?? new List<object>();
                pr.Controls.Add(Look.Button("Show in folder", (o, e) => Look.Try(f, () => { if (pl.SelectedItems.Count != 1) throw new AgentException("Choose a line first."); var x = (string)pl.SelectedItems[0].Tag; Process.Start("explorer.exe", File.Exists(x) ? "/select,\"" + x + "\"" : "\"" + x + "\""); })));
                pr.Controls.Add(Look.Button("Add path", (o, e) => Look.Try(f, () => { using (var d = new OpenFileDialog { Title = "Add a chat plugin", Filter = "Chat plugins (*.zip;*.mcpb;*.plugin)|*.zip;*.mcpb;*.plugin|All files|*.*" }) if (d.ShowDialog(f) == DialogResult.OK) { var l = Paths(); if (!l.Contains(d.FileName)) l.Add(d.FileName); Settings.Set("plugins", l); refresh(); } })));
                pr.Controls.Add(Look.Button("Remove path", (o, e) => Look.Try(f, () => { if (pl.SelectedItems.Count != 1) return; var l = Paths(); l.Remove((string)pl.SelectedItems[0].Tag); Settings.Set("plugins", l); refresh(); })));
                plugins.Controls.Add(Look.Words("On this PC the page Chats adds BIMja, with nothing to upload. For chats on the web and on a phone, upload bimjaagent.zip (ChatGPT: Plugins, Add, Upload plugin archive): there it runs BIMja inside the chat, with no server, and writes task files. bimjaagent-desktop.zip is the plugin with direct control, only for a desktop app that Chats could not add it to.", DockStyle.Top, 58, Look.Soft));

                // 5. what ran
                var ran = Page("Activity"); var rl = Look.List("When", 130, "App", 90, "From", 130, "What", 270, "Steps", 50, "", 90); ran.Controls.Add(rl);

                refresh = () =>
                {
                    al.Items.Clear(); var links = new Dictionary<string, Args>(); foreach (var x in Directory.GetFiles(Folders.Links, "*.json")) try { var a = new Args(Json.ParseObject(File.ReadAllText(x), "A link")); Process.GetProcessById(a.Int("pid", 0)); links[a.Str("app") + a.Str("pid")] = a; } catch (Exception) { /* that app has closed */ }
                    foreach (var a in new[] { "navisworks", "revit", "autocad" })
                    {
                        var on = links.Values.Where(l => l.Str("app") == a).ToList();
                        if (on.Count == 0) al.Items.Add(new ListViewItem(new[] { TaskFile.AppName(a), "off", "", "" }) { ForeColor = Look.Soft });
                        foreach (var l in on) al.Items.Add(new ListViewItem(new[] { TaskFile.AppName(a) + " " + l.Str("version"), "on", l.Str("document", ""), l.Str("since", "").Replace('T', ' ') }) { ForeColor = Look.Good });
                    }
                    cl.Items.Clear(); try { foreach (var x in Tool("status").List("clients")) { var a = Args.Of(x); cl.Items.Add(new ListViewItem(new[] { a.Str("name"), a.Str("words"), a.Str("file") }) { Tag = a.Str("id"), ForeColor = a.Bool("added") ? Look.Good : a.Bool("found") ? SystemColors.WindowText : Look.Soft }); } add.Enabled = take.Enabled = true; } catch (AgentException e) { cl.Items.Add(new ListViewItem(new[] { "", "", e.Message }) { ForeColor = Look.Red }); add.Enabled = take.Enabled = false; }
                    sl.Items.Clear(); foreach (var x in Servers()) { var a = Args.Of(x); sl.Items.Add(new ListViewItem(new[] { a.Str("name"), a.Bool("on") ? "yes" : "no", a.Str("command") + " " + string.Join(" ", a.Strings("args")) }) { ForeColor = a.Bool("on") ? Look.Good : Look.Soft }); }
                    pl.Items.Clear(); var root = Installed.Str("root"); var own = root == null ? new string[0] : new[] { "bimjaagent.zip", "bimjaagent-desktop.zip", "bimjaagent.mcpb" }.Select(n => Path.Combine(root, "chat", n)).Where(File.Exists).ToArray();
                    foreach (var x in own) pl.Items.Add(new ListViewItem(new[] { x, "comes with BIMja" }) { Tag = x }); foreach (var x in Paths().OfType<string>()) pl.Items.Add(new ListViewItem(new[] { x, File.Exists(x) || Directory.Exists(x) ? "added by you" : "not there any more" }) { Tag = x, ForeColor = File.Exists(x) || Directory.Exists(x) ? SystemColors.WindowText : Look.Red });
                    rl.Items.Clear(); foreach (var a in Activity.Last(200)) rl.Items.Add(new ListViewItem(new[] { a.Str("at", "").Replace('T', ' '), TaskFile.AppName(a.Str("app")), a.Str("from"), a.Str("title"), a.Str("steps"), a.Str("state") }) { ForeColor = a.Str("state") == "done" ? SystemColors.WindowText : Look.Warn });
                };
                body.Controls.Add(tabs); var close = Look.Button("Close", (o, e) => f.Close(), true); bar.Controls.Add(close); bar.Controls.Add(Look.Button("Refresh", (o, e) => Look.Try(f, refresh))); bar.Controls.Add(Look.Button("Open BIMja folder", (o, e) => Look.Try(f, () => Look.Open(Folders.Made(Folders.Files))))); f.CancelButton = close;
                f.Shown += (o, e) => Look.Try(f, refresh); f.ShowDialog(owner);
            }
        }
    }
}
