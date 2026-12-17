using System.Text;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;

namespace ConsoleForge.Tests.Layout;

public class HeldPayloadsTests
{
    private sealed class Retained(int hash, long bytes, bool canBeKept = true) : IRetainedPayload
    {
        public int ContentHash => hash;
        public bool CanBeKept => canBeKept;
        public long HeldBytes => bytes;
        public string Release() => $"[free {hash}]";
        public IEnumerable<string> Encode(Region region, ColorProfile profile) => ["E"];
        public string? Cleanup(Region region) => null;
    }

    private sealed class Plain(int hash) : IRawEscapePayload
    {
        public int ContentHash => hash;
        public IEnumerable<string> Encode(Region region, ColorProfile profile) => ["E"];
        public string? Cleanup(Region region) => null;
    }

    private static string Trim(HeldPayloads held, long limit)
    {
        var sb = new StringBuilder();
        held.TrimTo(limit, sb);
        return sb.ToString();
    }

    [Fact]
    public void Bytes_add_up_and_come_off_on_remove()
    {
        var held = new HeldPayloads();
        held.Add(1, new Retained(1, 10));
        held.Add(2, new Retained(2, 5));
        held.Remove(1);

        Assert.Equal(5, held.Bytes);
        Assert.False(held.Contains(1));
        Assert.True(held.Contains(2));
    }

    [Fact]
    public void Trim_frees_the_oldest_first_until_within_the_limit()
    {
        var held = new HeldPayloads();
        held.Add(1, new Retained(1, 10));
        held.Add(2, new Retained(2, 10));
        held.Add(3, new Retained(3, 10));

        Assert.Equal("[free 1][free 2]", Trim(held, 10));
        Assert.Equal(10, held.Bytes);
        Assert.True(held.Contains(3));
    }

    [Fact]
    public void Adding_again_makes_it_the_newest()
    {
        var held = new HeldPayloads();
        held.Add(1, new Retained(1, 10));
        held.Add(2, new Retained(2, 10));
        held.Add(1, new Retained(1, 10));

        Assert.Equal("[free 2]", Trim(held, 10));
        Assert.Equal(10, held.Bytes);
    }

    [Fact]
    public void Payloads_that_cannot_be_freed_cost_nothing_and_are_never_trimmed()
    {
        var held = new HeldPayloads();
        held.Add(1, new Plain(1));
        held.Add(2, new Retained(2, 10, canBeKept: false));
        held.Add(3, new Retained(3, 10));

        Assert.Equal(10, held.Bytes);
        Assert.Equal("[free 3]", Trim(held, 0));
        Assert.True(held.Contains(1));
        Assert.True(held.Contains(2));
    }

    [Fact]
    public void ReleaseAll_frees_every_retained_payload_and_empties_the_set()
    {
        var held = new HeldPayloads();
        held.Add(1, new Plain(1));
        held.Add(2, new Retained(2, 10));

        var sb = new StringBuilder();
        held.ReleaseAll(sb);

        Assert.Equal("[free 2]", sb.ToString());
        Assert.Equal(0, held.Count);
        Assert.Equal(0, held.Bytes);
    }

    [Theory]
    [InlineData(1, 1, 4)]
    [InlineData(300, 450, 540_000)]
    [InlineData(65_536, 65_536, 17_179_869_184)] // past int: counted in long
    public void A_PNG_costs_four_bytes_a_pixel(uint width, uint height, long expected)
    {
        var header = new byte[24];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(20), height);

        Assert.Equal(expected, KittyProtocol.PngPixelBytes(header));
    }

    [Fact]
    public void A_PNG_too_short_to_read_costs_nothing_by_its_header()
    {
        Assert.Equal(0, KittyProtocol.PngPixelBytes(new byte[23]));
    }
}
