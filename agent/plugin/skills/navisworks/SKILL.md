---
name: navisworks
description: Navisworks Manage and Simulate through BIMja. Search and selection sets, clash tests, grouping and reporting clashes, colour studies, viewpoints, section boxes, TimeLiner tasks, own properties, property tables and counts. Use with the bimjaagent skill to write a task or work directly.
---
# Navisworks

Exact names and arguments are in `references/actions.md`. Working examples are in `examples/`.

- **Finding items.** `where` compares the tab and property names of the Properties window, for example `["Element", "Category", "equals", "Walls"]` in models from Revit, `["Item", "Layer", ...]` in models from AutoCAD. Take them from `properties` in the context, not from memory: they differ by source and language. A value that does not exist gives a warning with the values that do.
- **Sets first.** Make search sets, then build clash tests, colours and TimeLiner on `{"set": "Folder/Name"}`. Search sets follow the model when it is updated; selection sets do not. `sets.create_by` makes one for each category, level or system in one step.
- **Clash.** `clash.create` or `clash.matrix` with `"run": true`, then `clash.group`. Group by the element that has to move or that many services cross (`item_a`, `item_b`), by `property` (level, system) or by `near`. Groups start with "BIMja: ", and grouping again takes only those apart. Then `clash.results`, `clash.status`, `clash.assign`, `view.save_each`, `clash.report`.
- **Studies.** `model.count_by` for a count by any property, `appearance.colour_by` for a coloured view with a legend, `export.table` for Excel.
- **Clash Detective** comes with Manage only. In Simulate say so.
- **Large models.** Clash tests and searches over everything can take minutes, and Navisworks cannot be used meanwhile. Say it before. Narrow with `inside` or a set.
- **Pictures** are viewport quality. For renders use Export BIMja and the BIMja rendering studio on the same tab.
