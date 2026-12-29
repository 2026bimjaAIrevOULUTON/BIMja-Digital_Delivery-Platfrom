// The Revit knowledge of the plugin: every entry is whole, every name in it exists, and a question finds its answer, or an honest "not researched".
// Questions are "words | right answers": ids of facts, or job: and how the job begins. One of them among the first five facts or the jobs shown is a hit.
import { spawnSync } from "node:child_process"; import { readFileSync, statSync } from "node:fs"; import { fileURLToPath } from "node:url";
import { data, fact, fits, look } from "../../agent/plugin/skills/revit/scripts/look.mjs"; import catalogue from "../../src/revit/api-catalogue.js";
let bad = 0; const is = (what, ok, seen) => { console.log(`  ${ok ? "ok " : "BAD"} ${what}${ok || seen === undefined ? "" : "\n      " + JSON.stringify(seen).slice(0, 1500)}`); if (!ok) bad++; }, here = (p) => fileURLToPath(new URL(p, import.meta.url)), K = here("../../agent/plugin/skills/revit/knowledge/"), D = data();

// ------------------------------------------------------------------ the entries
const FIELDS = ["id", "title", "fact", "do", "not", "versions", "sources", "sure", "topic", "words"], TOPICS = ["api", "behaviour", "dynamo", "family", "limits", "pyrevit", "python", "script", "ui"], raw = readFileSync(K + "facts.jsonl", "utf8").trim().split("\n").map((l) => JSON.parse(l));
is("every fact has all fields", raw.every((f) => FIELDS.every((k) => k in f) && Object.keys(f).length === FIELDS.length && f.title && f.fact.length > 30 && f.do && f.words.length >= 2), raw.filter((f) => !f.fact || !f.do || f.words.length < 2).map((f) => f.id));
is("sources, sureness and topic are of the known kinds", raw.every((f) => f.sources.length >= 1 && f.sources.length <= 3 && ["high", "medium", "low"].includes(f.sure) && TOPICS.includes(f.topic)));
is("ids are unique, order is topic, then id", new Set(raw.map((f) => f.id)).size === raw.length && raw.every((f, i) => !i || raw[i - 1].topic < f.topic || (raw[i - 1].topic === f.topic && raw[i - 1].id < f.id)));
is("what is not confirmed says so in words", raw.filter((f) => f.sure === "low").every((f) => /not confirmed/i.test(f.fact)), raw.filter((f) => f.sure === "low" && !/not confirmed/i.test(f.fact)).map((f) => f.id));
is("every entry stands alone: no pointers to notes, rounds or other entries", !raw.some((f) => /\b(round [12]|see [a-z0-9]+-[a-z0-9-]{3,}|HALF RIGHT|PARTLY|I found|our (test|prototype|add-in|own))\b/.test([f.title, f.fact, f.do, f.not].join(" "))), raw.filter((f) => /\b(round [12]|see [a-z0-9]+-[a-z0-9-]{3,}|I found|our (test|prototype|add-in|own))\b/.test([f.title, f.fact, f.do, f.not].join(" "))).map((f) => f.id));
is("versions can be read", raw.every((f) => { const v = f.versions.replace(/\(.*?\)/g, "").trim(); return /^(all|\d{4}(\.\d)?(-\d{4}|\+)?)$/.test(v); }), raw.filter((f) => !/^(all|\d{4}(\.\d)?(-\d{4}|\+)?)$/.test(f.versions.replace(/\(.*?\)/g, "").trim())).map((f) => [f.id, f.versions]));

