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
