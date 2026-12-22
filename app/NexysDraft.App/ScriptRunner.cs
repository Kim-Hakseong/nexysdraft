using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using NexysDraft.App.Services;
using NexysDraft.Core.Edit;
using NexysDraft.Core.Model;
using NexysDraft.Core.Pdf;

namespace NexysDraft.App;

/// <summary>
/// <c>NexysDraft.exe --script job.txt [--out dir] [--json]</c>: line-oriented commands without a window. Each line: a command and its
/// arguments (coordinates as x,y). Results and errors (line number, reason) go to result.json in --out (default: the job file's folder) and,
/// with --json, to stdout. Exit code 0 when every line succeeded, 1 otherwise, 2 when the job file could not be read.
/// Commands: new | open PATH | save PATH(.dxf|.dwg) [--ver r2000|keep] [--no-image] [--no-fontfix] | pdf PATH [--merged] [--sheets] [--overview] [--mono] [--pages 1,3-5,rest | --selection] | select all|none|window X0,Y0 X1,Y1|crossing …|handles H1 H2 … | layer new NAME [COLOR] |
/// layer current NAME | layer set NAME on|off|frozen|thawed|locked|unlocked | l X0,Y0 X1,Y1 [X2,Y2 …] | pl [c] X,Y … | c CX,CY R | dli X0,Y0 X1,Y1 DX,DY [angle] |
/// rec X0,Y0 X1,Y1 | a X1,Y1 X2,Y2 X3,Y3 | el X0,Y0 X1,Y1 HALF | pol N CX,CY R [c] | po X,Y | dt X,Y H TEXT | mt X,Y W H TEXT |
/// layer new NAME [COLOR] [LINETYPE] | layer set NAME LINETYPE | lt LINETYPE (selection) | ltscale N | ddi CX,CY R [ANGLE] | dra CX,CY R [ANGLE] | dli … [--text "Ø<>"] |
/// hatch PATTERN [SCALE] [ANGLE] X,Y X,Y X,Y … [/ island …] [/ c CX,CY R] | hatch PATTERN [SCALE] [ANGLE] sel |
/// tr X,Y [X,Y …] (trim the part under each point at the nearest crossings) | ex X,Y [X,Y …] (extend the end near each point to the next object) |
/// m DX,DY | co DX,DY | e | ro CX,CY DEG | mi X0,Y0 X1,Y1 [erase] | o H DIST SX,SY | s X0,Y0 X1,Y1 DX,DY | text H STRING | replace OLD NEW | undo | redo |
/// query entities|layers|extents|texts | echo TEXT. Lines starting with # are comments.
/// </summary>
public static class ScriptRunner
{
    public static int Run(string[] args)
    {
        string job = Arg(args, "--script"); string outDir = Arg(args, "--out", Path.GetDirectoryName(Path.GetFullPath(job)) ?? "."); bool json = args.Contains("--json");
        var result = new Dictionary<string, object?> { ["job"] = job, ["ok"] = false, ["lines"] = new List<object>(), ["errors"] = new List<object>() };
        var lines = (List<object>)result["lines"]!; var errors = (List<object>)result["errors"]!;
        string[] script;
        try { script = File.ReadAllLines(job, Encoding.UTF8); } catch (Exception ex) { errors.Add(new { line = 0, error = "cannot read job: " + ex.Message }); return Finish(2, result, outDir, json); }
        var e = new Engine(); var sel = new List<string>();
        bool ok = true;
        for (int i = 0; i < script.Length; i++)
        {
            string raw = script[i].Trim(); if (raw.Length == 0 || raw.StartsWith("#")) continue;
            var sw = System.Diagnostics.Stopwatch.StartNew(); object? res = null; string? err = null;
            try { res = Exec(e, sel, raw, outDir); }
            catch (Exception ex) { err = ex.Message; }
            if (err != null) { ok = false; errors.Add(new { line = i + 1, cmd = raw, error = err }); lines.Add(new { line = i + 1, cmd = raw, error = err, ms = sw.Elapsed.TotalMilliseconds }); if (json) Console.Error.WriteLine($"line {i + 1}: {raw} → {err}"); break; }
            lines.Add(new { line = i + 1, cmd = raw, result = res, ms = sw.Elapsed.TotalMilliseconds });
        }
        result["ok"] = ok; result["entities"] = e.Doc?.Entities.Count ?? 0; result["layers"] = e.Doc?.Layers.Count ?? 0; result["file"] = e.Doc?.Path;
        return Finish(ok ? 0 : 1, result, outDir, json);
    }
    static int Finish(int code, Dictionary<string, object?> result, string outDir, bool json)
    {
        string text = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        try { Directory.CreateDirectory(outDir); File.WriteAllText(Path.Combine(outDir, "result.json"), text, new UTF8Encoding(false)); } catch { }
        if (json) { try { Console.OutputEncoding = Encoding.UTF8; } catch { } Console.WriteLine(text); }
        return code;
    }
    /// <summary>"1,3-5,rest" → page labels 001, 003, 004, 005, rest.</summary>
    static List<string> PageLabels(string list)
    {
        var r = new List<string>();
        foreach (var t in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (t.Equals("rest", StringComparison.OrdinalIgnoreCase)) { r.Add("rest"); continue; }
            var m = t.Split('-'); if (m.Length > 2 || !int.TryParse(m[0], out int x) || !int.TryParse(m[^1], out int y) || x < 1 || y < x || y > 9999) throw new ArgumentException($"--pages: '{t}' is not a page number or range");
            for (int i = x; i <= y; i++) r.Add(i.ToString("D3"));
        }
        return r;
    }
    static string Arg(string[] a, string name, string dflt = "") { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : dflt; }

