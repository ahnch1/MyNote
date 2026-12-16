namespace MyNote.Core.Geometry;

/// <summary>
/// 획 질감 재현용 난수. 저장한 시드로 언제 어디서 열어도 같은 모양이 나오도록
/// .NET 버전에 따라 바뀔 수 있는 System.Random 대신 고정 알고리즘(xorshift32)을 쓴다.
/// </summary>
public struct Rng
{
    private uint _state;

    public Rng(int seed) => _state = (uint)seed == 0 ? 0x9E3779B9u : (uint)seed;

    public uint NextUInt()
    {
        var x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return _state = x;
    }

    /// <summary>[0, 1)</summary>
    public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

    /// <summary>[-1, 1)</summary>
    public float NextSigned() => NextFloat() * 2f - 1f;
}

/// <summary>표본점별 난수·부드러운 잡음. 앞쪽 표본 수가 바뀌어도 뒤쪽 모양이 흔들리지 않도록 위치마다 따로 시드를 만든다.</summary>
public static class Noise
{
    /// <summary>시드와 번호로 만든 독립 난수열.</summary>
    public static Rng For(int seed, int index) => new((int)Hash((uint)seed, (uint)index));

    /// <summary>부드러운 1차원 잡음 [-1, 1]. x는 보통 경로 길이 × 빈도.</summary>
    public static float Smooth(int seed, float x)
    {
        var i = (int)MathF.Floor(x);
        var f = x - i;
        var u = f * f * (3f - 2f * f);
        return Lattice(seed, i) + (Lattice(seed, i + 1) - Lattice(seed, i)) * u;
    }

    private static float Lattice(int seed, int i) => (Hash((uint)seed, (uint)i) >> 8) * (2f / 16777216f) - 1f;

    private static uint Hash(uint a, uint b)
    {
        var h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u) * 0x85EBCA77u;
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return h == 0 ? 1u : h;
    }
}
