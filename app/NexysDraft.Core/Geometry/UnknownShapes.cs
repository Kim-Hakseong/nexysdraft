using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using NexysDraft.Core.Model;

namespace NexysDraft.Core.Geometry;

/// <summary>What NexysDraft can draw of an entity it keeps only as raw groups (<see cref="Unknown"/>): outlines, filled polygons and one
/// picture, in the entity's own coordinates (block or world). The raw groups stay untouched, so saving writes the entity back as read.</summary>
public sealed class UnknownShape
{
    /// <summary>Open polylines, x y pairs.</summary>
    public List<double[]> Lines = new();
    /// <summary>Filled polygons, x y pairs.</summary>
    public List<double[]> Fills = new();
    public Picture? Picture;
    /// <summary>How the shape was read (for gates and the file panel).</summary>
    public string Source = "";
    public bool IsEmpty => Lines.Count == 0 && Fills.Count == 0 && Picture == null;
    public IEnumerable<(double x, double y)> Points()
    {
        foreach (var l in Lines) for (int i = 0; i + 1 < l.Length; i += 2) yield return (l[i], l[i + 1]);
        foreach (var f in Fills) for (int i = 0; i + 1 < f.Length; i += 2) yield return (f[i], f[i + 1]);
        if (Picture is { } p) { yield return (p.Ox, p.Oy); yield return (p.Ox + p.Ux, p.Oy + p.Uy); yield return (p.Ox + p.Vx, p.Oy + p.Vy); yield return (p.Ox + p.Ux + p.Vx, p.Oy + p.Uy + p.Vy); }
    }
}

/// <summary>A raster picture placed on a parallelogram: lower-left corner O, width vector U, height vector V. Pixels top row first, RGB.</summary>
public sealed class Picture
{
    public double Ox, Oy, Ux, Uy, Vx, Vy;
    public int Width, Height;
    public byte[] Rgb = Array.Empty<byte>();
    byte[]? _png;
    public byte[] Png => _png ??= PngWriter.Encode(Width, Height, Rgb);
}

public static class UnknownShapes
{
    sealed class Holder { public UnknownShape? Shape; }
    static readonly ConditionalWeakTable<Unknown, Holder> Cache = new();

    /// <summary>The drawable shape of an unknown entity, or null when there is nothing NexysDraft can draw of it. Cached per entity object.</summary>
    public static UnknownShape? Of(Unknown u, Document? doc = null)
    {
        if (Cache.TryGetValue(u, out var h)) return h.Shape;
        UnknownShape? s;
        try
        {
            s = u.Name switch
            {
                "REGION" or "3DSOLID" or "BODY" => Acis(u.Raw),
                "LEADER" => Leader(u.Raw, doc),
                "OLE2FRAME" => Ole(u.Raw),
                _ => null,
            };
        }
        catch { s = null; }
        if (s != null && s.IsEmpty) s = null;
        Cache.AddOrUpdate(u, new Holder { Shape = s });
        return s;
    }

    static double Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN;
    static bool IsNum(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    // ------------------------------------------------------------------ REGION / 3DSOLID / BODY: the edges of the ACIS (SAT) model
    /// <summary>The SAT text of a modeler entity: group 1 starts a line, group 3 continues it. AutoCAD writes it "encrypted" (each character c
    /// as 159 − c, spaces kept); plain SAT starts with the version number. "A" becomes '^', which the file caret-escapes as "^ " — the reader
    /// has already turned that back into '^'.</summary>
    public static List<string> SatLines(List<Group> raw)
    {
        var lines = new List<string>();
        foreach (var g in raw) { if (g.Code == 1) lines.Add(g.Value); else if (g.Code == 3 && lines.Count > 0) lines[^1] += g.Value; }
        if (lines.Count == 0) return lines;
        bool plain = lines[0].TrimStart().Length > 0 && char.IsDigit(lines[0].TrimStart()[0]);
        if (!plain) for (int i = 0; i < lines.Count; i++) lines[i] = SatDecode(lines[i]);
        return lines;
    }
    public static string SatDecode(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            sb.Append(c <= ' ' || c > 158 ? c : (char)(159 - c));
        }
        return sb.ToString();
    }