// ------------------------------------------------------------------ names of the Revit API
const byShort = new Map(); for (const k of Object.keys(catalogue.types)) { const s = k.split(/[.+]/).pop(); byShort.set(s, [...(byShort.get(s) ?? []), k]); }
const has = (t, m, deep = 0) => (byShort.get(t) ?? []).some((k) => Object.entries(catalogue.types[k].members).some(([s, x]) => (x.m || s) === m) || (catalogue.types[k].base && deep < 9 && has(catalogue.types[k].base.split(/[.+]/).pop(), m, deep + 1))) || (byShort.get(m) ?? []).some((k) => k.endsWith(`${t}+${m}`));
const factory = (m) => Object.entries(catalogue.types).some(([k, t]) => (t.ns === "Creation" || /ItemFactoryBase/.test(k)) && Object.entries(t.members).some(([s, x]) => (x.m || s) === m)), exists = (name) => { const p = name.split("."), m = p.pop(), t = p.pop(); return !t ? byShort.has(m) : t === "Create" || t === "FamilyCreate" ? factory(m) : /^get_/.test(m) ? has(t, m) || has(t, m.slice(4)) : has(t, m); };
// Named although the catalogue does not hold them: gone, shown as wrong, of the program and not of a file, or a variable in an example that is called like a type.
const APART = new Set("Curve.StartPoint Definition.ParameterGroup Definition.UnitType ElementId.IntegerValue FamilyInstance.Activate Floor.SlabShapeEditor RoofBase.SlabShapeEditor FormatOptions.DisplayUnits Parameter.DisplayUnitType Parameter.Value ScheduleField.UnitType SiteSubRegion.Create SlabShapeEditor.DrawPoint TopographySurface.Create View.HideCategory Wall.Height Definition.IncludeLinkedFiles Definition.IsFilteredBySheet Application.OpenDocumentFile Application.SharedParametersFilename Application.ShortCurveTolerance PostableCommand.ActivateView PostableCommand.ManageTemplates PostableCommand.PropertyLine PostableCommand.Render PostableCommand.RepairCentralModel".split(" ")), commands = new Set(D.commands.map((c) => c.name)), unknown = [];
for (const f of raw) if (f.topic !== "dynamo") for (const [n, t, m] of `${f.fact} ${f.do}`.matchAll(/\b([A-Z][A-Za-z0-9]+)\.([A-Z][A-Za-z0-9_]+)\b/g)) if (!APART.has(n) && (t === "PostableCommand" ? !commands.has(m) : (byShort.has(t) || t === "Create" || t === "FamilyCreate") && !exists(n))) unknown.push(`${f.id}: ${n}`);
is("every API name in facts is in the catalogue of 2025 to 2027", !unknown.length, unknown);

// ------------------------------------------------------------------ the jobs and commands
const ids = new Set(raw.map((f) => f.id)), actions = JSON.parse(readFileSync(here("../../agent/actions/revit.json"), "utf8")).actions, J = D.jobs;
is(`${J.length} jobs, each with a way to do it`, J.length >= 150 && J.length <= 230 && J.every((j) => j.job && j.words.length && (j.action || j.api.length || j.by_hand) && (j.facts.length || j.api.length) && typeof j.trap === "string") && new Set(J.map((j) => j.job)).size === J.length);
is("facts named in jobs exist", J.every((j) => j.facts.every((i) => ids.has(i))), J.flatMap((j) => j.facts.filter((i) => !ids.has(i)))); is("actions named in jobs exist", J.every((j) => !j.action || j.action.split(", ").every((a) => a in actions)), J.filter((j) => j.action && !j.action.split(", ").every((a) => a in actions)).map((j) => j.action));
is("API names in jobs exist", J.every((j) => j.api.every(exists)), J.flatMap((j) => j.api.filter((a) => !exists(a)))); is(`${D.commands.length} commands, each once`, D.commands.length > 200 && commands.size === D.commands.length && D.commands.every((c) => /^\w+$/.test(c.name) && c.opens && /^20\d\d/.test(c.versions)));
const kb = ["facts.jsonl", "jobs.json", "postable.txt"].map((n) => Math.round(statSync(K + n).size / 1024)); is(`sizes: facts ${kb[0]} KB, jobs ${kb[1]} KB, commands ${kb[2]} KB`, kb[0] < 900 && kb[1] < 160 && kb[2] < 30);

