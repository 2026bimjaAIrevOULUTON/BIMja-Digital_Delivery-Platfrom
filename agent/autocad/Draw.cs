// AutoCAD: new objects. Lengths are drawing units, angles degrees, points [x, y] or [x, y, z].
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace BIMja.Agent.AutoCAD
{
    internal sealed partial class Host
    {
        static Polyline Poly(List<double[]> pts, bool closed, double width = 0, List<object> bulges = null)
        {
            if (pts.Count > 2 && pts[0].SequenceEqual(pts[pts.Count - 1])) { pts = pts.Take(pts.Count - 1).ToList(); closed = true; }
            var p = new Polyline(pts.Count); for (int i = 0; i < pts.Count; i++) p.AddVertexAt(i, new Point2d(pts[i][0], pts[i][1]), bulges != null && i < bulges.Count ? Args.ToNum(bulges[i], "A bulge") : 0, width, width); p.Closed = closed; p.Elevation = pts[0][2]; return p;
        }
        static double Plus(Args a, string k) { var v = a.Num(k); if (!(v > 0)) throw new AgentException($"\"{k}\" should be more than 0."); return v; }
        static AttachmentPoint Attach(string align) => align == "centre" ? AttachmentPoint.TopCenter : align == "right" ? AttachmentPoint.TopRight : AttachmentPoint.TopLeft;

        object Drawing(string action, Args a, RunState s) => In<object>(t =>
        {
            switch (action)
            {
                case "draw.line": { var p = a.Points("points"); return Add(t, a, s, Enumerable.Range(0, p.Count - 1).Select(i => (Entity)new Line(Pt(p[i]), Pt(p[i + 1]))).ToArray()); }
                case "draw.polyline":
                    {
                        var p = a.Points("points"); if (p.Any(x => Math.Abs(x[2] - p[0][2]) > 1e-9)) { if (a.Has("bulges") || a.Has("width")) s.Warn("A polyline in 3D has no width or arcs."); return Add(t, a, s, new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(p.Select(Pt).ToArray()), a.Bool("closed"))); }
                        return Add(t, a, s, Poly(p, a.Bool("closed"), a.Num("width", 0), a.List("bulges")));
                    }
                case "draw.rectangle": { double[] p = a.Point("from"), q = a.Point("to"); if (p[0] == q[0] || p[1] == q[1]) throw new AgentException("The two corners make no rectangle."); return Add(t, a, s, Poly(new List<double[]> { p, new[] { q[0], p[1], p[2] }, new[] { q[0], q[1], p[2] }, new[] { p[0], q[1], p[2] } }, true)); }
                case "draw.circle": return Add(t, a, s, new Circle(Pt(a.Point("centre")), Vector3d.ZAxis, Plus(a, "radius")));
                case "draw.arc": return Add(t, a, s, new Arc(Pt(a.Point("centre")), Plus(a, "radius"), Rad(a.Num("start_deg")), Rad(a.Num("end_deg"))));
                case "draw.text":
                    {
                        var at = Pt(a.Point("at")); var style = a.Has("style") ? Style(t, Db.TextStyleTableId, a.Str("style"), "text style") : Db.Textstyle; var align = a.Str("align", "left"); var text = a.Need("text").Replace("\r\n", "\n");
                        if (a.Has("width") || text.Contains("\n")) { var m = new MText(); m.SetDatabaseDefaults(Db); m.Location = at; m.TextStyleId = style; m.TextHeight = Plus(a, "height"); if (a.Has("width")) m.Width = Plus(a, "width"); m.Rotation = Rad(a.Num("rotation_deg", 0)); m.Attachment = Attach(align); m.Contents = Plain(text); return Add(t, a, s, m); }
                        var d = new DBText(); d.SetDatabaseDefaults(Db); d.TextStyleId = style; d.Height = Plus(a, "height"); d.Position = at; d.Rotation = Rad(a.Num("rotation_deg", 0)); d.TextString = text; if (align != "left") { d.HorizontalMode = align == "centre" ? TextHorizontalMode.TextCenter : TextHorizontalMode.TextRight; d.AlignmentPoint = at; d.AdjustAlignment(Db); } return Add(t, a, s, d);
                    }
                case "draw.hatch":
                    {
                        var loops = new List<ObjectId>(); ObjectId own = ObjectId.Null; var sp = (BlockTableRecord)t.GetObject(Space(t, a.Str("space")), OpenMode.ForWrite);
                        if (a.Has("points")) { var p = Poly(a.Points("points", 3), true); sp.AppendEntity(p); t.AddNewlyCreatedDBObject(p, true); own = p.ObjectId; loops.Add(own); } else if (a.Has("items")) loops = Items(t, a.Obj("items"), s).Where(i => t.GetObject(i, OpenMode.ForRead) is Curve c && c.Closed).ToList(); else throw new AgentException("\"points\" or \"items\" is needed.");
                        if (loops.Count == 0) throw new AgentException("There is no closed outline in these items."); var made = new List<Entity>(); var name = a.Str("pattern", "ANSI31").ToUpperInvariant();
                        foreach (var l in loops)
                        {
                            var h = new Hatch(); h.SetDatabaseDefaults(Db); sp.AppendEntity(h); t.AddNewlyCreatedDBObject(h, true); h.PatternScale = a.Num("scale", 1); try { h.SetHatchPattern(HatchPatternType.PreDefined, name); } catch (Autodesk.AutoCAD.Runtime.Exception) { throw new AgentException($"AutoCAD does not know the pattern \"{name}\"."); }
                            h.PatternAngle = Rad(a.Num("angle_deg", 0)); h.Associative = own.IsNull; h.AppendLoop(HatchLoopTypes.External, new ObjectIdCollection { l }); h.EvaluateHatch(true); made.Add(h);
                        }
                        if (!own.IsNull) t.GetObject(own, OpenMode.ForWrite).Erase(); return Add(t, a, s, made.ToArray());
                    }
                case "draw.dimension":
                    {
                        var p = a.Points("points"); var off = a.Num("offset"); var kind = a.Str("kind", "aligned"); var style = a.Has("style") ? Style(t, Db.DimStyleTableId, a.Str("style"), "dimension style") : Db.Dimstyle; var made = new List<Entity>();
                        for (int i = 0; i + 1 < p.Count; i++)
                        {
                            Point3d x = Pt(p[i]), y = Pt(p[i + 1]); if (x.DistanceTo(y) < 1e-9) throw new AgentException("Two points of a dimension are the same."); Dimension d;
                            if (kind == "aligned") { var side = (y - x).GetNormal().CrossProduct(Vector3d.ZAxis).Negate() * off; d = new AlignedDimension(x, y, x + (y - x) / 2 + side, "", style); }
                            else { var flat = kind == "horizontal"; double base1 = flat ? p[0][1] : p[0][0]; d = new RotatedDimension(flat ? 0 : Math.PI / 2, x, y, flat ? new Point3d((x.X + y.X) / 2, base1 + off, x.Z) : new Point3d(base1 + off, (x.Y + y.Y) / 2, x.Z), "", style); }
                            d.SetDatabaseDefaults(Db); d.DimensionStyle = style; made.Add(d);
                        }
                        return Add(t, a, s, made.ToArray());
                    }
                case "draw.leader":
                    {
                        Point3d at = Pt(a.Point("at")), to = Pt(a.Point("text_at")); var h = Plus(a, "height"); var l = new MLeader(); l.SetDatabaseDefaults(Db); l.ContentType = ContentType.MTextContent; var m = new MText(); m.SetDatabaseDefaults(Db); m.Contents = Plain(a.Need("text")); m.TextHeight = h; m.Location = to; l.MText = m; l.TextHeight = h; l.ArrowSize = h; l.LandingGap = h / 2; l.DoglegLength = h;
                        l.TextLocation = to; var line = l.AddLeaderLine(l.AddLeader()); l.AddFirstVertex(line, at); l.AddLastVertex(line, to); return Add(t, a, s, l);
                    }
                case "draw.table":
                    {
                        var rows = a.List("rows").Select(r => (r as List<object> ?? throw new AgentException("Each row should be a list of texts.")).Select(c => c == null ? "" : c as string ?? Json.Write(c)).ToList()).ToList(); if (rows.Count == 0 || rows.Max(r => r.Count) == 0) throw new AgentException("The table has no rows."); if (rows.Count > 2000) throw new AgentException("At most 2,000 rows.");
                        int cols = rows.Max(r => r.Count), top = a.Has("title") ? 1 : 0; var th = a.Num("text_height", a.Num("row_height") / 2); var tb = new Table(); tb.SetDatabaseDefaults(Db); tb.TableStyle = Db.Tablestyle; tb.Position = Pt(a.Point("at")); tb.SetSize(rows.Count + top, cols); tb.SetRowHeight(Plus(a, "row_height")); tb.SetColumnWidth(Plus(a, "column_width"));
                        if (top == 0) tb.UnmergeCells(CellRange.Create(tb, 0, 0, 0, cols - 1)); else { tb.Cells[0, 0].TextString = Plain(a.Str("title")); tb.Cells[0, 0].TextHeight = th; }
                        for (int r = 0; r < rows.Count; r++) for (int c = 0; c < rows[r].Count; c++) { var x = tb.Cells[r + top, c]; x.TextString = Plain(rows[r][c]); x.TextHeight = th; x.Alignment = CellAlignment.MiddleLeft; }
                        tb.GenerateLayout(); return Add(t, a, s, tb);
                    }
                case "draw.solid":
                    {
                        var d = new Solid3d(); d.SetDatabaseDefaults(Db); var kind = a.Str("kind"); var at = a.Has("at") ? Pt(a.Point("at")) : Point3d.Origin;
                        if (kind == "box") { var z = a.Point("size"); if (!z.All(x => x > 0)) throw new AgentException("The size should be more than 0 in each direction."); d.CreateBox(z[0], z[1], z[2]); d.TransformBy(Matrix3d.Displacement(at + new Vector3d(z[0] / 2, z[1] / 2, z[2] / 2) - Point3d.Origin)); }
                        else if (kind == "cylinder") { var h = Plus(a, "height"); var r = Plus(a, "radius"); d.CreateFrustum(h, r, r, r); d.TransformBy(Matrix3d.Displacement(at + new Vector3d(0, 0, h / 2) - Point3d.Origin)); }
                        else { using (var p = Poly(a.Points("points", 3), true)) { var rg = Autodesk.AutoCAD.DatabaseServices.Region.CreateFromCurves(new DBObjectCollection { p }); if (rg.Count == 0) throw new AgentException("The outline does not close cleanly."); using (var g = (Autodesk.AutoCAD.DatabaseServices.Region)rg[0]) d.Extrude(g, g.Normal.Z < 0 ? -a.Num("height") : a.Num("height"), 0); } }
                        return Add(t, a, s, d);
                    }
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        });
        /// <summary>Plain words for multiline text, where \ and { } would be formatting codes.</summary>
        static string Plain(string s) => s.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}").Replace("\r\n", "\n").Replace("\n", "\\P");
    }
}
