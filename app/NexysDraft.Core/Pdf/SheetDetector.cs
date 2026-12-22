using NexysDraft.Core.Geometry;
using NexysDraft.Core.Model;

namespace NexysDraft.Core.Pdf;

public sealed record Sheet(double X0, double Y0, double X1, double Y1, string Label)
{
    public double W => X1 - X0; public double H => Y1 - Y0;
    public bool Contains(double x, double y) => x >= X0 && x <= X1 && y >= Y0 && y <= Y1;
}

/// <summary>
/// Drawing sheets laid out side by side in model space (the dwg2spdf rules, simplified): frame mode — a block inserted ≥2 times whose
/// boxes do not overlap and hold ≥60 % of the other content; rectangle mode — closed 4-vertex LWPOLYLINEs (or 4 LINEs) of one repeating
/// size; otherwise the whole drawing is one sheet. Sheets are returned in reading order (rows top→bottom, left→right).
/// </summary>
public static class SheetDetector
{
    const int MinSheets = 2; const double MinCoverage = 0.6, MaxOverlap = 0.05, SameSize = 0.005;

    public static List<Sheet> Detect(Document doc, out bool detected)
    {
        detected = false;
        var ents = doc.Entities.Where(e => !e.PaperSpace && e is not Unknown).ToList();
        var centres = new List<(double x, double y, string h)>();
        foreach (var e in ents) { var b = Bounds.Of(e, doc, 0); if (b == null) continue; centres.Add(((b.Value.x0 + b.Value.x1) / 2, (b.Value.y0 + b.Value.y1) / 2, e.Handle)); }
        var candidates = new List<(double cov, List<Sheet> sheets)>();
        // frame mode
        foreach (var grp in ents.OfType<Insert>().GroupBy(i => i.Block, StringComparer.OrdinalIgnoreCase))
        {
            if (grp.Count() < MinSheets || !doc.Blocks.TryGetValue(grp.Key, out var blk)) continue;
            var own = new HashSet<string>(grp.Select(i => i.Handle));
            var boxes = new List<Sheet>();
            foreach (var ins in grp) { var b = Bounds.Of(ins, doc, 0); if (b == null || b.Value.x1 - b.Value.x0 <= 0 || b.Value.y1 - b.Value.y0 <= 0) continue; boxes.Add(new Sheet(b.Value.x0, b.Value.y0, b.Value.x1, b.Value.y1, "")); }
            var other = centres.Where(c => !own.Contains(c.h)).ToList(); if (other.Count == 0) continue;
            var (cov, ok) = Believable(boxes, other); if (ok) candidates.Add((cov, boxes));
        }
        // rectangle mode
        if (candidates.Count == 0 || candidates.Max(c => c.cov) < 0.95)
        {
            var rects = new List<(double x0, double y0, double x1, double y1, string h)>();
            foreach (var e in ents)
            {
                if (e is LwPolyline p && p.Vertices.Count is 4 or 5 && (p.Closed || p.Vertices.Count == 5) && p.Vertices.All(v => Math.Abs(v.Bulge) < 1e-12)) { var r = AsRect(p.Vertices.Select(v => (v.X, v.Y)).ToList()); if (r != null) rects.Add((r.Value.x0, r.Value.y0, r.Value.x1, r.Value.y1, e.Handle)); }
                else if (e is Polyline hp && hp.Vertices.Count is 4 or 5 && (hp.Closed || hp.Vertices.Count == 5)) { var r = AsRect(hp.Vertices.Select(v => (v.X, v.Y)).ToList()); if (r != null) rects.Add((r.Value.x0, r.Value.y0, r.Value.x1, r.Value.y1, e.Handle)); }
            }
            // groups of the same size
            var groups = rects.GroupBy(r => (Math.Round(Math.Log(Math.Max(1e-9, r.x1 - r.x0)) / SameSize), Math.Round(Math.Log(Math.Max(1e-9, r.y1 - r.y0)) / SameSize))).Where(g => g.Count() >= MinSheets).OrderByDescending(g => g.Sum(r => (r.x1 - r.x0) * (r.y1 - r.y0))).Take(8);
            foreach (var g in groups)
            {
                var own = new HashSet<string>(g.Select(r => r.h)); var boxes = g.Select(r => new Sheet(r.x0, r.y0, r.x1, r.y1, "")).ToList();
                // drop rectangles nested inside another of the group
                boxes = boxes.Where(b => !boxes.Any(o => o != b && o.X0 <= b.X0 && o.Y0 <= b.Y0 && o.X1 >= b.X1 && o.Y1 >= b.Y1 && (o.W > b.W || o.H > b.H))).ToList();
                if (boxes.Count < MinSheets) continue;
                var other = centres.Where(c => !own.Contains(c.h)).ToList(); if (other.Count == 0) continue;
                var (cov, ok) = Believable(boxes, other); if (ok) candidates.Add((cov, boxes));
            }
        }
        if (candidates.Count == 0) return Fallback(doc);
        var best = candidates.OrderByDescending(c => c.cov).First();
        if (best.cov < MinCoverage || best.sheets.Count < MinSheets) return Fallback(doc);
        detected = true;
        return ReadingOrder(doc, best.sheets);
    }

