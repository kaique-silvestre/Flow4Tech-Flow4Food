using System.Buffers.Binary;

namespace Flow4Tech.Carga;

/// <summary>
/// SplitMix64: a tiny deterministic generator whose output is fixed by this file, not by the runtime (System.Random does not promise the same sequence across versions). Every day of every
/// organization draws from its own stream (<see cref="Para"/>), so the data of one day never depends on how many days were generated before it.
/// </summary>
internal sealed class Prng(ulong seed)
{
    private ulong _state = seed;

    /// <summary>The stream of one (seed, organization, day): same arguments, same numbers, in any order of generation.</summary>
    public static Prng Para(int seed, int organizacao, int dia) => new(Mistura((ulong)seed, (ulong)organizacao, (ulong)dia));

    public ulong Proximo()
    {
        _state += 0x9E3779B97F4A7C15UL;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform in [0, <paramref name="limiteExclusivo"/>).</summary>
    public int Proximo(int limiteExclusivo) => limiteExclusivo <= 1 ? 0 : (int)(Proximo() % (ulong)limiteExclusivo);

    /// <summary>Uniform in [<paramref name="minimo"/>, <paramref name="maximo"/>].</summary>
    public int Entre(int minimo, int maximo) => minimo + Proximo((maximo - minimo) + 1);

    /// <summary>Uniform in [0, 1).</summary>
    public double ProximoDouble() => (Proximo() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Index drawn with the given weights (they need not sum to one).</summary>
    public int Ponderado(IReadOnlyList<double> pesos)
    {
        ArgumentNullException.ThrowIfNull(pesos);
        var alvo = ProximoDouble() * pesos.Sum();
        var acumulado = 0.0;
        for (var i = 0; i < pesos.Count; i++)
        {
            acumulado += pesos[i];
            if (alvo < acumulado)
            {
                return i;
            }
        }

        return pesos.Count - 1;
    }

    /// <summary>UUID v7 layout (48-bit millisecond instant, version 7, variant 10, 74 random bits) whose bits come from this stream: deterministic and still time-ordered like <c>EntityId.New()</c>.</summary>
    public Guid ProximoGuid(DateTimeOffset instante)
    {
        Span<byte> bytes = stackalloc byte[16];
        var milissegundos = (ulong)Math.Max(0, instante.ToUnixTimeMilliseconds());
        for (var i = 0; i < 6; i++)
        {
            bytes[i] = (byte)(milissegundos >> (8 * (5 - i)));
        }

        var a = Proximo();
        var b = Proximo();
        BinaryPrimitives.WriteUInt16BigEndian(bytes.Slice(6, 2), (ushort)(0x7000 | (a & 0x0FFF)));
        BinaryPrimitives.WriteUInt64BigEndian(bytes.Slice(8, 8), (b & 0x3FFFFFFFFFFFFFFFUL) | 0x8000000000000000UL);
        return new Guid(bytes, bigEndian: true);
    }

    private static ulong Mistura(ulong a, ulong b, ulong c)
    {
        var p = new Prng(a * 0x9E3779B97F4A7C15UL ^ 0xD1B54A32D192ED03UL);
        _ = p.Proximo();
        p._state ^= b * 0xBF58476D1CE4E5B9UL;
        _ = p.Proximo();
        p._state ^= c * 0x94D049BB133111EBUL;
        return p.Proximo();
    }
}
