# Model a building

1. Read first: `describe` gives the levels, the counts and the size of what exists.
2. `find` with the word you need gives a command's arguments and an example; `find` alone lists every name, by domain (`author` is modelling).
3. Put the whole step in one plan, and end it with a read, so that the result can be reported.
4. Tell the person what was added (ids, counts, areas) and what you did not check.

## Rules that keep the model right

- Units are millimetres, x east, y north. Wall points are centre lines: for an outside size of 6 x 4 m with 230 mm walls, move the points in by 115 mm.
- A new project already has "Level 1" at 0 and "Level 2" at 3000. Add further levels above, each with a new name; no second level at 0.
- `walls` with `"closed": true` draws a room outline and returns the wall ids. Place a door or window by position with `at`, a point on the wall line.
- `floor` with `"from_walls": true` fills the outline. `room` needs a `name` and a point inside the walls. `pitched_roof` goes over the walls.
- Columns and beams reach the level above by default.
- To change something, find it with `query` (by `kind`, `level` or `type`), then `set`, `move`, `copy`, `rotate` or `delete` by id. `--dry-run` says first what would change.
- In a `script`, a step tagged `"as": "a"` gives its id to later steps as `"$a"`.

```json
{"commands": [
  {"name": "level", "args": {"name": "Level 3", "elevation": 6000}},
  {"name": "column", "args": {"at": [0,0]}},
  {"name": "column", "args": {"at": [6000,0]}},
  {"name": "beam", "args": {"start": [0,0], "end": [6000,0]}},
  {"name": "schedule", "args": {"kind": "column"}}
]}
```
