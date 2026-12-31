using System;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). Googol is a 256-bit fixed-mantissa float used by the
    // Jerez convex hull builder's exact orientation predicate.
    //
    // Only the operations the hull builder's exact fallback actually calls are ported: construction
    // from a double, +, -, *, and conversion back to double. The upstream type also has /, comparisons,
    // Abs, Floor, Sqrt/InvSqrt and ToString, none of which ConvexHullFace.Evalue's fallback path uses.
    //
    // m_mantissa[0] is the most significant 64-bit word; normalized values keep exactly 2 leading zero
    // bits there (a Googol invariant every operation below preserves), matching the upstream layout.
    internal struct Googol
    {
        private const int Size = 4;

        private int _sign;
        private int _exponent;
        private ulong _m0, _m1, _m2, _m3;

        public Googol(double value)
        {
            double magnitude = Frexp(Math.Abs(value), out int exponent);
            _exponent = exponent;
            _sign = value >= 0 ? 0 : 1;
            _m0 = unchecked((ulong)((double)(1UL << 62) * magnitude));
            _m1 = 0;
            _m2 = 0;
            _m3 = 0;
        }

        public static explicit operator double(Googol g)
        {
            double mantissa = (1.0 / (double)(1UL << 62)) * g._m0;
            mantissa = Ldexp(mantissa, g._exponent);
            return g._sign != 0 ? -mantissa : mantissa;
        }

        public static Googol operator +(Googol a, Googol b)
        {
            var result = default(Googol);
            if (a._m0 != 0 && b._m0 != 0)
            {
                Span<ulong> mantissa0 = stackalloc ulong[Size];
                Span<ulong> mantissa1 = stackalloc ulong[Size];
                Span<ulong> mantissa = stackalloc ulong[Size];

                a.CopySignedMantissa(mantissa0);
                b.CopySignedMantissa(mantissa1);

                int exponentDiff = a._exponent - b._exponent;
                int exponent = a._exponent;
                if (exponentDiff > 0)
                {
                    ShiftRightMantissa(mantissa1, exponentDiff);
                }
                else if (exponentDiff < 0)
                {
                    exponent = b._exponent;
                    ShiftRightMantissa(mantissa0, -exponentDiff);
                }

                ulong carrier = 0;
                for (int i = Size - 1; i >= 0; i--)
                {
                    ulong m0 = mantissa0[i];
                    ulong m1 = mantissa1[i];
                    mantissa[i] = unchecked(m0 + m1 + carrier);
                    carrier = CheckCarrier(m0, m1) | CheckCarrier(unchecked(m0 + m1), carrier);
                }

                int sign = 0;
                if (unchecked((long)mantissa[0]) < 0)
                {
                    sign = 1;
                    NegateMantissa(mantissa);
                }

                int bits = NormalizeMantissa(mantissa);
                if (bits <= -64 * Size)
                {
                    result._sign = 0;
                    result._exponent = 0;
                }
                else
                {
                    result._sign = sign;
                    result._exponent = exponent + bits;
                }

                result.SetMantissa(mantissa);
            }
            else if (b._m0 != 0)
            {
                result = b;
            }
            else
            {
                result = a;
            }

            return result;
        }

        public static Googol operator -(Googol a, Googol b)
        {
            b._sign = b._sign != 0 ? 0 : 1;
            return a + b;
        }

        public static Googol operator *(Googol a, Googol b)
        {
            if (a._m0 == 0 || b._m0 == 0)
            {
                return new Googol(0.0);
            }

            Span<ulong> mantissaAcc = stackalloc ulong[2 * Size];
            Span<ulong> mantissaScale = stackalloc ulong[2 * Size];
            for (int i = Size - 1; i >= 0; i--)
            {
                ulong ai = a.GetMantissaWord(i);
                if (ai == 0)
                {
                    continue;
                }

                mantissaScale.Clear();
                b.ScaleMantissa(mantissaScale, i, ai);

                ulong carrier = 0;
                for (int j = 0; j < 2 * Size; j++)
                {
                    int k = 2 * Size - 1 - j;
                    ulong m0 = mantissaAcc[k];
                    ulong m1 = mantissaScale[k];
                    mantissaAcc[k] = unchecked(m0 + m1 + carrier);
                    carrier = CheckCarrier(m0, m1) | CheckCarrier(unchecked(m0 + m1), carrier);
                }
            }

            int bits = LeadingZeros(mantissaAcc[0]) - 2;
            ulong shiftCarrier = 0;
            for (int i = 0; i < 2 * Size; i++)
            {
                int k = 2 * Size - 1 - i;
                ulong a2 = mantissaAcc[k];
                mantissaAcc[k] = unchecked((a2 << bits) | shiftCarrier);
                shiftCarrier = unchecked(a2 >> (64 - bits));
            }

            var result = default(Googol);
            result._sign = a._sign ^ b._sign;
            result._exponent = a._exponent + b._exponent - (bits - 2);
            result.SetMantissa(mantissaAcc.Slice(0, Size));
            return result;
        }

        private readonly ulong GetMantissaWord(int index) => index switch
        {
            0 => _m0,
            1 => _m1,
            2 => _m2,
            _ => _m3,
        };

        private void SetMantissa(ReadOnlySpan<ulong> mantissa)
        {
            _m0 = mantissa[0];
            _m1 = mantissa[1];
            _m2 = mantissa[2];
            _m3 = mantissa[3];
        }

        private readonly void CopySignedMantissa(Span<ulong> mantissa)
        {
            mantissa[0] = _m0;
            mantissa[1] = _m1;
            mantissa[2] = _m2;
            mantissa[3] = _m3;
            if (_sign != 0)
            {
                NegateMantissa(mantissa);
            }
        }

        // dst is an 8-word buffer; this writes dst[baseIndex .. baseIndex + Size], matching the upstream
        // pointer-offset call `A.ScaleMantissa(&mantissaScale[i], a)` into an array sized 2 * Size.
        private readonly void ScaleMantissa(Span<ulong> dst, int baseIndex, ulong scale)
        {
            ulong carrier = 0;
            for (int i = Size - 1; i >= 0; i--)
            {
                ulong word = GetMantissaWord(i);
                if (word != 0)
                {
                    ExtendedMultiply(scale, word, out ulong high, out ulong low);
                    ulong acc = unchecked(low + carrier);
                    carrier = CheckCarrier(low, carrier);
                    carrier = unchecked(carrier + high);
                    dst[baseIndex + i + 1] = acc;
                }
                else
                {
                    dst[baseIndex + i + 1] = carrier;
                    carrier = 0;
                }
            }

            dst[baseIndex] = carrier;
        }

        private static void NegateMantissa(Span<ulong> mantissa)
        {
            ulong carrier = 1;
            for (int i = Size - 1; i >= 0; i--)
            {
                ulong a = unchecked(~mantissa[i] + carrier);
                if (a != 0)
                {
                    carrier = 0;
                }

                mantissa[i] = a;
            }
        }

        private static int NormalizeMantissa(Span<ulong> mantissa)
        {
            int bits;
            if (unchecked((long)(mantissa[0] * 2)) < 0)
            {
                bits = 1;
                ShiftRightMantissa(mantissa, 1);
            }
            else
            {
                bits = 0;
                while (mantissa[0] == 0 && bits > -64 * Size)
                {
                    bits -= 64;
                    for (int i = 1; i < Size; i++)
                    {
                        mantissa[i - 1] = mantissa[i];
                    }

                    mantissa[Size - 1] = 0;
                }

                if (bits > -64 * Size)
                {
                    int n = LeadingZeros(mantissa[0]) - 2;
                    if (n > 0)
                    {
                        ulong carrier = 0;
                        for (int i = Size - 1; i >= 0; i--)
                        {
                            ulong a = mantissa[i];
                            mantissa[i] = unchecked((a << n) | carrier);
                            carrier = unchecked(a >> (64 - n));
                        }

                        bits -= n;
                    }
                    else if (n < 0)
                    {
                        ulong carrier = 0;
                        int shift = -n;
                        for (int i = 0; i < Size; i++)
                        {
                            ulong a = mantissa[i];
                            mantissa[i] = unchecked((a >> shift) | carrier);
                            carrier = unchecked(a << (64 - shift));
                        }

                        bits -= n;
                    }
                }
            }

            return bits;
        }

        private static void ShiftRightMantissa(Span<ulong> mantissa, int bits)
        {
            ulong carrier = unchecked((long)mantissa[0]) < 0 ? ulong.MaxValue : 0UL;

            while (bits >= 64)
            {
                for (int i = Size - 2; i >= 0; i--)
                {
                    mantissa[i + 1] = mantissa[i];
                }

                mantissa[0] = carrier;
                bits -= 64;
            }

            if (bits > 0)
            {
                carrier = unchecked(carrier << (64 - bits));
                for (int i = 0; i < Size; i++)
                {
                    ulong a = mantissa[i];
                    mantissa[i] = unchecked((a >> bits) | carrier);
                    carrier = unchecked(a << (64 - bits));
                }
            }
        }

        private static ulong CheckCarrier(ulong a, ulong b) => unchecked(ulong.MaxValue - b) < a ? 1UL : 0UL;

        private static int LeadingZeros(ulong a)
        {
            int n = 0;
            CountBit(ref a, ref n, 0xffffffff00000000UL, 32);
            CountBit(ref a, ref n, 0xffff0000ffff0000UL, 16);
            CountBit(ref a, ref n, 0xff00ff00ff00ff00UL, 8);
            CountBit(ref a, ref n, 0xf0f0f0f0f0f0f0f0UL, 4);
            CountBit(ref a, ref n, 0xccccccccccccccccUL, 2);
            CountBit(ref a, ref n, 0xaaaaaaaaaaaaaaaaUL, 1);
            return n;

            static void CountBit(ref ulong value, ref int count, ulong mask, int add)
            {
                ulong test = value & mask;
                count += test != 0 ? 0 : add;
                value = test != 0 ? test : value & ~mask;
            }
        }

        private static void ExtendedMultiply(ulong a, ulong b, out ulong high, out ulong low)
        {
            ulong bLow = b & 0xffffffffUL;
            ulong bHigh = b >> 32;
            ulong aLow = a & 0xffffffffUL;
            ulong aHigh = a >> 32;

            ulong l = unchecked(bLow * aLow);

            ulong c1 = unchecked(bHigh * aLow);
            ulong c2 = unchecked(bLow * aHigh);
            ulong m = unchecked(c1 + c2);
            ulong carrier = unchecked(CheckCarrier(c1, c2) << 32);

            ulong h = unchecked(bHigh * aHigh + carrier);

            ulong ml = unchecked(m << 32);
            ulong ll = unchecked(l + ml);
            ulong mh = unchecked((m >> 32) + CheckCarrier(l, ml));
            ulong hh = unchecked(h + mh);

            low = ll;
            high = hh;
        }

        /// <summary>Magnitude in [0.5, 1.0) such that <paramref name="value"/> == the result * 2^exponent. <paramref name="value"/> must be &gt;= 0.</summary>
        private static double Frexp(double value, out int exponent)
        {
            if (value == 0.0)
            {
                exponent = 0;
                return 0.0;
            }

            long bits = BitConverter.DoubleToInt64Bits(value);
            int biasedExponent = (int)((bits >> 52) & 0x7FFL);
            long mantissaBits = bits & 0xFFFFFFFFFFFFFL;

            if (biasedExponent == 0)
            {
                // Subnormal: scale up by an exact power of two and re-derive from the normalized result.
                double scaled = value * 18446744073709551616.0; // 2^64
                bits = BitConverter.DoubleToInt64Bits(scaled);
                biasedExponent = (int)((bits >> 52) & 0x7FFL);
                mantissaBits = bits & 0xFFFFFFFFFFFFFL;
                exponent = biasedExponent - 1022 - 64;
            }
            else
            {
                exponent = biasedExponent - 1022;
            }

            long resultBits = (1022L << 52) | mantissaBits;
            return BitConverter.Int64BitsToDouble(resultBits);
        }

        /// <summary>value * 2^exponent, exact (no transcendental call), for exponent magnitudes far beyond a normal double's range.</summary>
        private static double Ldexp(double value, int exponent)
        {
            if (value == 0.0 || exponent == 0)
            {
                return value;
            }

            while (exponent > 1000)
            {
                value *= Pow2(1000);
                exponent -= 1000;
            }

            while (exponent < -1000)
            {
                value *= Pow2(-1000);
                exponent += 1000;
            }

            return value * Pow2(exponent);
        }

        /// <summary>Builds 2^exponent directly from its IEEE-754 bit pattern; exponent must keep the biased exponent field in range (|exponent| up to ~1000 is safe).</summary>
        private static double Pow2(int exponent) => BitConverter.Int64BitsToDouble((long)(1023 + exponent) << 52);
    }
}