// ------------------------------------------------------------------ questions
const ENGLISH = `
how do I change the text in a title block | job:Change lines, frames a12-titleblock-from-project
can the API edit what a label shows | a01-label-content-write job:Change what a label
add a custom field to the title block that I can fill per sheet | tb-custom-field-recipe label-shared-parameter job:Add a new field
label shows a question mark on the sheet | tb-label-shows-family-sample gap-tag-question-mark
replace title block on all sheets | tb-swap-many-sheets job:Swap the title block
logo has a white box behind it | tb-logo-transparency
title blocks moved on every sheet after I edited the family | titleblock-origin job:Change lines, frames
revision table should grow upwards | tb-revision-build-direction job:Revision table grows
scale shows As indicated on the sheet | tb-scale-as-indicated job:Scale on the sheet
hide a stamp on some sheets only | tb-stamp-visibility-instance job:Show or hide a stamp
create 60 sheets from an excel list | gap-batch-sheets-table job:Make many sheets sheet-bulk-from-list
place a view on a sheet with code | recipe-viewport job:Put a view on a sheet
Viewport.Create returns null | err-viewport-null
align plans at the same position on every sheet | recipe-align-viewports job:Same plan gap-align-sheets-method
duplicate a sheet with its views | b23-placeholder-sheets job:Duplicate a sheet
sheet number already in use | gap-same-sheet-number recipe-sheet recipe-renumber
rotate a view 90 degrees on the sheet | gap-rotate-view-on-sheet job:Turn a view
pdf comes out blurry | pdf-raster-forced tb-logo-blurry
name pdf files by sheet number and sheet name | pdf-naming-rule recipe-export-pdf job:PDF file names
export to dwg in shared coordinates | gap-dwg-export-shared job:Export DWG
nwc file is missing the linked models | gap-nwc-options recipe-export-nwc
export ifc with only one view | recipe-export-ifc job:Export IFC
exported image has a different file name | image-file-name recipe-export-image
create a wall with height from level to level | recipe-wall-straight job:Draw a wall job:Change wall height
attach wall top to roof by API | recipe-wall-attach-top job:Attach walls
wall corner lines do not clean up | gap-layer-joins job:Wall corners
add a layer of plaster to a wall type | recipe-compound-layers job:New wall, floor
NewFamilyInstance door has no level | recipe-door-window-place job:Place a door
the symbol is not active | err-symbol-not-active
NewFloor does not exist | break-2022-floor recipe-floor break-creation-document-invented
change floor boundary sketch with the API | a08-sketch-edit-scope job:Change the outline of a floor
make a gable roof | recipe-roof-footprint job:Make a roof
StairsEditScope example | recipe-stairs job:Make a stair
put a door in a curtain wall | gap-cw-door-by-hand recipe-curtain-panel-door job:Door or other panel
curtain panel cannot be selected or changed | gap-cw-pinned job:Door or other panel
room is not enclosed | gap-room-not-enclosed job:Room not enclosed
tag all rooms | recipe-room-tag job:Room tags
from room and to room are empty in door schedule | gap-to-room-empty job:To Room
room colours by department | gap-colour-plan job:Coloured room
renumber doors without duplicate errors | recipe-renumber job:Number doors
number doors from the room number | gap-number-doors-by-room
parameter is read-only cannot set value | err-readonly-parameter job:Parameter is grey
create a shared parameter and bind it to doors | recipe-shared-parameter job:Add a parameter
rename a project parameter | b03-project-parameter-rename job:Rename a project parameter
IntegerValue is gone in 2026 | break-2024-elementid c27-elementid-removed id-int64
convert millimetres to feet | recipe-units b53-units
why can I not see my wall in the floor plan | visibility-checklist job:Element not visible gap-invisible-other-causes
view scale is greyed out | view-template-basics job:Change scale
create section view facing the right direction | recipe-section-view job:Make a section
colour elements by fire rating | recipe-view-filter job:Colour by a parameter pyrevit-tool-colour
solid red override for one element | b18-graphic-overrides job:Colour elements
legend with all door types | gap-door-legend a06b-legend-component-swap job:Legend with door
start a rendering from code | a09-render job:Render
dimension between two grids | recipe-dimension job:Dimension grids
IndependentTag LeaderEnd removed | break-2023-tags b40-tags-leaders
text note width unit | text-width-paper
find out how wide a text is before placing it | text-measure
two texts overlap in a title block cell | text-overlap-test job:Texts overlap
line is too short for Revit | line-short-tolerance
calculated field in a schedule by API | b30-schedule-formula job:Calculated column
schedule total does not match the sum of rows | gap-totals-rounding
split a long schedule | sch-split b34-schedule-split-filter-sheet job:Long schedule
get schedule into Excel | sch-export-excel job:Schedule to Excel
LoadFamily returns false | fam-loadoptions-not-called recipe-family-load-file
There is no current type in family manager | fam-type-needed
less than or equal in a family formula | fam-formulas-if fam-formula-errors
make family width drive the geometry | recipe-family-flex job:Make a family parametric
reload link clears undo | a11b-undo-lost b51-links-load-unload
link a dwg to the current view only | link-cad-not-import recipe-link-cad job:Link or import
turn off layers of an imported cad file | b47-cad-link-layers job:Hide layers
element is owned by another user | ws-check-before gap-borrow-request job:Element belongs
create a new phase | a04-phases-create job:Phases
edit members of a group by API | a07-group-members job:Groups
attempt to modify the model outside of transaction | err-no-transaction
Starting a transaction from an external application running outside of API context | err-outside-context
test a script without changing the model | rehearsal-group-rollback job:Try a change
revit model is very slow | perf-lean-model job:Slow model
which python does pyrevit use | pyrevit-engines
UnwrapElement in dynamo | dynamo-unwrap
dynamo creates duplicates each time I run | dynamo-binding dynamo-transactions
`.trim().split("\n");
const HINGLISH = `
title block badalna hai | job:Change lines, frames job:Swap the title block a12-titleblock-from-project
label me naya parameter dikhana hai | a01-label-content-write tb-custom-field-recipe job:Change what a label job:Add a new field label-shared-parameter
sab sheets ka title block ek saath badlo | tb-swap-many-sheets job:Swap the title block
sheet banao A101 naam ground floor plan | job:Make one sheet sheet-new recipe-sheet
excel se 50 sheet banao | gap-batch-sheets-table job:Make many sheets
view ko sheet pe lagao | recipe-viewport job:Put a view on a sheet
print pdf nikalo | pdf-export-own job:Export sheets as PDF
pdf dhundhla aa raha hai | pdf-raster-forced tb-logo-blurry
dwg me export kaise kare | recipe-export-dwg job:Export DWG
deewar banao 3 meter height | recipe-wall-straight job:Draw a wall job:Change wall height
deewar ki motai badlo | recipe-compound-layers recipe-duplicate-type job:New wall, floor
darwaza lagao wall me | recipe-door-window-place job:Place a door
khidki ka size badlo | job:Change the size recipe-duplicate-type job:Place a window
chhat banao slope wali | recipe-roof-footprint job:Make a roof job:Change a roof slope
farsh me chhed karna hai | recipe-wall-opening job:Opening or shaft
seedhi kaise banaye | recipe-stairs job:Make a stair
khamba lagao grid par | recipe-column job:Place columns
kamra ka naam badlo | job:Rename or number rooms recipe-room
room enclosed nahi aa raha | gap-room-not-enclosed job:Room not enclosed
door ka number badalna | recipe-renumber job:Number doors gap-number-doors-by-room
wall dikh nahi raha plan me | visibility-checklist job:Element not visible gap-invisible-other-causes
chhupa hua element wapas dikhao | reveal-hidden job:Hide or unhide
element ka rang lal karo | b18-graphic-overrides job:Colour elements
section kaato | recipe-section-view job:Make a section
elevation banao kamre ka | recipe-elevation-view job:Make interior elevations
sab doors ko tag lagao | recipe-tag job:Tag doors
dimension lagao grid ke beech | recipe-dimension job:Dimension grids
text ka size bada karo | job:Change text size text-size-capheight
schedule banao doors ka | recipe-schedule job:Make a schedule
schedule excel me chahiye | sch-export-excel job:Schedule to Excel
total nahi aa raha schedule me | sch-totals job:Totals and grouping
family me parameter jodo | recipe-family-parameters job:Add parameters or formulas
family load nahi ho rahi | fam-loadoptions-not-called recipe-family-load-file job:Load a family
link reload karo | b51-links-load-unload job:Reload, unload
cad file ki layer band karo | b47-cad-link-layers job:Hide layers
undo nahi ho raha | a11b-undo-lost a11-undo job:Undo
file bahut badi ho gayi size kam karo | compact-file job:Purge
revit bahut slow chal raha hai | perf-lean-model job:Slow model
purana revision cloud hatao | revision-hide-old-clouds
naya phase banana hai | a04-phases-create job:Phases
`.trim().split("\n");
// written before the search existed; measured once before tuning (34 of 40 then), and looked at after that
const HELD_OUT_ENGLISH = `
the company name in the border of our drawings is wrong, where do I fix it | tb-three-homes-of-a-field job:Change client name job:Change lines, frames
drawn by and checked by for all sheets at once | job:Fill in title block titleblock-sheet-vs-instance tb-edit-value-on-sheet
revision triangle does not show up in the table | tb-revision-one-per-family revision-on-sheet-without-cloud
which paper size is this sheet | titleblock-size job:Read a title block
put the same general notes on every sheet | legend-many-sheets
print only the sheets that changed | b26-print-sets-pdf-names print-set-columns job:Print set gap-revision-cloud-find
hole through three floors for a lift | recipe-wall-opening job:Opening or shaft
beam length parameter empty after upgrade | break-2026-system-length
ceiling height | recipe-ceiling job:Make a ceiling gap-ceiling-plan-range
swap one curtain panel for a louvre | gap-cw-wall-as-panel recipe-curtain-panel-door job:Door or other panel
rooms from the architects link are not recognised for spaces | gap-spaces-from-link job:Spaces from
elements placed by script are at the wrong height | recipe-units recipe-family-instance-overload recipe-door-window-place
copy view templates from another project | transfer-standards job:Copy types a10-transfer-standards
find all imported cad files | gap-dwg-manage-many
who deleted my wall | gap-element-history
filter by two parameters at once | recipe-view-filter
write into a cell of a schedule | b32-schedule-header-cells recipe-schedule-read
bounding box is null after creating an element | regen-when
delete every warning by code | recipe-warnings job:Warnings
family type names come back after reload | fam-reload-effect
create elbow between two pipes | recipe-mep-fittings job:Fittings
how accurate is cut and fill | gap-cut-fill
set surface colour of a material | recipe-material job:Materials
run a pyrevit script on many files overnight | pyrevit-cli-run pyrevit-run-ways
numpy in dynamo or pyrevit | pyrevit-engines pyrevit-cpython-differences pyrevit-write-for-all
`.trim().split("\n");
const HELD_OUT_HINGLISH = `
client ka naam sab sheet par galat hai | tb-three-homes-of-a-field job:Change client name
title block ki line bahut moti hai | titleblock-lineweight tb-line-weights-in-family job:Line styles
logo hatao aur naya logo daalo | job:Replace the logo tb-logo-import
sheet ka number change karna hai | job:Renumber or rename recipe-renumber
north arrow ghumana hai | tb-north-arrow
slab banao 150 mm ki | recipe-floor job:Make a floor job:New wall, floor
do deewar ko jodna hai | job:Join or unjoin recipe-wall-join-control gap-join-order job:Wall corners gap-layer-joins
kitne darwaze hai project me | job:Find, count recipe-collector
parking ki numbering karni hai | gap-number-along-path job:Number doors
grid line dusre plan me gayab | grid-2d-3d
view ki copy banao | recipe-duplicate-view job:Duplicate views
dusri file se family laani hai | job:Load a family job:Copy types recipe-family-load-file a10-transfer-standards transfer-standards
file khul nahi rahi corrupt bol raha hai | corrupt-file-steps job:Corrupt file
central file me save kaise kare | recipe-sync-central job:Sync with central
quantity nikalni hai concrete ki | gap-material-takeoff job:Quantities
`.trim().split("\n");
const NOTHING = `
View3D.RenderToFile method arguments
how does Wall.AutoLayoutFacade work
Document.MergeModels example
what does the FluxGrid tool in Revit do
BuiltInParameter.WALL_ACOUSTIC_SCORE
smart stair optimizer dialog
Sheet hologram export settings
UIApplication.TrainModel for machine learning
how much does a Revit licence cost in India
biryani recipe
wind load calculation to IS 875
Tekla Structures bolt numbering
SketchUp plugin installation
Enscape VR headset setup
ReCap scan registration accuracy
photovoltaic energy yield simulation
acoustic reverberation time of a hall
Civil 3D corridor surface
hydraulic calculation NFPA 13 report
escalator traffic simulation
Revit subscription renewal email
kal mausam kaisa rahega
gaadi ka insurance kaise kare
steel connection design to Eurocode 3
`.trim().split("\n");
const HELD_OUT_NOTHING = `
Element.PredictCost returns what
QuantumJoin command
daylight autonomy LEED credit
crane lifting plan generator
Twinmotion vegetation library
gst rate for construction
RoomFinishSolver class
concrete cube test strength at 28 days
`.trim().split("\n");
// written after the first tuning; measured once (29 of 40 then), and looked at after that
const FRESH_ENGLISH = `
our architect moved grid C, how do I see what changed | gap-coordination-review-actions gap-copy-monitor-levels job:Copy levels
view name shown on the printed sheet should be different from the browser | viewport-title-text job:Change the title
move the door tag but keep its leader on the door | b40-tags-leaders b43-align-annotations recipe-tag
demolished walls should be dashed in the plan | phase-filter-defaults gap-phase-workflow phase-demolish-not-a-phase recipe-phase job:Phases
make only one word of a text bold | b45-text-notes
why does my sheet list not show one sheet | sheet-exclude-from-list sheet-list-create
set the finishes of rooms with a key | sch-key b33-key-schedule job:Key schedule
family is not cut in plan view | fam-cuttable
calculate the area of painted walls | gap-material-takeoff
show the linked file in halftone | b15-link-visibility job:How a link
building looks tilted on the sheet, turn the plan | gap-rotate-view-on-sheet job:Turn a view
load only one size from a family with hundreds of types | c18-type-catalog-lookup fam-type-catalog recipe-family-load-file
set sill height of windows to 900 | recipe-door-window-place job:Place a window job:Fill in or change
try changes on a copy detached from central | job:Try a change rehearsal-group-rollback gap-local-from-central-api job:New central gap-handover-model
transaction commit failed but there was no exception | rehearsal-status-check
get the level of a door in the API | break-invented-members recipe-door-window-place
which members were removed in Revit 2027 | c27-elementid-removed break-2027-rebar-hooks break-2026-viewport-position break-2026-wire-types
read the faces of a wall geometry | recipe-geometry-read
dwg background makes the file slow | gap-cad-clean link-cad-not-import perf-lean-model
landing between two stair runs | recipe-stairs job:Make a stair
latest revision date on the title block | recipe-revision tb-current-revision-label
change a view from 1:100 to 1:50 scale | job:Change scale view-template-basics
select every window of the same type in the whole model | select-all-instances
dynamo says the file location is not trusted | dynamo-trust
pipe diameter cannot be set | recipe-duct-pipe err-readonly-parameter
`.trim().split("\n");
const FRESH_HINGLISH = `
sheet par view ka title badalna hai | viewport-title-text job:Change the title
grid ke bubble ek side hide karne hai | recipe-levels-grids grid-2d-3d
ceiling plan me light nahi dikh rahi | gap-ceiling-plan-range job:Element not visible visibility-checklist
door schedule me width height add karo | job:Make a schedule sch-fields recipe-schedule
room ka area galat aa raha hai | gap-room-area-at gap-room-not-enclosed job:Room not enclosed gap-room-computation-height recipe-room-boundary
pdf me sab sheet ek file me chahiye | job:Export sheets pdf-export-own recipe-export-pdf
column ko upar wale level tak le jao | recipe-column job:Place columns
wall ka material change karo | recipe-compound-layers job:Materials recipe-material job:New wall
autocad ki drawing revit me lani hai | job:Link or import link-cad-not-import recipe-link-cad
title block me date kaise daale | tb-date-stamp tb-sheet-issue-date-default job:Fill in title
kisi aur user ne element le rakha hai | gap-borrow-request job:Element belongs ws-check-before
family ka origin galat jagah hai | fam-origin c16-reference-plane-isreference titleblock-origin
ek hi legend sab sheets par lagana hai | legend-many-sheets
clash report nikalo pipe aur beam ka | job:Clash check recipe-clash
railing seedhi ke upar lagao | recipe-railing job:Make a railing
`.trim().split("\n");
const FRESH_NOTHING = `
Wall.GetThermalScore
BIM execution plan contract clauses
Revit for Mac download
Lumion scene lighting
concrete mix ratio M25
SiteOptimizer.Run
salary of a BIM modeler in Dubai
Primavera P6 baseline
door hardware supplier list
bhukamp zone ka code
Element.Explode3D
write a poem about walls
`.trim().split("\n");
// harder ones, written after the second tuning; measured once (24 of 40 then), and looked at after that
const LAST_ENGLISH = `
detail number on the viewport cannot be edited | err-readonly-parameter
model lines vs detail lines, which one shows in all views | recipe-detail-lines
how to lock a view so nobody can move the tags in 3D | gap-annotate-3d
central model says incompatible with local file | gap-repair-central gap-local-from-central-api corrupt-file-steps job:New central
room name does not appear in the MEP space | gap-spaces-from-link job:Spaces from
elevation shows things far behind the building | recipe-elevation-view elevation-tag-move recipe-section-view gap-elevation-direction
count doors per level without a schedule | job:Find, count recipe-collector
sheet names in capital letters by script | job:Renumber or rename recipe-sheet recipe-renumber
wall type with different brick at the bottom | a08c-stacked-wall-type recipe-compound-layers job:New wall, floor
remove unused line styles | purge-limits pyrevit-tool-clean b54-line-styles
views that are not on any sheet | gap-model-health-list sheet-list-create
text shows as squares or another font in pdf | job:Change text size
how to place 200 family instances quickly by code | perf-one-transaction recipe-family-instance-overload job:Place furniture
get all walls visible in the active view | coll-view-slow coll-visibleinview recipe-collector
yes no parameter is grey in the family type dialog | err-readonly-parameter fam-set-formula-blocked view-template-basics job:Parameter is grey
change the default 3D view section box to one room | recipe-3d-view job:3D view with a section
loaded a new family version but the type values did not change | fam-reload-effect tb-reload-overwrite fam-loadoptions-not-called job:Edit a loaded
add prefix D- to all door marks | recipe-renumber job:Number doors job:Fill in or change
which add-in slows down Revit at start | n25-addin-manager
import excel table onto a sheet as text | job:Bring values gap-titleblock-params-from-table pyrevit-tool-excel sch-export-excel
curved wall by API | recipe-wall-straight job:Draw a wall
floor finish area per room | recipe-room-boundary gap-material-takeoff job:Quantities
revit asks for transaction in modeless window | err-outside-context ctx-external-event
mirrored doors, check which ones | gap-schedule-door-swing job:Flip doors
the view template keeps resetting my filter colours | view-template-basics view-temp-properties b11-view-template-include job:View templates
`.trim().split("\n");
const LAST_HINGLISH = `
do sheets par same view lagana hai | recipe-viewport legend-many-sheets err-viewport-null job:Put a view on a sheet
door ke upar number likha hua nahi dikhta | gap-tag-question-mark visibility-checklist recipe-tag job:Tag doors job:Element not visible job:Tag shows
sheet ka size A1 se A0 karna hai | tb-size-types-or-families tb-swap-many-sheets titleblock-size job:Swap the title block tb-sheet-edge-lines
poore project ke doors ki list nikalo | job:Make a schedule job:Find, count recipe-collector sch-export-excel job:Schedule to Excel recipe-schedule
level 2 ko 300 mm upar karo | job:Delete or change a level job:Make a level recipe-levels-grids job:Move, copy
wall ke andar pipe chhupana hai | job:Hide or unhide visibility-checklist recipe-mep-fittings hide-in-view-avoid
plan me furniture halka dikhana hai | b18-graphic-overrides job:Colour elements
naya family parameter formula ke saath | recipe-family-parameters job:Add parameters or formulas
revision ki date badalni hai | recipe-revision revision-start revision-issued-lock job:Add a revision
ye column pin kholo aur move karo | err-pinned job:Pin or unpin job:Move, copy
colour ke saath pdf print nahi ho raha | pdf-raster-forced pdf-export-own job:Export sheets
door window ki legend chahiye | gap-door-legend job:Legend with door
site ka level survey ke hisab se set karo | gap-shared-coords-one-source recipe-coordinates job:Shared coordinates
kis view me crop on hai | recipe-crop-view job:Crop a view
unused family saaf karo | recipe-purge job:Purge purge-limits
`.trim().split("\n");
const LAST_NOTHING = `
Room.AutoFurnish
rebar price per ton today
how to become an autodesk certified professional
FloorPlanGenerator.Create(doc, brief)
Archicad hotlink module
hire a revit freelancer
CSI SAP2000 shell mesh
revit student licence activation error
Wall.PaintWithAI
mumbai dcr side margin rules
pump head calculation formula
Ductwork.OptimizeNoise
`.trim().split("\n");
// how a chat asks when it follows the skill: English keywords and API names. Written last, measured once, nothing was changed for these
const CHAT_STYLE = `
move viewport title API | b24-viewport-title
purge unused families GetUnusedElements | recipe-purge
room tag leader outside room | recipe-room-tag
split pipe BreakCurve insert tee | recipe-mep-split
copy view template between documents CopyElements | a10-transfer-standards transfer-standards job:Copy types
title block visibility yes/no instance parameter | tb-stamp-visibility-instance job:Show or hide a stamp
detail line style title block family subcategory | titleblock-lineweight
family formula nested if text | fam-formulas-if
export PDF in background | pdf-background
apply color fill scheme to view | b20-color-fill-scheme gap-colour-plan job:Coloured room
IFailuresPreprocessor delete warnings | fail-order fail-warning-vs-error recipe-warnings
change workset of element ELEM_PARTITION_PARAM | recipe-workset
linked model transform coordinates | coord-link recipe-link-revit
create sheet collection | b22-sheet-collections job:Group sheets
compound structure set layer width | recipe-compound-layers
dependent view crop scope box | gap-dependent-views recipe-crop-view scope-box-use gap-propagate-dependents
schedule filter has no value | recipe-schedule tb-required-field-marker
plan region for high window | plan-region gap-view-range-rules
AnnotationLabel read parameters | a01-label-content-write
DirectShape from solid | recipe-geometry-create
ElementId 64-bit long | id-int64 break-2024-elementid
reference plane is reference strong weak | fam-ref-planes c16-reference-plane-isreference
nested shared family in schedule | fam-shared-nested
set phase created and demolished | recipe-phase job:Phases
dimension reference of a family instance | recipe-dimension
exported image too wide because of grids | image-frame-by-annotation
toposolid subdivision | recipe-toposolid break-2024-toposolid
Revit.ini temporary dimension font size | revit-ini-useful temp-dimensions
bundle.yaml context selection | pyrevit-bundle-yaml
dynamo python OUT wrap element | dynamo-wrap dynamo-unwrap
connect circuit to panel API | recipe-mep-system
instance parameter vary by group instance | recipe-param-vary-groups a07-group-members
detach from central and save as new central | gap-local-from-central-api job:New central
label wraps in title block cell | label-wrap tb-label-wrap
assembly views and sheet transaction | recipe-assembly
ceiling height offset from level | recipe-ceiling job:Make a ceiling
door FacingFlipped HandFlipped | gap-schedule-door-swing recipe-door-window-place job:Flip doors
room separation lines sketch plane | recipe-room-separation
spot elevation face reference | b39-spot-dimensions job:Spot elevation
rebar unobscured in view | gap-rebar-visible
`.trim().split("\n");