    /// <summary>The record with every SAT line whole again: LibreDWG breaks a line at each 4 KB block of the DWG's data, and AutoCAD cannot restore
    /// such a model ("Cannot restore object from ShapeManager representation"). A line goes on until its '#' ('|' when encrypted); longer than
    /// 255 characters it is continued with group 3 (draft5u).</summary>
    public static List<Group> WholeSat(List<Group> raw)
    {
        int first = raw.FindIndex(g => g.Code == 1); if (first < 0) return raw;
        var lines = new List<string>(); foreach (var g in raw) { if (g.Code >= 1000) break; if (g.Code == 1) lines.Add(g.Value); else if (g.Code == 3 && lines.Count > 0) lines[^1] += g.Value; }
        string h0 = lines[0].TrimStart(); if (lines.Count < 4 || h0 == "") return raw; char stop = char.IsDigit(h0[0]) ? '#' : '|';
        var whole = lines.Take(3).ToList(); bool open = false;
        foreach (var l in lines.Skip(3)) { if (open) whole[^1] += l; else whole.Add(l); open = !whole[^1].TrimEnd().EndsWith(stop); }
        var o = raw.Take(first).ToList();
        foreach (var l in whole) for (int i = 0; i == 0 || i < l.Length; i += 255) o.Add(new Group(i == 0 ? 1 : 3, l.Substring(i, Math.Min(255, l.Length - i))));
        o.AddRange(raw.Skip(first).SkipWhile(g => g.Code is 1 or 3)); return o;
    }

    static bool TrimmedEndsWithHash(StringBuilder sb) { for (int i = sb.Length - 1; i >= 0; i--) { if (char.IsWhiteSpace(sb[i])) continue; return sb[i] == '#'; } return false; }

