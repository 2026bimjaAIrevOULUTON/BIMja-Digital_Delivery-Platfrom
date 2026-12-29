---
name: autocad
description: AutoCAD 2024 to 2027 through BIMja. Layers, lines, text, hatches, dimensions, tables, blocks and attributes, find and replace, layouts and viewports, xrefs, quantities, drawing checks, 3D solids and interference, PDF plots and any command with its answers. Not for AutoCAD LT. Use with the bimjaagent skill to write a task or work directly.
---
# AutoCAD

Exact names and arguments are in `references/actions.md`. Working examples are in `examples/`.

- **Units.** Everything is in drawing units. Read `units` in the context first: 200 is 200 mm in one drawing and 200 m in another. Text height is in the space it is drawn in.
- **Draw on layers.** Give `layer` on each step; a missing one is made. Set colours and linetypes on the layer with `layer.set`, not on the objects.
- **Finding objects.** `{"layer": "A-DOOR*", "type": "block"}`, `{"block": "TITLE*"}`, `{"text": "*FFL*"}`. Locked layers stay as they are, with a warning.
- **Title blocks** are blocks with attributes: `block.attributes` on `{"block": "TB-A1"}`, for all layouts at once.
- **Quantities.** `items.measure` adds up lengths and areas by layer or type.
- **Checking.** `drawing.check` finds objects on layer 0, colours set by hand, missing xrefs and typed-over dimensions.
- **Any command.** `app.command` takes the command and each answer in order: `["_.-LAYER", "_M", "A-NEW", ""]`. Use the form without a window (with the minus). LISP, scripts and loading programs are refused.
- **Plotting.** `plot.pdf` uses DWG To PDF with the paper and plot style of each layout.
