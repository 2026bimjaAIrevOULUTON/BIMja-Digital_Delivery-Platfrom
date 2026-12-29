# BIMja for Windows

One package: the BIMja app, which works without the internet; the BIMja tab for Navisworks, Revit and AutoCAD, in Revit also with Project Standards and Revit handover; and the plugin bimjaagent for ChatGPT.

## Install

1. Close Navisworks, Revit, AutoCAD and ChatGPT, also ChatGPT's icon near the clock.
2. Extract the whole zip, then double-click `INSTALL-BIMJA.cmd`. No administrator rights, nothing is downloaded. The three programs need not be there.
3. It puts the plugin bimjaagent into ChatGPT's desktop app and replaces the one from an earlier run. This plugin has no server. Then it asks whether to use the plugin with a local server instead: if your workspace does not allow local servers, answer `n`. It asks the same for each other chat on this PC.
4. Start ChatGPT again. Afterwards the extracted folder can be deleted.

**To update later:** do the same with the newer package. The installer cannot change the copy that you uploaded to your ChatGPT account, which chats on the web, on a phone and ordinary chats use: see [below](#the-copy-in-your-chatgpt-account).

Windows may say the publisher is unknown, because the files are not signed. Revit asks once about the add-in: choose Always Load.

**Coming from an earlier version:** do the same. The earlier entries in the chat's settings are replaced, so BIMja is there once. The old folder from BIMja-windows.zip is not used any more and can be deleted; your projects are in the browser.

## Open BIMja

Press the **BIMja** icon in the Start menu or on the desktop. Projects are kept in your browser on this PC, so save a copy of important ones as a file (**Save project**).

Only maps, satellite pictures, terrain, buildings from OpenStreetMap, weather, opening from a web address and DWG import need the internet. DXF works without.

## BIMja inside the chat, with no server

All of BIMja as files that the chat itself runs. It is there in two places, and each is brought up to date on its own:

| Chat | Plugin | New version |
|---|---|---|
| ChatGPT's desktop app, a chat that runs on this PC | **bimjaagent on this PC** | `INSTALL-BIMJA.cmd`, then start ChatGPT again |
| Web, phone, and every chat that does not run on this PC | the copy in your ChatGPT account | **Upload new version**, below |

If `@` shows both in a chat on this PC, choose **bimjaagent on this PC**. Keep the uploaded one if you use the other kinds of chat, otherwise remove it under Plugins.

**Watch it work, in a chat on this PC:** start the build in the chat, then press **BIMja live view** in the Start menu (Microsoft Edge or Chrome), **Follow the chat**, and pick `project.bimja.json`. The chat tells you its full path; paste it into the file window. Each step shows in 3D a few seconds after the chat has done it. In the other chats, look at the pictures in the chat and at the build replay in the app's file.

### The copy in your ChatGPT account

1. In ChatGPT: **Plugins**, **Add**, **Upload plugin archive**, choose `chat\bimjaagent.zip` as it is. If bimjaagent is there already: open it and choose **Upload new version**.
2. New chat, type `@`, choose **bimjaagent**: "Open BIMja and check what works here."
3. "Draw a 12 x 8 m house with two rooms and a gable roof. Show me a picture, and give me the plans as PDF, the IFC and the BIMja app."

The app comes as one HTML file with your project in it; a double click opens it in your browser. The chat cannot reach Navisworks, Revit and AutoCAD this way: for these it writes task files.

## BIMja in ChatGPT, with the local server

Only if you answered `y` to it.

1. Start ChatGPT's desktop app again after installing.
2. Start a new chat that runs on this PC, type `@`, choose **bimjaagent** and write: open BIMja. Or press **BIMja in ChatGPT** in the Start menu, then Enter.
3. Say what you want, for example: "Draw a 6 x 4 m room with a door and a window, then list the rooms."

To open a file, name it: "open tower.ifc". It is looked for in Documents\BIMja, Downloads and on the desktop. What BIMja exports is saved in Documents\BIMja.

ChatGPT asks before it uses a tool that can change something. It works in a new, empty BIMja window. To let it work in the window you have open: in BIMja, Settings, ChatGPT connection, **Let the desktop app work in this window**.

An ordinary web or phone chat cannot start a program on your PC. For ChatGPT on the web, see below.

## Navisworks, Revit, AutoCAD: first try, five minutes

Use a copy of a model, not live project work.

1. Open the file. On the BIMja tab press **Task Context**, then Save file.
2. Give that file to the chat and say what you want, for example: "Make a search set for each category and test ducts against walls."
3. Save the task file it gives you, or copy its text.
4. Press **Task Run**, choose or paste the task, press **Check only**, then **Run**.
5. One Undo takes it back. Give the result file to the chat if a step failed.

### A Revit title block or another family (.rfa): five minutes

Use a copy of the title block, not the one of a live project.

1. Open the copy (.rfa) in Revit. From a project: select the title block on the sheet and press **Edit Family**.
2. BIMja tab, **Task Context**, Save file. Give the file to the chat and say what to change, for example: "Move everything in the bottom right box up by 5 mm, make the outer frame thicker, and change the note Drawn by to Prepared by."
3. **Task Run**, choose or paste the task, **Try and take back**: Revit does every step, writes down what comes out, and takes it back. Then **Run**. One Undo takes it back again. A task with a script shows you the script before it runs.
4. What a label shows (Sheet Number, Project Name and so on) is Revit's to change by hand: select the label, **Edit Label**. The chat tells you which one and what to pick.
5. Save it under a new name, or load it into a test project and look at a sheet.

On a sheet in a project, Task Context can add the title block of that sheet too, so that you can ask about it before you open it.

## In Revit, with pyRevit

Everything of BIMja in Revit is on the one **BIMja** tab. Two of its panels need [pyRevit](https://github.com/pyrevitlabs/pyRevit/releases), which has to be installed already; Revit 2022 to 2027:

- **Project Standards:** saves a right file as the project standard, then checks and fixes other files against it and keeps a record. Guide: `addins\pyrevit\STANDARDS.md`.
- **Revit handover:** builds Revit files, views and sheets from the handover file of the BIMja app. Guide: `addins\pyrevit\README.md`.

Use a detached copy first.

| Panel on the BIMja tab | Buttons | Needs |
|---|---|---|
| Bridge | Connect, Open BIMja, Status, Disconnect | Revit 2025 or later |
| Agent | Task Context, Task Run, Agent Control, MCP Control Centre | Revit 2025 or later |
| Project Standards | Project Standards (Load, Save, Records), Run project standardisation, Check only, All files (Clarity) | pyRevit |
| Revit handover | Preview, Run handover, Check file | pyRevit |

Coming from 1.4.0: the tabs BIMja Standards and Handover are gone, and their buttons are here. Keyboard shortcuts that you gave them have to be set again.

## Let the chat work directly in the three programs

**ChatGPT or Claude app on this PC:** if you answered `y` to the local server, the installer has added BIMja to it. Restart the app. In ChatGPT, use a chat that runs on this PC and choose bimjaagent.

**ChatGPT on the web:** double-click `CONNECT-CHATGPT-WEB.cmd`, or press **ChatGPT on the web** in the MCP Control Centre, Chats. It uses OpenAI's own tunnel: once, you make a tunnel and a key on platform.openai.com and add it in ChatGPT; the window says each step. The key is never saved. It works while that window is open. Your ChatGPT plan or workspace has to allow custom MCP servers that make changes.

Other web and phone chats use task files. Upload `chat\bimjaagent.zip` as it is there, as in "BIMja inside the chat" above. Claude: Customize, Plugins.

Then, each time:

1. Press **Agent Control**, choose Ask me, press Turn on.
2. In the chat: "What is open in Navisworks?"
3. Every change is shown in the app first and runs only when you press Allow.

## If something is missing

- **bimjaagent is not in ChatGPT's desktop app:** restart the app completely, also its icon near the clock, and use a chat that runs on this PC. If it is still not there, run the installer again and read its last lines. A company can switch off plugins or local servers; `ADMIN-REQUEST.txt` is a text for the admin.
- **ChatGPT shows bimjaagent but says that it cannot reach its tools:** the chat does not run on this PC. Start a new one that does.
- **BIMja does not open from its icon:** run the installer again. On a company PC, IT may have to allow `tools\node\node.exe`.
- **No BIMja tab in Navisworks:** look on the Tool add-ins tab. If it is not there either, run the installer again and read its last lines.
- **No Project Standards and Revit handover on the BIMja tab in Revit:** pyRevit is not installed, or needs Reload on its own tab.
- **A Revit button is there twice, or the old tabs BIMja Standards and Handover are still there:** an older copy of `Handover.extension` is in pyRevit's Settings, Custom Extension Folders. Remove that entry and restart Revit.
- **The BIMja tab is gone after you switched the BIMja extension off in pyRevit:** restart Revit.
- **No BIMja tab in AutoCAD:** type `BIMJATAB`. AutoCAD LT cannot load it.
- **The chat finds no app:** Agent Control has to be on in that app, and the chat restarted after installing.
- **MCP Control Centre** shows what is connected and what ran.

- **ChatGPT has no Upload plugin archive:** a workspace admin may have switched it off. The direct ways above work without it.
- **The window for ChatGPT on the web says NOT CONNECTED:** it gives the reason under it.

To take it out: `UNINSTALL-BIMJA.cmd`. Your files in Documents\BIMja stay.

What a chat reads from your model goes to the company that runs the chat. Keep Agent Control off, and do not upload context files, for work that must not leave your PC.