    /// <summary>Plan view of an ACIS model: every edge as a polyline (straight edges between their vertices, circular / elliptical edges
    /// tessellated between their vertices in the edge's sense, other curves as a chord). Z is dropped.</summary>
    static UnknownShape? Acis(List<Group>? raw)
    {
        if (raw == null) return null;
        var lines = SatLines(raw); if (lines.Count < 4) return null;
        // records end with '#'. A line that stops inside a record is the 4 KB block boundary of the DWG's SAT data (LibreDWG starts a new
        // group 1 there, even inside a number: "point $-1 -43.8499" + "999999998545 11.5 4943 #", draft5q): glue it to the next line.
        var sb = new StringBuilder();
        foreach (var l in lines.Skip(3)) { if (sb.Length > 0 && sb[^1] != ' ' && TrimmedEndsWithHash(sb)) sb.Append('\n'); sb.Append(l); }
        var body = sb.ToString();
        int end = body.IndexOf("End-of-ACIS-data", StringComparison.Ordinal); if (end >= 0) body = body[..end];
        var recs = new List<string[]>();
        foreach (var part in body.Split('#'))
        {
            var tok = part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tok.Length == 0) continue;
            if (tok.Length > 1 && tok[0].StartsWith('-') && int.TryParse(tok[0], out _)) tok = tok[1..];   // "-12 edge …": numbered records
            recs.Add(tok);
        }
        string Type(int i) => i >= 0 && i < recs.Count ? recs[i][0] : "";
        IEnumerable<int> Refs(string[] t) { foreach (var s in t) if (s.Length > 1 && s[0] == '$' && int.TryParse(s.AsSpan(1), out var r) && r >= 0) yield return r; }
        (double x, double y, double z)? PointOf(int vertex)
        {
            if (Type(vertex) != "vertex") return null;
            foreach (var r in Refs(recs[vertex])) if (Type(r) == "point")
                {
                    var nums = recs[r].Where(IsNum).Select(Num).ToList(); if (nums.Count < 3) return null;
                    return (nums[^3], nums[^2], nums[^1]);
                }
            return null;
        }
        var shape = new UnknownShape { Source = "ACIS " + lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() };
        foreach (var t in recs)
        {
            if (t[0] != "edge") continue;
            var refs = Refs(t).ToList();
            var verts = refs.Where(r => Type(r) == "vertex").Take(2).ToList();
            int curve = refs.FirstOrDefault(r => Type(r).EndsWith("curve", StringComparison.Ordinal), -1);
            bool reversed = t.Contains("reversed");
            var p0 = verts.Count > 0 ? PointOf(verts[0]) : null; var p1 = verts.Count > 1 ? PointOf(verts[1]) : p0;
            string ct = Type(curve);
            if (ct == "ellipse-curve")
            {
                var c = recs[curve]; double[]? run = null;
                for (int i = 1; i < c.Length && run == null; i++)
                {
                    int j = i; while (j < c.Length && IsNum(c[j])) j++;
                    if (j - i >= 10) run = c[i..(i + 10)].Select(Num).ToArray(); i = j;
                }
                if (run == null) continue;
                var pts = EllipseEdge(run, p0, p1, verts.Count == 2 && verts[0] == verts[1] || p0 == null, reversed);
                if (pts != null) shape.Lines.Add(pts);
                continue;
            }
            if (p0 == null || p1 == null) continue;
            shape.Lines.Add(new[] { p0.Value.x, p0.Value.y, p1.Value.x, p1.Value.y });   // straight-curve (and the chord of any other curve)
        }
        return shape;
    }

    /// <summary>Points of an elliptical edge: centre c, normal n, major axis m (vector), ratio r → P(t) = c + m cos t + r (n̂ × m) sin t.</summary>
    static double[]? EllipseEdge(double[] e, (double x, double y, double z)? p0, (double x, double y, double z)? p1, bool full, bool reversed)
    {
        double cx = e[0], cy = e[1], cz = e[2], nx = e[3], ny = e[4], nz = e[5], mx = e[6], my = e[7], mz = e[8], ratio = e[9];
        double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (nl < 1e-15) return null; nx /= nl; ny /= nl; nz /= nl;
        double vx = (ny * mz - nz * my) * ratio, vy = (nz * mx - nx * mz) * ratio, vz = (nx * my - ny * mx) * ratio;
        double mm = mx * mx + my * my + mz * mz, vv = vx * vx + vy * vy + vz * vz; if (mm < 1e-24 || vv < 1e-24) return null;
        double Param((double x, double y, double z) p) { double dx = p.x - cx, dy = p.y - cy, dz = p.z - cz; return Math.Atan2((dx * vx + dy * vy + dz * vz) / vv, (dx * mx + dy * my + dz * mz) / mm); }
        double t0 = 0, sweep = 2 * Math.PI;
        if (!full && p0 != null && p1 != null)
        {
            double a = Param(p0.Value), b = Param(p1.Value);
            if (reversed) (a, b) = (b, a);   // the edge runs against the curve: the arc is the curve's from the end vertex to the start vertex
            t0 = a; sweep = b - a; while (sweep <= 1e-12) sweep += 2 * Math.PI;
        }
        int n = Math.Max(4, (int)Math.Ceiling(sweep / (2 * Math.PI) * 72));
        var o = new double[(n + 1) * 2];
        for (int i = 0; i <= n; i++) { double t = t0 + sweep * i / n, ct = Math.Cos(t), st = Math.Sin(t); o[i * 2] = cx + mx * ct + vx * st; o[i * 2 + 1] = cy + my * ct + vy * st; }
        return o;
    }

    // ------------------------------------------------------------------ LEADER: the path and a closed filled arrowhead
    static UnknownShape? Leader(List<Group>? raw, Document? doc)
    {
        if (raw == null) return null;
        int start = raw.FindIndex(g => g.Code == 100 && g.Value == "AcDbLeader"); if (start < 0) return null;
        var pts = new List<double>(); bool arrow = true; string style = "";
        for (int i = start + 1; i < raw.Count; i++)
        {
            var g = raw[i]; if (g.Code >= 1000) break;
            if (g.Code == 10) pts.Add(Num(g.Value)); else if (g.Code == 20) pts.Add(Num(g.Value)); else if (g.Code == 71) arrow = g.Value.Trim() != "0"; else if (g.Code == 3) style = g.Value;
        }
        if (pts.Count < 4 || pts.Any(double.IsNaN)) return null;
        var shape = new UnknownShape { Source = "LEADER" }; shape.Lines.Add(pts.ToArray());
        if (arrow)
        {
            double asz = ArrowSize(raw, doc, style);
            double dx = pts[2] - pts[0], dy = pts[3] - pts[1], l = Math.Sqrt(dx * dx + dy * dy);
            if (l > 1e-12 && asz > 0 && l > asz * 0.5)
            {
                dx /= l; dy /= l; double bx = pts[0] + dx * asz, by = pts[1] + dy * asz, hw = asz / 6;
                shape.Fills.Add(new[] { pts[0], pts[1], bx - dy * hw, by + dx * hw, bx + dy * hw, by - dx * hw });
            }
        }
        return shape;
    }
    /// <summary>DIMASZ × DIMSCALE: the leader's own override (ACAD DSTYLE xdata 41 / 40), else its dimension style, else the header, else 2.5.</summary>
    static double ArrowSize(List<Group> raw, Document? doc, string style)
    {
        double? asz = null, scale = null;
        for (int i = 0; i + 1 < raw.Count; i++)
            if (raw[i].Code == 1070 && raw[i + 1].Code == 1040)
            {
                var k = raw[i].Value.Trim(); if (k == "41") asz = Num(raw[i + 1].Value); else if (k == "40") scale = Num(raw[i + 1].Value);
            }
        if (doc != null && (asz == null || scale == null))
        {
            var ds = doc.RawTables.FirstOrDefault(t => t.Name == "DIMSTYLE")?.Entries.FirstOrDefault(e => e.Any(g => g.Code == 2 && g.Value.Equals(style, StringComparison.OrdinalIgnoreCase)));
            if (ds != null) { foreach (var g in ds) { if (g.Code == 41 && asz == null) asz = Num(g.Value); else if (g.Code == 40 && scale == null) scale = Num(g.Value); } }
            asz ??= doc.HeaderDouble("$DIMASZ", 2.5); scale ??= doc.HeaderDouble("$DIMSCALE", 1);
        }
        double a = asz is > 0 ? asz.Value : 2.5, s = scale is > 0 ? scale.Value : 1;
        return a * s;
    }

    // ------------------------------------------------------------------ OLE2FRAME: the picture inside the embedded OLE object
    static UnknownShape? Ole(List<Group>? raw)
    {
        if (raw == null) return null;
        var hex = new StringBuilder(); foreach (var g in raw) if (g.Code == 310) hex.Append(g.Value.Trim());
        if (hex.Length < 16) return null;
        byte[] data; try { data = Convert.FromHexString(hex.ToString()); } catch { return null; }
        var pic = OlePicture(data); if (pic == null) return null;
        string where;
        if (FrameCorners(data) is { } c) { (pic.Ox, pic.Oy) = c.ll; pic.Ux = c.lr.x - c.ll.x; pic.Uy = c.lr.y - c.ll.y; pic.Vx = c.ul.x - c.ll.x; pic.Vy = c.ul.y - c.ll.y; where = "frame in the OLE header"; }
        else
        {
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            foreach (var g in raw) switch (g.Code) { case 10: x0 = Num(g.Value); break; case 20: y0 = Num(g.Value); break; case 11: x1 = Num(g.Value); break; case 21: y1 = Num(g.Value); break; }
            if (!(Math.Abs(x1 - x0) > 1e-12 && Math.Abs(y1 - y0) > 1e-12)) return null;
            pic.Ox = Math.Min(x0, x1); pic.Oy = Math.Min(y0, y1); pic.Ux = Math.Abs(x1 - x0); pic.Uy = 0; pic.Vx = 0; pic.Vy = Math.Abs(y1 - y0); where = "groups 10 / 11";
        }
        return new UnknownShape { Picture = pic, Source = $"{pic.Width}x{pic.Height}, {where}" };
    }

    /// <summary>The frame of an OLE2FRAME as AutoCAD keeps it in front of the compound file: upper-left, upper-right, lower-right, lower-left
    /// (x y z doubles) after a 2-byte tag. Groups 10 / 11 of a DXF written by LibreDWG do not hold it (draft5q: (30, −19)–(35, −22) for a
    /// 145 × 240 frame at (−1392, 758)–(−1247, 998)). Null unless the 12 numbers form a non-degenerate parallelogram.</summary>
    public static ((double x, double y) ul, (double x, double y) ur, (double x, double y) lr, (double x, double y) ll)? FrameCorners(byte[] data)
    {
        for (int off = 2; off <= 16 && off + 96 <= data.Length; off += 2)
        {
            var v = new double[12]; for (int i = 0; i < 12; i++) v[i] = BinaryPrimitives.ReadDoubleLittleEndian(data.AsSpan(off + i * 8));
            if (v.Any(x => !double.IsFinite(x) || Math.Abs(x) > 1e12)) continue;
            (double x, double y) ul = (v[0], v[1]), ur = (v[3], v[4]), lr = (v[6], v[7]), ll = (v[9], v[10]);
            double wx = lr.x - ll.x, wy = lr.y - ll.y, hx = ul.x - ll.x, hy = ul.y - ll.y, size = Math.Max(Math.Abs(wx) + Math.Abs(wy), Math.Abs(hx) + Math.Abs(hy));
            if (size < 1e-9 || Math.Abs(wx * hy - wy * hx) < size * size * 1e-6) continue;
            if (Math.Abs(ur.x - (ll.x + wx + hx)) > size * 1e-6 || Math.Abs(ur.y - (ll.y + wy + hy)) > size * 1e-6) continue;
            return (ul, ur, lr, ll);
        }
        return null;
    }

    /// <summary>The picture of an OLE object blob (AutoCAD header + compound file): the native bitmap of a Paintbrush object
    /// (\x01Ole10Native = size + BMP file), else the presentation (\x02OlePres000: a DIB, or the largest DIB inside its metafile).</summary>
    public static Picture? OlePicture(byte[] blob)
    {
        int k = IndexOf(blob, new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }); if (k < 0) return null;
        var streams = Cfb.Streams(blob.AsSpan(k).ToArray());
        if (streams.TryGetValue("\u0001Ole10Native", out var native) && native.Length > 18 && native[4] == 'B' && native[5] == 'M')
        {
            var p = Dib.FromBmpFile(native, 4); if (p != null) return p;
        }
        foreach (var kv in streams.Where(s => s.Key.StartsWith("\u0002OlePres", StringComparison.Ordinal)).OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            var p = FromPresentation(kv.Value); if (p != null) return p;
        }
        return null;
    }
    /// <summary>MS-OLEDS OLEPresentationStream: clipboard format, target device, aspect, lindex, advf, reserved, width, height, size, data.</summary>
    static Picture? FromPresentation(byte[] s)
    {
        if (s.Length < 40) return null;
        int o = 0; uint marker = U32(s, o); o += 4; uint format = 0;
        if (marker is 0xFFFFFFFF or 0xFFFFFFFE) { format = U32(s, o); o += 4; } else if (marker > 0 && marker < 256) o += (int)marker; else if (marker != 0) return null;
        uint tds = U32(s, o); o += 4; if (tds >= 4) o += (int)tds - 4; else return null;
        o += 16 + 8;   // aspect, lindex, advf, reserved1, width, height
        if (o + 4 > s.Length) return null; int size = (int)U32(s, o); o += 4; if (size <= 0 || o + size > s.Length) size = s.Length - o;
        var data = s.AsSpan(o, size).ToArray();
        if (format == 8) return Dib.Decode(data, 0, -1);
        if (data.Length > 44 && U32(data, 0) == 1 && U32(data, 40) == 0x464D4520) return Emf.LargestDib(data);
        return Wmf.LargestDib(data);
    }

    internal static uint U32(byte[] b, int o) => o + 4 <= b.Length ? BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o)) : 0;
    internal static int I32(byte[] b, int o) => o + 4 <= b.Length ? BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o)) : 0;
    internal static int U16(byte[] b, int o) => o + 2 <= b.Length ? BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o)) : 0;
    static int IndexOf(byte[] b, byte[] pat) { for (int i = 0; i + pat.Length <= b.Length; i++) { int j = 0; while (j < pat.Length && b[i + j] == pat[j]) j++; if (j == pat.Length) return i; } return -1; }
}

