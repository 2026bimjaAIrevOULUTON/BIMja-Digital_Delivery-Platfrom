# Clashes by zone

Clashes found in Navisworks, grouped by the room they are in, reviewed and resolved in BIMja, with the decisions sent back.
The Navisworks side is **Clashes by zone** in the BIMja add-in for Navisworks (repository BIMja-Rendering-And-viz-platform-,
`docs/COORDINATION.md`). It needs Navisworks Manage, because Clash Detective is part of Manage only.

## The loop

1. **Navisworks:** run the clash tests, then press **Clashes by zone**. The add-in groups the clashes by room, by the nearest
   grid where there is no room, and opens BIMja with them. Without a link, save the file and use **Import BCF** in BIMja.
2. **BIMja, Clash and federation, Clashes by zone:** the zones, most open clashes first. A zone names the item that is in most
   of its clashes and the free space around it.
3. **Pick a clash:** the two items, the zone and what stands within 1.5 m show in 3D, with the straight moves that clear every
   open clash of the item. Press a move to see it.
4. **Decide:**
   - **Use this move and model it:** the item is drawn in its new place in the BIMja model, with its Revit id, and its clashes are marked resolved with the move as the comment.
   - **Mark resolved:** for a reroute or a change to the other item. It needs a comment.
   - **Can stay: for review:** goes back as Reviewed with your reason. Approving a clash stays a person's act in Navisworks.
5. **Send decisions to Navisworks**, then **Get decisions** there. Or save the file and open it there.
6. **Change the source model** (Revit or CAD), refresh Navisworks and run the test again. A clash that was resolved and is still found opens again here, with a comment that says so.

## What the search for moves does, and does not

- It tries up, down and sideways in 25 mm steps up to 600 mm, never along a run. It tests the two clashing items by their own shapes, and everything else by its outer box, so it can turn down a move that would fit beside a sloped or bent item.
- It keeps 25 mm clear. `coordination_options` takes another clearance, step and distance.
- It says what the item would newly touch, the height above the level's floor and whether it leaves the room.
- It does not know slopes, supports, insulation, access or what the item is connected to. The connected run has to follow.
- A marked decision is not a proof. The proof is the next clash run in Navisworks on the changed model.

## Where it draws

Beside an opened IFC in the same coordinates, or in the project's own frame. Map coordinates follow the project's
georeference (`geolocate`). Without one, a model far from the origin is brought near it, and the import says by how much.

## Commands

`coordination_import`, `coordination_study`, `coordination_options`, `coordination_resolve`, `coordination_export`. An agent's
decisions are proposals that a person applies, like every other change.

The project keeps the zones, the items' boxes and ids, the clashes and the decisions. The items' shapes and what stands
around them stay in memory only: after opening a saved project, send the clashes again to search for moves.
