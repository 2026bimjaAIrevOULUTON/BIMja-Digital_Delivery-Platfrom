# Drawings, IFC and other files

1. `drawing_setup` once, when the person gives a standard, project code, client or paper size.
2. `sheets_auto` makes the standard sheet set from the model: register, plans, elevations, sections, schedules.
3. `register` lists the sheets with their ids and container names. `standards_check` checks them against the drafting standard: report its findings as they are.
4. `node scripts/bimja.mjs drawings --formats pdf` saves every sheet; `drawing` with a sheet id and a `format` (`pdf`, `dxf`, `svg`) saves one.
5. `publish` issues sheets with a status and raises the revisions. Only when the person asks to issue, with the status they gave.

```json
{"commands": [
  {"name": "sheets_auto", "args": {}},
  {"name": "register"},
  {"name": "standards_check"},
  {"name": "export_ifc"}
]}
```

- Look at a sheet before you describe it: turn the PDF or SVG into a picture with the tools of this workspace.
- `export_ifc` gives the whole model or one discipline, `export_fbx` a mesh for other programs, `cobie` the asset data, `boq` and `estimate` quantities and cost, `auto_sequence` a construction programme, `save` the project.
- Drawings from BIMja are for review until a qualified person has checked them.
