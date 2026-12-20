namespace ArnoSc.Panel;

/// <summary>Unpacks raw LZMA data (no header, the size known beforehand), as OpenCTM files hold it.
/// Written from the LZMA format as Igor Pavlov describes it in the LZMA SDK's specification.</summary>
public sealed class Lzma
{
    const int TopBits = 24, ModelBits = 11, MoveBits = 5;
    const int States = 12, PosStatesMax = 16, AlignBits = 4, EndPosModel = 14, FullDistances = 128, MatchMinLength = 2;

    readonly byte[] input;
    int at;
    uint range, code;

    Lzma(byte[] input, int start)
    {
        this.input = input;
        at = start;
        if (Next() != 0)
            throw new FormatException("Bad LZMA stream.");
        range = 0xFFFFFFFF;
        for (int i = 0; i < 4; i++)
            code = code << 8 | Next();
    }

    byte Next() => at < input.Length ? input[at++] : throw new FormatException("LZMA stream ends early.");

    void Normalise()
    {
        if (range < 1u << TopBits)
        {
            range <<= 8;
            code = code << 8 | Next();
        }
    }

    uint Bit(ref ushort probability)
    {
        uint p = probability, bound = (range >> ModelBits) * p, bit;
        if (code < bound)
        {
            p += ((1u << ModelBits) - p) >> MoveBits;
            range = bound;
            bit = 0;
        }
        else
        {
            p -= p >> MoveBits;
            code -= bound;
            range -= bound;
            bit = 1;
        }
        probability = (ushort)p;
        Normalise();
        return bit;
    }

    uint Direct(int count)
    {
        uint result = 0;
        for (; count > 0; count--)
        {
            range >>= 1;
            code -= range;
            uint t = 0u - (code >> 31);
            code += range & t;
            Normalise();
            result = (result << 1) + (t + 1);
        }
        return result;
    }

    uint Tree(ushort[] probabilities, int offset, int bits)
    {
        uint m = 1;
        for (int i = 0; i < bits; i++)
            m = (m << 1) + Bit(ref probabilities[offset + m]);
        return m - (1u << bits);
    }

    uint ReverseTree(ushort[] probabilities, int offset, int bits)
    {
        uint m = 1, symbol = 0;
        for (int i = 0; i < bits; i++)
        {
            uint bit = Bit(ref probabilities[offset + m]);
            m = (m << 1) + bit;
            symbol |= bit << i;
        }
        return symbol;
    }

    static ushort[] Probabilities(int count)
    {
        var p = new ushort[count];
        Array.Fill(p, (ushort)(1 << (ModelBits - 1)));
        return p;
    }

    sealed class Lengths
    {
        readonly ushort[] choice = Probabilities(2), low = Probabilities(PosStatesMax << 3), mid = Probabilities(PosStatesMax << 3), high = Probabilities(256);

        public uint Read(Lzma lzma, int posState)
        {
            if (lzma.Bit(ref choice[0]) == 0)
                return lzma.Tree(low, posState << 3, 3);
            if (lzma.Bit(ref choice[1]) == 0)
                return 8 + lzma.Tree(mid, posState << 3, 3);
            return 16 + lzma.Tree(high, 0, 8);
        }
    }

    /// <summary>Unpacks <paramref name="size"/> bytes from <paramref name="data"/>, starting at
    /// <paramref name="start"/>, with the 5 property bytes at <paramref name="properties"/>.</summary>
    public static byte[] Unpack(byte[] data, int properties, int start, int size)
    {
        int d = data[properties];
        if (d >= 9 * 5 * 5)
            throw new FormatException("Bad LZMA properties.");
        int lc = d % 9, lp = d / 9 % 5, pb = d / 45;
        return new Lzma(data, start).Run(size, lc, lp, pb);
    }

