# bimjaagent

Open the BIMja app from the chat and work in it, and work in Navisworks, Revit and AutoCAD through the BIMja tab in each of them. One plugin and one server for all of it. ChatGPT or Claude does the thinking; BIMja carries out the steps and asks no AI of its own.

- **The BIMja app:** in a chat that runs on this PC, write "open BIMja". It opens in its own window and needs no internet itself.
- **Navisworks, Revit, AutoCAD, in any chat:** upload the context file that Task Context saves, say what you want, and open the task file you get back with Task Run. In Revit this works in a project and in a family file, such as a title block (.rfa).
- **The same three, directly:** the ChatGPT or Claude app on your PC, or ChatGPT on the web through your own OpenAI tunnel (CONNECT-CHATGPT-WEB.cmd). Turn on Agent Control on the BIMja tab, and the chat can read the open file and make changes. Each change is shown in the app first, unless you choose automatic; deleting, files and app commands are always shown.

In ChatGPT's desktop app the installer puts this plugin in; restart the app, type @ and choose bimjaagent. `bimjaagent.zip` is this plugin without a server: all of BIMja runs inside the chat, also on the web and on the phone (Plugins, Add, Upload plugin archive).

In Revit the same tab has Project Standards and Revit handover, where pyRevit is installed. The chat can prepare them, open them and read what they wrote; you answer their windows.

It needs the BIMja package for Windows, which brings the app, the add-ins and this plugin (INSTALL-BIMJA.cmd). What a chat reads from your model goes to the company that runs the chat, so do not use it for work that must not leave your PC. Results are drafts until a qualified person has checked them.

Works with Navisworks, Revit and AutoCAD; not made or endorsed by Autodesk.