    static List<Sheet> Fallback(Document doc)
    {
        var b = Bounds.Of(doc); if (b == null) return new List<Sheet> { new(0, 0, 100, 100, "001") };
        return new List<Sheet> { new(b.Value.x0, b.Value.y0, b.Value.x1, b.Value.y1, "001") };
    }
    static (double cov, bool ok) Believable(List<Sheet> boxes, List<(double x, double y, string h)> centres)
    {
        if (boxes.Count < MinSheets) return (0, false);
        double inter = 0, total = 0;
        for (int i = 0; i < boxes.Count; i++) { total += boxes[i].W * boxes[i].H; for (int j = i + 1; j < boxes.Count; j++) { double w = Math.Min(boxes[i].X1, boxes[j].X1) - Math.Max(boxes[i].X0, boxes[j].X0), h = Math.Min(boxes[i].Y1, boxes[j].Y1) - Math.Max(boxes[i].Y0, boxes[j].Y0); if (w > 0 && h > 0) inter += w * h; } }
        if (total <= 0 || inter / total > MaxOverlap) return (0, false);
        int inside = centres.Count(c => boxes.Any(b => b.Contains(c.x, c.y)));
        return ((double)inside / centres.Count, true);
    }
    static (double x0, double y0, double x1, double y1)? AsRect(List<(double X, double Y)> pts)
    {
        if (pts.Count == 5) { if (Math.Abs(pts[0].X - pts[4].X) > 1e-9 || Math.Abs(pts[0].Y - pts[4].Y) > 1e-9) return null; pts = pts.Take(4).ToList(); }
        if (pts.Count != 4) return null;
        double x0 = pts.Min(p => p.X), x1 = pts.Max(p => p.X), y0 = pts.Min(p => p.Y), y1 = pts.Max(p => p.Y); double tol = 1e-4 * Math.Max(x1 - x0, y1 - y0);
        if (Math.Min(x1 - x0, y1 - y0) <= 10 * tol) return null;
        foreach (var p in pts) { bool onX = Math.Abs(p.X - x0) <= tol || Math.Abs(p.X - x1) <= tol, onY = Math.Abs(p.Y - y0) <= tol || Math.Abs(p.Y - y1) <= tol; if (!onX || !onY) return null; }
        for (int i = 0; i < 4; i++) { var a = pts[i]; var b = pts[(i + 1) % 4]; int turns = (Math.Abs(a.X - b.X) > tol ? 1 : 0) + (Math.Abs(a.Y - b.Y) > tol ? 1 : 0); if (turns != 1) return null; }
        return (x0, y0, x1, y1);
    }
    /// <summary>Page order (draft5u). A sheet that holds smaller sheets comes first and its small sheets follow it. Side by side sheets go row by row
    /// (left → right, top → bottom); when the numbers written in the sheets (AI1, AI3 … TC01~08, TC09~16 … "3/12") rise better down the columns,
    /// column by column. "Same row" is measured with the smaller of the two sheets: the old rule used one height for all sizes and mixed the rows.</summary>
    static List<Sheet> ReadingOrder(Document doc, List<Sheet> sheets)
    {
        var parent = sheets.Select(s => sheets.Where(o => o != s && o.W * o.H > 2 * s.W * s.H && o.Contains((s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2)).OrderBy(o => o.W * o.H).FirstOrDefault()).ToList();
        var numbers = Numbers(doc, sheets); var ordered = new List<Sheet>();
        void Add(Sheet? under)
        {
            var kids = sheets.Where((s, i) => ReferenceEquals(parent[i], under)).ToList(); if (kids.Count == 0) return;
            var rows = Lines(kids, s => -s.Y1, s => s.H, s => s.X0); var cols = Lines(kids, s => s.X0, s => s.W, s => -s.Y1);
            foreach (var s in Rising(cols, numbers) > Rising(rows, numbers) ? cols : rows) { ordered.Add(s); Add(s); }
        }
        Add(null);
        return ordered.Select((s, i) => s with { Label = (i + 1).ToString("D3") }).ToList();
    }
    static List<Sheet> Lines(List<Sheet> sheets, Func<Sheet, double> across, Func<Sheet, double> size, Func<Sheet, double> along)
    {
        var lines = new List<List<Sheet>>();
        foreach (var s in sheets.OrderBy(across)) { var line = lines.LastOrDefault(); if (line == null || across(s) - across(line[0]) >= 0.5 * Math.Min(size(line[0]), size(s))) lines.Add(new List<Sheet> { s }); else line.Add(s); }
        return lines.SelectMany(l => l.OrderBy(along)).ToList();
    }
    static readonly System.Text.RegularExpressions.Regex Numbered = new(@"^\s*(\D*\p{L}\D*?)0*(\d{1,5})(?!\d)"), OfTotal = new(@"^\s*(\d{1,4})\s*/\s*(\d{1,4})\s*$");
    /// <summary>For each sheet the smallest number after each word written in it ("AI" → 1).</summary>
    static Dictionary<Sheet, Dictionary<string, int>> Numbers(Document doc, List<Sheet> sheets)
    {
        var r = sheets.ToDictionary(s => s, _ => new Dictionary<string, int>());
        void Put(string text, double x, double y)
        {
            string key; int n; var m = OfTotal.Match(text);
            if (m.Success && int.Parse(m.Groups[1].Value) <= int.Parse(m.Groups[2].Value)) { key = "/" + m.Groups[2].Value; n = int.Parse(m.Groups[1].Value); }
            else { m = Numbered.Match(text); if (!m.Success) return; key = m.Groups[1].Value.Trim().ToUpperInvariant(); if (key.Length < 2) return; n = int.Parse(m.Groups[2].Value); }
            var at = sheets.Where(s => s.Contains(x, y)).OrderBy(s => s.W * s.H).FirstOrDefault(); if (at == null) return;
            var d = r[at]; if (!d.TryGetValue(key, out int old) || n < old) d[key] = n;
        }
        foreach (var e in doc.Entities)
        {
            if (e.PaperSpace) continue;
            if (e is Text t) Put(t.Value, t.Pos.X, t.Pos.Y);
            else if (e is Insert ins) foreach (var a in ins.Attribs) Put(a.Value, a.Text.Pos.X, a.Text.Pos.Y);
        }
        return r;
    }
    /// <summary>How often the shared numbers rise from one page to the next, minus how often they fall.</summary>
    static int Rising(List<Sheet> order, Dictionary<Sheet, Dictionary<string, int>> numbers)
    {
        int score = 0;
        for (int i = 1; i < order.Count; i++) { int d = 0; foreach (var (k, n) in numbers[order[i]]) if (numbers[order[i - 1]].TryGetValue(k, out int before)) d += Math.Sign(n - before); score += Math.Sign(d); }
        return score;
    }
}
