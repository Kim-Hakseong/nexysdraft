using NexysDraft.Core.Dxf;
using NexysDraft.Core.Edit;
using NexysDraft.Core.Geometry;
using NexysDraft.Core.Model;
using Xunit;

namespace NexysDraft.Tests;

/// <summary>draft5p: 전기도면 showed dimension pieces far from their objects (a yellow corner, red brackets, white marks off to the right).
/// Those DIMENSIONs keep their anonymous block at an old place and carry the shift in group 12; the block is drawn translated by it.
/// Holds for bounds, PDF, DXF round trip and edits (move / rotate keep the picture, rebuilding drops the shift).</summary>
public class D5pTests
{
    static readonly V3 Shift = new(-23927.02777390027, 12194.55129263472);

    /// <summary>A plain linear dimension 0…100 (block in world coordinates) and the same with its block stored away + group 12.</summary>
    static (Document d, Dimension dim) Make(bool offset)
    {
        var d = Document.CreateNew(); var ed = new Editor(d);
        ed.AddLinearDimension(new V3(0, 0), new V3(100, 0), new V3(50, 20), 0, "0");
        var dim = d.Entities.OfType<Dimension>().Last();
        if (offset) { foreach (var e in d.Blocks[dim.Block].Entities) e.Transform(Xform.Translate(-Shift.X, -Shift.Y)); dim.Insert = Shift; }
        return (d, dim);
    }

    static void Same((double x0, double y0, double x1, double y1) a, (double x0, double y0, double x1, double y1) b)
    {
        Assert.Equal(a.x0, b.x0, 6); Assert.Equal(a.y0, b.y0, 6); Assert.Equal(a.x1, b.x1, 6); Assert.Equal(a.y1, b.y1, 6);
    }

    [Fact]
    public void Shifted_Dimension_Block_Has_The_Plain_Bounds()
    {
        var (plain, _) = Make(false); var (moved, _) = Make(true);
        Same(Bounds.Of(plain)!.Value, Bounds.Of(moved)!.Value);
        var b = Bounds.Of(moved)!.Value; Assert.True(b.x1 - b.x0 < 200 && b.y1 - b.y0 < 200, $"{b}");
    }

    [Fact]
    public void Shift_Survives_A_Dxf_Round_Trip()
    {
        var (d, dim) = Make(true); string p = Path.Combine(Path.GetTempPath(), "nx_d5p_" + Guid.NewGuid().ToString("N") + ".dxf");
        try
        {
            DxfWriter.Write(d, p, DxfWriter.Mode.R2000, FontCompat.Plan(d), false, true);
            var r = DxfReader.Read(p); var rd = r.Entities.OfType<Dimension>().Single(x => x.Handle == dim.Handle);
            Assert.Equal(Shift.X, rd.Insert.X, 9); Assert.Equal(Shift.Y, rd.Insert.Y, 9);
            Same(Bounds.Of(d)!.Value, Bounds.Of(r)!.Value);
        }
        finally { File.Delete(p); }
    }

    [Fact]
    public void Move_And_Rotate_Keep_The_Picture()
    {
        var (plain, pd) = Make(false); var (moved, md) = Make(true);
        new Editor(plain).Move(new[] { pd.Handle }, 10, 5); new Editor(moved).Move(new[] { md.Handle }, 10, 5);
        Same(Bounds.Of(plain)!.Value, Bounds.Of(moved)!.Value);
        new Editor(plain).Rotate(new[] { pd.Handle }, 0, 0, 90); new Editor(moved).Rotate(new[] { md.Handle }, 0, 0, 90);
        Same(Bounds.Of(plain)!.Value, Bounds.Of(moved)!.Value);
        var c = new Editor(moved).Copy(new[] { moved.Entities.OfType<Dimension>().Last().Handle }, 300, 0);
        var copy = (Dimension)c.Added[0].e; var cb = Bounds.Of(moved)!.Value; var ob = Bounds.Of(plain)!.Value;
        Assert.Equal(ob.x1 + 300, cb.x1, 6);   // the copy sits 300 to the right of the original, not 300 + shift
        Assert.True(copy.HasBlockOffset);
    }

    [Fact]
    public void Pdf_Prints_The_Shifted_Dimension_Where_The_Plain_One_Is()
    {
        var (plain, _) = Make(false); var (moved, _) = Make(true); string dir = Samples.WorkDir("d5p");
        string a = Path.Combine(dir, "plain.pdf"), b = Path.Combine(dir, "shifted.pdf");
        Core.Pdf.DrawingPdf.Export(plain, a); Core.Pdf.DrawingPdf.Export(moved, b);
        Assert.Equal(G3Tests.Content(a), G3Tests.Content(b));   // same page content, line for line
    }

    [Fact]
    public void Rebuilding_Drops_The_Shift()
    {
        var (plain, _) = Make(false); var (moved, md) = Make(true);
        new Editor(moved).RegenerateDimensions();
        Assert.False(md.HasBlockOffset);
        Same(Bounds.Of(plain)!.Value, Bounds.Of(moved)!.Value);
    }
}