/// <summary>Compound File Binary (MS-CFB) reader: every stream by name (first one wins when names repeat in sub-storages).</summary>
public static class Cfb
{
    const uint End = 0xFFFFFFFA;   // 0xFFFFFFFA.. are markers (end of chain, free, FAT, DIFAT)
    public static Dictionary<string, byte[]> Streams(byte[] d)
    {
        var res = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (d.Length < 512) return res;
        int ss = 1 << UnknownShapes.U16(d, 30), mss = 1 << UnknownShapes.U16(d, 32); if (ss < 128 || ss > 65536 || mss > ss) return res;
        uint nfat = UnknownShapes.U32(d, 44), dir0 = UnknownShapes.U32(d, 48), cutoff = UnknownShapes.U32(d, 56), mini0 = UnknownShapes.U32(d, 60), difat0 = UnknownShapes.U32(d, 68), ndifat = UnknownShapes.U32(d, 72);
        int off(uint s) => (int)Math.Min(int.MaxValue, ((long)s + 1) * ss);   // the header fills sector "−1" (512 bytes in version 3, 4096 in version 4)
        var fatSectors = new List<uint>();
        for (int i = 0; i < 109 && fatSectors.Count < nfat; i++) fatSectors.Add(UnknownShapes.U32(d, 76 + i * 4));
        uint ds = difat0; int guard = 0;
        while (fatSectors.Count < nfat && ds < End && guard++ < 10000)
        {
            int o = off(ds); if (o + ss > d.Length) break;
            for (int i = 0; i < ss / 4 - 1 && fatSectors.Count < nfat; i++) fatSectors.Add(UnknownShapes.U32(d, o + i * 4));
            ds = UnknownShapes.U32(d, o + ss - 4);
        }
        var fat = new List<uint>();
        foreach (var s in fatSectors) { int o = off(s); if (o + ss > d.Length) break; for (int i = 0; i < ss / 4; i++) fat.Add(UnknownShapes.U32(d, o + i * 4)); }
        byte[] Chain(uint s, long max)
        {
            var ms = new MemoryStream(); int n = 0;
            while (s < End && s < fat.Count && n++ < 1_000_000 && ms.Length < max) { int o = off(s); if (o + ss > d.Length) break; ms.Write(d, o, ss); s = fat[(int)s]; }
            return ms.ToArray();
        }
        var dir = Chain(dir0, 64L << 20);
        var ents = new List<(string name, int type, uint start, long size)>();
        for (int i = 0; i + 128 <= dir.Length; i += 128)
        {
            int nl = UnknownShapes.U16(dir, i + 64); string name = nl >= 2 && nl <= 64 ? Encoding.Unicode.GetString(dir, i, nl - 2) : "";
            ents.Add((name, dir[i + 66], UnknownShapes.U32(dir, i + 116), UnknownShapes.U32(dir, i + 120)));
        }
        if (ents.Count == 0) return res;
        var ministream = ents[0].type == 5 ? Chain(ents[0].start, ents[0].size) : Array.Empty<byte>();
        var minifat = new List<uint>(); { var mf = Chain(mini0, 64L << 20); for (int i = 0; i + 4 <= mf.Length; i += 4) minifat.Add(UnknownShapes.U32(mf, i)); }
        foreach (var (name, type, start, size) in ents)
        {
            if (type != 2 || res.ContainsKey(name) || size > (256L << 20)) continue;
            byte[] data;
            if (size < cutoff)
            {
                var ms = new MemoryStream(); uint s = start; int n = 0;
                while (s < End && s < minifat.Count && ms.Length < size && n++ < 1_000_000) { int o = (int)s * mss; if (o + mss > ministream.Length) break; ms.Write(ministream, o, mss); s = minifat[(int)s]; }
                data = ms.ToArray();
            }
            else data = Chain(start, size);
            if (data.Length > size) Array.Resize(ref data, (int)size);
            res[name] = data;
        }
        return res;
    }
}

