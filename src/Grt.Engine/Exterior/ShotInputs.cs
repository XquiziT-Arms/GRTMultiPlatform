// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>All inputs to a firing solution, strictly SI. Each correction is active only when its inputs are present
/// (and its Enable flag is on). Values are checked on init, so <c>with</c> copies are checked too.</summary>
public sealed record ShotInputs
{
    private readonly double _muzzleVelocity, _sightHeight, _zeroRange, _massKg;
    private readonly double _timeStep = 0.0005, _maxTime = 12.0;
    private readonly double? _bulletDiameterM, _bulletLengthM, _twistRateMPerTurn, _latitudeDeg;

    public required IDragModel DragModel { get; init; }

    /// <summary>m/s, &gt; 0.</summary>
    public required double MuzzleVelocity { get => _muzzleVelocity; init => _muzzleVelocity = Positive(value, nameof(MuzzleVelocity)); }

    /// <summary>Optic over bore, m, ≥ 0.</summary>
    public required double SightHeight
    {
        get => _sightHeight;
        init => _sightHeight = value >= 0.0 ? value
            : throw new ArgumentOutOfRangeException(nameof(SightHeight), value, $"sightHeight must be >= 0, was {value}");
    }

    /// <summary>m, &gt; 0.</summary>
    public required double ZeroRange { get => _zeroRange; init => _zeroRange = Positive(value, nameof(ZeroRange)); }

    /// <summary>Bullet mass, kg, &gt; 0.</summary>
    public required double MassKg { get => _massKg; init => _massKg = Positive(value, nameof(MassKg)); }

    /// <summary>m, any order (sorted internally). Ranges not reached within <see cref="MaxTime"/> are omitted from the result.</summary>
    public required IReadOnlyList<double> Ranges { get; init; }

    public Atmosphere Atmosphere { get; init; } = Atmosphere.Standard;

    /// <summary>m/s, ground frame (x downrange, y up, z right).</summary>
    public Vec3 Wind { get; init; } = Vec3.Zero;

    /// <summary>Integrator step, s.</summary>
    public double TimeStep { get => _timeStep; init => _timeStep = Positive(value, nameof(TimeStep)); }

    /// <summary>Integration cap, s.</summary>
    public double MaxTime { get => _maxTime; init => _maxTime = Positive(value, nameof(MaxTime)); }

    /// <summary>m; with <see cref="BulletLengthM"/> and <see cref="TwistRateMPerTurn"/> enables spin drift and aero jump.</summary>
    public double? BulletDiameterM { get => _bulletDiameterM; init => _bulletDiameterM = PositiveOrNull(value, nameof(BulletDiameterM)); }

    /// <summary>m.</summary>
    public double? BulletLengthM { get => _bulletLengthM; init => _bulletLengthM = PositiveOrNull(value, nameof(BulletLengthM)); }

    /// <summary>m per turn.</summary>
    public double? TwistRateMPerTurn { get => _twistRateMPerTurn; init => _twistRateMPerTurn = PositiveOrNull(value, nameof(TwistRateMPerTurn)); }

    public bool TwistRightHand { get; init; } = true;

    /// <summary>deg, −90..90, +N; with <see cref="AzimuthDeg"/> enables Coriolis.</summary>
    public double? LatitudeDeg
    {
        get => _latitudeDeg;
        init => _latitudeDeg = value is not { } v || (v >= -90.0 && v <= 90.0) ? value
            : throw new ArgumentOutOfRangeException(nameof(LatitudeDeg), value, $"latitudeDeg must be in [-90,90], was {value}");
    }

    /// <summary>deg from true north, clockwise.</summary>
    public double? AzimuthDeg { get; init; }

    /// <summary>Line-of-sight angle, deg; + up, − down.</summary>
    public double InclinationDeg { get; init; }

    /// <summary>Full-value crossing target speed, m/s, for lead.</summary>
    public double TargetSpeedMps { get; init; }

    /// <summary>m/s per °C; with <see cref="PropellantTempC"/> enables the MV temperature correction.</summary>
    public double? MuzzleVelocityTempCoeff { get; init; }

    /// <summary>°C.</summary>
    public double? PropellantTempC { get; init; }

    /// <summary>°C at which <see cref="MuzzleVelocity"/> was measured.</summary>
    public double MuzzleVelocityRefTempC { get; init; } = 15.0;

    /// <summary>Custom drag factor; &gt; 1 = more drag.</summary>
    public double DragScale { get; init; } = 1.0;

    public bool EnableSpinDrift { get; init; } = true;
    public bool EnableAeroJump { get; init; } = true;
    public bool EnableCoriolis { get; init; } = true;

    private static double Positive(double value, string name) =>
        value > 0.0 ? value : throw new ArgumentOutOfRangeException(name, value, $"{Camel(name)} must be > 0, was {value}");

    private static double? PositiveOrNull(double? value, string name) => value is { } v ? Positive(v, name) : null;

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