    static readonly Dictionary<string, string> Alias = new(StringComparer.OrdinalIgnoreCase) { ["line"] = "l", ["pline"] = "pl", ["circle"] = "c", ["move"] = "m", ["copy"] = "co", ["cp"] = "co", ["erase"] = "e", ["del"] = "e", ["rotate"] = "ro", ["mirror"] = "mi", ["offset"] = "o", ["stretch"] = "s", ["dimlinear"] = "dli", ["dim"] = "dli", ["dimdia"] = "ddi", ["dimdiameter"] = "ddi", ["dimrad"] = "dra", ["dimradius"] = "dra", ["h"] = "hatch", ["bhatch"] = "hatch", ["linetype"] = "lt", ["trim"] = "tr", ["extend"] = "ex", ["u"] = "undo", ["ed"] = "text", ["sel"] = "select" };

    static object? Exec(Engine e, List<string> sel, string raw, string outDir)
    {
        var parts = Split(raw); string cmd = parts[0].ToLowerInvariant(); if (Alias.TryGetValue(cmd, out var al)) cmd = al;
        var a = parts.Skip(1).ToList();
        Document Doc() => e.Doc ?? throw new InvalidOperationException("no drawing open (use open or new)");
        Editor Ed() => e.Editor ?? throw new InvalidOperationException("no drawing open");
        List<string> Sel() { if (sel.Count == 0) throw new InvalidOperationException("nothing selected (use select)"); return sel; }
        switch (cmd)
        {
            case "echo": return string.Join(" ", a);
            case "new": e.New(); return "new drawing";
            case "open": { string p = Path.GetFullPath(string.Join(" ", a)); if (!e.OpenAsync(p).GetAwaiter().GetResult()) throw new IOException(e.StatusText); sel.Clear(); return new { entities = e.Doc!.Entities.Count, layers = e.Doc.Layers.Count, version = e.Doc.Version, ms = e.OpenMs }; }
            case "save":
                {
                    bool noFix = a.RemoveAll(x => x.Equals("--no-fontfix", StringComparison.OrdinalIgnoreCase)) > 0; e.FontCompat = !noFix;
                    bool noImage = a.RemoveAll(x => x.Equals("--no-image", StringComparison.OrdinalIgnoreCase)) > 0;
                    string? ver = null; int vi = a.FindIndex(x => x.Equals("--ver", StringComparison.OrdinalIgnoreCase)); if (vi >= 0) { if (vi + 1 >= a.Count) throw new ArgumentException("save PATH [--ver r2000|keep] [--no-image] [--no-fontfix]"); ver = a[vi + 1]; a.RemoveRange(vi, 2); }
                    string p = Path.GetFullPath(string.Join(" ", a)); Doc(); if (!e.SaveAsync(p, ver, noImage).GetAwaiter().GetResult()) throw new IOException(e.StatusText);
                    return new { path = p, status = e.StatusText, format = e.LastSave.Format, version = e.LastSave.Version, reason = e.LastSave.Reason, droppedImages = e.LastSave.DroppedImages, fontFixes = e.LastFontFixes.Select(f => new { style = f.Style, oldFont = f.OldFont, oldBigFont = f.OldBigFont, newFont = f.NewFamilyKo, newFile = f.NewFile, xdataFamily = f.NewFamily, mode = f.Mode.ToString(), koreanTexts = f.KoreanTexts }).ToList() };
                }
            case "check":
                {
                    var r = Core.Dwg.R2000Check.Run(Doc(), !a.Contains("--no-fontfix"));
                    return new { dwgOk = r.DwgOk, recommended = r.Recommended, planB = r.PlanB, estimateSeconds = r.EstimateSeconds, r2000DxfBytes = r.R2000DxfBytes, items = r.Items.Select(i => new { i.Kind, i.Count, i.Detail, i.Blocking, i.RecommendDxf, handles = i.Handles }).ToList(), fontFixes = r.FontFixes.Select(f => new { style = f.Style, oldFont = f.OldFont, newFont = f.NewFamily, newFile = f.NewFile, mode = f.Mode.ToString() }).ToList(), imageOnly = r.ImageOnly, imageCount = r.ImageCount, dxfDefault = Core.Dxf.DxfSave.Choose(Doc(), Core.Dxf.DxfSave.Ver.Auto).reason };
                }
            case "pdf":
                {
                    // pdf PATH [--merged] [--sheets] [--overview]: no flag = all three (draft5 I3), collapsed to the merged file for a single-page drawing (draft5b); named flags are followed as given
                    bool fm = a.RemoveAll(x => x.Equals("--merged", StringComparison.OrdinalIgnoreCase)) > 0, fs = a.RemoveAll(x => x.Equals("--sheets", StringComparison.OrdinalIgnoreCase)) > 0, fo = a.RemoveAll(x => x.Equals("--overview", StringComparison.OrdinalIgnoreCase)) > 0;
                    bool mono = a.RemoveAll(x => x.Equals("--mono", StringComparison.OrdinalIgnoreCase)) > 0;   // every line and text black
                    bool sel1 = a.RemoveAll(x => x.Equals("--selection", StringComparison.OrdinalIgnoreCase)) > 0; int pi0 = a.FindIndex(x => x.Equals("--pages", StringComparison.OrdinalIgnoreCase)); DrawingPdf.Pick? pick = null;
                    if (pi0 >= 0) { if (pi0 + 1 >= a.Count) throw new ArgumentException("--pages needs a list such as 1,3-5,rest"); pick = new(Labels: PageLabels(a[pi0 + 1])); a.RemoveRange(pi0, 2); }
                    if (sel1) { if (pick != null) throw new ArgumentException("--pages and --selection cannot be combined"); if (sel.Count == 0) throw new InvalidOperationException("nothing is selected"); pick = new(Handles: sel.ToList()); }
                    if (sel1 && (fs || fo)) throw new ArgumentException("--selection writes one page: no --sheets / --overview");
                    bool named = fm || fs || fo; if (!named && pick != null) { fm = true; named = true; } if (!named) fm = fs = fo = true;
                    string p = Path.GetFullPath(string.Join(" ", a)); Doc(); var r = e.ExportPdfAsync(p, fm, fs, fo, named, mono, pick).GetAwaiter().GetResult() ?? throw new IOException(e.StatusText); var lp = e.LastPdf;
                    var files = e.LastPdfFiles.Select(f => new { path = f.Path, kind = f.Kind, pages = f.Pages, paper = f.Paper }).ToList();
                    return new { path = p, files, fileCount = files.Count, note = e.LastPdfNote, pages = lp?.Pages ?? 0, sheets = lp?.Sheets.Count(s => s.Label != "rest") ?? 0, detected = lp?.SheetsDetected ?? false, texts = lp?.Texts ?? 0, ms = lp?.Ms ?? 0, paper = lp?.PageInfos.Select(pi => new { pi.Label, pi.Paper, pi.WidthMm, pi.HeightMm, pi.Basis, pi.Texts, minTextMm = Math.Round(pi.MinTextMm, 2), p10TextMm = Math.Round(pi.P10TextMm, 2), medianTextMm = Math.Round(pi.MedianTextMm, 2) }).ToList() };
                }
            case "select":
                {
                    var d = Doc(); string what = a.Count > 0 ? a[0].ToLowerInvariant() : "all";
                    if (what == "all") { sel.Clear(); sel.AddRange(d.Entities.Where(x => !x.PaperSpace).Select(x => x.Handle)); }
                    else if (what == "none") sel.Clear();
                    else if (what is "window" or "crossing") { var p0 = Pt(a[1]); var p1 = Pt(a[2]); sel.Clear(); sel.AddRange(SelectRect(d, p0, p1, what == "crossing")); }
                    else if (what == "handles") { sel.Clear(); sel.AddRange(a.Skip(1).Where(h => d.Find(h) != null)); }
                    else if (what == "layer") { sel.Clear(); sel.AddRange(d.Entities.Where(x => x.Layer.Equals(a[1], StringComparison.OrdinalIgnoreCase)).Select(x => x.Handle)); }
                    else if (what == "type") { sel.Clear(); sel.AddRange(d.Entities.Where(x => x.DxfName.Equals(a[1], StringComparison.OrdinalIgnoreCase)).Select(x => x.Handle)); }
                    else throw new ArgumentException("select all|none|window P0 P1|crossing P0 P1|handles H…|layer NAME|type TYPE");
                    return new { selected = sel.Count };
                }
            case "layer":
                {
                    string sub = a.Count > 0 ? a[0].ToLowerInvariant() : ""; var d = Doc();
                    if (sub == "new")
                    {
                        int color = 7; string lt = "Continuous"; foreach (var tok in a.Skip(2)) { if (int.TryParse(tok, out var ci0)) color = ci0; else lt = tok; }
                        Ed().AddLayerWithLinetype(a[1], color, lt); return new { layer = a[1], color, linetype = d.LayerOf(a[1])?.Linetype };
                    }
                    if (sub == "current") { if (d.LayerOf(a[1]) == null) Ed().AddLayer(a[1]); e.CurrentLayer = a[1]; return new { current = a[1] }; }
                    if (sub == "set" && a.Count > 2 && (Core.Edit.StdLinetypes.All.ContainsKey(a[2]) || a[2].Equals("continuous", StringComparison.OrdinalIgnoreCase))) { var cl = Ed().SetLayerState(a[1], linetype: Ed().EnsureLinetype(a[2])) ?? throw new ArgumentException("unknown layer " + a[1]); return new { layer = a[1], linetype = d.LayerOf(a[1])?.Linetype }; }
                    if (sub == "set") { string st = a[2].ToLowerInvariant(); var c = Ed().SetLayerState(a[1], off: st == "off" ? true : st == "on" ? false : null, frozen: st == "frozen" ? true : st == "thawed" ? false : null, locked: st == "locked" ? true : st == "unlocked" ? false : null, color: int.TryParse(st, out var ci) ? ci : null) ?? throw new ArgumentException("unknown layer " + a[1]); return new { layer = a[1], state = st }; }
                    throw new ArgumentException("layer new NAME [COLOR] [LINETYPE] | layer current NAME | layer set NAME on|off|frozen|thawed|locked|unlocked|COLOR|LINETYPE");
                }
            case "l": { if (a.Count < 2) throw new ArgumentException("l X0,Y0 X1,Y1 [X2,Y2 …]"); int n = 0; for (int i = 0; i + 1 < a.Count; i++) { var p = Pt(a[i]); var q = Pt(a[i + 1]); Ed().AddLine(p.x, p.y, q.x, q.y, e.CurrentLayer); n++; } return new { lines = n }; }
            case "pl": { bool closed = a.Count > 0 && a[0].Equals("c", StringComparison.OrdinalIgnoreCase); var pts = a.Where(x => x.Contains(',')).Select(Pt).Select(p => (p.x, p.y)).ToList(); if (pts.Count < 2) throw new ArgumentException("pl [c] X,Y X,Y …"); Ed().AddPolyline(pts, closed, e.CurrentLayer); return new { vertices = pts.Count, closed }; }
            case "c": { var p = Pt(a[0]); double r = D(a[1]); Ed().AddCircle(p.x, p.y, r, e.CurrentLayer); return new { center = a[0], r }; }
            // draft5e basic shapes
            case "rec": { var p = Pt(a[0]); var q = Pt(a[1]); Ed().AddPolyline(Core.Edit.Shapes.Rectangle(p.x, p.y, q.x, q.y), true, e.CurrentLayer); return new { corners = new[] { a[0], a[1] } }; }
            case "a": { var p = Pt(a[0]); var m = Pt(a[1]); var q = Pt(a[2]); var arc = Core.Edit.Shapes.Arc3(p.x, p.y, m.x, m.y, q.x, q.y) ?? throw new ArgumentException("a: the three points are collinear"); Ed().AddArc(arc.cx, arc.cy, arc.r, arc.a0, arc.a1, e.CurrentLayer); return new { center = $"{arc.cx},{arc.cy}", r = arc.r, start = arc.a0, end = arc.a1 }; }
            case "el": { var p = Pt(a[0]); var q = Pt(a[1]); double o = D(a[2]); var el = Core.Edit.Shapes.EllipseByAxis(p.x, p.y, q.x, q.y, o) ?? throw new ArgumentException("el X0,Y0 X1,Y1 OTHER_HALF_AXIS"); Ed().AddEllipse(el.cx, el.cy, el.mx, el.my, el.ratio, e.CurrentLayer); return new { center = $"{el.cx},{el.cy}", major = $"{el.mx},{el.my}", ratio = el.ratio }; }
            case "pol": { int n = int.Parse(a[0], CultureInfo.InvariantCulture); var c = Pt(a[1]); double r = D(a[2]); bool ins = !(a.Count > 3 && a[3].StartsWith("c", StringComparison.OrdinalIgnoreCase)); var pts = Core.Edit.Shapes.Polygon(n, c.x, c.y, r, ins, ins ? -90 - 180.0 / n : -90); Ed().AddPolyline(pts, true, e.CurrentLayer); return new { sides = pts.Count, inscribed = ins }; }
            case "po": { var p = Pt(a[0]); Ed().AddPoint(p.x, p.y, e.CurrentLayer); return new { point = a[0] }; }
            case "dt": { var p = Pt(a[0]); double h = D(a[1]); string text = string.Join(" ", a.Skip(2)); if (text.Length == 0) throw new ArgumentException("dt X,Y HEIGHT TEXT"); Ed().AddText(p.x, p.y, h, 0, text, e.CurrentLayer); return new { handle = e.Doc!.Entities[^1].Handle, text }; }
            case "mt": { var p = Pt(a[0]); double w = D(a[1]), h = D(a[2]); string text = string.Join(" ", a.Skip(3)); if (text.Length == 0) throw new ArgumentException("mt X,Y WIDTH HEIGHT TEXT (\\P = new line)"); Ed().AddMText(p.x, p.y, h, w, text, e.CurrentLayer); return new { handle = e.Doc!.Entities[^1].Handle, text }; }
            case "dli":
                {
                    string? txt = TakeText(a); if (a.Count < 3) throw new ArgumentException("dli X0,Y0 X1,Y1 DX,DY [ANGLE] [--text STRING]");
                    var p0 = Pt(a[0]); var p1 = Pt(a[1]); var pl = Pt(a[2]); double ang = a.Count > 3 ? D(a[3]) : (Math.Abs(pl.y - (p0.y + p1.y) / 2) >= Math.Abs(pl.x - (p0.x + p1.x) / 2) ? 0 : 90);
                    Ed().AddLinearDimension(new V3(p0.x, p0.y), new V3(p1.x, p1.y), new V3(pl.x, pl.y), ang, e.CurrentLayer, txt); var dim = e.Doc!.Entities.OfType<Dimension>().Last();
                    return new { measurement = dim.Measurement, angle = ang, text = DimShown(e.Doc!, dim) };
                }
            case "ddi":
            case "dra":
                {
                    string? txt = TakeText(a); if (a.Count < 2) throw new ArgumentException(cmd + " CX,CY R [ANGLE] [--text STRING] — " + (cmd == "ddi" ? "diameter" : "radius") + " dimension of a circle / arc, the dimension line at ANGLE (default 45)");
                    var c0 = Pt(a[0]); double r = D(a[1]); double ang = a.Count > 2 ? D(a[2]) : 45;
                    Ed().AddRadialDimension(c0.x, c0.y, r, ang, cmd == "ddi", e.CurrentLayer, txt); var dim = e.Doc!.Entities.OfType<Dimension>().Last();
                    return new { measurement = dim.Measurement, angle = ang, text = DimShown(e.Doc!, dim) };
                }
            case "lt": { if (a.Count < 1) throw new ArgumentException("lt LINETYPE|bylayer — linetype of the selection"); var c = Ed().SetLinetype(Sel(), a[0]); return new { changed = c.Replaced.Count, linetype = a[0].ToUpperInvariant() }; }
            case "ltscale": { double v = D(a[0]); if (!(v > 0)) throw new ArgumentException("ltscale N (N > 0)"); Doc().Header["$LTSCALE"] = v.ToString("R", CultureInfo.InvariantCulture); Doc().Dirty = true; return new { ltscale = v }; }
            case "hatch":
                {
                    const string usage = "hatch PATTERN [SCALE] [ANGLE] X,Y X,Y X,Y … [/ X,Y … | / c CX,CY R] — or: hatch PATTERN [SCALE] [ANGLE] sel (closed polylines / circles of the selection). Patterns: SOLID, ANSI31, ANSI32, ANSI37, LINE, NET, DASH";
                    if (a.Count < 2) throw new ArgumentException(usage);
                    string pat = a[0]; int k = 1; double scale = 1, ang = 0; var nums = new List<double>();
                    while (k < a.Count && !a[k].Contains(',') && double.TryParse(a[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var nv)) { nums.Add(nv); k++; }
                    if (nums.Count > 0) scale = nums[0]; if (nums.Count > 1) ang = nums[1];
                    var loops = new List<List<PVertex>>();
                    if (k < a.Count && a[k].Equals("sel", StringComparison.OrdinalIgnoreCase))
                    {
                        var withArea = new List<(double area, List<PVertex> loop)>();
                        foreach (var h0 in Sel())
                        {
                            var en = Doc().Find(h0);
                            if (en is Circle ci) withArea.Add((Math.PI * ci.Radius * ci.Radius, Core.Edit.Editor.CircleLoop(ci.Center.X, ci.Center.Y, ci.Radius)));
                            else if (en is LwPolyline lp && lp.Closed && lp.Vertices.Count >= 2) { var b = Core.Geometry.Bounds.Of(lp, Doc(), 0); withArea.Add((b == null ? 0 : (b.Value.x1 - b.Value.x0) * (b.Value.y1 - b.Value.y0), new List<PVertex>(lp.Vertices))); }
                        }
                        if (withArea.Count == 0) throw new ArgumentException("hatch … sel: the selection holds no closed polyline or circle");
                        loops.AddRange(withArea.OrderByDescending(x => x.area).Select(x => x.loop));   // the largest is the outer boundary
                    }
                    else
                    {
                        var cur = new List<PVertex>();
                        void Flush() { if (cur.Count > 0) { if (cur.Count < 3 && cur.All(v => v.Bulge == 0)) throw new ArgumentException("hatch: a polygon loop needs at least 3 points"); loops.Add(cur); cur = new List<PVertex>(); } }
                        for (; k < a.Count; k++)
                        {
                            if (a[k] == "/") { Flush(); continue; }
                            if (a[k].Equals("c", StringComparison.OrdinalIgnoreCase)) { Flush(); if (k + 2 >= a.Count) throw new ArgumentException(usage); var cc = Pt(a[k + 1]); loops.Add(Core.Edit.Editor.CircleLoop(cc.x, cc.y, D(a[k + 2]))); k += 2; continue; }
                            var q = Pt(a[k]); cur.Add(new PVertex { X = q.x, Y = q.y });
                        }
                        Flush();
                    }
                    if (loops.Count == 0) throw new ArgumentException(usage);
                    Ed().AddHatch(pat, scale, ang, loops, e.CurrentLayer); var hh = e.Doc!.Entities.OfType<Hatch>().Last();
                    return new { pattern = hh.Pattern, solid = hh.Solid, loops = hh.Loops.Count, scale, angle = ang, lines = Core.Edit.HatchPattern.Lines(hh).Count / 4 };
                }
            case "m": { var d = Pt(a[0]); Ed().Move(Sel(), d.x, d.y); return new { moved = sel.Count }; }
            case "co": { var d = Pt(a[0]); var c = Ed().Copy(Sel(), d.x, d.y); return new { copied = c.Added.Count }; }
            case "e": { int n = Sel().Count; Ed().Delete(sel); sel.Clear(); return new { erased = n }; }
            case "ro": { var c = Pt(a[0]); Ed().Rotate(Sel(), c.x, c.y, D(a[1])); return new { rotated = sel.Count }; }
            case "mi": { var p0 = Pt(a[0]); var p1 = Pt(a[1]); bool erase = a.Count > 2 && a[2].StartsWith("e", StringComparison.OrdinalIgnoreCase); Ed().Mirror(Sel(), p0.x, p0.y, p1.x, p1.y, !erase); return new { mirrored = sel.Count, erase }; }
            case "o": { var side = Pt(a[2]); var c = Ed().Offset(a[0], D(a[1]), new V3(side.x, side.y)) ?? throw new ArgumentException("offset: entity not found or type not supported (line, circle, arc, lwpolyline)"); return new { offset = a[0] }; }
            case "s": { var p0 = Pt(a[0]); var p1 = Pt(a[1]); var dd = Pt(a[2]); Ed().Stretch(Sel(), p0.x, p0.y, p1.x, p1.y, dd.x, dd.y); return new { stretched = sel.Count }; }
            case "tr":
            case "ex":
                {
                    if (a.Count == 0) throw new ArgumentException(cmd + " X,Y [X,Y …] — a point on the part to " + (cmd == "tr" ? "remove" : "lengthen (near the end to extend)"));
                    var picks = new List<(string, V3)>(); foreach (var s in a) { var p = Pt(s); var v = new V3(p.x, p.y); var t = Ed().NearestTrimmable(v) ?? throw new ArgumentException("no line, arc, circle or polyline in the drawing"); picks.Add((t.Handle, v)); }
                    var msgs = new List<string>(); var c = Ed().TrimExtend(picks, null, cmd == "ex", msgs);
                    if (msgs.Count > 0) throw new ArgumentException(cmd + ": " + string.Join("; ", msgs));
                    return new { changed = c.Replaced.Count, added = c.Added.Count };
                }
            case "text": { string h = a[0]; string text = string.Join(" ", a.Skip(1)); var ent = Doc().Find(h) ?? throw new ArgumentException("no entity " + h); var c = ent is MText ? Ed().SetMTextPlain(h, text) : Ed().SetText(h, text); if (c == null) throw new ArgumentException(h + " is not TEXT/MTEXT"); return new { handle = h, text }; }
            case "replace":
                {
                    if (a.Count < 2) throw new ArgumentException("replace OLD NEW"); string oldS = a[0], newS = a[1]; var d = Doc(); int n = 0;
                    foreach (var t in d.Entities.OfType<Text>().ToList()) if (t.Value.Contains(oldS)) { Ed().SetText(t.Handle, t.Value.Replace(oldS, newS)); n++; }
                    foreach (var m in d.Entities.OfType<MText>().ToList()) if (m.Value.Contains(oldS)) { Ed().SetText(m.Handle, m.Value.Replace(oldS, newS)); n++; }
                    foreach (var ins in d.Entities.OfType<Insert>()) foreach (var at in ins.Attribs) if (at.Text.Value.Contains(oldS)) { at.Text.Value = at.Text.Value.Replace(oldS, newS); at.Value = at.Text.Value; at.Text.Dirty = true; at.Raw = null; ins.Dirty = true; d.Dirty = true; n++; }
                    return new { replaced = n };
                }
            case "undo": return new { undone = e.Undo() };
            case "redo": return new { redone = e.Redo() };
            case "query":
                {
                    var d = Doc(); string what = a.Count > 0 ? a[0].ToLowerInvariant() : "entities";
                    if (what == "entities") return new { total = d.Entities.Count, model = d.Entities.Count(x => !x.PaperSpace), byType = d.Entities.Where(x => !x.PaperSpace).GroupBy(x => x.DxfName).OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()), byLayer = d.Entities.Where(x => !x.PaperSpace).GroupBy(x => x.Layer).ToDictionary(g => g.Key, g => g.Count()), blocks = d.Blocks.Count, unknown = d.UnknownCount };
                    if (what == "layers") return d.Layers.Select(l => new { l.Name, l.Color, l.Off, l.Frozen, l.Locked, l.Linetype, count = d.Entities.Count(x => x.Layer.Equals(l.Name, StringComparison.OrdinalIgnoreCase)) }).ToList();
                    if (what == "extents") { var b = Core.Geometry.Bounds.Of(d); return b == null ? null : new { x0 = b.Value.x0, y0 = b.Value.y0, x1 = b.Value.x1, y1 = b.Value.y1, width = b.Value.x1 - b.Value.x0, height = b.Value.y1 - b.Value.y0 }; }
                    if (what == "texts") return d.Entities.Where(x => !x.PaperSpace).Select(x => x switch { Text t => new { handle = t.Handle, type = t.DxfName, text = t.Value, x = t.Pos.X, y = t.Pos.Y, height = t.Height }, MText m => new { handle = m.Handle, type = "MTEXT", text = Core.MTextFmt.MTextParser.Plain(m.Value), x = m.Pos.X, y = m.Pos.Y, height = m.Height }, _ => null }).Where(x => x != null).ToList();
                    if (what == "selection") return sel;
                    if (what == "styles") { var use = Core.Dxf.FontCompat.KoreanUse(d); return d.Styles.Select(st => new { name = st.Name, font = st.Font, bigFont = st.BigFont, family = st.TrueTypeFamily, flags = st.FontFlags, ok = Core.Dxf.FontCompat.StyleOk(st), koreanTexts = use.GetValueOrDefault(st.Name) }).ToList(); }
                    if (what == "spaces") return new { model = d.Entities.Count(x => !x.PaperSpace), paper = d.Entities.Count(x => x.PaperSpace), paperBlocks = d.Blocks.Values.Where(b => b.Name.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase)).Sum(b => b.Entities.Count), paperTypes = d.Entities.Where(x => x.PaperSpace).GroupBy(x => x.DxfName).ToDictionary(g => g.Key, g => g.Count()) };
                    if (what == "sheets") { var sh = Core.Pdf.SheetDetector.Detect(d, out bool det); return new { detected = det, sheets = sh.Select(x => new { x.Label, x.X0, x.Y0, x.X1, x.Y1, w = x.W, h = x.H }).ToList() }; }
                    if (what == "frames") return d.Entities.OfType<Insert>().GroupBy(i => i.Block).Where(g => g.Count() >= 1).Select(g => new { block = g.Key, count = g.Count(), items = g.Take(6).Select(i => { var b = Core.Geometry.Bounds.Of(i, d, 0); return new { i.Handle, i.Layer, x0 = b?.x0, y0 = b?.y0, x1 = b?.x1, y1 = b?.y1, layerOff = d.LayerOf(i.Layer)?.Off, layerFrozen = d.LayerOf(i.Layer)?.Frozen, layerPlot = d.LayerOf(i.Layer)?.Plot }; }).ToList() }).Where(x => x.items.Any(i => i.x1 - i.x0 > 1000)).ToList();
                    if (what == "blockbounds") { var blk = d.Blocks.TryGetValue(a[1], out var bb) ? bb : throw new ArgumentException("no block " + a[1]); return blk.Entities.Select(x => (e: x, b: Core.Geometry.Bounds.Of(x, d, 1))).Select(x => new { handle = x.e.Handle, type = x.e.DxfName, x0 = x.b?.x0, y0 = x.b?.y0, x1 = x.b?.x1, y1 = x.b?.y1, text = x.e is Text tt ? tt.Value : x.e is MText mm ? mm.Value[..Math.Min(40, mm.Value.Length)] : null, h = x.e is Text t2 ? t2.Height : x.e is MText m2 ? m2.Height : 0, w = x.e is MText m3 ? m3.Width : 0 }).ToList(); }
                    if (what == "bounds") return d.Entities.Where(x => !x.PaperSpace).Select(x => (e: x, b: Core.Geometry.Bounds.Of(x, d, 0))).Where(x => x.b != null).OrderByDescending(x => Math.Max(Math.Abs(x.b!.Value.x1), Math.Abs(x.b!.Value.x0)) + Math.Max(Math.Abs(x.b!.Value.y1), Math.Abs(x.b!.Value.y0))).Take(8).Select(x => new { handle = x.e.Handle, type = x.e.DxfName, x0 = x.b!.Value.x0, y0 = x.b!.Value.y0, x1 = x.b!.Value.x1, y1 = x.b!.Value.y1, layer = x.e.Layer, blk = x.e is Insert ii ? ii.Block : null }).ToList();
                    throw new ArgumentException("query entities|layers|extents|texts|selection");
                }
            default: throw new ArgumentException("unknown command " + cmd);
        }
    }
    static List<string> Split(string s)
    {
        var list = new List<string>(); var sb = new StringBuilder(); bool q = false;
        foreach (var c in s) { if (c == '"') { q = !q; continue; } if (char.IsWhiteSpace(c) && !q) { if (sb.Length > 0) { list.Add(sb.ToString()); sb.Clear(); } } else sb.Append(c); }
        if (sb.Length > 0) list.Add(sb.ToString()); return list;
    }
    /// <summary>Remove a trailing "--text STRING…" from the arguments and return the string.</summary>
    static string? TakeText(List<string> a) { int i = a.FindIndex(x => x.Equals("--text", StringComparison.OrdinalIgnoreCase)); if (i < 0) return null; string t = string.Join(" ", a.Skip(i + 1)); a.RemoveRange(i, a.Count - i); return t == "" ? null : t; }
    /// <summary>The text a dimension shows (the TEXT inside its block).</summary>
    static string DimShown(Document d, Dimension dim) => d.Blocks.TryGetValue(dim.Block, out var b) ? b.Entities.OfType<Text>().FirstOrDefault()?.Value ?? "" : "";
    static (double x, double y) Pt(string s) { var p = s.Split(','); if (p.Length < 2) throw new ArgumentException("point expected as X,Y: " + s); return (D(p[0]), D(p[1])); }
    static double D(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    static IEnumerable<string> SelectRect(Document d, (double x, double y) p0, (double x, double y) p1, bool crossing)
    {
        double x0 = Math.Min(p0.x, p1.x), x1 = Math.Max(p0.x, p1.x), y0 = Math.Min(p0.y, p1.y), y1 = Math.Max(p0.y, p1.y);
        foreach (var e in d.Entities.Where(e => !e.PaperSpace))
        {
            var b = Core.Geometry.Bounds.Of(e, d, 0); if (b == null) continue;
            bool inside = b.Value.x0 >= x0 && b.Value.x1 <= x1 && b.Value.y0 >= y0 && b.Value.y1 <= y1; bool touches = !(b.Value.x1 < x0 || b.Value.x0 > x1 || b.Value.y1 < y0 || b.Value.y0 > y1);
            if (inside || (crossing && touches)) yield return e.Handle;
        }
    }
}