/// <summary>Device-independent bitmaps: BITMAPCOREHEADER / BITMAPINFOHEADER (and larger), 1/4/8/16/24/32 bits, uncompressed,
/// bit fields or RLE8; to RGB, top row first.</summary>
public static class Dib
{
    public static Picture? FromBmpFile(byte[] b, int at)
    {
        if (at + 14 > b.Length || b[at] != 'B' || b[at + 1] != 'M') return null;
        int bits = (int)UnknownShapes.U32(b, at + 10);
        return Decode(b, at + 14, at + bits);
    }
    /// <summary>The DIB whose header starts at <paramref name="hdr"/>; pixel bits at <paramref name="bitsAt"/> (−1 = right after header and palette).</summary>
    public static Picture? Decode(byte[] b, int hdr, int bitsAt)
    {
        int hs = (int)UnknownShapes.U32(b, hdr); int w, h, bpp, comp = 0, used = 0;
        if (hs == 12) { w = UnknownShapes.U16(b, hdr + 4); h = (short)UnknownShapes.U16(b, hdr + 6); bpp = UnknownShapes.U16(b, hdr + 10); }
        else if (hs >= 40 && hs <= 124) { w = UnknownShapes.I32(b, hdr + 4); h = UnknownShapes.I32(b, hdr + 8); bpp = UnknownShapes.U16(b, hdr + 14); comp = (int)UnknownShapes.U32(b, hdr + 16); used = (int)UnknownShapes.U32(b, hdr + 32); }
        else return null;
        bool topDown = h < 0; h = Math.Abs(h);
        if (w <= 0 || h <= 0 || (long)w * h > 40_000_000) return null;
        int pal = bpp <= 8 ? (used > 0 ? Math.Min(used, 1 << bpp) : 1 << bpp) : 0; int pe = hs == 12 ? 3 : 4;
        int masksAt = hdr + hs; uint rm = 0, gm = 0, bm = 0;
        int palAt = masksAt;
        if (hs == 40 && comp == 3) { rm = UnknownShapes.U32(b, masksAt); gm = UnknownShapes.U32(b, masksAt + 4); bm = UnknownShapes.U32(b, masksAt + 8); palAt += 12; }
        else if (hs > 40 && comp == 3) { rm = UnknownShapes.U32(b, hdr + 40); gm = UnknownShapes.U32(b, hdr + 44); bm = UnknownShapes.U32(b, hdr + 48); }
        if (bitsAt < 0) bitsAt = palAt + pal * pe;
        var palette = new int[Math.Max(pal, 1)];
        for (int i = 0; i < pal; i++) { int o = palAt + i * pe; if (o + 3 > b.Length) return null; palette[i] = (b[o + 2] << 16) | (b[o + 1] << 8) | b[o]; }
        var rgb = new byte[w * h * 3];
        void Put(int x, int row, int c) { int y = topDown ? row : h - 1 - row; if (x < 0 || x >= w || y < 0 || y >= h) return; int o = (y * w + x) * 3; rgb[o] = (byte)(c >> 16); rgb[o + 1] = (byte)(c >> 8); rgb[o + 2] = (byte)c; }
        if (comp == 1 && bpp == 8)
        {
            int x = 0, row = 0, p = bitsAt;
            while (p + 1 < b.Length && row < h)
            {
                int n = b[p], v = b[p + 1]; p += 2;
                if (n > 0) { for (int i = 0; i < n; i++) Put(x++, row, palette[Math.Min(v, palette.Length - 1)]); continue; }
                if (v == 0) { x = 0; row++; } else if (v == 1) break; else if (v == 2) { if (p + 1 >= b.Length) break; x += b[p]; row += b[p + 1]; p += 2; }
                else { for (int i = 0; i < v && p + i < b.Length; i++) Put(x++, row, palette[Math.Min(b[p + i], palette.Length - 1)]); p += v + (v & 1); }
            }
            return new Picture { Width = w, Height = h, Rgb = rgb };
        }
        if (comp != 0 && comp != 3) return null;
        int stride = (w * bpp + 31) / 32 * 4; if (bitsAt + (long)stride * h > b.Length) return null;
        static int Shift(uint m) { int s = 0; if (m == 0) return 0; while ((m & 1) == 0) { m >>= 1; s++; } return s; }
        static int Scale(uint v, uint m) { if (m == 0) return 0; int s = Shift(m); uint mx = m >> s; return (int)((v & m) >> s) * 255 / (int)Math.Max(1, mx); }
        if (comp == 0 && bpp == 16) { rm = 0x7C00; gm = 0x03E0; bm = 0x001F; }
        for (int row = 0; row < h; row++)
        {
            int ro = bitsAt + row * stride;
            for (int x = 0; x < w; x++)
            {
                int c;
                switch (bpp)
                {
                    case 1: c = palette[Math.Min((b[ro + x / 8] >> (7 - x % 8)) & 1, palette.Length - 1)]; break;
                    case 4: c = palette[Math.Min((b[ro + x / 2] >> (x % 2 == 0 ? 4 : 0)) & 15, palette.Length - 1)]; break;
                    case 8: c = palette[Math.Min((int)b[ro + x], palette.Length - 1)]; break;
                    case 16: { uint v = (uint)UnknownShapes.U16(b, ro + x * 2); c = (Scale(v, rm) << 16) | (Scale(v, gm) << 8) | Scale(v, bm); break; }
                    case 24: { int o = ro + x * 3; c = (b[o + 2] << 16) | (b[o + 1] << 8) | b[o]; break; }
                    case 32:
                        {
                            int o = ro + x * 4;
                            if (comp == 3 && rm != 0) { uint v = UnknownShapes.U32(b, o); c = (Scale(v, rm) << 16) | (Scale(v, gm) << 8) | Scale(v, bm); }
                            else c = (b[o + 2] << 16) | (b[o + 1] << 8) | b[o];
                            break;
                        }
                    default: return null;
                }
                Put(x, row, c);
            }
        }
        return new Picture { Width = w, Height = h, Rgb = rgb };
    }
}