    byte[] Run(int size, int lc, int lp, int pb)
    {
        var output = new byte[size];
        var literals = Probabilities(0x300 << (lc + lp));
        var posSlots = Probabilities(4 << 6);
        var posSpecial = Probabilities(1 + FullDistances - EndPosModel);
        var align = Probabilities(1 << AlignBits);
        var isMatch = Probabilities(States << 4);
        var isRep = Probabilities(States);
        var isRepG0 = Probabilities(States);
        var isRepG1 = Probabilities(States);
        var isRepG2 = Probabilities(States);
        var isRep0Long = Probabilities(States << 4);
        var lengths = new Lengths();
        var repLengths = new Lengths();
        uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
        int state = 0, outAt = 0;
        int pbMask = (1 << pb) - 1, lpMask = (1 << lp) - 1;

        while (outAt < size)
        {
            int posState = outAt & pbMask;
            if (Bit(ref isMatch[(state << 4) + posState]) == 0)
            {
                int previous = outAt > 0 ? output[outAt - 1] : 0;
                int offset = 0x300 * (((outAt & lpMask) << lc) + (previous >> (8 - lc)));
                uint symbol = 1;
                if (state >= 7)
                {
                    uint match = output[Back(outAt, rep0)];
                    do
                    {
                        uint matchBit = (match >> 7) & 1;
                        match <<= 1;
                        uint bit = Bit(ref literals[offset + ((1 + matchBit) << 8) + symbol]);
                        symbol = (symbol << 1) | bit;
                        if (matchBit != bit)
                            break;
                    }
                    while (symbol < 0x100);
                }
                while (symbol < 0x100)
                    symbol = (symbol << 1) | Bit(ref literals[offset + symbol]);
                output[outAt++] = (byte)(symbol - 0x100);
                state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                continue;
            }

            uint length;
            if (Bit(ref isRep[state]) != 0)
            {
                if (outAt == 0)
                    throw new FormatException("Bad LZMA stream.");
                if (Bit(ref isRepG0[state]) == 0)
                {
                    if (Bit(ref isRep0Long[(state << 4) + posState]) == 0)
                    {
                        state = state < 7 ? 9 : 11;
                        output[outAt] = output[Back(outAt, rep0)];
                        outAt++;
                        continue;
                    }
                }
                else
                {
                    uint distance;
                    if (Bit(ref isRepG1[state]) == 0)
                        distance = rep1;
                    else
                    {
                        if (Bit(ref isRepG2[state]) == 0)
                            distance = rep2;
                        else
                        {
                            distance = rep3;
                            rep3 = rep2;
                        }
                        rep2 = rep1;
                    }
                    rep1 = rep0;
                    rep0 = distance;
                }
                length = repLengths.Read(this, posState);
                state = state < 7 ? 8 : 11;
            }
            else
            {
                (rep3, rep2, rep1) = (rep2, rep1, rep0);
                length = lengths.Read(this, posState);
                state = state < 7 ? 7 : 10;
                rep0 = Distance(length, posSlots, posSpecial, align);
                if (rep0 == 0xFFFFFFFF)
                    break;
            }

            length += MatchMinLength;
            for (uint i = 0; i < length && outAt < size; i++, outAt++)
                output[outAt] = output[Back(outAt, rep0)];
        }
        return output;
    }

    static int Back(int outAt, uint distance) => distance < (uint)outAt ? outAt - (int)distance - 1 : throw new FormatException("Bad LZMA distance.");

    uint Distance(uint length, ushort[] posSlots, ushort[] posSpecial, ushort[] align)
    {
        int lengthState = (int)Math.Min(length, 3);
        uint slot = Tree(posSlots, lengthState << 6, 6);
        if (slot < 4)
            return slot;
        int directBits = (int)(slot >> 1) - 1;
        uint distance = (2 | (slot & 1)) << directBits;
        if (slot < EndPosModel)
            return distance + ReverseTree(posSpecial, (int)(distance - slot), directBits);
        distance += Direct(directBits - AlignBits) << AlignBits;
        return distance + ReverseTree(align, 0, AlignBits);
    }
}
