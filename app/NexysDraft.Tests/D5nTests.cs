using NexysDraft.Core.Dxf;
using NexysDraft.Core.Edit;
using NexysDraft.Core.Geometry;
using NexysDraft.Core.Model;
using Xunit;

namespace NexysDraft.Tests;

/// <summary>draft5n: a colleague's drawing opened as "one circle". (1) An ARC with a huge radius and a near-zero sweep (a nearly straight piece:
/// r = 1.96e13, sweep 1.6e-10°) is a short arc, not a full circle. (2) The view saved in the file (VPORT *Active) is what other CAD programs open on;
/// <see cref="DxfWriter.SavedView"/> returns it in world coordinates (centre + target).</summary>
public class D5nTests
{
    static Arc NearlyStraight() => new() { Center = new V3(19639270152027.1, 8744.223320271276), Radius = 19639270170348.54, StartDeg = 179.9999999999444, EndDeg = 180.0000000001077 };

    [Fact]
    public void Near_Zero_Sweep_Arc_Is_A_Short_Piece()
    {
        var d = Document.CreateNew(); var ed = new Editor(d);
        ed.AddLine(-18400, 8700, -18200, 8800, "0"); ed.Add(NearlyStraight(), "0");
        var b = Bounds.Of(d)!.Value;
        Assert.True(b.x1 - b.x0 < 1000 && b.y1 - b.y0 < 1000, $"extents {b.x0} {b.y0} {b.x1} {b.y1}");
        var p = Tess.Arc(NearlyStraight().Center.X, NearlyStraight().Center.Y, NearlyStraight().Radius, NearlyStraight().StartDeg, NearlyStraight().EndDeg);
        Assert.InRange(p[0], -18322, -18320); Assert.InRange(p[^2], -18322, -18320);
    }

    [Fact]
    public void Saved_View_Is_Read_In_World_Coordinates()
    {
        var d = Document.CreateNew(); var ed = new Editor(d); ed.AddLine(0, 0, 100, 0, "0");
        var vp = new RawTable { Name = "VPORT" };
        vp.Entries.Add(new List<Group> { new(0, "VPORT"), new(2, "*Active"), new(70, "0"), new(12, "-284729.2980265406"), new(22, "-183022.7241114621"), new(16, "0.0"), new(26, "0.0"), new(36, "1.0"), new(17, "269149.2282890461"), new(27, "193269.1351456494"), new(37, "0.0"), new(40, "34127.55641654658"), new(41, "1.83547557840617"), new(51, "0.0") });
        d.RawTables.RemoveAll(t => t.Name.Equals("VPORT", StringComparison.OrdinalIgnoreCase)); d.RawTables.Add(vp);
        var v = DxfWriter.SavedView(d)!.Value;
        Assert.Equal(-15580.0697, v.cx, 3); Assert.Equal(10246.4110, v.cy, 3); Assert.Equal(34127.5564, v.h, 3); Assert.Equal(1.83547557840617, v.aspect, 9);
        d.RawTables.RemoveAll(t => t.Name.Equals("VPORT", StringComparison.OrdinalIgnoreCase));
        Assert.Null(DxfWriter.SavedView(d));
    }
}
