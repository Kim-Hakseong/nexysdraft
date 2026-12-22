using NexysDraft.Core.Dxf;
using NexysDraft.Core.Dwg;
using NexysDraft.Core.Model;
using NexysDraft.Core.Pdf;
using Xunit;

namespace NexysDraft.Tests;

/// <summary>draft5u: a drawing with several STYLE records of one name could not be saved at all ("An item with the same key has already been
/// added. Key: Standard") — neither DXF nor DWG. Same-named layers are written once too.</summary>
public class D5uTests
{
    static Document Make()
    {
        var d = Document.CreateNew(); d.Styles.Clear();
        void S(string name, string font, int flags = 0) => d.Styles.Add(new TextStyle { Name = name, Font = font, Flags = flags, Handle = d.NewHandle() });
        S("Standard", "SYMBOL", 1); S("Standard", "없는글꼴.ttf"); S("굴림", "없는1.ttf"); S("굴림", "없는2.ttf"); S("굴림", "gulim.ttc");
        d.Layers.Add(new Layer { Name = "배선", Color = 1, Handle = d.NewHandle(), Dirty = true }); d.Layers.Add(new Layer { Name = "배선", Color = 3, Handle = d.NewHandle(), Dirty = true });
        foreach (var (st, y) in new[] { ("Standard", 0.0), ("굴림", 20.0) }) d.Entities.Add(new Text { Pos = new V3(0, y), Align = new V3(0, y), Height = 5, Value = "한글 " + st, Style = st, Layer = "배선", Handle = d.NewHandle(), Dirty = true, Owner = d.ModelSpaceHandle });
        d.Entities.Add(new Line { P0 = new V3(0, 0), P1 = new V3(100, 0), Layer = "배선", Handle = d.NewHandle(), Dirty = true, Owner = d.ModelSpaceHandle });
        return d;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Same_Named_Styles_Do_Not_Stop_Dxf_Or_Dwg(bool dwg)
    {
        var d = Make(); var fixes = FontCompat.Plan(d); Assert.Equal(fixes.Count, fixes.Select(f => f.Style).Distinct().Count()); Assert.Equal(2, fixes.Count);
        new Core.Edit.Editor(d).Delete(new[] { d.Entities.OfType<Line>().Single().Handle });
        string dir = Samples.WorkDir("d5u"), p = Path.Combine(dir, dwg ? "w.dxf" : "s.dxf");
        DxfWriter.Write(d, p, DxfWriter.Mode.R2000, fixes, false, !dwg);
        if (dwg) { string o = Path.Combine(dir, "s.dwg"), back = Path.Combine(dir, "back.dxf"); Assert.True(Core.Dwg.LibreDwg.DxfToDwg(p, o).Ok); Assert.True(Core.Dwg.LibreDwg.DwgToDxf(o, back).Ok); p = back; }
        var r = DxfReader.Read(p);
        Assert.Equal(2, r.Entities.OfType<Text>().Count()); Assert.Empty(r.Entities.OfType<Line>());
        Assert.Contains(r.Entities.OfType<Text>(), t => t.Value == "한글 굴림" && t.Style == "굴림" && t.Layer == "배선");
        Assert.Equal(r.Styles.Count, r.Styles.Select(s => s.Name.ToLowerInvariant()).Distinct().Count());
        Assert.Equal(1, r.Layers.Single(l => l.Name == "배선").Color);
    }

    [Fact]
    public void A_Shape_File_Never_Stands_For_A_Text_Style() => Assert.Equal("없는글꼴.ttf", Make().TextStyles().Single(s => s.Name == "Standard").Font);

    static Document Read(string dxf) => DxfReader.Read(dxf);
    static string Dir() { var p = Path.Combine(Samples.WorkDir("d5u"), "save"); Directory.CreateDirectory(p); return p; }

    [Fact]
    public void Dimension_Shift_Is_Written_Before_The_Aligned_Subclass()
    {
        var d = Document.CreateNew(); d.Entities.Add(new Dimension { Handle = d.NewHandle(), Layer = "0", Dirty = true, Type = 32, Style = "Standard", DefPoint = new V3(0, 10), P13 = new V3(0, 0), P14 = new V3(50, 0), Insert = new V3(3, 4) });
        string p = Path.Combine(Dir(), "dim12.dxf"); DxfWriter.Write(d, p, DxfWriter.Mode.R2000, null, false, true);
        var t = File.ReadAllText(p); int e = t.IndexOf("AcDbDimension\r\n", StringComparison.Ordinal), a = t.IndexOf("AcDbAlignedDimension", StringComparison.Ordinal), g = t.IndexOf("\r\n 12\r\n3", e, StringComparison.Ordinal);
        Assert.True(e > 0 && g > e && g < a, $"{e} {g} {a}"); Assert.Equal(new V3(3, 4), Read(p).Entities.OfType<Dimension>().Single().Insert);
    }

    [Fact]
    public void Rational_Spline_Keeps_Every_Weight_Through_Dwg()
    {
        var d = Document.CreateNew(); var sp = new Spline { Handle = d.NewHandle(), Layer = "0", Dirty = true, Flags = 12, Degree = 2 };
        sp.Knots.AddRange(new[] { 0.0, 0, 0, 1, 1, 1 }); sp.Weights.AddRange(new[] { 1, 0.7071, 0.9 }); sp.Control.AddRange(new[] { new V3(0, 0), new V3(10, 0), new V3(10, 10) }); d.Entities.Add(sp);
        string dxf = Path.Combine(Dir(), "rat.dxf"), dwg = Path.Combine(Dir(), "rat.dwg"), back = Path.Combine(Dir(), "rat_back.dxf"); DxfWriter.Write(d, dxf, DxfWriter.Mode.R2000);
        Assert.Equal(sp.Weights, Read(dxf).Entities.OfType<Spline>().Single().Weights);
        Assert.True(LibreDwg.DxfToDwg(dxf, dwg).Ok); Assert.True(LibreDwg.DwgToDxf(dwg, back).Ok); Assert.Equal(sp.Weights, Read(back).Entities.OfType<Spline>().Single().Weights);
    }

    [Fact]
    public void Reference_To_A_Left_Out_Style_Goes_To_The_Kept_One()
    {
        var d = Document.CreateNew(); var kept = d.TextStyles().First(s => s.Name.Equals("Standard", StringComparison.OrdinalIgnoreCase)); if (kept.Handle == "") kept.Handle = d.NewHandle();
        string gone = d.NewHandle(); d.Styles.Add(new TextStyle { Name = "Standard", Flags = 1, Font = "SYMBOL", Handle = gone });
        d.Entities.Add(new Unknown { Name = "TOLERANCE", Handle = d.NewHandle(), Raw = new List<Group> { new(0, "TOLERANCE"), new(5, d.NewHandle()), new(100, "AcDbEntity"), new(8, "0"), new(340, gone) } });
        string p = Path.Combine(Dir(), "moved.dxf"); DxfWriter.Write(d, p, DxfWriter.Mode.R2000); var t = File.ReadAllText(p);
        Assert.DoesNotContain("\r\n" + gone + "\r\n", t); Assert.Contains("340\r\n" + kept.Handle + "\r\n", t);
    }

    static string Enc(string s) => string.Concat(s.Select(c => c <= ' ' ? c : (char)(159 - c)));
    [Fact]
    public void Region_Lines_Are_Whole_In_Dxf_And_Outlines_In_The_Dwg_Staging_File()
    {
        var sat = new[] { "400 8 1 0", "6 A TEST", "1 1e-06 1e-10", "body $-1 #", "edge $-1 $2 $3 $-1 $6 forward #", "vertex $-1 $1 $4 #", "vertex $-1 $1 $5 #", "point $-1 -43.8499", "999 11.5 0 #", "point $-1 10 20 0 #", "straight-curve $-1 0 0 0 1 0 0 I I #" };
        var raw = new List<Group> { new(0, "REGION"), new(5, "AB12"), new(100, "AcDbEntity"), new(8, "0"), new(100, "AcDbModelerGeometry"), new(70, "1") }; raw.AddRange(sat.Select(l => new Group(1, Enc(l))));
        var d = Document.CreateNew(); d.Entities.Add(new Unknown { Name = "REGION", Handle = "AB12", Layer = "0", Raw = raw });
        string full = Path.Combine(Dir(), "region.dxf"), stage = Path.Combine(Dir(), "region_stage.dxf"); DxfWriter.Write(d, full, DxfWriter.Mode.R2000, null, false, true); var warn = DxfWriter.Write(d, stage, DxfWriter.Mode.R2000);
        var u = Read(full).Entities.OfType<Unknown>().Single(); Assert.Equal(sat.Length - 1, u.Raw!.Count(g => g.Code == 1)); Assert.Contains(NexysDraft.Core.Geometry.UnknownShapes.SatLines(u.Raw!), l => l.Contains("-43.8499999 11.5"));
        var o = Read(stage); Assert.Empty(o.Entities.OfType<Unknown>()); var pl = o.Entities.OfType<LwPolyline>().Single(); Assert.Equal(-43.8499999, pl.Vertices[0].X, 7); Assert.Contains(warn, w => w.Contains("REGION"));
    }

    // ------------------------------------------------------------------ page order
    static Document Sheets(string word, bool down, bool withBig)
    {
        var d = Document.CreateNew(); d.Blocks["F"] = new Block { Name = "F" }; void L(double a, double b, double c, double e) => d.Blocks["F"].Entities.Add(new Line { P0 = new V3(a, b), P1 = new V3(c, e) });
        L(0, 0, 420, 0); L(420, 0, 420, 297); L(420, 297, 0, 297); L(0, 297, 0, 0);
        void F(double x, double y, double k) => d.Entities.Add(new Insert { Block = "F", Pos = new V3(x, y), SX = k, SY = k, SZ = k, Handle = d.NewHandle(), Layer = "0" });
        if (withBig) { F(-500, -500, 16); F(-500, 6000, 16); }
        for (int c = 0; c < 3; c++) for (int r = 0; r < 4; r++)
            {
                double x = c * 415, y = -r * 293 + 900; F(x, y, 1); int n = down ? c * 4 + r : r * 3 + c;
                for (int k = 0; k < 3; k++) d.Entities.Add(new Text { Pos = new V3(x + 60, y + 60 + 40 * k), Height = 10, Value = k == 0 ? $"{word}{n + 1}" : "x", Handle = d.NewHandle(), Layer = "0" });
            }
        return d;
    }
    static List<string> Order(Document d, string word) => SheetDetector.Detect(d, out _).Select(s => d.Entities.OfType<Text>().Where(t => t.Value.StartsWith(word) && s.Contains(t.Pos.X, t.Pos.Y)).ToList()).Where(l => l.Count == 1).Select(l => l[0].Value).ToList();

    [Theory]
    [InlineData("AI", true, false)] [InlineData("AI", false, false)] [InlineData("TC", true, true)] [InlineData("TC", false, true)]
    public void Pages_Follow_The_Numbers_In_The_Sheets(string word, bool down, bool withBig) => Assert.Equal(Enumerable.Range(1, 12).Select(i => word + i), Order(Sheets(word, down, withBig), word));

    [Fact]
    public void Without_Numbers_Pages_Go_Row_By_Row()
    {
        var d = Sheets("AI", true, false); foreach (var t in d.Entities.OfType<Text>()) t.Value = "x"; var s = SheetDetector.Detect(d, out _); Assert.Equal(12, s.Count);
        for (int i = 1; i < 12; i++) Assert.True(i % 3 == 0 ? s[i].Y1 < s[i - 1].Y1 - 100 : s[i].X0 > s[i - 1].X0 && Math.Abs(s[i].Y1 - s[i - 1].Y1) < 1);
    }
}
