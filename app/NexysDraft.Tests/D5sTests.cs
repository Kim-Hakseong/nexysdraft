using System.Text;
using System.Text.Json;
using NexysDraft.Core.Dxf;
using NexysDraft.Core.Model;
using NexysDraft.Core.Page;
using Xunit;

namespace NexysDraft.Tests;

/// <summary>draft5s: an R12 DXF without any handle (FreeCAD's 2D export: no group 5 in tables, blocks or entities) showed only its last TEXT —
/// the view keys entities by handle and all of them had "". The reader now gives every entity without a handle (or with a taken one) a fresh
/// one, starting at 100 so the handles the R2000 writer reserves (12, 1F) stay free. Synthetic file in FreeCAD's layout.</summary>
public class D5sTests
{
    static string R12(bool withBlock)
    {
        var sb = new StringBuilder();
        void G(int c, string v) => sb.Append(c).Append("\r\n").Append(v).Append("\r\n");
        G(0, "SECTION"); G(2, "HEADER"); G(9, "$ACADVER"); G(1, "AC1009"); G(0, "ENDSEC");
        G(0, "SECTION"); G(2, "TABLES"); G(0, "TABLE"); G(2, "LAYER"); G(70, "2");
        G(0, "LAYER"); G(2, "OUTLINE"); G(70, "0"); G(62, "7"); G(6, "CONTINUOUS");
        G(0, "LAYER"); G(2, "TEXT"); G(70, "0"); G(62, "3"); G(6, "CONTINUOUS"); G(0, "ENDTAB"); G(0, "ENDSEC");
        G(0, "SECTION"); G(2, "BLOCKS");
        if (withBlock) { G(0, "BLOCK"); G(8, "0"); G(2, "MARK"); G(70, "0"); G(10, "0.0"); G(20, "0.0"); G(30, "0.0"); G(3, "MARK");
            G(0, "LINE"); G(8, "0"); G(10, "0.0"); G(20, "0.0"); G(30, "0.0"); G(11, "5.0"); G(21, "5.0"); G(31, "0.0");
            G(0, "LINE"); G(8, "0"); G(10, "0.0"); G(20, "5.0"); G(30, "0.0"); G(11, "5.0"); G(21, "0.0"); G(31, "0.0"); G(0, "ENDBLK"); G(8, "0"); }
        G(0, "ENDSEC");
        G(0, "SECTION"); G(2, "ENTITIES");
        double[][] sq = { new[] { 0.0, 0, 100, 0 }, new[] { 100.0, 0, 100, 50 }, new[] { 100.0, 50, 0, 50 }, new[] { 0.0, 50, 0, 0 } };
        foreach (var l in sq) { G(0, "LINE"); G(8, "OUTLINE"); G(10, l[0].ToString("0.0000")); G(20, l[1].ToString("0.0000")); G(30, "0.0"); G(11, l[2].ToString("0.0000")); G(21, l[3].ToString("0.0000")); G(31, "0.0"); }
        G(0, "CIRCLE"); G(8, "OUTLINE"); G(10, "50.0"); G(20, "25.0"); G(30, "0.0"); G(40, "10.0");
        if (withBlock) { G(0, "INSERT"); G(8, "0"); G(2, "MARK"); G(10, "120.0"); G(20, "0.0"); G(30, "0.0"); }
        G(0, "TEXT"); G(8, "TEXT"); G(7, "STANDARD"); G(10, "0.0"); G(20, "-20.0"); G(30, "0.0"); G(40, "5.0"); G(1, "DATE: 2026-12-08"); G(50, "0.00"); G(72, "0"); G(73, "2"); G(11, "0.0"); G(21, "-20.0"); G(31, "0.0");
        G(0, "ENDSEC"); G(0, "EOF");
        return sb.ToString();
    }
    static Document Read(bool withBlock) => DxfReader.ReadBytes(Encoding.ASCII.GetBytes(R12(withBlock)), "freecad_r12.dxf");

    [Fact]
    public void Every_Entity_Without_A_Handle_Gets_Its_Own()
    {
        var d = Read(true);
        var all = d.Entities.Concat(d.Blocks.Values.SelectMany(b => b.Entities)).ToList();
        Assert.Equal(9, all.Count);   // 4 lines + circle + insert + text, 2 lines in the block
        Assert.All(all, e => Assert.NotEqual("", e.Handle.Trim()));
        Assert.Equal(all.Count, all.Select(e => e.Handle).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, e => Assert.True(DxfCodec.ParseHandle(e.Handle) >= 0x100, e.Handle));   // 12 and 1F stay free for the R2000 writer
        Assert.Equal(9, d.HandlesAssigned);
        Assert.True(d.HandSeed > all.Max(e => DxfCodec.ParseHandle(e.Handle)));
    }

    [Fact]
    public void The_Page_Gets_Every_Entity_Not_Only_The_Last()
    {
        var d = Read(false);
        var ents = JsonDocument.Parse(PageJson.DocMessage(d)).RootElement.GetProperty("doc").GetProperty("ents").EnumerateArray().ToList();
        Assert.Equal(6, ents.Count);
        Assert.Equal(6, ents.Select(e => e.GetProperty("h").GetString()).Distinct().Count());
        Assert.Contains(ents, e => e.TryGetProperty("s", out var s) && s.GetString() == "DATE: 2026-12-08");
    }

    [Fact]
    public void Edited_And_Saved_It_Stays_Whole_And_Clean()
    {
        var d = Read(true);
        var ed = new Core.Edit.Editor(d); var line = d.Entities.OfType<Line>().First(); ed.Move(new[] { line.Handle }, 0, 10);
        string p = Path.Combine(Path.GetTempPath(), "nx_d5s_" + Guid.NewGuid().ToString("N") + ".dxf");
        try
        {
            var warn = DxfWriter.Write(d, p, DxfWriter.Mode.R2000, FontCompat.Plan(d), false, true);
            Assert.DoesNotContain(warn, w => w.Contains("handle 12 is taken"));
            var r = DxfReader.Read(p);
            Assert.Equal(7, r.Entities.Count); Assert.Equal(0, r.HandlesAssigned);
            Assert.Equal(10, r.Entities.OfType<Line>().First().P0.Y, 9);
            Assert.Equal(7, r.Entities.Select(e => e.Handle).Distinct().Count());
        }
        finally { File.Delete(p); }
    }

    [Fact]
    public void A_File_With_Handles_Keeps_Them()
    {
        Samples.EnsureGenerated(); var d = DxfReader.Read(Path.Combine(Samples.GenDir, "g03_blocks_dims.dxf"));
        Assert.Equal(0, d.HandlesAssigned);
    }
}
