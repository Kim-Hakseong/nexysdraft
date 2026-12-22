using System.Globalization;
using System.Text.RegularExpressions;
using NexysDraft.Core.Model;
using NexysDraft.Core.Pdf;
using Xunit;

namespace NexysDraft.Tests;

/// <summary>draft5t: PDF pages of sheets that touch (or overlap slightly) showed cut-off pieces of the neighbour sheets in the page margin.
/// Synthetic 2 × 2 sheets, 420 × 297, pitch 410 × 297: neighbours overlap by 10 sideways and touch vertically.</summary>
public class D5tTests
{
    const double W = 420, H = 297, Pitch = 410;
    static Document Make()
    {
        var d = Document.CreateNew();
        var f = new Block { Name = "FRAME", Handle = d.NewHandle(), EndHandle = d.NewHandle(), RecordHandle = d.NewHandle() };
        void B(double x0, double y0, double x1, double y1) => f.Entities.Add(new Line { P0 = new V3(x0, y0), P1 = new V3(x1, y1), Handle = d.NewHandle(), Layer = "0", Dirty = true });
        B(0, 0, W, 0); B(W, 0, W, H); B(W, H, 0, H); B(0, H, 0, 0);
        d.Blocks["FRAME"] = f; d.BlockOrder.Add("FRAME");
        void Add(Entity e) { e.Handle = d.NewHandle(); e.Layer = "0"; e.Dirty = true; e.Owner = d.ModelSpaceHandle; d.Entities.Add(e); }
        for (int r = 0; r < 2; r++) for (int c = 0; c < 2; c++)
            {
                double x = c * Pitch, y = -r * H;
                Add(new Insert { Block = "FRAME", Pos = new V3(x, y) });
                for (int i = 0; i < 6; i++) Add(new Circle { Center = new V3(x + 60 + i * 50, y + 150), Radius = 10 });
                Add(new Text { Pos = new V3(x + 50, y + 50), Align = new V3(x + 50, y + 50), Height = 8, Value = "SHEET" + (r * 2 + c + 1) });
                Add(new Text { Pos = new V3(x + 50, y + 1), Align = new V3(x + 50, y + 1), Height = 3, Value = "LOW" + (r * 2 + c + 1) });
            }
        return d;
    }
    /// <summary>All line end points of a page in drawing units, relative to the sheet box; clipped ones cut at their clip rectangle.</summary>
    static List<(double x, double y)> Points(string pdf, Sheet s, double k)
    {
        double pw = 420 * 72 / 25.4, ph = 297 * 72 / 25.4; double ox = (pw - s.W * k) / 2, oy = (ph - s.H * k) / 2; var pts = new List<(double, double)>();
        double[]? clip = null;
        foreach (var raw in G3Tests.Content(pdf).Split('\n'))
        {
            if (Regex.Match(raw, @"^q (\S+) (\S+) (\S+) (\S+) re W n") is { Success: true } m) { var v = Enumerable.Range(1, 4).Select(i => double.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray(); clip = new[] { v[0], v[1], v[0] + v[2], v[1] + v[3] }; continue; }
            if (raw == "Q") { clip = null; continue; }
            foreach (Match q in Regex.Matches(raw, @"(-?[\d.]+) (-?[\d.]+) [ml]\b"))
            {
                double x = double.Parse(q.Groups[1].Value, CultureInfo.InvariantCulture), y = double.Parse(q.Groups[2].Value, CultureInfo.InvariantCulture);
                if (clip != null) { x = Math.Clamp(x, clip[0], clip[2]); y = Math.Clamp(y, clip[1], clip[3]); }
                pts.Add(((x - ox) / k, (y - oy) / k));
            }
        }
        return pts;
    }
    static (List<Sheet> sheets, List<string> files) Export(Document d, string name)
    {
        string dir = Path.Combine(Samples.WorkDir("d5t"), name); Directory.CreateDirectory(dir);
        var (res, outs) = DrawingPdf.ExportSet(d, Path.Combine(dir, "t.pdf"), overview: false);
        Assert.True(res!.SheetsDetected); return (res.Sheets, outs.Where(o => o.Kind == "sheet").Select(o => o.Path).ToList());
    }

    [Fact]
    public void A_Page_Shows_Nothing_Of_Its_Neighbours()
    {
        var d = Make(); var (sheets, files) = Export(d, "plain"); Assert.Equal(4, sheets.Count);
        for (int i = 0; i < 4; i++)
        {
            var s = sheets[i]; var pts = Points(files[i], s, DrawingPdf.MmPerUnit(d, s) * 72 / 25.4);
            Assert.All(pts, p => Assert.True(p.x > -0.5 && p.x < W + 0.5 && p.y > -0.5 && p.y < H + 0.5, $"{s.Label}: {p}"));
            // the neighbour's frame reaches 10 inside this sheet: no line there either (own frame only at the edges)
            Assert.DoesNotContain(pts, p => p.x is > 5 and < 15 || p.x > W - 15 && p.x < W - 5);
            if (PdfTests.PdfToText() == null) continue;
            var t = PdfTests.Extract(files[i]); foreach (var n in new[] { 1, 2, 3, 4 }) foreach (var w in new[] { "SHEET", "LOW" }) if (n == i + 1) Assert.Contains(w + n, t); else Assert.DoesNotContain(w + n, t);
        }
    }

    [Fact]
    public void A_Line_Across_Two_Sheets_Is_On_Both_Cut_At_The_Edge()
    {
        var d = Make(); d.Entities.Add(new Line { P0 = new V3(200, 222), P1 = new V3(700, 222), Handle = d.NewHandle(), Layer = "0", Dirty = true, Owner = d.ModelSpaceHandle });
        var (sheets, files) = Export(d, "across");
        List<(double x, double y)> On(int i) => Points(files[i], sheets[i], DrawingPdf.MmPerUnit(d, sheets[i]) * 72 / 25.4).Where(p => Math.Abs(p.y - 222) < 0.3).ToList();
        var a = On(0); Assert.Equal(200, a.Min(p => p.x), 0); Assert.Equal(W, a.Max(p => p.x), 0);
        var b = On(1); Assert.Equal(0, b.Min(p => p.x), 0); Assert.Equal(700 - Pitch, b.Max(p => p.x), 0);
        Assert.Empty(On(2));
    }

    [Fact]
    public void Own_Content_Sticking_Out_Into_Free_Space_Stays_Whole()
    {
        var d = Make(); d.Entities.Add(new Line { P0 = new V3(100, 250), P1 = new V3(100, H + 6), Handle = d.NewHandle(), Layer = "0", Dirty = true, Owner = d.ModelSpaceHandle });
        var (sheets, files) = Export(d, "stickout");
        Assert.Equal(H + 6, Points(files[0], sheets[0], DrawingPdf.MmPerUnit(d, sheets[0]) * 72 / 25.4).Max(p => p.y), 0);
    }
}
