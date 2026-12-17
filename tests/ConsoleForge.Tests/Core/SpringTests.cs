using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="Spring"/> is a closed-form solution rather than an integrator, so these pin
/// the physics (each regime, step independence) and the contract an app relies on to stop
/// its subscription (settling and snapping).
/// </summary>
public class SpringTests
{
    private const double Stiffness = 100;                       // critical damping is 20
    private const double Under     = 5;
    private const double Critical  = 20;
    private const double Over      = 60;

    private static Spring From(double damping, double position = 0, double target = 10, double velocity = 0)
        => new() { Stiffness = Stiffness, Damping = damping, Position = position, Target = target, Velocity = velocity };

    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    private static IEnumerable<Spring> Run(Spring s, int steps)
    {
        for (int i = 0; i < steps; i++) yield return s = s.Step(Frame);
    }

    // ── Convergence ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Under)]
    [InlineData(Critical)]
    [InlineData(Over)]
    public void Converges_to_the_target_and_settles_in_every_regime(double damping)
    {
        var end = Run(From(damping), 2000).Last();

        Assert.True(end.IsSettled);
        Assert.Equal(10, end.Position);
        Assert.Equal(0, end.Velocity);
    }

    [Fact]
    public void Critical_damping_matches_the_known_solution()
    {
        // k = 100, c = 20: x(t) = T + (x0 - T) e^-10t (1 + 10t).
        var s = From(Critical, position: 0, target: 10).Step(TimeSpan.FromSeconds(0.2));

        Assert.Equal(10 - 10 * Math.Exp(-2) * 3, s.Position, 10);
    }

    [Fact]
    public void Undamped_oscillates_with_the_natural_frequency()
    {
        // Zero damping: x(t) = T + (x0 - T) cos(sqrt(k) t), a quarter period reaches the target.
        var s = From(damping: 0, position: 0, target: 10).Step(TimeSpan.FromSeconds(Math.PI / 20));

        // TimeSpan rounds to 100 ns ticks, which moves the answer by about 1e-6.
        Assert.Equal(10, s.Position, 4);
        Assert.False(From(0).Step(TimeSpan.FromSeconds(1000)).IsSettled);
    }

    // ── Overshoot ────────────────────────────────────────────────────────────

    [Fact]
    public void Under_damped_overshoots_the_target()
        => Assert.Contains(Run(From(Under), 200), s => s.Position > s.Target + 0.5);

    [Theory]
    [InlineData(Critical)]
    [InlineData(Over)]
    public void Critical_and_over_damped_never_overshoot(double damping)
        => Assert.All(Run(From(damping), 2000), s => Assert.True(s.Position <= s.Target));

    [Fact]
    public void Near_critical_damping_is_continuous_with_critical()
    {
        // The over/under formulas divide by sqrt(|beta²|); right next to critical that
        // is a division by almost nothing and must not blow up.
        var expected = From(Critical, position: 0, velocity: 3).Step(TimeSpan.FromSeconds(0.3));

        foreach (double offset in new[] { -1e-3, -1e-6, -1e-9, -1e-12, 0, 1e-12, 1e-9, 1e-6, 1e-3 })
        {
            var s = From(Critical + offset, position: 0, velocity: 3).Step(TimeSpan.FromSeconds(0.3));
            Assert.Equal(expected.Position, s.Position, 2);
            Assert.Equal(expected.Velocity, s.Velocity, 2);
        }
    }

    // ── Time stepping ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Under)]
    [InlineData(Critical)]
    [InlineData(Over)]
    public void Two_half_steps_equal_one_step(double damping)
    {
        var s = From(damping, position: -4, velocity: 7);
        var whole = s.Step(TimeSpan.FromSeconds(0.2));
        var halves = s.Step(TimeSpan.FromSeconds(0.1)).Step(TimeSpan.FromSeconds(0.1));

        Assert.Equal(whole.Position, halves.Position, 9);
        Assert.Equal(whole.Velocity, halves.Velocity, 9);
    }

    [Fact]
    public void Splitting_a_step_never_changes_the_result()
    {
        var spring =
            from k in Gen.Choose(1, 2000)
            from ratio in Gen.Choose(5, 500)               // damping ratio 0.05 to 5
            from y0 in Gen.Choose(-100, 100)
            from v0 in Gen.Choose(-100, 100)
            from ms in Gen.Choose(1, 1000)
            select (K: (double)k, Ratio: ratio / 100.0, Y0: (double)y0, V0: (double)v0, Ticks: ms * 2 * TimeSpan.TicksPerMillisecond);

        Prop.ForAll(Arb.From(spring), p =>
        {
            var s = new Spring
            {
                Stiffness = p.K, Damping = 2 * p.Ratio * Math.Sqrt(p.K),
                Position = p.Y0, Velocity = p.V0, Target = 0,
            };
            var whole = s.Step(TimeSpan.FromTicks(p.Ticks));
            var half  = s.Step(TimeSpan.FromTicks(p.Ticks / 2));

            // A spring that has come to rest snaps, which is deliberately not step-independent.
            if (IsSnapped(whole) || IsSnapped(half)) return;
            var halves = half.Step(TimeSpan.FromTicks(p.Ticks / 2));
            if (IsSnapped(halves)) return;

            double tolerance = 1e-9 * (1 + Math.Abs(p.Y0) + Math.Abs(p.V0) * 0.1);
            Assert.InRange(halves.Position - whole.Position, -tolerance, tolerance);
            Assert.InRange(halves.Velocity - whole.Velocity, -tolerance * 100, tolerance * 100);
        }).QuickCheckThrowOnFailure();
    }

