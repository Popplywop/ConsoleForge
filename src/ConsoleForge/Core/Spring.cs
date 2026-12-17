namespace ConsoleForge.Core;

/// <summary>
/// A damped spring as a pure value: a position pulled toward a target, and one function
/// from a time step to the next state.
/// </summary>
/// <remarks>
/// <para>
/// Smooth motion — a panel sliding in, a bar easing to its value — needs per-frame physics.
/// The state lives in your model like any other value, <see cref="Step"/> returns the next
/// one, and nothing here owns a timer, so it tests without one. Retarget with
/// <c>spring with { Target = x }</c>: position and velocity carry over, so the motion bends
/// toward the new target instead of jumping.
/// </para>
/// <para>
/// The spring is a unit mass obeying <c>x'' = -Stiffness (x - Target) - Damping x'</c>.
/// <see cref="Step"/> evaluates the closed-form solution of that equation, not a numerical
/// integration, so the result does not depend on how the time is cut into steps — two steps
/// of <c>dt/2</c> equal one of <c>dt</c> up to rounding — and a long step or a stalled frame
/// cannot make it unstable. All three regimes are handled: under-damped (overshoots and
/// rings), critically damped (the fastest approach with no overshoot) and over-damped
/// (slow, no overshoot). The defaults are just short of critical, so a default spring
/// overshoots by a hair.
/// </para>
/// <para>
/// Declare a <see cref="Sub.Interval"/> only while the spring is not <see cref="IsSettled"/>,
/// and the subscription stops by itself once the motion is done:
/// </para>
/// <code>
/// sealed record Model(Spring Bar) : IModel
/// {
///     public (IModel, ICmd?) Update(IMsg msg) => msg switch
///     {
///         FrameMsg => (this with { Bar = Bar.Step(TimeSpan.FromMilliseconds(16)) }, null),
///         _        => (this, null),
///     };
///
///     public IReadOnlyList&lt;(string Key, ISub Sub)&gt; Subscriptions() =>
///         Bar.IsSettled
///             ? []
///             : [("bar", Sub.Interval(TimeSpan.FromMilliseconds(16), _ => new FrameMsg()))];
/// }
/// </code>
/// <para>
/// Zero <see cref="Damping"/> is allowed but never loses energy, so the spring oscillates for
/// ever and never settles. Stiffness must be positive and damping not negative, or the
/// property throws <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// </remarks>
public sealed record Spring
{
    /// <summary>
    /// How close to <see cref="Target"/> the position, and how close to zero the velocity,
    /// must be for the spring to count as at rest. In the spring's own units: for a spring
    /// driving a column that is a hundredth of a cell.
    /// </summary>
    public const double RestThreshold = 0.01;

    private readonly double _stiffness = 170;
    private readonly double _damping   = 26;

    /// <summary>Where the spring is now.</summary>
    public double Position { get; init; }

    /// <summary>How fast the position is changing, in units per second.</summary>
    public double Velocity { get; init; }

    /// <summary>The position the spring is pulled toward.</summary>
    public double Target { get; init; }

    /// <summary>
    /// The pull toward the target per unit of distance; a stiffer spring is faster. Must be
    /// greater than zero. Default 170.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero, negative or NaN.</exception>
    public double Stiffness
    {
        get => _stiffness;
        init => _stiffness = value > 0 && double.IsFinite(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Stiffness), value, "Stiffness must be greater than zero.");
    }

    /// <summary>
    /// The drag against the velocity. Critical damping is <c>2 * sqrt(Stiffness)</c>: below
    /// it the spring overshoots, above it it creeps. Must not be negative; zero never settles.
    /// Default 26, just under critical for the default stiffness.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or NaN.</exception>
    public double Damping
    {
        get => _damping;
        init => _damping = value >= 0 && double.IsFinite(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Damping), value, "Damping must not be negative.");
    }

    /// <summary>
    /// True when the position is within <see cref="RestThreshold"/> of <see cref="Target"/>
    /// and the speed is under it too. <see cref="Step"/> snaps a settled spring onto its
    /// target, so once this is true after a step the motion is exactly over.
    /// </summary>
    public bool IsSettled =>
        Math.Abs(Position - Target) < RestThreshold && Math.Abs(Velocity) < RestThreshold;

    /// <summary>
    /// The spring after <paramref name="dt"/> of motion. When the result is within
    /// <see cref="RestThreshold"/> of rest it is exactly on the target with zero velocity.
    /// </summary>
    /// <param name="dt">Time to advance; zero returns this spring unchanged.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dt"/> is negative.</exception>
    public Spring Step(TimeSpan dt)
    {
        if (dt < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(dt), dt, "A spring cannot step backwards in time.");
        if (dt == TimeSpan.Zero) return this;

        double t = dt.TotalSeconds;
        double a = _damping / 2;                  // decay rate of the envelope
        double q = a * a - _stiffness;            // beta²: > 0 over-damped, 0 critical, < 0 under-damped
        double y0 = Position - Target;
        double v0 = Velocity;

        // With y = x - Target all three regimes share one shape:
        //   y(t) = c y0 + s (v0 + a y0)        y'(t) = c v0 - s (a v0 + k y0)
        // where c = e^-at cosh(βt) and s = e^-at sinh(βt)/β, continued to cos and sin when
        // q < 0. Only c and s differ between regimes.
        (double c, double s) = Basis(a, q, t);
        double y = c * y0 + s * (v0 + a * y0);
        double v = c * v0 - s * (a * v0 + _stiffness * y0);

        var next = this with { Position = Target + y, Velocity = v };
        return next.IsSettled ? this with { Position = Target, Velocity = 0 } : next;
    }

    private static (double C, double S) Basis(double a, double q, double t)
    {
        double envelope = Math.Exp(-a * t);
        double z = q * t * t;

        // Near critical damping, sinh(βt)/β and cosh(βt) are 0/0 and 1 - 1 in disguise.
        // The series in z = β²t² is exact to rounding here and has no division at all.
        if (Math.Abs(z) < 1e-3)
        {
            double cosh = 1 + z / 2 + z * z / 24 + z * z * z / 720;
            double sinhc = 1 + z / 6 + z * z / 120 + z * z * z / 5040;
            return (envelope * cosh, envelope * t * sinhc);
        }

        if (q < 0)
        {
            double w = Math.Sqrt(-q);
            return (envelope * Math.Cos(w * t), envelope * Math.Sin(w * t) / w);
        }

        // Over-damped. Two decaying exponentials, each at most 1, rather than e^-at times
        // cosh/sinh, which overflow on a long step before the product underflows.
        double beta = Math.Sqrt(q);
        double slow = Math.Exp((beta - a) * t);
        double fast = Math.Exp(-(a + beta) * t);
        return ((slow + fast) / 2, (slow - fast) / (2 * beta));
    }
}
