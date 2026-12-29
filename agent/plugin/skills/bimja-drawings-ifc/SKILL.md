---
name: bimja-drawings-ifc
description: Use when the person asks for drawings, sheets, a drawing register, a standards check of the sheets, an issue of the set, or an IFC export from the BIMja model.
---
# Drawings and IFC from BIMja

Tools: `bimja_commands` and `bimja_batch` of the MCP server `bimjaagent`. Look up the drawing commands with `bimja_commands` and `{"domain": "docs"}`.

## Order of work

1. `describe`, so that there is a model to draw.
2. `drawing_setup` once, when the person gives a standard, project code, client or paper size. It is a write.
3. `sheets_auto` makes the standard sheet set from the model (register, plans, elevations, sections, schedules). It is a write.
4. `register` lists the sheets with their ids and container names.
5. `standards_check` checks the sheets against the drafting standard. Report its findings as they are.
6. `drawing` with a sheet id and `"format": "svg"` gives one sheet to look at.
7. `publish` issues sheets with a status and raises the revisions. Do this only when the person asks to issue, and name the status they gave.

## Example

```json
{"apply": true, "commands": [
  {"name": "sheets_auto", "args": {}},
  {"name": "register"},
  {"name": "standards_check"}
]}
```

## Files

- What a command makes as a file does not come back as text. `drawing` with `pdf` or `dxf`, `publish`, `export_ifc`, `export_fbx`, `save` and the like save it in `Documents\BIMja`, and the answer has the full path under `saved`. Tell the person the path. Nothing there is overwritten.
- Over an online connection, or on a BIMja page in a browser, the file goes to that browser's downloads instead, and `saved` gives its name.
- `sheet_import` brings a PDF from another tool in: `{"name": "sheet_import", "file": "plan.pdf"}`, then `sheet_align`.
- Never describe a sheet you did not read back. The register and `standards_check` say what exists and what is wrong with it.
- Drawings from BIMja are for review until a qualified person has checked them.
