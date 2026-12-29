# Check and measure

| Question | Command | Arguments |
|---|---|---|
| What is in the project, and in the open IFC | `describe` | none |
| Find elements | `query` | `kind`, `level` or `type` |
| Doors, windows, rooms, walls, floors, roofs, columns, beams, stairs as a list | `schedule` | `kind` |
| Quantities of an opened IFC, by class | `quantity` | none |
| Is an IFC ready for handover (names, storeys, types, property sets) | `check_handover`, then `export_issues` or `export_report` | none |
| Clashes in and between opened IFC models | `clash` | `a`, `b`: a class such as `IfcWall`, a file name, `F1` for the first federated model, or `all`; `tolerance` and `clearance` in metres |
| Do solids of the BIMja model run through each other | `clash_model` | `a`, `b`: a discipline letter, an IFC class, an id or `all`; `min_volume_m3` |
| Rules that can be measured (room sizes, door and corridor widths, stairs) | `code_check` | `code`: `dbc-2021` |

An IFC, its clashes and an issue for the first one, as BCF. `clash_index` counts in the clash run of the same plan:

```json
{"commands": [
  {"name": "load", "file": "architecture.ifc"},
  {"name": "federate", "file": "services.ifc"},
  {"name": "clash", "args": {"a": "architecture.ifc", "b": "services.ifc"}},
  {"name": "issue", "args": {"title": "Duct through beam", "clash_index": 0}},
  {"name": "bcf_export"}
]}
```

- Give the numbers the commands returned, with their units.
- `code_check` answers pass, fail or cannot check for each rule, with the clause. "Cannot check" means that the model lacks the data, not that the rule is met. It is not an approval.
- A clash list is a list of solids that meet. Say how many and where; whether each one matters is for the person to judge.
