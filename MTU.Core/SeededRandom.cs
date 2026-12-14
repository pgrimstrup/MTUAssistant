using System.Text;

namespace MTU.Core;

/// <summary>
/// A repeatable random number generator for procedural generation. The same seed always gives
/// the same sequence, on every machine and every .NET version, because both the hash (FNV-1a,
/// 64-bit) and the generator (SplitMix64) are written out here rather than taken from the
/// framework. Changing either changes everything generated from it, so
/// <c>SeededRandomChecks</c> pins their output.
/// Not thread-safe: create one per piece of generation and use it from start to finish.
/// </summary>
public sealed class SeededRandom
{
    private const ulong FnvOffsetBasis = 0xCBF29CE484222325;
    private const ulong FnvPrime = 0x100000001B3;
    private const ulong Gamma = 0x9E3779B97F4A7C15;
    private const char Separator = '\u001F';

    private ulong _state;

    public SeededRandom(ulong seed) => _state = seed;

    /// <summary>
    /// The generator for one purpose in one system. Systems are keyed by sector abbreviation and
    /// hex, as everywhere else. The label names what is being generated ("stars", "orbits"), so
    /// each purpose has its own sequence and adding a roll to one never shifts another.
    /// The abbreviation ignores case; the label does not.
    /// </summary>
    public static SeededRandom ForSystem(string sectorAbbreviation, string hex, string label) =>
        new(SystemSeed(sectorAbbreviation, hex, label));

    public static ulong SystemSeed(string sectorAbbreviation, string hex, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sectorAbbreviation);
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return Seed(
            string.Join(
                Separator,
                sectorAbbreviation.Trim().ToUpperInvariant(),
                hex.Trim(),
                label.Trim()
            )
        );
    }

    /// <summary>FNV-1a (64-bit) over the text's UTF-8 bytes.</summary>
    public static ulong Seed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var hash = FnvOffsetBasis;
        foreach (var value in Encoding.UTF8.GetBytes(text))
        {
            hash ^= value;
            hash *= FnvPrime;
        }
        return hash;
    }

    /// <summary>The next 64 random bits (SplitMix64).</summary>
    public ulong NextUInt64()
    {
        unchecked
        {
            var z = _state += Gamma;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }
    }

    /// <summary>A whole number from 0 up to, but not including, <paramref name="maximum"/>.</summary>
    public int Next(int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum);
        var bound = (ulong)maximum;
        // Values below the threshold would make the low results slightly more likely, so they are
        // drawn again.
        var threshold = unchecked(0UL - bound) % bound;
        while (true)
        {
            var value = NextUInt64();
            if (value >= threshold)
                return (int)(value % bound);
        }
    }

    /// <summary>
    /// A whole number from <paramref name="minimum"/> up to, but not including,
    /// <paramref name="maximum"/>.
    /// </summary>
    public int Next(int minimum, int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(minimum, maximum);
        var span = (long)maximum - minimum;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(span, int.MaxValue);
        return minimum + Next((int)span);
    }

    /// <summary>A number from 0 up to, but not including, 1.</summary>
    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>One die: 1 to 6. Fits the generators that take a <c>Func&lt;int&gt;</c> d6.</summary>
    public int D6() => Next(1, 7);

    /// <summary>The total of <paramref name="dice"/> six-sided dice.</summary>
    public int Roll(int dice)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dice);
        var total = 0;
        for (var index = 0; index < dice; index++)
            total += D6();
        return total;
    }
}
