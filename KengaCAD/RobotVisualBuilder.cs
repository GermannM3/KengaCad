using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace KengaCAD;

/// <summary>OEM-style робот: link radii из LinkMeshSpec + трубы FK (fallback без mesh-файла).</summary>
public static class RobotVisualBuilder
{
    public static void Build(
        ModelVisual3D parent,
        RobotInstance inst,
        bool isActive,
        Func<double, double, double, Point3D> mapFk,
        Action<ModelVisual3D, Point3D, double, double, int, Material> addCylinder,
        Action<ModelVisual3D, Point3D, double, int, Material> addSphere,
        Action<ModelVisual3D, Point3D, Point3D, double, int, Material> addTube)
    {
        var fk = RobotKinematics.FkFull(inst.JointAngles, inst.Dh);
        var links = fk.LinkPositions;
        var specs = inst.Definition?.ResolveLinkMeshes()
                    ?? RobotDefinition.BuildDefaultLinkMeshes(inst.Definition?.Manufacturer ?? inst.Name);

        var brand = inst.BrandColor;
        if (!isActive)
        {
            brand = Color.FromRgb(
                (byte)(brand.R * 0.55 + 80),
                (byte)(brand.G * 0.55 + 80),
                (byte)(brand.B * 0.55 + 80));
        }

        // Base pedestal
        double baseR = specs.Count > 0 ? specs[0].RadiusMm : 70;
        var matBase = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(55, 58, 68)));
        addCylinder(parent, new Point3D(0, 0, 0), baseR, 32, 32, matBase);

        for (int i = 0; i < links.Count; i++)
        {
            var p = links[i];
            var p3 = mapFk(p.X, p.Y, p.Z);
            var spec = specs.FirstOrDefault(s => s.LinkIndex == i)
                       ?? specs.ElementAtOrDefault(Math.Min(i, specs.Count - 1));
            double jointR = (spec?.RadiusMm ?? 28) * (i == links.Count - 1 ? 0.55 : 0.75);
            double tubeR = (spec?.RadiusMm ?? 28) * 0.35;
            byte cr = spec?.ColorR ?? brand.R;
            byte cg = spec?.ColorG ?? brand.G;
            byte cb = spec?.ColorB ?? brand.B;
            if (!isActive)
            {
                cr = (byte)(cr * 0.55 + 80);
                cg = (byte)(cg * 0.55 + 80);
                cb = (byte)(cb * 0.55 + 80);
            }

            var matJoint = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(
                (byte)Math.Min(255, cr + 30),
                (byte)Math.Min(255, cg + 30),
                (byte)Math.Min(255, cb + 30))));
            var matArm = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(cr, cg, cb)));
            var matTool = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(200, 60, 60)));
            var mat = i == links.Count - 1 ? matTool : matJoint;

            addSphere(parent, p3, jointR, 24, mat);

            Point3D from = i > 0
                ? mapFk(links[i - 1].X, links[i - 1].Y, links[i - 1].Z)
                : new Point3D(0, 0, 32);
            addTube(parent, from, p3, tubeR, 16, matArm);
        }

        // TCP frame triad
        if (links.Count > 0)
        {
            var tcp = mapFk(fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z);
            var matX = new DiffuseMaterial(new SolidColorBrush(Colors.OrangeRed));
            var matY = new DiffuseMaterial(new SolidColorBrush(Colors.LimeGreen));
            var matZ = new DiffuseMaterial(new SolidColorBrush(Colors.DodgerBlue));
            addTube(parent, tcp, new Point3D(tcp.X + 60, tcp.Y, tcp.Z), 3, 8, matX);
            addTube(parent, tcp, new Point3D(tcp.X, tcp.Y + 60, tcp.Z), 3, 8, matY);
            addTube(parent, tcp, new Point3D(tcp.X, tcp.Y, tcp.Z + 60), 3, 8, matZ);
        }
    }
}
