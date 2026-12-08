using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using NexysDraft.Core.Dxf;
using NexysDraft.Core.Geometry;
using NexysDraft.Core.Model;
using NexysDraft.Core.Page;
using Xunit;

namespace NexysDraft.Tests;

/// <summary>draft5q: entities NexysDraft kept but did not draw. The title block logo is an OLE2FRAME (a Paintbrush bitmap inside a compound
/// file, placed by the frame in front of it — groups 10 / 11 written by LibreDWG are not the frame); cabinet parts are REGIONs (ACIS edges,
/// whose SAT text LibreDWG breaks at 4 KB blocks, even inside a number); LEADERs are lines with an arrowhead. All built from synthetic data.</summary>
public class D5qTests
{
    // ------------------------------------------------------------------ synthetic data
    /// <summary>24-bit BMP file, w × h: top-left quarter red, top-right green, bottom-left blue, bottom-right white.</summary>
    static byte[] Bmp(int w, int h)
    {
        int stride = (w * 3 + 3) / 4 * 4; var b = new byte[54 + stride * h];
        b[0] = (byte)'B'; b[1] = (byte)'M'; W32(b, 2, (uint)b.Length); W32(b, 10, 54); W32(b, 14, 40); W32(b, 18, (uint)w); W32(b, 22, (uint)h); W16(b, 26, 1); W16(b, 28, 24);
        for (int row = 0; row < h; row++)   // file rows are bottom-up
        {
            int y = h - 1 - row;
            for (int x = 0; x < w; x++)
            {
                int c = y < h / 2 ? (x < w / 2 ? 0xFF0000 : 0x00FF00) : (x < w / 2 ? 0x0000FF : 0xFFFFFF);
                int o = 54 + row * stride + x * 3; b[o] = (byte)c; b[o + 1] = (byte)(c >> 8); b[o + 2] = (byte)(c >> 16);
            }
        }
        return b;
    }
    static void W32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o), v);
    static void W16(byte[] b, int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), (ushort)v);

    /// <summary>Compound file (version 3) holding one stream at least 4096 bytes long (regular sectors, no mini stream).</summary>
    static byte[] Cfb(string name, byte[] stream)
    {
        var data = stream.Length >= 4096 ? stream : stream.Concat(new byte[4096 - stream.Length]).ToArray();
        int n = (data.Length + 511) / 512; var f = new byte[512 + (2 + n) * 512];
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(f, 0);
        W16(f, 24, 0x3E); W16(f, 26, 3); W16(f, 28, 0xFFFE); W16(f, 30, 9); W16(f, 32, 6);
        W32(f, 44, 1); W32(f, 48, 1); W32(f, 56, 4096); W32(f, 60, 0xFFFFFFFE); W32(f, 68, 0xFFFFFFFE);
        for (int i = 0; i < 109; i++) W32(f, 76 + i * 4, i == 0 ? 0 : 0xFFFFFFFF);
        int fat = 512; for (int i = 0; i < 128; i++) W32(f, fat + i * 4, 0xFFFFFFFF);
        W32(f, fat, 0xFFFFFFFD); W32(f, fat + 4, 0xFFFFFFFE);
        for (int i = 0; i < n; i++) W32(f, fat + (2 + i) * 4, i == n - 1 ? 0xFFFFFFFE : (uint)(3 + i));
        void Entry(int at, string nm, byte type, uint child, uint start, uint size)
        {
            var u = Encoding.Unicode.GetBytes(nm); u.CopyTo(f, at); W16(f, at + 64, u.Length + 2); f[at + 66] = type; f[at + 67] = 1;
            W32(f, at + 68, 0xFFFFFFFF); W32(f, at + 72, 0xFFFFFFFF); W32(f, at + 76, child); W32(f, at + 116, start); W32(f, at + 120, size);
        }
        int dir = 1024; Entry(dir, "Root Entry", 5, 1, 0xFFFFFFFE, 0); Entry(dir + 128, name, 2, 0xFFFFFFFF, 2, (uint)data.Length);
        for (int k = 2; k < 4; k++) { W32(f, dir + k * 128 + 68, 0xFFFFFFFF); W32(f, dir + k * 128 + 72, 0xFFFFFFFF); W32(f, dir + k * 128 + 76, 0xFFFFFFFF); }
        data.CopyTo(f, 1536);
        return f;
    }

    /// <summary>OLE2FRAME blob: 2-byte tag, frame corners UL UR LR LL (x y z), padding to 128 bytes, then the compound file.</summary>
    static byte[] OleBlob(byte[] cfb, (double x, double y)[]? corners)
    {
        var head = new byte[128]; head[0] = 0x80; head[1] = 0x55;
        if (corners != null) for (int i = 0; i < 4; i++) { BinaryPrimitives.WriteDoubleLittleEndian(head.AsSpan(2 + i * 24), corners[i].x); BinaryPrimitives.WriteDoubleLittleEndian(head.AsSpan(10 + i * 24), corners[i].y); }
        return head.Concat(cfb).ToArray();
    }
    static readonly (double x, double y)[] Frame = { (-1391.741, 998.229), (-1247.015, 998.229), (-1247.015, 758.274), (-1391.741, 758.274) };

    static string G(int code, object v) => code.ToString(CultureInfo.InvariantCulture) + "\n" + Convert.ToString(v, CultureInfo.InvariantCulture) + "\n";
    static string OleEntity(string handle, byte[] blob)
    {
        var sb = new StringBuilder();
        sb.Append(G(0, "OLE2FRAME")).Append(G(5, handle)).Append(G(100, "AcDbEntity")).Append(G(8, "0")).Append(G(100, "AcDbOle2Frame")).Append(G(70, 2)).Append(G(3, "OLE"));
        sb.Append(G(10, 30.136)).Append(G(20, -18.989)).Append(G(30, 0.0)).Append(G(11, 35.272)).Append(G(21, -22.393)).Append(G(31, 0.0));   // what LibreDWG writes: not the frame
        sb.Append(G(71, 2)).Append(G(72, 1)).Append(G(73, 2)).Append(G(90, blob.Length));
        var hex = Convert.ToHexString(blob); for (int i = 0; i < hex.Length; i += 254) sb.Append(G(310, hex.Substring(i, Math.Min(254, hex.Length - i))));
        sb.Append(G(1, "OLE"));
        return sb.ToString();
    }

    /// <summary>ACIS 4.00 text of a square 0…10 with straight edges, a forward quarter arc (centre 10,10 r 5: (15,10) → (10,15)), a reversed
    /// quarter arc (centre 0,0 r 5: the edge runs (0,5) → (5,0) against the curve, so the arc is the first-quadrant one) and a full circle
    /// (centre 20,0 r 2: one vertex at both ends). Extents x 0…22, y −2…15.</summary>
    static List<string> SatSquare()
    {
        var recs = new List<string> { "body $-1 $-1 $-1 $-1 #" };
        int Add(string r) { recs.Add(r); return recs.Count - 1; }
        int Pt(double x, double y) { int p = Add($"point $-1 {x.ToString(CultureInfo.InvariantCulture)} {y.ToString(CultureInfo.InvariantCulture)} 0 #"); return Add($"vertex $-1 $-1 ${p} #"); }
        void Edge(int a, int b, string curve, string sense = "forward") { int c = Add(curve); Add($"edge $-1 ${a} ${b} $-1 ${c} {sense} #"); }
        int v00 = Pt(0, 0), v10 = Pt(10, 0), v11 = Pt(10, 10), v01 = Pt(0, 10);
        Edge(v00, v10, "straight-curve $-1 0 0 0 1 0 0 I I #"); Edge(v10, v11, "straight-curve $-1 10 0 0 0 1 0 I I #");
        Edge(v11, v01, "straight-curve $-1 10 10 0 -1 0 0 I I #"); Edge(v01, v00, "straight-curve $-1 0 10 0 0 -1 0 I I #");
        Edge(Pt(15, 10), Pt(10, 15), "ellipse-curve $-1 10 10 0 0 0 1 5 0 0 1 I I #");
        Edge(Pt(0, 5), Pt(5, 0), "ellipse-curve $-1 0 0 0 0 0 1 5 0 0 1 I I #", "reversed");
        int vc = Pt(22, 0); Edge(vc, vc, "ellipse-curve $-1 20 0 0 0 0 1 2 0 0 1 I I #");
        var lines = new List<string> { $"400 {recs.Count} 1 0", "@7 unknown 14 ACIS 4.00 NT 24 Mon Jan 01 00:00:00 2026", "1 9.9999999999999995e-07 1e-10" };
        lines.AddRange(recs); lines.Add("End-of-ACIS-data");
        return lines;
    }
    /// <summary>REGION with the SAT encrypted as AutoCAD writes it (159 − c, '^' caret-escaped) and one record broken inside a number,
    /// as LibreDWG does at the DWG's 4 KB block boundaries ("point $-1 1" + "5 10 0 #").</summary>
    static string RegionEntity(string handle, bool breakInsideNumber)
    {
        var sb = new StringBuilder(); sb.Append(G(0, "REGION")).Append(G(5, handle)).Append(G(100, "AcDbEntity")).Append(G(8, "0")).Append(G(100, "AcDbModelerGeometry")).Append(G(70, 1));
        var lines = SatSquare();
        if (breakInsideNumber) { int i = lines.FindIndex(l => l.StartsWith("point $-1 15 10")); var l0 = lines[i]; lines[i] = l0[..11]; lines.Insert(i + 1, l0[11..]); }
        foreach (var l in lines) { var enc = new string(l.Select(c => c <= ' ' ? c : (char)(159 - c)).ToArray()).Replace("^", "^ "); sb.Append(G(1, enc)); }
        return sb.ToString();
    }
    static string LeaderEntity(string handle) =>
        G(0, "LEADER") + G(5, handle) + G(100, "AcDbEntity") + G(8, "0") + G(100, "AcDbLeader") + G(3, "Standard") + G(71, 1) + G(72, 0) + G(73, 3) + G(76, 3)
        + G(10, 0.0) + G(20, 0.0) + G(30, 0.0) + G(10, 10.0) + G(20, 10.0) + G(30, 0.0) + G(10, 20.0) + G(20, 10.0) + G(30, 0.0)
        + G(1001, "ACAD") + G(1000, "DSTYLE") + G(1002, "{") + G(1070, 41) + G(1040, 2.0) + G(1070, 40) + G(1040, 1.5) + G(1002, "}");

    static Document Read(string entities)
    {
        string dxf = G(0, "SECTION") + G(2, "HEADER") + G(9, "$ACADVER") + G(1, "AC1015") + G(9, "$DWGCODEPAGE") + G(3, "ANSI_1252") + G(0, "ENDSEC")
            + G(0, "SECTION") + G(2, "ENTITIES") + entities + G(0, "ENDSEC") + G(0, "EOF");
        return DxfReader.ReadBytes(Encoding.ASCII.GetBytes(dxf), "d5q.dxf");
    }
    static Document Sample() => Read(OleEntity("1F0", OleBlob(Cfb("\u0001Ole10Native", Native(Bmp(40, 40))), Frame)) + RegionEntity("1F1", true) + LeaderEntity("1F2"));
    static byte[] Native(byte[] bmp) { var n = new byte[bmp.Length + 4]; W32(n, 0, (uint)bmp.Length); bmp.CopyTo(n, 4); return n; }
    static UnknownShape ShapeOf(Document d, string name) => UnknownShapes.Of(d.Entities.OfType<Unknown>().Single(u => u.Name == name), d)!;
    static (double x0, double y0, double x1, double y1) Box(UnknownShape s) { var p = s.Points().ToList(); return (p.Min(q => q.x), p.Min(q => q.y), p.Max(q => q.x), p.Max(q => q.y)); }
    static int Px(Picture p, int x, int y) { int o = (y * p.Width + x) * 3; return (p.Rgb[o] << 16) | (p.Rgb[o + 1] << 8) | p.Rgb[o + 2]; }

    // ------------------------------------------------------------------ gates
    [Fact]
    public void Ole_Picture_Comes_From_The_Native_Bitmap_On_The_Frame_In_Front_Of_It()
    {
        var s = ShapeOf(Sample(), "OLE2FRAME"); var p = s.Picture!;
        Assert.Equal(40, p.Width); Assert.Equal(40, p.Height);
        Assert.Equal(0xFF0000, Px(p, 0, 0)); Assert.Equal(0x00FF00, Px(p, 39, 0)); Assert.Equal(0x0000FF, Px(p, 0, 39)); Assert.Equal(0xFFFFFF, Px(p, 39, 39));   // top row first
        Assert.Equal(-1391.741, p.Ox, 6); Assert.Equal(758.274, p.Oy, 6);                       // lower-left corner of the frame
        Assert.Equal(144.726, p.Ux, 6); Assert.Equal(0, p.Uy, 6); Assert.Equal(0, p.Vx, 6); Assert.Equal(239.955, p.Vy, 6);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, p.Png.Take(4).ToArray());
    }

    [Fact]
    public void Ole_Without_The_Frame_Header_Falls_Back_To_Groups_10_And_11()
    {
        var d = Read(OleEntity("1F0", OleBlob(Cfb("\u0001Ole10Native", Native(Bmp(8, 8))), null)));
        var p = ShapeOf(d, "OLE2FRAME").Picture!;
        Assert.Equal(30.136, p.Ox, 6); Assert.Equal(-22.393, p.Oy, 6); Assert.Equal(5.136, p.Ux, 6); Assert.Equal(3.404, p.Vy, 6);
    }

    [Fact]
    public void Ole_Presentation_Metafile_Gives_Its_Bitmap()
    {
        // \x02OlePres000: clipboard format CF_ENHMETAFILE (14), no target device, then a WMF whose META_STRETCHDIB carries a 16 × 8 DIB
        var bmp = Bmp(16, 8); var dib = bmp.AsSpan(14).ToArray();
        var rec = new byte[28 + dib.Length + (dib.Length & 1)]; W32(rec, 0, (uint)(rec.Length / 2)); W16(rec, 4, 0x0F43); dib.CopyTo(rec, 28);
        var wmfHead = new byte[18]; W16(wmfHead, 0, 1); W16(wmfHead, 2, 9); W16(wmfHead, 4, 0x300);
        var eof = new byte[6]; W32(eof, 0, 3);
        var wmf = wmfHead.Concat(rec).Concat(eof).ToArray();
        var pres = new byte[40 + wmf.Length]; W32(pres, 0, 0xFFFFFFFF); W32(pres, 4, 14); W32(pres, 8, 4); W32(pres, 12, 1); W32(pres, 16, 0xFFFFFFFF); W32(pres, 20, 2); W32(pres, 36, (uint)wmf.Length); wmf.CopyTo(pres, 40);
        var p = UnknownShapes.OlePicture(OleBlob(Cfb("\u0002OlePres000", pres), Frame))!;
        Assert.Equal(16, p.Width); Assert.Equal(8, p.Height); Assert.Equal(0xFF0000, Px(p, 0, 0)); Assert.Equal(0xFFFFFF, Px(p, 15, 7));
    }

    [Fact]
    public void Region_Edges_From_Encrypted_Sat_Broken_Inside_A_Number()
    {
        var s = ShapeOf(Sample(), "REGION"); var b = Box(s);
        Assert.Equal(0, b.x0, 6); Assert.Equal(-2, b.y0, 3); Assert.Equal(22, b.x1, 6); Assert.Equal(15, b.y1, 6);   // a reversed arc drawn the wrong way would reach −5
        Assert.Equal(7, s.Lines.Count);
        Assert.Contains(s.Lines, l => Math.Abs(l[0] - 15) < 1e-9 && Math.Abs(l[1] - 10) < 1e-9);   // the point glued back from "1" + "5 10 0 #"
        Assert.Equal("400 0 1 0".Split(' ')[0], UnknownShapes.SatLines(Sample().Entities.OfType<Unknown>().Single(u => u.Name == "REGION").Raw!)[0].Split(' ')[0]);
        Assert.Contains("ACIS 4.00", UnknownShapes.SatLines(Sample().Entities.OfType<Unknown>().Single(u => u.Name == "REGION").Raw!)[1]);   // '^' = 'A' after the caret escape
    }

    [Fact]
    public void Leader_Is_Its_Path_With_A_Filled_Arrow_Of_Dimasz_Times_Dimscale()
    {
        var s = ShapeOf(Sample(), "LEADER");
        Assert.Equal(new[] { 0.0, 0, 10, 10, 20, 10 }, s.Lines.Single());
        var f = s.Fills.Single(); Assert.Equal(0, f[0], 9); Assert.Equal(0, f[1], 9);
        double bx = (f[2] + f[4]) / 2, by = (f[3] + f[5]) / 2; Assert.Equal(3.0, Math.Sqrt(bx * bx + by * by), 9);   // 2 × 1.5 from the leader's own DSTYLE
    }

    [Fact]
    public void Bounds_Page_And_Round_Trip_Carry_Them()
    {
        var d = Sample();
        var bb = Bounds.Of(d)!.Value; Assert.Equal(-1391.741, bb.x0, 6); Assert.Equal(998.229, bb.y1, 6);
        var json = JsonDocument.Parse(PageJson.DocMessage(d)).RootElement.GetProperty("doc").GetProperty("ents");
        var ole = json.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "OLE2FRAME");
        var png = Convert.FromBase64String(ole.GetProperty("img").GetProperty("png").GetString()!); Assert.Equal(0x89, png[0]);
        Assert.Equal(6, ole.GetProperty("img").GetProperty("q").GetArrayLength());
        var reg = json.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "REGION"); Assert.Equal(7, reg.GetProperty("pl").GetArrayLength());
        var led = json.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "LEADER"); Assert.Equal(1, led.GetProperty("fl").GetArrayLength());
        var rec = PageDoc.Record(d.Entities.OfType<Unknown>().Single(u => u.Name == "OLE2FRAME"), d, new())!; Assert.True(rec.ContainsKey("img"));
        string p = Path.Combine(Path.GetTempPath(), "nx_d5q_" + Guid.NewGuid().ToString("N") + ".dxf");
        try
        {
            DxfWriter.Write(d, p, DxfWriter.Mode.R2000, FontCompat.Plan(d), false, true);
            var r = DxfReader.Read(p);
            foreach (var name in new[] { "OLE2FRAME", "REGION", "LEADER" }) Assert.Equal(Box(ShapeOf(d, name)), Box(ShapeOf(r, name)));
            Assert.Equal(ShapeOf(d, "OLE2FRAME").Picture!.Rgb, ShapeOf(r, "OLE2FRAME").Picture!.Rgb);
        }
        finally { File.Delete(p); }
    }

    [Fact]
    public void Pdf_Prints_The_Picture_And_The_Edges()
    {
        var d = Sample(); string dir = Samples.WorkDir("d5q"); string a = Path.Combine(dir, "color.pdf"), m = Path.Combine(dir, "mono.pdf");
        Core.Pdf.DrawingPdf.Export(d, a); Core.Pdf.DrawingPdf.Export(d, m, mono: true);
        string sa = Encoding.Latin1.GetString(File.ReadAllBytes(a)), sm = Encoding.Latin1.GetString(File.ReadAllBytes(m));
        Assert.Contains("/Subtype /Image /Width 40 /Height 40 /ColorSpace /DeviceRGB", sa); Assert.Contains("/XObject << /Im0", sa);
        Assert.Contains("/Subtype /Image /Width 40 /Height 40 /ColorSpace /DeviceGray", sm);
        var content = G3Tests.Content(a); Assert.Contains(" cm /Im0 Do Q", content);
    }

    // ------------------------------------------------------------------ DIMENSION block shift that dwg2dxf drops
    /// <summary>A linear dimension 0…100 whose block (with AutoCAD's Defpoints POINTs on 10 / 13 / 14) is stored moved by −shift and whose
    /// group 12 is <paramref name="written"/> or missing — as LibreDWG writes it when one component of the shift is exactly 0.</summary>
    static (Document d, Dimension dim) ShiftedDim(V3 shift, bool written)
    {
        var d = Document.CreateNew(); var ed = new Core.Edit.Editor(d);
        ed.AddLinearDimension(new V3(0, 0), new V3(100, 0), new V3(50, 20), 0, "0");
        var dim = d.Entities.OfType<Dimension>().Last(); var blk = d.Blocks[dim.Block];
        foreach (var p in new[] { dim.DefPoint, dim.P13, dim.P14 }) blk.Entities.Add(new Point { Pos = p, Layer = "Defpoints", Handle = d.NewHandle() });
        foreach (var e in blk.Entities) e.Transform(Xform.Translate(-shift.X, -shift.Y));
        dim.Insert = written ? shift : new V3(0, 0);
        return (d, dim);
    }
    static Document ThroughDxf(Document d)
    {
        string p = Path.Combine(Path.GetTempPath(), "nx_d5q_" + Guid.NewGuid().ToString("N") + ".dxf");
        try { DxfWriter.Write(d, p, DxfWriter.Mode.R2000, FontCompat.Plan(d), false, true); return DxfReader.Read(p); } finally { File.Delete(p); }
    }

    [Fact]
    public void Dimension_Shift_Dropped_By_Dwg2dxf_Is_Read_Back_From_The_Block()
    {
        var shift = new V3(0, -1445.7702584049784);   // the report drawing's clone_ins_pt: x exactly 0, so dwg2dxf wrote no group 12
        var (good, _) = ShiftedDim(shift, true); var (lost, ld) = ShiftedDim(shift, false);
        Assert.False(ld.HasBlockOffset);
        var r = ThroughDxf(lost); var rd = r.Entities.OfType<Dimension>().Single(x => x.Handle == ld.Handle);
        Assert.Equal(1, r.RestoredDimShifts);
        Assert.Equal(0, rd.Insert.X); Assert.Equal(shift.Y, rd.Insert.Y, 6);
        var a = Bounds.Of(ThroughDxf(good))!.Value; var b = Bounds.Of(r)!.Value;
        Assert.Equal(a.x0, b.x0, 6); Assert.Equal(a.y0, b.y0, 6); Assert.Equal(a.x1, b.x1, 6); Assert.Equal(a.y1, b.y1, 6);
        Assert.True(b.y1 < 40, $"{b}");                                            // drawn on its object, not 1446 above it
        var again = ThroughDxf(r); Assert.Equal(0, again.RestoredDimShifts);        // saved with group 12 from then on
        Assert.Equal(shift.Y, again.Entities.OfType<Dimension>().Single(x => x.Handle == ld.Handle).Insert.Y, 6);
        // sideways: y exactly 0
        var (side, sd) = ShiftedDim(new V3(2500, 0), false); var rs = ThroughDxf(side);
        Assert.Equal(1, rs.RestoredDimShifts); Assert.Equal(2500, rs.Entities.OfType<Dimension>().Single(x => x.Handle == sd.Handle).Insert.X, 6);
    }

    [Fact]
    public void Dimension_Shift_Is_Not_Invented()
    {
        // a block already on its points, a block without POINTs, and a stale block off by a shift LibreDWG would have written (both ≠ 0)
        var (inPlace, _) = ShiftedDim(new V3(0, 0), false);
        Assert.Equal(0, ThroughDxf(inPlace).RestoredDimShifts);
        var d = Document.CreateNew(); new Core.Edit.Editor(d).AddLinearDimension(new V3(0, 0), new V3(100, 0), new V3(50, 20), 0, "0");
        var dim = d.Entities.OfType<Dimension>().Last(); foreach (var e in d.Blocks[dim.Block].Entities) e.Transform(Xform.Translate(0, 500));
        Assert.Equal(0, ThroughDxf(d).RestoredDimShifts);
        var (both, bd) = ShiftedDim(new V3(300, -400), false); var rb = ThroughDxf(both);
        Assert.Equal(0, rb.RestoredDimShifts); Assert.False(rb.Entities.OfType<Dimension>().Single(x => x.Handle == bd.Handle).HasBlockOffset);
    }
}