/// <summary>Windows metafile: the largest bitmap drawn by META_STRETCHDIB / META_DIBSTRETCHBLT / META_DIBBITBLT / META_SETDIBTODEV.</summary>
public static class Wmf
{
    public static Picture? LargestDib(byte[] d)
    {
        int p = 0; if (UnknownShapes.U32(d, 0) == 0x9AC6CDD7) p = 22;   // placeable header
        int hw = UnknownShapes.U16(d, p + 2); if (hw != 9) return null; p += hw * 2;
        Picture? best = null; int guard = 0;
        while (p + 6 <= d.Length && guard++ < 1_000_000)
        {
            long size = UnknownShapes.U32(d, p) * 2L; int fn = UnknownShapes.U16(d, p + 4); if (size < 6 || p + size > d.Length) break;
            int at = fn switch { 0x0F43 => 28, 0x0B41 => 26, 0x0940 => 22, 0x0D33 => 24, _ => -1 };
            if (at > 0 && at + 40 <= size && UnknownShapes.U32(d, p + at) is 40 or 12 or 108 or 124)
            {
                var pic = Dib.Decode(d, p + at, -1);
                if (pic != null && (best == null || (long)pic.Width * pic.Height > (long)best.Width * best.Height)) best = pic;
            }
            if (fn == 0) break; p += (int)size;
        }
        return best;
    }
}

