# bimjaagent, inside the chat

All of BIMja in this plugin, run by the chat in its own workspace. There is no server and nothing to install: the plugin holds one script with BIMja's engine and one HTML file with the whole app.

- **BIMja:** write "open BIMja", or say what you want: "Draw a 12 x 8 m house with two rooms and a gable roof, show me a picture, and give me the plans as PDF and the IFC." Upload an IFC to have it checked, measured or clashed. The chat shows a picture after each stage and, where it can show interactive visuals, the model in 3D with its steps to play. You also get the app with your project in it as one HTML file: download it and open it with a double click, no internet needed; its bar at the bottom plays how the model was built.
- **Navisworks, Revit, AutoCAD:** the chat cannot reach your PC. It writes task files: upload the context file that Task Context saves, say what you want, and open the task file you get back with Task Run on the BIMja tab. In Revit this works in a project and in a family file, such as a title block (.rfa). This part needs the BIMja package for Windows.

To install it in ChatGPT: Plugins, Add, Upload plugin archive; choose this zip as it is. Then start a new chat, type @ and choose bimjaagent. The chat has to be able to run code.

Not here, because the workspace of a chat has no internet: maps, satellite pictures, OpenStreetMap buildings, weather, and DWG import (DXF works).

What you upload or model in a chat goes to the company that runs the chat. Results are drafts until a qualified person has checked them.

Works with files for Navisworks, Revit and AutoCAD; not made or endorsed by Autodesk or OpenAI. Third-party software in it: `skills/bimja-app/third-party.txt` and `skills/bimja-app/NOTICE`.