const hit = (line) => { const [q, right] = line.split(" | "), r = look(q), jobs = [...right.matchAll(/job:(.*?)(?= job:| [a-z0-9]+-[a-z0-9-]+|$)/g)].map((m) => m[1].trim()), facts = right.replace(/job:.*?(?= job:| [a-z0-9]+-[a-z0-9-]+|$)/g, "").split(/\s+/).filter(Boolean); if (!facts.every((i) => ids.has(i)) || !jobs.every((b) => J.some((j) => j.job.startsWith(b)))) is(`the test names what exists: ${line}`, false); return r.state === "FOUND" && (r.facts.slice(0, 5).some((f) => facts.includes(f.id)) || r.jobs.some((j) => jobs.some((b) => j.job.startsWith(b)))); };
const ask = (name, list, least) => { const missed = list.filter((l) => !hit(l)), share = (list.length - missed.length) / list.length; is(`${name}: recall@5 ${list.length - missed.length} of ${list.length} = ${share.toFixed(3)}`, share >= least, missed.map((l) => l.split(" | ")[0])); if (share >= least && missed.length) console.log(`      missed: ${missed.map((l) => l.split(" | ")[0]).join("; ")}`); };
ask("English", ENGLISH, 0.9); ask("Hinglish", HINGLISH, 0.8);
// Each of these was measured once when new: 0.85, 0.73 and 0.60, harder each time. They were looked at after that, so what they show now is no proof for new questions. CHAT_STYLE was measured last (1.00) and nothing was changed for it.
ask("held out 1, English", HELD_OUT_ENGLISH, 0.85); ask("held out 1, Hinglish", HELD_OUT_HINGLISH, 0.8); ask("held out 2, English", FRESH_ENGLISH, 0.85); ask("held out 2, Hinglish", FRESH_HINGLISH, 0.8); ask("held out 3, English", LAST_ENGLISH, 0.85); ask("held out 3, Hinglish", LAST_HINGLISH, 0.7); ask("as a chat asks, held out", CHAT_STYLE, 0.95);
const nothing = [...NOTHING, ...HELD_OUT_NOTHING, ...FRESH_NOTHING, ...LAST_NOTHING], wrongly = nothing.filter((q) => look(q).state === "FOUND"); is(`${nothing.length} questions about things not researched or invented: none is FOUND`, !wrongly.length, wrongly);

