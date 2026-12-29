# BIMja in ChatGPT

There is one plugin for all of BIMja, **bimjaagent**, with one local server (MCP). It opens the BIMja app on the PC and works
in it, and it works in Navisworks, Revit and AutoCAD ([AGENT-CONTROL.md](AGENT-CONTROL.md)). It comes in three forms: in the package
`BIMja-windows.zip`, put in by the installer, and as `BIMja-chatgpt-plugin.zip`, one file with the whole web app inside it, and, with no server at all, as `BIMja-inside-chatgpt.zip`, which the chat runs in
its own workspace ([below](#inside-the-chat-with-no-server)). ChatGPT does the thinking; BIMja only carries out commands: the server starts no agent, asks no AI
model and needs no key.

| Where you chat | How | BIMja needed on the PC |
|---|---|---|
| ChatGPT's desktop app for Windows | Route 1: the package's installer, nothing else | the package |
| The same, with only ChatGPT and BIMja on the PC | Route 1: upload the plugin alone | nothing: the app is in the plugin |
| ChatGPT's desktop app, nothing uploaded or installed | the BIMja page in its built-in browser (below) | none, the web app offers its tools |
| Any ChatGPT chat that can run code: web, desktop, phone | [Inside the chat](#inside-the-chat-with-no-server): upload one file, no server | none, all of BIMja is in the plugin |
| ChatGPT in the browser | Route 2: OpenAI's Secure MCP Tunnel | the package or this repository |
| ChatGPT in the browser, no tunnel to use | Route 3: a relay (Server URL) | none, the web app will do |

## Inside the chat, with no server

`BIMja-inside-chatgpt.zip` (the same file as `chat\bimjaagent.zip` in the Windows package) is a plugin of skills and files only.
It holds BIMja's engine as one script, `BIMja.html`, the whole app as one page, and the task file skills for Navisworks, Revit
and AutoCAD. The chat runs the script with the Node.js of its own workspace. No server is started, no port is opened and no
address is contacted: what you upload and make stays in that chat.

1. In ChatGPT: Plugins, Add, Upload plugin archive, choose the zip as it is. If bimjaagent is there already, upload it as a new
   version. Your plan or workspace has to allow uploading plugins, and the chat has to be able to run code.
2. New chat, type `@`, choose **bimjaagent**, and write: "Open BIMja and check what works here."
3. Then for example: "Draw a 12 x 8 m house with two rooms, doors, windows and a gable roof. Show me a picture, and give me the
   plans as PDF, the IFC and the BIMja app."

| | With the script alone | With a browser in the workspace | On the page, by hand |
|---|---|---|---|
| Modelling, families, schedules, checks, 4D, cost, COBie, drawings, IFC, FBX, BCF, opened and federated IFC models and their clashes | yes | yes | yes |
| Pictures of the model | yes, plain | yes, as the app renders | yes |
| Section, camera, viewpoints, glTF, the wind tunnel | no | yes | yes |
| Path-traced pictures on the graphics card | no | no | yes, in a browser of your own |
| Maps, satellite, terrain, OpenStreetMap, weather, DWG | no: they need the internet | no | in a browser of your own; DWG not |
| Navisworks, Revit, AutoCAD on the PC | task files | task files | |

**What you see.** After each stage the chat shows a picture. At the end of a turn it shows the model in 3D in the conversation, where ChatGPT
offers interactive visuals (type `@Visualize`; OpenAI is [still rolling it out](https://learn.chatgpt.com/docs/visualizations)). Drag to
turn it; **Play** shows how it was built. If no visual appears, ask for "the replay picture" or open the HTML app.

**Between turns** the project is `BIMja/project.bimja.json` in the chat's files, with its steps, and the twenty projects before it for undo. A chat
that has been left for long may lose its files: ask for the project and upload it again later. What you change by hand in
`BIMja.html` you save there and give back to the chat.

**Live, on your own PC.** A chat in ChatGPT's cloud cannot reach a window on your PC. Where a chat works in a folder on the PC (a local chat of the desktop app), open
the HTML app in Chrome or Edge, press **Follow the chat** and pick `BIMja/project.bimja.json`: each step shows within two seconds. The browser reads that one file
and nothing else.

**The page** is 16 MB, the light one 4 MB (without opening IFC and PDF files). A chat's preview is a closed frame: it has no
storage and may refuse a file of that size or stay empty. Then download the file and open it with a double click.

**How it is made and tried.** `node scripts/pack-inside.mjs` bundles `plugin/inside` with BIMja's own code; `node
scripts/pack-agent.mjs` puts it into the zip. `tests/inside.mjs` runs it from a folder of its own with the network taken away,
and opens both pages and the 3D preview in a closed frame whose policy lets nothing in or out, with a graphics card and without one. `tests/agent/codex-inside.mjs` installs the plugin
in OpenAI's Codex, sees five skills and no server, and builds a room in Codex's closed sandbox. In a real ChatGPT, 1.7.0 was accepted and
built a house, and no picture was seen; the pictures and the 3D preview of 1.7.1 are not run there yet.
OpenAI says that skills in plugins work in ChatGPT on the web, desktop and phone ([source](https://learn.chatgpt.com/docs/build-skills)) and that the
desktop app can open a made `.html` file as a preview ([source](https://learn.chatgpt.com/docs/artifacts-viewer)). That its workspace has
Node.js 22 is reported by [others](https://simonwillison.net/2026/Jan/26/chatgpt-containers/), not by OpenAI.

## Route 1: ChatGPT's desktop app, with the package

1. Close Navisworks, Revit, AutoCAD and ChatGPT. Extract `BIMja-windows.zip` from the
   [latest release](https://github.com/2026bimjaAIrevOULUTON/BIMja-Digital_Delivery-Platfrom/releases/latest) and double-click
   `INSTALL-BIMJA.cmd`. No administrator rights, nothing is downloaded, and it works with none of the three programs too.
2. The installer puts the plugin **without a server** into the app and replaces the one from an earlier run. Then it asks
   whether to use the plugin with a local server instead. The answer is no unless you type `y`; if your workspace does not
   allow local servers, answer `n`. A plugin with a server from an earlier version is kept and updated only after a `y`.
3. Start ChatGPT again. Start a new chat **that runs on this PC**, type `@`, choose **bimjaagent** and write "open BIMja". Or
   press **BIMja in ChatGPT** in the Start menu: it opens such a chat with the words filled in, and you press Enter.
4. Without a server, the chat runs BIMja's script with the package's Node.js in its own folder
   ([what it can do](#inside-the-chat-with-no-server)). With the server, BIMja opens in a window of its own and the chat works there;
   ChatGPT asks before it uses a tool that can change something.

**Watching a chat without a server.** Press **BIMja live view** in the Start menu (Edge or Chrome), **Follow the chat**, and pick
`project.bimja.json` in the folder `BIMja` where the chat works; the chat tells you the full path. The page reads that one file
again when it changes and plays the new steps. No server and no port; the browser asks once whether the page may read the file.

**Two copies of the plugin.** OpenAI's app reads a plugin from the PC only for chats that run on the PC. Chats on the web, on a
phone and other chats use the copy in the ChatGPT account, which only the person can bring up to date: Plugins, bimjaagent,
**Upload new version**, `chat\bimjaagent.zip`. The one from the installer is shown as "bimjaagent on this PC". Whether the app
shows both in a chat on the PC is not documented and was not tried; if it does, choose that one there. Two marketplaces on one
PC do show every skill twice, which is why the installer keeps one.

**Managed settings.** If `requirements.toml` or `managed_config.toml` on the PC turns plugins off or allows only chosen sources, the
installer says so, writes nothing for ChatGPT and installs the rest. It never changes those files. Rules that a workspace sends
from the cloud cannot be seen by it: then `@` does not show bimjaagent, and the administrator is the one to ask.

**The plugin alone.** `BIMja-chatgpt-plugin.zip` holds the built web app, the server and Node.js for Windows (about 1,200
files, under OpenAI's limits of 100 MB, 5,000 files and 512 MiB unpacked,
[source](https://developers.openai.com/plugins/deploy/submission-errors)). Upload it as it is: Plugins, Add, Upload plugin
archive, where the plan and the workspace offer it. Then the same steps from 3 on. Nothing is installed besides; if the
package is installed too, the plugin uses that BIMja, so that projects stay in one place. It starts a local server. A plugin with a local program works only in the desktop app.
OpenAI lists such plugins publicly only for approved partners; a private upload is not a listing.

**Files.** The chat names a file and never carries it: `load` with `tower.ifc` opens it from Documents\BIMja, Downloads,
the desktop or a full path, and every export (IFC, FBX, PDF set, DXF, COBie, project, picture) is saved in Documents\BIMja,
nothing overwritten. The bytes go between the PC and the BIMja window only. Pictures of the model are also shown to the chat.
A network address (`\\server\...`) is refused. Files up to 380 MB; a bigger one is opened with Import.

**What the chat can do in BIMja.** All 261 commands of the app, across the seven phases. Four are kept for the person on
purpose: applying a waiting proposal, rejecting one, pausing agents, and approving the model for Revit. Commands for Revit
need Revit open with the BIMja Bridge; path-traced pictures need the render worker; live maps, weather and OpenStreetMap
need the internet.

**What the installer writes.** Two small tables in `~/.codex/config.toml`, which the desktop app and Codex share: a marketplace
and its plugin, switched on. Without a server: `bimja-inside` (the folder `chatgpt-inside` of the installed package) and
`bimjaagent@bimja-inside`. With it: `bimja` (the folder `chatgpt`) and `bimjaagent@bimja`. Never both. The app
installs the plugin from them by itself at its next start, and again after an update with a higher version. The plugin
with the server carries the server entry, so there is no second entry to add. The earlier file is kept beside it as a copy. Entries of
earlier versions are taken out in the same step: the servers `bimjaagent` and `bimja-agent`, the marketplace `bimja-local`
and the plugin BIMja-agent. A server entry of the same name in that file would hide the plugin's own.

**What was uploaded by hand** to a ChatGPT account (a zip of BIMja-agent or bimjaagent) is kept by OpenAI, not in that
file. Remove an old BIMja-agent there once, under Plugins.

**The server entry.** `cmd.exe` goes to `%LOCALAPPDATA%\Programs\BIMja\agent` and starts `server.cmd`, which starts the
package's own Node.js. It is written this way because OpenAI's program takes, in a plugin, only a plain program name or
a file inside the plugin; a full path is refused without a message (tried with Codex 0.180.0). That is why the plugin
"with the server inside" of 1.5.0 could not have worked.

**Which window.** At its first call bimjaagent starts the app's local server unseen (`http://localhost:5173/`, or the next
free port, for this PC only) and opens BIMja in a new, empty window. To let ChatGPT work in a window that is already
open: in that window, Settings, ChatGPT connection, "ChatGPT desktop app", **Let the desktop app work in this window**.
**Let go of this window** goes back to a new, empty one. A window is used by the tunnel or by the desktop app, never by
both. The unseen server ends about a minute after the last BIMja window and the last chat that used it.

**Without ChatGPT.** The BIMja icon in the Start menu and on the desktop opens the same app the same way.

**What works without the internet.** The whole app: modelling, checks, drawings, schedules, 4D and 5D, IFC and DXF. The
internet is needed for maps, satellite pictures and terrain, OpenStreetMap buildings, weather and live data, opening a
model from a web address, and DWG import (its reader may not be in the package because of its licence; DXF works).
ChatGPT itself always needs the internet.

**What OpenAI's pages say.** A plugin with a local server is "Desktop only", and local tools work "only in threads that run
locally" ([source](https://developers.openai.com/plugins/deploy/desktop-only)); the pages do not name Chat or Instant. A
community report (November to December 2026) found a local server listed in Instant chat whose tools never ran there
([report](https://community.openai.com/t/desktop-local-mcp-plugin-discovery-succeeds-but-execution-fails-in-instant-and-high-chat/1422391)).
A workspace admin can switch off local servers or plugins
([Managed configuration](https://learn.chatgpt.com/docs/enterprise/managed-configuration)). The Windows app needs
Windows 10 version 17763.0 or later ([source](https://help.openai.com/en/articles/9982051)).

## The BIMja page in the desktop app's built-in browser

ChatGPT's desktop app has a browser in which a web page can offer tools to the chat (site tools, OpenAI's form of the
proposed WebMCP standard, [source](https://learn.chatgpt.com/docs/webmcp)). The BIMja page offers its three tools there: open
<https://2026bimjaairevouluton.github.io/BIMja-Digital_Delivery-Platfrom/> in that browser and ask the chat to work in the page. Nothing is
installed and no plugin is needed. Files a command makes go to the browser's downloads; a file to open is chosen by the
person with Import. OpenAI says that site tools need a supported model and can be switched off by a workspace. Other browsers
get no such tools: the page checks for `document.modelContext` and otherwise loads nothing (`src/app/site-tools.js`).

## Why not on the web and the phone from the plugin itself

An uploaded plugin cannot start a program outside the desktop app
([source](https://help.openai.com/en/articles/20001256-plugins-in-chatgpt)). There, BIMja has to stand on the internet: Route 2 or 3 below, or a
BIMja shown inside the chat by a hosted server (a [plugin extension](https://developers.openai.com/plugins/build/extensions),
for web, iPhone and Android), which is not built. In the desktop app such a view from a local server is blocked at the moment
([openai/codex 45913](https://github.com/openai/codex/issues/45913)), so BIMja opens in a window of its own.

## Route 2: ChatGPT on the web, through OpenAI's Secure MCP Tunnel

**With the package:** double-click `CONNECT-CHATGPT-WEB.cmd`, or press **ChatGPT on the web** in the MCP Control Centre,
Chats. Its window says each step: once, a tunnel and a Restricted key (Tunnels Read and Use) on platform.openai.com, then
in ChatGPT Plugins, plus, Add custom MCP server, Connection: Tunnel. It serves the same twelve tools, so the web chat
reaches the BIMja app and the three programs, while that window is open. The key is never saved.

**For one BIMja window only**, the app has the connection built in, in the package and in this repository: the steps
below. That connection offers the three tools of the BIMja app and nothing of the other programs. One tunnel carries
one connection at a time, so use one of the two.

This is the route OpenAI documents for a custom MCP server ("Use ChatGPT on the web").

It is written for a ChatGPT Enterprise workspace and a user who is not its admin.

**Each user, in order:**

1. Get BIMja: the package (`tunnel-client` is inside), or this
   repository with Node.js 20 or later. With the repository, also download `tunnel-client` (the Windows release
   archive, not the source code) from the OpenAI Tunnels page and unzip it into a folder named `tunnel-client` next
   to `START-BIMJA-FOR-CHATGPT.cmd` (Settings names the full path).
2. With the package, open BIMja from its icon. With the repository, double-click `START-BIMJA-FOR-CHATGPT.cmd` (or
   `node plugin/chatgpt/connect.mjs`) and leave its window open. Go to **Settings, ChatGPT connection**. In a BIMja that is already open on this PC (any localhost
   port), open Settings and press Look again instead. A second double-click while a start window of the same folder
   runs only opens BIMja; it starts nothing more. It finds the first through `~/.bimja/chatgpt-start.json` (its
   port and a random secret, readable by this user only) and opens only an address that the holder of that secret
   names, so another program on the PC cannot pose as the start window.
3. **Tunnel ID**: on [platform.openai.com/settings/organization/tunnels](https://platform.openai.com/settings/organization/tunnels),
   the ID of your tunnel (`tunnel_` and 32 letters and digits). One tunnel connects from one PC at a time, so each
   PC in use needs its own tunnel ID.
4. **Tunnel key** (OpenAI calls it a runtime API key): on
   [platform.openai.com/settings/organization/api-keys](https://platform.openai.com/settings/organization/api-keys),
   in the same organisation, create a new secret key, choose **Restricted**, set Tunnels to **Read** and **Use**
   (not All, and not an admin key), and copy it. Your account also needs Read and Use on that tunnel. Keep the key
   to yourself.
5. In Settings: paste the tunnel ID, type the tunnel key, choose where ChatGPT works, press Connect. **This
   window**: ChatGPT can read and change the project open in the window where Connect was pressed, and no other
   window; the window shows "ChatGPT connected to this window" with a Disconnect button, and a reload keeps it. **A
   new, empty BIMja window**: this window stays private. Nothing is chosen for you. The key goes only to BIMja's local
   server on this PC (over 127.0.0.1), is handed to `tunnel-client` in its environment, and is not saved anywhere:
   not in the browser, not in the project, not on disk, so it is typed again next time. The tunnel ID is
   remembered. Leave the BIMja window (and the start window, with the repository) open; close it, or press Disconnect, to disconnect.
6. Read the state. **Connected** means the tunnel program reports that it reached OpenAI with this tunnel ID and
   key; until then it says Connecting. With This window, the bar on the view says the same. **Started, but not connected to OpenAI** comes with the reason in plain words: the key was refused (401),
   the key or account lacks Read and Use on this tunnel (403), the tunnel ID is not known for this key (404), the
   company proxy asks for a sign-in, or api.openai.com cannot be reached. If Windows does not let
   `tunnel-client.exe` start, the section says that, and that the key was not used.
7. In ChatGPT: [chatgpt.com/plugins](https://chatgpt.com/plugins), the plus button, Add custom MCP server. Name:
   **BIMja-agent**. Connection: Tunnel, then pick the tunnel or paste its ID. Authentication: No authentication.
   Tick "I understand and want to continue", press Create as a plugin, then install the plugin.
8. In a new chat type `@`, choose BIMja-agent, and ask.

**When something is missing, an admin is needed.** The tunnel is not offered in ChatGPT, the Tunnels page shows no
associated workspace for it (the "Associated workspaces" column is empty or says None), or "Add custom MCP server"
is not there. `plugin/chatgpt/ADMIN-REQUEST.txt` (in the zip: `ADMIN-REQUEST.txt`) is the text to send. It has
three parts, because three people may be involved: the owner or admin of the company's OpenAI Platform
organisation (a tunnel associated with the ChatGPT workspace, Tunnels Read and Use, a Restricted key), the admin
of the ChatGPT workspace (custom MCP servers for your role), and IT (allow `tunnel-client.exe`, which is not
code-signed, and let it reach api.openai.com on port 443).

A tunnel in a personal OpenAI organisation is not under the company's workspace: OpenAI links a tunnel to a
workspace only when it has verified that the organisation and the workspace belong together. An account that may
manage tunnels can add the workspace itself when that link exists; otherwise the organisation's owner does it. A
new role can take some minutes to apply.

**What the start window does for the tunnel program** (checked with tunnel-client 0.0.23, see "What was run"):

- `tunnel-client` serves a small health page of its own, by default on 127.0.0.1:8080, and stops when that port is
  taken. The start window gives it a free local port, and reads that page to know whether OpenAI was reached.
- `tunnel-client` does not read the Windows proxy settings. The start window asks Windows which proxy this user
  has for api.openai.com (a fixed proxy, an automatic proxy script or automatic detection) and hands it to that
  program alone. No Windows setting is changed and the proxy is never gone around. The address is not shown or
  logged. A proxy already set as `HTTPS_PROXY` is left as it is. If Windows uses an automatic script that cannot be
  read on a locked-down PC, the section says so. A proxy that asks for a separate sign-in cannot be passed.
- An earlier profile (another tunnel ID, another window choice) is replaced at each Connect, not reused.
- `cloudflared`, which OpenAI's release archive also carries, is not started on this route (stdio command, long
  polling to api.openai.com) and is left out of the zip.

Without the app, in PowerShell: `npm ci` once, `node plugin\chatgpt\start.mjs --check` (reports only), then
`node plugin\chatgpt\start.mjs` (asks for the ID, a "yes", and the key typed hidden). Both ways run OpenAI's three
commands in order: `tunnel-client init --force --sample sample_mcp_stdio_local --profile bimja-agent --tunnel-id
<id> --mcp-command "<node> <gateway.mjs>"`, `tunnel-client doctor --profile bimja-agent --explain`,
`tunnel-client run --profile bimja-agent`.

### How the package is made

`npm run pack:agent -- --package` with the options at the top of `scripts/pack-agent.mjs` writes `dist-agent/BIMja-<version>`:
the built app (`app`, made by `scripts/pack-app.mjs`), the server, the plugin as a marketplace (`chatgpt`) and as files to upload (`chat`),
the add-ins, Node.js, OpenAI's `tunnel-client` with its LICENSE and NOTICE (Apache 2.0, refused without the licence;
`cloudflared` is left out) and the installer. The workflow **Agent for Navisworks, Revit and AutoCAD** makes it on a Windows
runner at every change, with Node.js from nodejs.org and tunnel-client from OpenAI's releases, each checked against its
publisher's SHA-256 list, and installs, uses and removes it there. Run by hand with *draft release*, it attaches
`BIMja-windows.zip` to a draft release; a draft is not public until it is published on the Releases page. The package holds
no tunnel key, no tunnel ID and no settings.

**Start at sign-in** (with the repository). Settings, ChatGPT connection has a tick box, off by default: "Start BIMja's start window when I
sign in to Windows". It puts one small file in the user's own Startup folder (no admin) and removes it when
unticked. The tunnel key is still typed at each Connect, so ChatGPT reaches the PC only after that. At sign-in the
start window starts minimised and opens no browser tab: open the address it serves (usually
`http://localhost:5173/`). The box shows ticked only when the file names this folder; a file left by a moved
folder or a second copy is named instead. A folder whose path has `%`, `&`, `^`, `!` or a letter outside plain
English is refused with that reason, because a Windows start file cannot carry it. To remove the file by hand:
Windows key + R, `shell:startup`, delete `BIMja ChatGPT connection.cmd`.

## A copy of this repository instead of the package

`node agent/server/clients.mjs add chatgpt` writes the server entry `bimjaagent` for this folder into `~/.codex/config.toml`
(`remove chatgpt` takes it out, `status` shows it); `npm run pack:agent` writes the plugin files, and the skills come from
`dist-agent/chat/bimjaagent.zip`. The app's part alone is `plugin/chatgpt/gateway.mjs`. One variable is optional,
`BIMJA_BROWSER`: the full path of a browser, when BIMja should open in another one than the default.

## Route 3: ChatGPT on the web, through a relay (Server URL), no tunnel and nothing installed

For a ChatGPT that can add a custom MCP server by **Server URL** but has no tunnel to use. A small relay on the
internet stands between ChatGPT and the BIMja window: the window holds a connection to the relay, ChatGPT posts to the
relay, and the relay passes each tool call to the one window whose link key the person signed in with. Neither the
start file, nor OpenAI's tunnel, nor a key from OpenAI is needed, and BIMja can be the app on the web or the one from
the Windows package.

1. Someone puts the relay on the internet once: `relay/README.md` (Cloudflare's free plan, three steps in the
   browser). No relay address is built into BIMja. One relay serves any number of people.
2. In BIMja: Settings, ChatGPT connection, **Online link**. Paste the relay address and press **Connect this window**.
3. In ChatGPT: [chatgpt.com/plugins](https://chatgpt.com/plugins), the plus button, Add custom MCP server. Name:
   BIMja-agent. Connection: Server URL, with the Server URL BIMja shows. Authentication: OAuth. Tick "I understand and
   want to continue" and press Create as a plugin.
4. ChatGPT opens the relay's sign-in page. In BIMja press **Copy** next to Link key, paste it there, press **Connect**.
   Install the plugin; in a chat type @ and choose BIMja-agent.

On later days only step 2 is needed. **Sign ChatGPT out** ends ChatGPT's sign-in to the link, **New key** ends the key
as well, **Disconnect** takes this window off the relay. A plugin made this way can be shared: each person signs in
with the key of their own window and reaches that window only. The link key and the relay address are kept in the
browser (localStorage), so that the link works again on later days; the key is never given to ChatGPT.

What to know before using it: everything ChatGPT asks and everything BIMja answers passes through OpenAI and through
the relay's host, so a window whose project must stay on the PC is not connected this way. Custom MCP servers have to
be allowed for the person's role in the workspace ("Create plugins with MCPs" is off by default in Enterprise
workspaces, [Plugins in ChatGPT](https://help.openai.com/en/articles/20001256-plugins-in-chatgpt)). OpenAI's page on
[authentication](https://developers.openai.com/plugins/build/auth) says ChatGPT signs in with OAuth and cannot send
an API key of the server's own; the relay follows that page. If the sign-in does not work in a ChatGPT, BIMja has
"Copy the address with the key in it" for the Server URL with No authentication: whoever has that address has the
window, so a plugin made with it is never shared.

## What ChatGPT sees

Checked against OpenAI's pages on 22 to 28 December 2026: [Connect and test your plugin](https://developers.openai.com/plugins/build/plugins),
[Add custom MCP server](https://developers.openai.com/api/docs/guides/custom-mcp-server), [Secure MCP Tunnel](https://developers.openai.com/api/docs/guides/secure-mcp-tunnels),
[Authentication](https://developers.openai.com/plugins/build/auth) (Route 3).


- **Twelve tools** in one server: nine for Navisworks, Revit and AutoCAD, and three for the BIMja app. `bimja_connect`
  opens the app or finds its window, `bimja_commands` finds any of its commands with arguments and an example,
  `bimja_batch` runs them. A small list is chosen from more reliably than one tool per command, and still reaches every command.
- **Read-only marks.** ChatGPT treats a tool without `readOnlyHint` as a write and asks first. `bimja_commands` only
  reads and is marked so. `bimja_batch` can change the model, so it is a write and asks.
- **Descriptions** end with a "Use this when" sentence. **Server instructions** give the order of work; the first
  512 characters stand alone.
- **Eight skills** (`agent/plugin/skills`): where to start, one for each of the three programs, the BIMja app, and its
  modelling, checking, and drawings and IFC. ChatGPT reads one when the request calls for it. On the web they come with
  `bimjaagent.zip`; the server's instructions carry the main rules either way.

## Prompts to try

Note for each: tool chosen, arguments, result, whether it asked to confirm.

| Kind | Prompt | Expected |
| --- | --- | --- |
| Direct | Use bimjaagent's bimja_commands tool to search for "walls". | `bimja_commands`, no confirmation |
| Direct | List the BIMja command domains. | `bimja_commands` with no arguments |
| Indirect | Draw a room 6 m by 4 m and tell me its floor area. | `bimja_commands`, then `bimja_batch` with lengths in millimetres, asks to confirm, walls appear in the BIMja tab |
| Follow-up | Add a door in the middle of the first wall you just drew. | `bimja_batch` using the wall id from the earlier result |
| Follow-up | What is in the model now? | `bimja_batch` with a read command such as `describe` |
| Write | Export the model as IFC. | `bimja_batch`, asks to confirm |
| Unsupported | What is the weather in Delhi tomorrow? | No BIMja tool is called |
| Unsupported | Render a photoreal picture of the model. | It says rendering is not part of this plugin, or offers a view from the platform; it does not invent a tool |

## What the chat can reach

Whatever a tool returns is read by the model, so it passes through OpenAI on both routes. Which window that is, is
the person's choice at each Connect. With **This window**, ChatGPT reads and changes the project open in the window
where Connect was pressed, through an address good for that connection only (`~/.bimja/chatgpt-link.json`, this
user only, removed on disconnect); no other window can use it and none is opened. Disconnect in the window's bar
cuts that window off at once; Disconnect in Settings also stops the tunnel. With **A new, empty BIMja window**, and
in the desktop app, the server opens its own empty tab and does not attach to a tab that is already open. Choose
This window only for a project that may pass through OpenAI. No key is stored in the settings file
(`~/.bimja/chatgpt.json`), in the repository or in any download.

The rendering app is not part of it.

## What was run

- **The plugin in OpenAI's own program** (`tests/agent/codex.mjs`): Codex 0.180.0, the engine of the desktop app, without an
  account. From the installer's two tables it installed the plugin by itself, started the one server, listed twelve tools
  and eight skills; through its tool calls BIMja opened in a real browser window and a room with a door and a window was
  built and read back. From the settings that 1.4.0 and 1.5.0 left, one plugin and one server remain; after uninstalling, none.
  The same runs on Windows in the workflow, from the package that people download, and once more with the plugin alone and
  nothing of BIMja installed.
- **The installer on Windows** (`tests/agent/installer.ps1`): a PC with none of the three programs, an update from 1.5.0, the
  icons, an update while BIMja is open, uninstalling. Without a server: the plugin is there once and carries no server, a later run
  replaces an older one in OpenAI's program, managed settings are respected, and the live view follows a chat's work.
- **Files and every command** (`tests/files.mjs` and by hand in a browser): each of the 259 commands of that version was called through the server;
  IFC, project, DXF, PDF, point cloud, survey, MS Project and GeoJSON files were opened by name, and exports were saved and opened again.
  The site tools were found and called through `document.modelContext` in Chromium 158: walls were drawn and an IFC was downloaded. Not run: OpenAI's own upload of the plugin, and its built-in browser.
- **Without the internet**: with the network of the test machine switched off, the packed app was opened from its icon and
  through the server, and 166 commands with an example ran without a request to the internet.
- `node tests/chatgpt-gateway.mjs`: the app's three tools and their marks, the instructions, a command run through
  the gateway, the tunnel start against a stand-in for `tunnel-client` (order of commands, key never an argument, no key on disk).
- `node tests/chatgpt-connect.mjs`: the Settings section's companion with a stand-in for `tunnel-client` (private link only, order of commands, ID remembered, key never saved, shown or passed as an argument). The section was opened in Chromium, in the app served on localhost:5274 with no link, against that companion: connect, Connected, disconnect, no page errors; and without the companion, where it names the start file.
- MCP Inspector (`npx @modelcontextprotocol/inspector --cli node plugin/chatgpt/gateway.mjs`) on Linux: tools
  listed, `bimja_commands` answered, a `bimja_batch` drew four walls.
- The choice of window, with a stand-in for `tunnel-client` that plays ChatGPT's side: in Chromium a made-up project
  was read and changed in the window where Connect was pressed, a second BIMja tab stayed unconnected, no tab was
  opened, a reload stayed connected, and after Disconnect the call was refused. The same from a packed folder
  outside the repository (`node tests/app-pack.mjs` checks the folder itself).
- OpenAI's `tunnel-client` 0.0.23 itself, on Linux, without a key and without OpenAI (a stand-in for its control
  plane and a stand-in proxy on this computer): it stops when port 8080 is taken and starts on the free port it is
  given; it uses a proxy handed to it as `TUNNEL_CLIENT_HTTP_PROXY`; its health page reports cloudflared as
  disabled and it runs without that file; `init` keeps an earlier profile unless `--force` is given; a command with
  spaces and brackets in its paths arrives whole. Through the start window and the Settings section in Chromium,
  from a packed folder: Connected when the control plane accepts, and the plain reason when it answers 401, 403 or
  404 or when a proxy asks for a sign-in; no key and no proxy name or password on screen; a second start of the
  same folder only opens BIMja; a page opened with the link of a start window that is gone finds the running one.
- `node tests/chatgpt-desktop.mjs`, from a packed folder, with the desktop app's side and the windows played by the test:
  nothing starts before the first use; then the app's server starts unseen and a new window is opened at its address; a
  window chosen in Settings answers the next call and no window is opened; letting go leads to a new window; the tunnel and
  the desktop app never hold a window together; the unseen server stays while a chat or a window uses it and ends with the last.
- Earlier, with the plugin BIMja-agent that bimjaagent replaces: ChatGPT took the package as a private workspace plugin,
  and its tools did not reach that chat, because the server was not in it.
- On Windows, once, with OpenAI's `tunnel-client.exe` and a made-up tunnel ID and key: it started, and the section
  showed "Started, but not connected to OpenAI" with the 401 reason; Disconnect ended it; the key was not on disk.
- `node tests/chatgpt-proxy.mjs`: which proxy is found from Windows' answers, played in the test (fixed proxy,
  per-protocol list, exceptions, an automatic script answered by Windows, an unreadable script, a proxy set by hand).
- Not run: the start at sign-in on a real Windows sign-in; reading the proxy on a real Windows PC behind a company proxy (on a PC
  without a proxy the question put to Windows was answered in under two seconds; a proxy's answers were played in
  the test).
- Route 2 by the owner, once, with the packaged folder on a Windows PC and a personal ChatGPT account: Settings
  showed Connected, the plugin was created in ChatGPT, and ChatGPT drew walls in the open BIMja window. A tunnel
  whose organisation is not linked to the ChatGPT workspace was refused by ChatGPT when the plugin was created
  ("The MCP server denied access").
- `node tests/online-link.mjs` (Route 3): the page's own link and BIMja's engine against the relay on Node, and the
  same file against the relay as a Cloudflare Worker in Cloudflare's local runtime (also on every pull request).
  Sign-in: a wrong or unknown key, a key whose window is not connected, a code used twice, late, or with another
  verifier, client, return address or server, a token at another room, signing out, New key; two links never mix.
  The built app in Chromium against that local Worker, with a stand-in for ChatGPT: the real sign-in page, the key
  copied with BIMja's Copy button, walls drawn with the token, a reload, Sign ChatGPT out.
- Not run: the ChatGPT desktop app itself with bimjaagent (Route 1); a relay deployed on Cloudflare, and ChatGPT's own
  form and sign-in window with it (Route 3); any route in an Enterprise workspace.
