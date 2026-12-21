// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>3-vector in the shooting frame (x downrange, y up, z right).</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0.0, 0.0, 0.0);

    public static Vec3 operator +(Vec3 a, Vec3 o) => new(a.X + o.X, a.Y + o.Y, a.Z + o.Z);
    public static Vec3 operator -(Vec3 a, Vec3 o) => new(a.X - o.X, a.Y - o.Y, a.Z - o.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);

    public Vec3 Cross(Vec3 o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
    public double Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;
    public double Magnitude => System.Math.Sqrt(X * X + Y * Y + Z * Z);
    public Vec3 Unit() { double m = Magnitude; return m > 0.0 ? this * (1.0 / m) : this; }
}