// ------------------------------------------------------------------ what an answer looks like
const no = look("View3D.RenderToFile"), none = look("biryani recipe"), empty = look("  "); is("an unknown name is called unknown", no.state !== "FOUND" && !no.facts.length && /RenderToFile/.test(no.text) && /not state/i.test(no.text) && /not confirmed/.test(no.text) && /does not prove/.test(no.text), no.text); is("nothing researched is said in words", none.state === "NOT_FOUND" && /nothing was researched/.test(none.text) && empty.state === "NOT_FOUND", none.text);
is("a wrong name that people use is found as wrong", /^CAREFUL: Wall\.SetHeight/m.test(look("Wall.SetHeight").text) && !/CAREFUL/.test(look("Wall.Create").text));
const old = look("SheetCollection.Create", { version: 2024 }), of26 = look("sheet collection parameter in title block", { version: "2025" }); is("an entry for another version is marked, not hidden", of26.facts.some((f) => !f.fits) && /You asked about 2025, but this holds for 2026\+/.test(of26.text) && old.state === "FOUND", of26.text.slice(0, 900));
is("versions are compared by year and update", fits("2025-2027", 2026) && !fits("2025-2027", 2024) && fits("2026.3+", 2026) && fits("2026.3+", "2026.3") && !fits("2026.3+", "2026.1") && fits("all (seen in 2024)", 2027) && !fits("2027", 2026) && fits("2025", "2025.4") && fits("2027.2+", 2027));
is("a topic keeps to itself", look("transaction", { topic: "dynamo" }).facts.every((f) => f.topic === "dynamo") && look("wall", { limit: 2 }).facts.length <= 2);
is("an answer keeps to its length and never points to a file instead", [900, 2500, 7000].every((n) => ["create a wall", "title block", "sab doors ko tag lagao", "biryani recipe", "x".repeat(5000)].every((q) => look(q, { max_chars: n }).text.length <= n)) && !/\.jsonl?\b/.test(look("create a wall").text));
is("an answer has the fact, the way, the versions, the sureness and the source", ["Fact:", "Do:", "Versions:", "Sure:", "Source: http", "BIMja action:", "API:"].every((w) => look("create a straight wall").text.includes(w))); is("a command for the person", look("open the visibility graphics dialog").commands.some((c) => c.name === "VisibilityOrGraphics")); is("one entry whole", fact("recipe-wall-straight").text.includes("Wall.Create") && fact("nothing-like-this") === null);
const cli = (...a) => spawnSync(process.execPath, [here("../../agent/plugin/skills/revit/scripts/look.mjs"), ...a], { encoding: "utf8" }).stdout; is("run directly", /^FOUND/.test(cli("deewar banao")) && /=== b/.test(cli("wall", "b")) && /\[recipe-floor\]/.test(cli("--fact", "recipe-floor")) && JSON.parse(cli("--json", "create a floor")).state === "FOUND" && /Usage/.test(cli()) && cli("constructor __proto__").startsWith("NOT_FOUND"));
const t0 = performance.now(); for (let i = 0; i < 50; i++) look(ENGLISH[i].split(" | ")[0]); is(`fast: ${((performance.now() - t0) / 50).toFixed(1)} ms a question`, performance.now() - t0 < 5000);
console.log(bad ? `knowledge: ${bad} BAD` : "knowledge: OK"); process.exit(bad ? 1 : 0);