/// <summary>Enhanced metafile: the largest bitmap of the EMR_STRETCHDIBITS records.</summary>
public static class Emf
{
    public static Picture? LargestDib(byte[] d)
    {
        int p = 0; Picture? best = null; int guard = 0;
        while (p + 8 <= d.Length && guard++ < 1_000_000)
        {
            uint type = UnknownShapes.U32(d, p), size = UnknownShapes.U32(d, p + 4); if (size < 8 || p + size > d.Length) break;
            if (type == 81 && size >= 80)
            {
                int bmi = (int)UnknownShapes.U32(d, p + 48), bits = (int)UnknownShapes.U32(d, p + 56);
                if (bmi > 0 && bits > 0) { var pic = Dib.Decode(d, p + bmi, p + bits); if (pic != null && (best == null || (long)pic.Width * pic.Height > (long)best.Width * best.Height)) best = pic; }
            }
            if (type == 14) break; p += (int)size;
        }
        return best;
    }
}

/// <summary>PNG (8-bit RGB, no filter) for the page.</summary>
public static class PngWriter
{
    static readonly uint[] Crc = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; return c; }).ToArray();
    public static byte[] Encode(int w, int h, byte[] rgb)
    {
        var ms = new MemoryStream(); ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(ihdr, w); BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h); ihdr[8] = 8; ihdr[9] = 2;
        Chunk(ms, "IHDR", ihdr);
        var raw = new MemoryStream(); using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true)) { for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgb, y * w * 3, w * 3); } }
        Chunk(ms, "IDAT", raw.ToArray()); Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }
    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(len, data.Length); s.Write(len);
        var t = Encoding.ASCII.GetBytes(type); s.Write(t); s.Write(data);
        uint c = 0xFFFFFFFF; foreach (var b in t) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8); foreach (var b in data) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
        var crc = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(crc, c ^ 0xFFFFFFFF); s.Write(crc);
    }
}
