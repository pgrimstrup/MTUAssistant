using MTU.Core;

public static class SeededRandomChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        static bool Throws<T>(Action action)
            where T : Exception
        {
            try
            {
                action();
                return false;
            }
            catch (T)
            {
                return true;
            }
        }

        // The published FNV-1a (64-bit) and SplitMix64 test values. If either algorithm drifts,
        // everything generated from a seed changes, so these must never be updated to match.
        Check(
            SeededRandom.Seed("") == 0xCBF29CE484222325
                && SeededRandom.Seed("a") == 0xAF63DC4C8601EC8C
                && SeededRandom.Seed("foobar") == 0x85944171F73967E8,
            "Seed text hashes with FNV-1a (64-bit)"
        );
        var reference = new SeededRandom(1234567);
        Check(
            new[]
            {
                reference.NextUInt64(),
                reference.NextUInt64(),
                reference.NextUInt64(),
                reference.NextUInt64(),
                reference.NextUInt64(),
            }.SequenceEqual<ulong>([
                6457827717110365317,
                3203168211198807973,
                9817491932198370423,
                4593380528125082431,
                16408922859458223821,
            ]),
            "The generator is SplitMix64"
        );

        // A pinned system, worked out independently of this code.
        Check(
            SeededRandom.SystemSeed("Spin", "1910", "stars") == 15972920653452124379,
            "A system seed is the hash of sector, hex and label"
        );
        var pinned = SeededRandom.ForSystem("Spin", "1910", "stars");
        Check(
            pinned.NextUInt64() == 8823706665080775824
                && pinned.NextUInt64() == 2368421597743788350
                && pinned.NextUInt64() == 13961768371461041196,
            "A system's sequence is pinned"
        );
        var dice = SeededRandom.ForSystem("Spin", "1910", "stars");
        Check(
            Enumerable
                .Range(0, 10)
                .Select(_ => dice.D6())
                .SequenceEqual([3, 3, 1, 2, 2, 2, 1, 6, 3, 1]),
            "A system's dice are pinned"
        );

        static ulong[] Sequence(string sector, string hex, string label)
        {
            var random = SeededRandom.ForSystem(sector, hex, label);
            return [.. Enumerable.Range(0, 20).Select(_ => random.NextUInt64())];
        }
        var regina = Sequence("Spin", "1910", "stars");
        Check(
            regina.SequenceEqual(Sequence("Spin", "1910", "stars")),
            "The same system and label repeat the same sequence"
        );
        Check(
            regina.SequenceEqual(Sequence(" spin ", " 1910 ", " stars ")),
            "Sector case and surrounding spaces do not change the seed"
        );
        Check(
            !regina.SequenceEqual(Sequence("Spin", "1911", "stars"))
                && !regina.SequenceEqual(Sequence("Dene", "1910", "stars"))
                && !regina.SequenceEqual(Sequence("Spin", "1910", "orbits"))
                && !regina.SequenceEqual(Sequence("Spin", "1910", "Stars")),
            "Another hex, sector or label gives another sequence"
        );
        Check(
            SeededRandom.SystemSeed("Spin", "19", "10stars")
                != SeededRandom.SystemSeed("Spin", "1910", "stars"),
            "The parts of a seed cannot run together"
        );

        var random = new SeededRandom(42);
        var faces = new int[7];
        for (var index = 0; index < 60_000; index++)
        {
            var face = random.D6();
            Check(face is >= 1 and <= 6, "A die rolls 1 to 6");
            faces[face]++;
        }
        Check(
            faces.Skip(1).All(count => count is > 9_500 and < 10_500),
            "Each face of a die is about equally likely"
        );
        for (var index = 0; index < 10_000; index++)
        {
            Check(random.Next(17) is >= 0 and < 17, "Next stays below its maximum");
            Check(random.Next(-3, 4) is >= -3 and < 4, "Next stays within its range");
            Check(random.NextDouble() is >= 0 and < 1, "NextDouble is from 0 up to 1");
            Check(random.Roll(2) is >= 2 and <= 12, "2D rolls 2 to 12");
        }
        Check(random.Next(1) == 0, "A range of one value always gives it");
        Check(
            random.Next(int.MinValue, int.MinValue + 1) == int.MinValue,
            "The lowest range does not overflow"
        );

        Check(
            Throws<ArgumentOutOfRangeException>(() => random.Next(0))
                && Throws<ArgumentOutOfRangeException>(() => random.Next(5, 5))
                && Throws<ArgumentOutOfRangeException>(() => random.Next(int.MinValue, 1))
                && Throws<ArgumentOutOfRangeException>(() => random.Roll(0)),
            "Empty or oversized ranges are rejected"
        );
        Check(
            Throws<ArgumentException>(() => SeededRandom.ForSystem("", "1910", "stars"))
                && Throws<ArgumentException>(() => SeededRandom.ForSystem("Spin", " ", "stars"))
                && Throws<ArgumentException>(() => SeededRandom.ForSystem("Spin", "1910", "")),
            "A system seed needs a sector, a hex and a label"
        );

        Console.WriteLine(
            "Seeded random: pinned FNV-1a and SplitMix64 values, a pinned system, repeatability, labels, ranges and dice passed."
        );
    }
}
