// AutoCAD: changes to what is in the drawing, layouts, xrefs, files, commands and the open API.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BIMja.Agent.AutoCAD
{
    internal sealed partial class Host
    {
        object Changing(string action, Args a, RunState s)
        {
            switch (action)
            {
                case "layout.create": return LayoutCreate(a); case "layout.delete": return LayoutDelete(a); case "file.save": return FileSave(a); case "plot.pdf": return PlotPdf(a, s); case "app.command": return Command(a); case "view.zoom": return Zoom(a, s); case "setting.set": return Setting(a);
                case "xref.change": return XrefChange(a);
                case "api.call": return In<object>(t => Calls(t).Run(a.List("steps")));
            }
            return In<object>(t =>
            {
                switch (action)
                {
                    case "layer.set":
                        {
                            var l = (LayerTableRecord)t.GetObject(Layer(t, a.Need("name")), OpenMode.ForWrite); if (a.Has("colour")) l.Color = Colour(a["colour"]); if (a.Has("linetype")) l.LinetypeObjectId = Linetype(t, a.Str("linetype")); if (a.Has("lineweight_mm")) l.LineWeight = Weight(a.Num("lineweight_mm"));
                            if (a.Has("plot")) l.IsPlottable = a.Bool("plot"); if (a.Has("description")) l.Description = a.Str("description"); if (a.Bool("current")) { if (l.IsFrozen) l.IsFrozen = false; Db.Clayer = l.ObjectId; } return D("name", l.Name);
                        }
                    case "layer.state":
                        {
                            var like = a.Strings("layers").Select(Like).ToList(); var what = a.Str("state"); var n = 0; var hit = false;
                            foreach (var l in All<LayerTableRecord>(t, Db.LayerTableId))
                            {
                                var on = like.Any(x => x.IsMatch(l.Name)); hit |= on; if (what == "isolate" ? false : !on) continue; if (what == "isolate" && on && !l.IsOff) continue; n++; if (s.Dry) continue; l.UpgradeOpen();
                                switch (what) { case "on": l.IsOff = false; break; case "off": l.IsOff = true; break; case "lock": l.IsLocked = true; break; case "unlock": l.IsLocked = false; break; case "thaw": if (l.IsFrozen) l.IsFrozen = false; break; case "isolate": l.IsOff = !on; break; case "freeze": if (l.ObjectId == Db.Clayer) { n--; s.Warn($"\"{l.Name}\" is the current layer and cannot be frozen."); } else l.IsFrozen = true; break; }
                            }
                            if (!hit) throw new AgentException("No layer has a name like this: " + string.Join(", ", a.Strings("layers"))); return Count(n, "layers");
                        }
                    case "layer.rename":
                        {
                            var lt = (LayerTable)t.GetObject(Db.LayerTableId, OpenMode.ForRead); string from = a.Need("name"), to = a.Need("to"); if (!lt.Has(from)) throw new AgentException($"There is no layer \"{from}\"."); if (from == "0") throw new AgentException("Layer 0 cannot be renamed."); var l = (LayerTableRecord)t.GetObject(lt[from], OpenMode.ForWrite);
                            if (!lt.Has(to) || lt[to] == lt[from]) { l.Name = to; return D("name", to); } var n = 0; foreach (var b in All<BlockTableRecord>(t, Db.BlockTableId)) if (!b.IsFromExternalReference && !b.IsDependent) foreach (ObjectId id in b) if (t.GetObject(id, OpenMode.ForRead) is Entity e && e.LayerId == l.ObjectId) { t.GetObject(id, OpenMode.ForWrite, false, true); e.LayerId = lt[to]; n++; }
                            var c = new ObjectIdCollection { l.ObjectId }; if (Db.Clayer == l.ObjectId) Db.Clayer = lt[to]; Db.Purge(c); if (c.Count > 0) l.Erase(); else s.Warn($"\"{from}\" is still used somewhere and stays, empty."); return Count(n, $"objects moved to \"{to}\"");
                        }
                    case "style.text":
                        {
                            var st = (TextStyleTable)t.GetObject(Db.TextStyleTableId, OpenMode.ForRead); var name = a.Need("name"); TextStyleTableRecord r; if (st.Has(name)) r = (TextStyleTableRecord)t.GetObject(st[name], OpenMode.ForWrite); else { st.UpgradeOpen(); r = new TextStyleTableRecord { Name = name }; st.Add(r); t.AddNewlyCreatedDBObject(r, true); }
                            var font = a.Need("font"); if (font.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)) r.FileName = font; else r.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor(font, false, false, 0, 0); if (a.Has("height")) r.TextSize = a.Num("height"); if (a.Has("width")) r.XScale = Plus(a, "width"); return D("name", name);
                        }
                    case "style.dimension":
                        {
                            var st = (DimStyleTable)t.GetObject(Db.DimStyleTableId, OpenMode.ForRead); var name = a.Need("name"); DimStyleTableRecord r; if (st.Has(name)) r = (DimStyleTableRecord)t.GetObject(st[name], OpenMode.ForWrite); else { st.UpgradeOpen(); r = new DimStyleTableRecord(); r.CopyFrom(t.GetObject(Db.Dimstyle, OpenMode.ForRead)); r.Name = name; st.Add(r); t.AddNewlyCreatedDBObject(r, true); }
                            if (a.Has("text_height")) r.Dimtxt = Plus(a, "text_height"); if (a.Has("arrow_size")) r.Dimasz = a.Num("arrow_size"); if (a.Has("scale")) r.Dimscale = a.Num("scale"); if (a.Has("decimals")) r.Dimdec = a.Int("decimals", 0); if (a.Has("text_style")) r.Dimtxsty = Style(t, Db.TextStyleTableId, a.Str("text_style"), "text style"); if (a.Bool("current")) { Db.Dimstyle = r.ObjectId; Db.SetDimstyleData(r); } return D("name", name);
                        }
                    case "items.move": return Move(t, a, s, Matrix3d.Displacement(Vec(a.Point("by"))), "moved");
                    case "items.rotate": return Move(t, a, s, Matrix3d.Rotation(Rad(a.Num("angle_deg")), Vector3d.ZAxis, Pt(a.Point("about_point"))), "rotated");
                    case "items.scale": return Move(t, a, s, Matrix3d.Scaling(Plus(a, "factor"), Pt(a.Point("about_point"))), "scaled");
                    case "items.copy":
                        {
                            var ids = Items(t, a.Obj("items"), s); int n = Math.Max(1, a.Int("count", 1)), m = a.Has("then_by") ? Math.Max(1, a.Int("then_count", 1)) : 0; long all = ((long)n + 1) * (m + 1) - 1; if (all * ids.Count > 100000) throw new AgentException("That would make more than 100,000 objects."); if (s.Dry) return Count((int)all * ids.Count, "copies"); Vector3d v = Vec(a.Point("by")), w = m > 0 ? Vec(a.Point("then_by")) : new Vector3d(); var made = new List<ObjectId>();
                            for (int j = 0; j <= m; j++) for (int i = 0; i <= n; i++) if (i + j > 0) made.AddRange(Clone(t, ids, Matrix3d.Displacement(v * i + w * j))); s.Keep(made); return Count(made.Count, "copies made");
                        }
                    case "items.mirror":
                        {
                            Point3d p = Pt(a.Point("from")), q = Pt(a.Point("to")); if (p.DistanceTo(q) < 1e-9) throw new AgentException("The mirror line needs two different points."); var x = Matrix3d.Mirroring(new Line3d(p, q)); if (!a.Bool("keep", true)) return Move(t, a, s, x, "mirrored");
                            var ids = Items(t, a.Obj("items"), s); if (s.Dry) return Count(ids.Count, "objects to mirror"); var made = Clone(t, ids, x); s.Keep(made); return Count(made.Count, "mirrored copies made");
                        }
                    case "items.offset":
                        {
                            var made = new List<ObjectId>(); int no = 0; foreach (var id in Items(t, a.Obj("items"), s)) { if (!(t.GetObject(id, OpenMode.ForRead) is Curve c)) { no++; continue; } DBObjectCollection got; try { got = c.GetOffsetCurves(a.Num("distance")); } catch (Autodesk.AutoCAD.Runtime.Exception) { no++; continue; } var sp = (BlockTableRecord)t.GetObject(c.OwnerId, OpenMode.ForWrite); foreach (DBObject o in got) { var e = (Entity)o; e.SetPropertiesFrom(c); made.Add(sp.AppendEntity(e)); t.AddNewlyCreatedDBObject(e, true); } }
                            if (no > 0) s.Warn($"{no} objects cannot be offset by this distance."); if (made.Count == 0) throw new AgentException("Nothing could be offset."); s.Keep(made); return D("count", (long)made.Count, "handles", made.Take(200).Select(H).ToList());
                        }
                    case "items.change":
                        {
                            if (!new[] { "layer", "colour", "linetype", "linetype_scale", "lineweight_mm" }.Any(a.Has)) throw new AgentException("Say what to change: layer, colour, linetype, linetype_scale or lineweight_mm."); var l = ToChange(t, a, s); if (s.Dry) return Count(l.Count, "objects to change"); var layer = a.Has("layer") ? Layer(t, a.Str("layer")) : ObjectId.Null; var line = a.Has("linetype") ? a.Str("linetype") : null; if (line != null && !new[] { "bylayer", "byblock", "continuous" }.Contains(line.ToLowerInvariant())) Linetype(t, line);
                            foreach (var e in l) { if (!layer.IsNull) e.LayerId = layer; if (a.Has("colour")) e.Color = Colour(a["colour"]); if (line != null) e.Linetype = line; if (a.Has("linetype_scale")) e.LinetypeScale = Plus(a, "linetype_scale"); if (a.Has("lineweight_mm")) e.LineWeight = Weight(a.Num("lineweight_mm")); } return Count(l.Count, "objects changed");
                        }
                    case "items.delete": { var l = ToChange(t, a, s); if (!s.Dry) foreach (var e in l) e.Erase(); return Count(l.Count, s.Dry ? "objects to delete" : "objects deleted"); }
                    case "text.replace": return ReplaceText(t, a, s);
                    case "block.create": return BlockCreate(t, a, s);
                    case "block.insert": return BlockInsert(t, a, s);
                    case "block.attributes":
                        {
                            var v = a.Obj("values").D; var want = new Dictionary<string, object>(v, StringComparer.OrdinalIgnoreCase); var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int n = 0; var l = ToChange(t, a, s).OfType<BlockReference>().ToList(); if (l.Count == 0) throw new AgentException("There are no blocks in these items.");
                            foreach (var b in l) foreach (ObjectId id in b.AttributeCollection) { var r = (AttributeReference)t.GetObject(id, OpenMode.ForRead); if (!want.TryGetValue(r.Tag, out var x)) continue; found.Add(r.Tag); n++; if (!s.Dry) { t.GetObject(id, OpenMode.ForWrite, false, true); Fill(r, x); } }
                            foreach (var k in want.Keys.Where(k => !found.Contains(k))) s.Warn($"No block here has the attribute \"{k}\"."); return Count(n, s.Dry ? "attributes to fill in" : "attributes filled in");
                        }
                    case "layout.viewport":
                        {
                            var name = a.Need("layout"); if (name.Equals("model", StringComparison.OrdinalIgnoreCase)) throw new AgentException("A viewport goes on a layout, not in the model."); if (!LayoutManager.Current.CurrentLayout.Equals(name, StringComparison.OrdinalIgnoreCase)) LayoutManager.Current.CurrentLayout = name; // a viewport can only be switched on when its layout is open
                            var sp = (BlockTableRecord)t.GetObject(Space(t, name), OpenMode.ForWrite); var c = a.Point("look_at"); var v = new Viewport(); v.SetDatabaseDefaults(Db); v.CenterPoint = Pt(a.Point("centre")); v.Width = Plus(a, "width"); v.Height = Plus(a, "height"); if (a.Has("layer")) v.LayerId = Layer(t, a.Str("layer")); sp.AppendEntity(v); t.AddNewlyCreatedDBObject(v, true);
                            v.ViewDirection = Vector3d.ZAxis; v.ViewTarget = Point3d.Origin; v.ViewCenter = new Point2d(c[0], c[1]); v.CustomScale = Plus(a, "scale"); v.On = true; v.Locked = a.Bool("lock", true); s.Keep(new List<ObjectId> { v.ObjectId }); return D("handle", H(v.ObjectId), "layout", name);
                        }
                    case "xref.attach":
                        {
                            var path = a.Need("path"); if (!Path.IsPathRooted(path) || !path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)) throw new AgentException("\"path\" should be the full path of a DWG."); if (!File.Exists(path)) throw new AgentException($"There is no file {path}."); var name = a.Str("name", Path.GetFileNameWithoutExtension(path));
                            var id = a.Bool("overlay") ? Db.OverlayXref(path, name) : Db.AttachXref(path, name); if (id.IsNull) throw new AgentException("AutoCAD could not attach this drawing."); return Add(t, a, s, new BlockReference(a.Has("at") ? Pt(a.Point("at")) : Point3d.Origin, id));
                        }
                    case "purge":
                        {
                            var n = 0; for (int round = 0; round < (s.Dry ? 1 : 10); round++)
                            {
                                var c = new ObjectIdCollection(); foreach (var tb in new[] { Db.BlockTableId, Db.LayerTableId, Db.TextStyleTableId, Db.DimStyleTableId, Db.LinetypeTableId, Db.RegAppTableId }) foreach (ObjectId id in (SymbolTable)t.GetObject(tb, OpenMode.ForRead)) c.Add(id); Db.Purge(c); if (c.Count == 0) break; n += c.Count; if (s.Dry) break; foreach (ObjectId id in c) t.GetObject(id, OpenMode.ForWrite).Erase();
                            }
                            return Count(n, s.Dry ? "unused things to remove, perhaps more after them" : "unused things removed");
                        }
                    default: throw new AgentException($"\"{action}\" is not built into this add-in.");
                }
            });
        }

        object Move(Transaction t, Args a, RunState s, Matrix3d x, string word) { var l = ToChange(t, a, s); if (!s.Dry) foreach (var e in l) e.TransformBy(x); return Count(l.Count, "objects " + (s.Dry ? "to be " : "") + word); }
        static List<ObjectId> Clone(Transaction t, List<ObjectId> ids, Matrix3d x)
        {
            var made = new List<ObjectId>(); foreach (var g in ids.GroupBy(i => t.GetObject(i, OpenMode.ForRead).OwnerId)) { var map = new IdMapping(); Db.DeepCloneObjects(new ObjectIdCollection(g.ToArray()), g.Key, map, false); foreach (IdPair p in map) if (p.IsPrimary && p.IsCloned) { ((Entity)t.GetObject(p.Value, OpenMode.ForWrite, false, true)).TransformBy(x); made.Add(p.Value); } } return made;
        }
        static void Fill(AttributeReference r, object v)
        {
            var text = v == null ? "" : v as string ?? Json.Write(v); if (r.IsMTextAttribute) { var m = r.MTextAttribute; m.Contents = Plain(text); r.MTextAttribute = m; r.UpdateMTextAttribute(); } else { r.TextString = text; r.AdjustAlignment(Db); }
        }
        object ReplaceText(Transaction t, Args a, RunState s)
        {
            string find = a.Need("find"), with = a.Str("with", ""); var whole = a.Bool("whole"); int n = 0, locked = 0, formatted = 0, fields = 0; var ids = a.Has("items") ? Items(t, a.Obj("items"), s) : Items(t, new Args(new Dictionary<string, object> { ["all"] = true }), s, false);
            bool Has(string x) => x != null && (whole ? x.Trim() == find : x.Contains(find)); string New(string x) => whole ? with : x.Replace(find, with);
            foreach (var id in ids)
            {
                if (!(t.GetObject(id, OpenMode.ForRead) is Entity e)) continue; var shut = ((LayerTableRecord)t.GetObject(e.LayerId, OpenMode.ForRead)).IsLocked;
                if (e is BlockReference b) { foreach (ObjectId i in b.AttributeCollection) { var r = (AttributeReference)t.GetObject(i, OpenMode.ForRead); var x = r.IsMTextAttribute ? r.MTextAttribute.Text : r.TextString; if (!Has(x)) continue; if (r.HasFields) { fields++; continue; } if (shut) { locked++; continue; } n++; if (!s.Dry) { r.UpgradeOpen(); Fill(r, New(x)); } } continue; }
                if (!Has(TextOf(e))) continue; if (e.HasFields) { fields++; continue; } if (shut) { locked++; continue; } n++; if (s.Dry) continue; e.UpgradeOpen();
                if (e is DBText d) d.TextString = New(d.TextString);
                else if (e is MText m) { if (!whole && m.Contents.Contains(Plain(find))) m.Contents = m.Contents.Replace(Plain(find), Plain(with)); else { if (m.Contents != Plain(m.Text)) formatted++; m.Contents = Plain(New(m.Text)); } }
                else if (e is MLeader l) { var c = (MText)l.MText.Clone(); c.Contents = Plain(New(c.Text)); l.MText = c; }
            }
            if (fields > 0) s.Warn($"{fields} texts are fields that AutoCAD fills in (date, sheet number and so on) and stay as they are.");
            if (locked > 0) s.Warn($"{locked} texts are on locked layers and stay as they are."); if (formatted > 0) s.Warn($"{formatted} texts lost their own formatting, because it ran through the words that changed."); return Count(n, s.Dry ? "texts to change" : "texts changed");
        }

        object BlockCreate(Transaction t, Args a, RunState s)
        {
            var name = a.Need("name"); var bt = (BlockTable)t.GetObject(Db.BlockTableId, OpenMode.ForRead); if (bt.Has(name)) throw new AgentException($"There is a block \"{name}\" already."); try { SymbolUtilityServices.ValidateSymbolName(name, false); } catch (Exception) { throw new AgentException($"\"{name}\" cannot be a block name."); }
            var ids = Items(t, a.Obj("items"), s); var owner = t.GetObject(ids[0], OpenMode.ForRead).OwnerId; if (ids.Any(i => t.GetObject(i, OpenMode.ForRead).OwnerId != owner)) throw new AgentException("These objects are on different layouts."); var at = Pt(a.Point("base")); bt.UpgradeOpen(); var b = new BlockTableRecord { Name = name, Origin = at }; var bid = bt.Add(b); t.AddNewlyCreatedDBObject(b, true);
            Db.DeepCloneObjects(new ObjectIdCollection(ids.ToArray()), bid, new IdMapping(), false);
            foreach (var o in a.List("attributes") ?? new List<object>()) { var x = Args.Of(o); var tag = x.Need("tag"); if (tag.Any(char.IsWhiteSpace)) throw new AgentException("An attribute's tag has no spaces."); var d = new AttributeDefinition(); d.SetDatabaseDefaults(Db); d.Position = Pt(x.Point("at")); d.Height = Plus(x, "height"); d.Tag = tag.ToUpperInvariant(); d.Prompt = x.Str("prompt", tag); d.TextString = x.Str("value", ""); d.TextStyleId = Db.Textstyle; b.AppendEntity(d); t.AddNewlyCreatedDBObject(d, true); }
            if (a.Bool("keep")) return D("name", name, "objects", (long)ids.Count); foreach (var i in ids) t.GetObject(i, OpenMode.ForWrite, false, true).Erase(); var r = new BlockReference(at, bid); r.SetDatabaseDefaults(Db); ((BlockTableRecord)t.GetObject(owner, OpenMode.ForWrite)).AppendEntity(r); t.AddNewlyCreatedDBObject(r, true); Attributes(t, r, b, null); s.Keep(new List<ObjectId> { r.ObjectId }); return D("name", name, "objects", (long)ids.Count, "handle", H(r.ObjectId));
        }
        static void Attributes(Transaction t, BlockReference r, BlockTableRecord b, Dictionary<string, object> values)
        {
            if (!b.HasAttributeDefinitions) return; foreach (ObjectId id in b) if (t.GetObject(id, OpenMode.ForRead) is AttributeDefinition d && !d.Constant) { var x = new AttributeReference(); x.SetAttributeFromBlock(d, r.BlockTransform); r.AttributeCollection.AppendAttribute(x); t.AddNewlyCreatedDBObject(x, true); var v = values?.FirstOrDefault(k => k.Key.Equals(d.Tag, StringComparison.OrdinalIgnoreCase)); if (v?.Key != null) Fill(x, v.Value.Value); }
        }
        object BlockInsert(Transaction t, Args a, RunState s)
        {
            var name = a.Need("name"); var bt = (BlockTable)t.GetObject(Db.BlockTableId, OpenMode.ForRead); ObjectId id;
            if (bt.Has(name)) id = bt[name];
            else
            {
                var f = a.Str("file"); if (f == null) throw new AgentException($"There is no block \"{name}\" in this drawing. Give \"file\", or use one of: {string.Join(", ", All<BlockTableRecord>(t, Db.BlockTableId).Where(b => !b.IsLayout && !b.IsAnonymous).Select(b => b.Name).Take(30))}."); if (!File.Exists(f)) throw new AgentException($"There is no file {f}.");
                using (var side = new Database(false, true)) { side.ReadDwgFile(f, FileOpenMode.OpenForReadAndAllShare, true, null); ObjectId inside = ObjectId.Null; using (var u = side.TransactionManager.StartTransaction()) { var x = (BlockTable)u.GetObject(side.BlockTableId, OpenMode.ForRead); if (x.Has(name)) inside = x[name]; u.Commit(); } if (inside.IsNull) id = Db.Insert(name, side, true); else { Db.WblockCloneObjects(new ObjectIdCollection { inside }, Db.BlockTableId, new IdMapping(), DuplicateRecordCloning.Ignore, false); id = ((BlockTable)t.GetObject(Db.BlockTableId, OpenMode.ForRead))[name]; } }
            }
            var r = new BlockReference(Pt(a.Point("at")), id); r.SetDatabaseDefaults(Db); r.ScaleFactors = new Scale3d(a.Has("scale") ? Plus(a, "scale") : 1); r.Rotation = Rad(a.Num("rotation_deg", 0)); var done = Add(t, a, s, r); Attributes(t, r, (BlockTableRecord)t.GetObject(id, OpenMode.ForRead), a.Obj("attributes")?.D); return done;
        }

        // ------------------------------------------------------------------ layouts, xrefs, view, settings
        object LayoutCreate(Args a)
        {
            var name = a.Need("name"); var m = LayoutManager.Current; if (m.LayoutExists(name)) throw new AgentException($"There is a layout \"{name}\" already."); if (a.Has("copy_of")) { if (!m.LayoutExists(a.Str("copy_of"))) throw new AgentException($"There is no layout \"{a.Str("copy_of")}\"."); m.CopyLayout(a.Str("copy_of"), name); } else m.CreateLayout(name); m.CurrentLayout = name;
            if (a.Has("device") || a.Has("paper")) In<object>(t => { var l = (Layout)t.GetObject(m.GetLayoutId(name), OpenMode.ForWrite); Paper(l, a.Str("device"), a.Str("paper"), null); return null; }); return D("name", name);
        }
        static void Paper(PlotSettings l, string device, string paper, string style)
        {
            var v = PlotSettingsValidator.Current; if (device != null || paper != null) try { v.SetPlotConfigurationName(l, device ?? l.PlotConfigurationName, null); v.RefreshLists(l); } catch (Autodesk.AutoCAD.Runtime.Exception) { throw new AgentException($"AutoCAD has no plotter \"{device}\"."); }
            if (paper != null) { var all = v.GetCanonicalMediaNameList(l).Cast<string>().ToList(); var hit = all.FirstOrDefault(x => x.Equals(paper, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault(x => v.GetLocaleMediaName(l, x).Equals(paper, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault(x => v.GetLocaleMediaName(l, x).IndexOf(paper, StringComparison.OrdinalIgnoreCase) >= 0); if (hit == null) throw new AgentException($"This plotter has no paper \"{paper}\". It has: {string.Join("; ", all.Select(x => v.GetLocaleMediaName(l, x)).Take(40))}."); v.SetCanonicalMediaName(l, hit); }
            if (style != null) try { v.SetCurrentStyleSheet(l, style); } catch (Autodesk.AutoCAD.Runtime.Exception) { throw new AgentException($"AutoCAD has no plot style table \"{style}\"."); }
        }
        object LayoutDelete(Args a) { var m = LayoutManager.Current; var n = a.Need("name"); if (n.Equals("model", StringComparison.OrdinalIgnoreCase) || !m.LayoutExists(n)) throw new AgentException($"There is no layout \"{n}\" to delete."); if (m.CurrentLayout.Equals(n, StringComparison.OrdinalIgnoreCase)) m.CurrentLayout = "Model"; m.DeleteLayout(n); return D("deleted", n); }
        object XrefChange(Args a)
        {
            var n = a.Need("name"); var id = In(t => All<BlockTableRecord>(t, Db.BlockTableId).FirstOrDefault(b => b.IsFromExternalReference && b.Name.Equals(n, StringComparison.OrdinalIgnoreCase))?.ObjectId ?? throw new AgentException($"There is no xref \"{n}\".")); var c = new ObjectIdCollection { id };
            switch (a.Str("do")) { case "reload": Db.ReloadXrefs(c); break; case "unload": Db.UnloadXrefs(c); break; case "detach": Db.DetachXref(id); break; default: Db.BindXrefs(c, false); break; } return D("name", n, "done", a.Str("do"));
        }
        object Zoom(Args a, RunState s)
        {
            Extents3d e; if (a.Has("items")) e = In(t => { var x = new Extents3d(); var any = false; foreach (var i in Items(t, a.Obj("items"), s)) if (t.GetObject(i, OpenMode.ForRead) is Entity o && o.Bounds != null) { x.AddExtents(o.Bounds.Value); any = true; } return any ? x : throw new AgentException("These objects have no size to zoom to."); }); else if (a.Has("from")) { e = new Extents3d(); e.AddPoint(Pt(a.Point("from"))); e.AddPoint(Pt(a.Point("to"))); } else { Db.UpdateExt(true); if (Db.Extmin.X > Db.Extmax.X) throw new AgentException("The drawing is empty."); e = new Extents3d(Db.Extmin, Db.Extmax); }
            using (var v = Ed.GetCurrentView()) { var x = Matrix3d.PlaneToWorld(v.ViewDirection); x = Matrix3d.Displacement(v.Target - Point3d.Origin) * x; x = Matrix3d.Rotation(-v.ViewTwist, v.ViewDirection, v.Target) * x; e.TransformBy(x.Inverse()); double w = Math.Max(1e-6, e.MaxPoint.X - e.MinPoint.X) * 1.1, h = Math.Max(1e-6, e.MaxPoint.Y - e.MinPoint.Y) * 1.1, r = v.Width / v.Height; if (w > h * r) h = w / r; else w = h * r; v.CenterPoint = new Point2d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2); v.Width = w; v.Height = h; Ed.SetCurrentView(v); } return D("in_words", "Zoomed.");
        }
        static readonly string[] NoSetting = { "TRUSTEDPATHS", "TRUSTEDDOMAINS", "SECURELOAD", "ACADLSPASDOC", "LISPSYS", "LEGACYCODESEARCH", "SECUREREMOTEACCESS", "DEMANDLOAD", "APPAUTOLOAD", "ONLINEDOCUMENTS" };
        object Setting(Args a)
        {
            var n = a.Need("name").Trim().ToUpperInvariant(); if (NoSetting.Contains(n)) throw new AgentException($"{n} is about which programs may load. That is yours to change in AutoCAD itself."); object was; try { was = AcApp.GetSystemVariable(n); } catch (Autodesk.AutoCAD.Runtime.Exception) { throw new AgentException($"AutoCAD has no variable {n}."); } var v = a["value"]; object to;
            if (was is short) to = (short)Args.ToNum(v is bool f ? (f ? 1L : 0L) : v, n); else if (was is int) to = (int)Args.ToNum(v, n); else if (was is double) to = Args.ToNum(v, n); else if (was is Point2d) { var p = Args.ToPoint(v, n); to = new Point2d(p[0], p[1]); } else if (was is Point3d) to = Pt(Args.ToPoint(v, n)); else to = v as string ?? Json.Write(v);
            try { AcApp.SetSystemVariable(n, to); } catch (Autodesk.AutoCAD.Runtime.Exception e) { throw new AgentException($"{n} cannot be set to {Json.Write(v)}: {e.Message}"); } return D("name", n, "was", was is string || was is double ? was : was?.ToString(), "is", v);
        }

        // ------------------------------------------------------------------ files, commands, open API
        object FileSave(Args a)
        {
            if (!a.Has("path")) { if (Db.Filename == "" || !Path.IsPathRooted(Doc.Name)) throw new AgentException("This drawing has no file yet. Give \"path\"."); if (Doc.IsReadOnly) throw new AgentException("This drawing is open read-only. Give \"path\"."); Ed.Command("_.QSAVE"); return D("file", Doc.Name); }
            var p = a.Str("path"); var x = Path.GetExtension(p).ToLowerInvariant(); if (!Path.IsPathRooted(p) || x != ".dwg" && x != ".dxf") throw new AgentException("\"path\" should be a full path ending in .dwg or .dxf."); if (File.Exists(p)) throw new AgentException($"There is a file {p} already. Choose another name."); Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (x == ".dxf") Db.DxfOut(p, 16, DwgVersion.Current); else Db.SaveAs(p, true, DwgVersion.Current, Db.SecurityParameters); return D("file", p);
        }

        static readonly HashSet<string> NoCommand = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "NETLOAD", "APPLOAD", "SCRIPT", "RSCRIPT", "SCRIPTCALL", "VBARUN", "VBALOAD", "VBASTMT", "VBAIDE", "VBAMAN", "VLISP", "VLIDE", "ARX", "SHELL", "SH", "START", "EXPLORER", "BROWSER", "CUILOAD", "MENULOAD", "MENU", "LISP", "LOAD", "ACTRECORD", "ACTPLAY", "ACTUSERINPUT", "TRUSTEDPATHS", "SECURELOAD", "OPTIONS", "QUIT", "EXIT", "CLOSE", "CLOSEALL", "OPEN", "NEW", "QNEW", "RECOVER", "BIMJAAGENTWORK", "ETRANSMIT", "SHARE", "3DPRINT", "U", "UNDO", "MULTIPLE" };
        object Command(Args a)
        {
            var l = a.List("input"); if (l.Count == 0 || !(l[0] is string first) || first.Trim().Length == 0) throw new AgentException("The first thing in \"input\" is the command's name."); if (l.Count > 500) throw new AgentException("At most 500 answers for one command.");
            if (!Regex.IsMatch(first.Trim(), @"^[_.\-+]*[A-Za-z0-9]+$")) throw new AgentException($"\"{first}\" is not a command's name."); var root = first.Trim().TrimStart('_', '.', '-', '+'); if (NoCommand.Contains(root)) throw new AgentException($"{root.ToUpperInvariant()} is not available here: it loads programs, opens or closes files, or undoes other steps.");
            var give = new List<object> { "_." + (first.Contains("-") ? "-" : first.Contains("+") ? "+" : "") + root }; // "." means AutoCAD's own command: short names (SCR) and programs of acad.pgp do not answer to it
            foreach (var v in l.Skip(1))
                if (v is string t) { if (Regex.IsMatch(t, @"[;\r\n]") || Regex.IsMatch(t.TrimStart(), @"^['""]?[(!]") || t.TrimStart().StartsWith("'") || t.Split(' ', '\t').Any(w => NoCommand.Contains(w.TrimStart('_', '.', '-', '+', '\'')) && w.TrimStart('_', '.', '-', '+', '\'').Length > 4)) throw new AgentException($"\"{t}\" is not allowed as an answer: LISP, other commands and several lines at once are refused."); give.Add(t); }
                else if (v is long n) give.Add((int)n); else if (v is double d) give.Add(d); else if (v is List<object>) give.Add(Pt(Args.ToPoint(v, "A point"))); else throw new AgentException("An answer is a text, a number or a point.");
            var before = Db.Handseed.Value; var echo = AcApp.GetSystemVariable("FILEDIA"); try { AcApp.SetSystemVariable("FILEDIA", (short)0); Ed.Command(give.ToArray()); } catch (Autodesk.AutoCAD.Runtime.Exception e) { throw new AgentException($"AutoCAD did not accept the command ({e.Message}). Check its questions and their order."); } finally { AcApp.SetSystemVariable("FILEDIA", echo); }
            return D("command", first, "made", Math.Max(0, Db.Handseed.Value - before) > 0 ? (object)true : null, "last_prompt", AcApp.GetSystemVariable("LASTPROMPT") as string);
        }

        ApiCalls Calls(Transaction t)
        {
            var c = new ApiCalls { Assemblies = { typeof(Database).Assembly, typeof(Document).Assembly, typeof(DocumentCollection).Assembly }, Namespaces = { "Autodesk.AutoCAD.DatabaseServices", "Autodesk.AutoCAD.Geometry", "Autodesk.AutoCAD.Colors", "Autodesk.AutoCAD.EditorInput", "Autodesk.AutoCAD.BoundaryRepresentation" }, BlockedTypes = { "HostApplicationServices", "Library", "DwgFiler", "DxfFiler", "OleFrame", "Ole2Frame", "EmbeddedOleObject", "FileDependencyManager", "DataLink", "DataLinkManager" } };
            c.Assemblies = c.Assemblies.Distinct().ToList();
            c.Names["db"] = Db; c.Names["editor"] = Ed; c.Names["t"] = t; c.Names["model"] = Space(t, null); c.Fine.UnionWith(new[] { "GetObject", "AppendEntity", "AppendAttribute", "UpgradeOpen", "DowngradeOpen", "Erase", "AddNewlyCreatedDBObject" });
            c.Special = (v, type) => { if (type == typeof(Point3d) && v is List<object>) return Pt(Args.ToPoint(v, "A point")); if (type == typeof(Vector3d) && v is List<object>) return Vec(Args.ToPoint(v, "A vector")); if (type == typeof(Point2d) && v is List<object>) { var p = Args.ToPoint(v, "A point"); return new Point2d(p[0], p[1]); } if (type == typeof(Autodesk.AutoCAD.Colors.Color)) return Colour(v); if (type == typeof(ObjectId) && v is string h) return In(x => Items(x, new Args(new Dictionary<string, object> { ["handles"] = new List<object> { h } }), new RunState())[0]); return null; };
            c.Show = v => v is Point3d p ? P(p) : v is Vector3d w ? new[] { R(w.X), R(w.Y), R(w.Z) } : v is Point2d q ? new[] { R(q.X), R(q.Y) } : v is ObjectId i ? (i.IsNull ? "null" : H(i)) : v is DBObject o && !o.ObjectId.IsNull ? (object)D("handle", H(o.ObjectId), "type", TypeOf(o)) : null; return c;
        }

        // ------------------------------------------------------------------ PDF
        object PlotPdf(Args a, RunState s)
        {
            if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting) throw new AgentException("AutoCAD is still printing something else."); var folder = a.Str("folder", Folders.Results); if (!Path.IsPathRooted(folder)) throw new AgentException("\"folder\" should be a full path."); Directory.CreateDirectory(folder); var files = new List<object>(); var bg = AcApp.GetSystemVariable("BACKGROUNDPLOT"); var here = LayoutManager.Current.CurrentLayout;
            var names = In(t => { var l = Layouts(t).Where(x => !x.ModelType).Select(x => x.LayoutName).ToList(); if (!a.Has("layouts")) return l.Count > 0 ? l : throw new AgentException("This drawing has no layouts."); var w = a.Strings("layouts"); foreach (var n in w) if (!Layouts(t).Any(x => x.LayoutName.Equals(n, StringComparison.OrdinalIgnoreCase))) throw new AgentException($"There is no layout \"{n}\". There is: {string.Join(", ", l)}."); return w; });
            try
            {
                AcApp.SetSystemVariable("BACKGROUNDPLOT", (short)0);
                foreach (var name in names)
                {
                    if (s.Cancelled()) throw new AgentException("Stopped."); LayoutManager.Current.CurrentLayout = name; var file = Free(Path.Combine(folder, Safe(Path.GetFileNameWithoutExtension(Doc.Name) + "-" + name) + ".pdf"));
                    In<object>(t =>
                    {
                        var l = (Layout)t.GetObject(LayoutManager.Current.GetLayoutId(name), OpenMode.ForRead); var set = new PlotSettings(l.ModelType); set.CopyFrom(l); var had = l.CanonicalMediaName; var said = PlotSettingsValidator.Current.GetLocaleMediaName(set, had); Paper(set, "DWG To PDF.pc3", null, a.Str("plot_style")); if (a.Has("paper")) Paper(set, "DWG To PDF.pc3", a.Str("paper"), null); else try { Paper(set, "DWG To PDF.pc3", had, null); } catch (AgentException) { try { Paper(set, "DWG To PDF.pc3", said, null); } catch (AgentException) { throw new AgentException($"The layout \"{name}\" uses the paper \"{said}\", which DWG To PDF does not have. Give \"paper\"."); } }
                        if (l.ModelType) { var v = PlotSettingsValidator.Current; v.SetPlotType(set, Autodesk.AutoCAD.DatabaseServices.PlotType.Extents); v.SetUseStandardScale(set, true); v.SetStdScaleType(set, StdScaleType.ScaleToFit); v.SetPlotCentered(set, true); }
                        var info = new PlotInfo { Layout = l.ObjectId, OverrideSettings = set }; new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled }.Validate(info);
                        using (var e = PlotFactory.CreatePublishEngine()) { e.BeginPlot(null, null); e.BeginDocument(info, Doc.Name, null, 1, true, file); e.BeginPage(new PlotPageInfo(), info, true, null); e.BeginGenerateGraphics(null); e.EndGenerateGraphics(null); e.EndPage(null); e.EndDocument(null); e.EndPlot(null); } return null;
                    });
                    files.Add(file);
                }
            }
            finally { AcApp.SetSystemVariable("BACKGROUNDPLOT", bg); LayoutManager.Current.CurrentLayout = here; }
            return D("files", files, "count", (long)files.Count);
        }
        static string Safe(string n) => string.Join("_", n.Split(Path.GetInvalidFileNameChars())); static string Free(string f) { for (int i = 2; File.Exists(f); i++) f = Regex.Replace(f, @"( \(\d+\))?(\.[^.]+)$", $" ({i})$2"); return f; }
    }
}