    private static bool IsSnapped(Spring s) => s.Position == s.Target && s.Velocity == 0;

    [Theory]
    [InlineData(Under)]
    [InlineData(Critical)]
    [InlineData(Over)]
    [InlineData(0)]
    public void A_very_large_step_stays_finite(double damping)
    {
        var s = From(damping, position: -1e6, velocity: 1e6).Step(TimeSpan.FromDays(10_000));

        Assert.True(double.IsFinite(s.Position));
        Assert.True(double.IsFinite(s.Velocity));
        if (damping > 0) Assert.True(s.IsSettled);
    }

    [Fact]
    public void Zero_step_returns_the_same_state()
    {
        var s = From(Under, position: 3, velocity: 2);

        Assert.Same(s, s.Step(TimeSpan.Zero));
    }

    // ── Settling ─────────────────────────────────────────────────────────────

    [Fact]
    public void A_spring_on_its_target_at_rest_is_settled()
        => Assert.True(new Spring { Position = 4, Target = 4 }.IsSettled);

    [Fact]
    public void Settled_needs_both_position_and_velocity_close_to_rest()
    {
        Assert.False(new Spring { Position = 4, Target = 4, Velocity = 1 }.IsSettled);
        Assert.False(new Spring { Position = 4.5, Target = 4 }.IsSettled);
        Assert.True(new Spring { Position = 4.001, Target = 4, Velocity = -0.001 }.IsSettled);
    }

    [Fact]
    public void Stepping_into_the_threshold_snaps_onto_the_target()
    {
        // Stepped from just outside the threshold, so the exact answer is not on the target.
        var s = new Spring { Stiffness = 100, Damping = Over, Position = 10.5, Target = 10 };
        Spring? snapped = null;
        foreach (var next in Run(s, 2000))
        {
            if (next.IsSettled) { snapped = next; break; }
        }

        Assert.NotNull(snapped);
        Assert.Equal(10, snapped.Position);
        Assert.Equal(0, snapped.Velocity);
    }

    [Fact]
    public void Stepping_a_settled_spring_snaps_it()
    {
        var s = new Spring { Position = 4.001, Target = 4, Velocity = 0.001 }.Step(Frame);

        Assert.Equal(4, s.Position);
        Assert.Equal(0, s.Velocity);
    }

    // ── Retargeting ──────────────────────────────────────────────────────────

    [Fact]
    public void Retargeting_keeps_position_and_velocity()
    {
        var moving = From(Under).Step(TimeSpan.FromSeconds(0.1));
        var retargeted = moving with { Target = -20 };

        Assert.Equal(moving.Position, retargeted.Position);
        Assert.Equal(moving.Velocity, retargeted.Velocity);
        Assert.False(retargeted.IsSettled);
    }

    [Fact]
    public void A_retargeted_spring_heads_for_the_new_target()
    {
        var end = Run(From(Critical).Step(TimeSpan.FromSeconds(0.1)) with { Target = -20 }, 2000).Last();

        Assert.Equal(-20, end.Position);
    }

    // ── Arguments ────────────────────────────────────────────────────────────

    [Fact]
    public void Negative_step_throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => From(Under).Step(TimeSpan.FromTicks(-1)));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Stiffness_must_be_positive(double stiffness)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Spring { Stiffness = stiffness });

    [Theory]
    [InlineData(-0.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Damping_must_not_be_negative(double damping)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Spring { Damping = damping });

    [Fact]
    public void Defaults_are_stiffness_170_and_damping_26()
    {
        var s = new Spring();

        Assert.Equal(170, s.Stiffness);
        Assert.Equal(26, s.Damping);
        Assert.True(s.IsSettled);
    }

    // ── Value semantics ──────────────────────────────────────────────────────

    [Fact]
    public void Equal_springs_compare_equal()
    {
        Assert.Equal(From(Under, 1, 2, 3), From(Under, 1, 2, 3));
        Assert.NotEqual(From(Under, 1, 2, 3), From(Under, 1, 2, 3) with { Damping = Over });
        Assert.Equal(From(Under).Step(Frame), From(Under).Step(Frame));
    }
}
