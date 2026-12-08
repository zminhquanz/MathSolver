using MathSolver.Numerics;
using System.Globalization;
using System.Numerics;
using MathSolver.Models;
using MathSolver.Services.Core;

namespace MathSolver.Services;

internal static class TrigonometryDecimalMath
{
    private const decimal RadiansPerDegree = 0.0174532925199432957692369077m;
    private const decimal DegreesPerRadian = 57.295779513082320876798154814m;
    private const decimal Ln2 = 0.6931471805599453094172321215m;
    private static readonly BigInteger MaximumCoefficient = (BigInteger)decimal.MaxValue;

    // Generated from SinDegrees for 0° through 90°, with the same upper limit as the numeric ratio path.
    private static readonly decimal[] IntegerDegreeSines =
    [
        0m, // 0
        0.0174524064372835128194189785m, // 1
        0.0348994967025009716459951817m, // 2
        0.0523359562429438327221186296m, // 3
        0.0697564737441253007759588353m, // 4
        0.0871557427476581735580642709m, // 5
        0.1045284632676534713998341548m, // 6
        0.1218693434051474811128939193m, // 7
        0.1391731009600654441124966635m, // 8
        0.1564344650402308690101053196m, // 9
        0.173648177666930348851716627m, // 10
        0.1908089953765448124051404881m, // 11
        0.2079116908177593371017422846m, // 12
        0.2249510543438649980511072085m, // 13
        0.2419218955996677225604423743m, // 14
        0.2588190451025207623488988378m, // 15
        0.2756373558169991856499715748m, // 16
        0.2923717047227367280974686957m, // 17
        0.3090169943749474241022934176m, // 18
        0.3255681544571566687140089361m, // 19
        0.3420201433256687330440996148m, // 20
        0.3583679495453002734841377899m, // 21
        0.3746065934159120354149637749m, // 22
        0.3907311284892737550620845893m, // 23
        0.4067366430758002077539859908m, // 24
        0.4226182617406994361869784899m, // 25
        0.4383711467890774174527345409m, // 26
        0.4539904997395467915604083668m, // 27
        0.4694715627858907759594622887m, // 28
        0.484809620246337029075379623m, // 29
        0.5000000000000000000000000004m, // 30
        0.5150380749100542100816319367m, // 31
        0.5299192642332049540467811521m, // 32
        0.5446390350150270822240836925m, // 33
        0.5591929034707468301604281405m, // 34
        0.5735764363510460961080319133m, // 35
        0.587785252292473129168705955m, // 36
        0.6018150231520482799179770009m, // 37
        0.6156614753256582796688110932m, // 38
        0.6293203910498374527059024587m, // 39
        0.6427876096865393263226434104m, // 40
        0.6560590289905072847824959644m, // 41
        0.6691306063588582138262733313m, // 42
        0.6819983600624985004422257851m, // 43
        0.6946583704589972866564062999m, // 44
        0.7071067811865475244008443626m, // 45
        0.7193398003386511393560546751m, // 46
        0.7313537016191704832875436088m, // 47
        0.7431448254773942350146970493m, // 48
        0.7547095802227719979429842201m, // 49
        0.7660444431189780352023926511m, // 50
        0.7771459614569708799799377442m, // 51
        0.7880107536067219566939777883m, // 52
        0.7986355100472928462840008047m, // 53
        0.8090169943749474241022934178m, // 54
        0.8191520442889917896844883864m, // 55
        0.8290375725550416920063368419m, // 56
        0.8386705679454240296375909422m, // 57
        0.8480480961564259703861761792m, // 58
        0.8571673007021122874652179805m, // 59
        0.8660254037844386467637231711m, // 60
        0.8746197071393958002846369593m, // 61
        0.8829475928589269420321713606m, // 62
        0.891006524188367862359709572m, // 63
        0.8987940462991669927822956772m, // 64
        0.9063077870366499632425526572m, // 65
        0.9135454576426008955021275723m, // 66
        0.9205048534524403273968947237m, // 67
        0.9271838545667874008064744516m, // 68
        0.9335804264972017489900430636m, // 69
        0.9396926207859083840541092776m, // 70
        0.9455185755993168103481247079m, // 71
        0.9510565162951535721164393336m, // 72
        0.956304755963035481338650817m, // 73
        0.9612616959383188619164970488m, // 74
        0.9659258262890682867497432002m, // 75
        0.9702957262759964723063778743m, // 76
        0.9743700647852352285396944803m, // 77
        0.9781476007338056379285667481m, // 78
        0.9816271834476639534965049001m, // 79
        0.9848077530122080593667430249m, // 80
        0.9876883405951377261900402479m, // 81
        0.9902680687415703150837748676m, // 82
        0.9925461516413220349800615897m, // 83
        0.994521895368273336922691945m, // 84
        0.9961946980917455322950104026m, // 85
        0.9975640502598242476131626807m, // 86
        0.9986295347545738737844920584m, // 87
        0.9993908270190957300062434401m, // 88
        0.9998476951563912391570115587m, // 89
        1m, // 90
    ];

    internal static (decimal Sin, decimal Cos) GetIntegerDegreePair(int degrees) =>
        (IntegerDegreeSines[degrees], IntegerDegreeSines[90 - degrees]);

    internal static decimal SinDegrees(decimal degrees)
    {
        decimal radians = degrees * RadiansPerDegree;
        decimal square = radians * radians;
        decimal sum = radians, term = radians;
        for (int k = 2; term != 0; k += 2)
        {
            term = -term * square / (k * (k + 1));
            sum += term;
        }
        return sum;
    }

    internal static decimal AngleDegrees(decimal opposite, decimal adjacent) =>
        opposite <= adjacent ? AtanDegrees(opposite / adjacent) : 90m - AtanDegrees(adjacent / opposite);

    private static decimal AtanDegrees(decimal ratio)
    {
        // Shift the expansion point to 45° for ratios close to 1.
        decimal offset = 0m;
        if (ratio > 0.5m)
        {
            offset = 45m;
            ratio = (ratio - 1m) / (1m + ratio);
        }
        decimal square = ratio * ratio;
        decimal sum = ratio, term = ratio;
        for (int k = 3; term != 0; k += 2)
        {
            term = -term * square;
            sum += term / k;
        }
        return offset + sum * DegreesPerRadian;
    }

    internal static decimal Sqrt(ReducedFraction value)
    {
        if (value.Numerator.IsZero) return 0m;
        var (fraction, shift) = Normalize(value);
        decimal scaled = ToDecimal(fraction);
        if ((shift & 1) != 0)
        {
            scaled *= 2m;
            shift--;
        }
        decimal root = (scaled + 1m) / 2m;
        for (int i = 0; i < 16; i++)
        {
            decimal next = (root + scaled / root) / 2m;
            if (next == root) break;
            root = next;
        }
        return ScaleByPowerOfTwo(root, shift / 2);
    }

    internal static decimal Pow(ReducedFraction basis, ReducedFraction exponent)
    {
        var (fraction, shift) = Normalize(basis);
        // Normalize to [1, 2) so the logarithm's series argument is at most 1/3.
        decimal argument = ToDecimal(new(fraction.Numerator - fraction.Denominator,
            fraction.Numerator + fraction.Denominator));
        decimal square = argument * argument;
        decimal sum = argument, term = argument;
        for (int k = 3; term != 0; k += 2)
        {
            term *= square;
            sum += term / k;
        }
        decimal power = (2m * sum + shift * Ln2) * ToDecimal(exponent);
        if (power < -70m) return 0m;
        if (power > 70m) throw new OverflowException();

        int binaryExponent = (int)decimal.Floor(power / Ln2);
        decimal residual = power - binaryExponent * Ln2;
        sum = term = 1m;
        for (int k = 1; term != 0; k++)
        {
            term = term * residual / k;
            sum += term;
        }
        return ScaleByPowerOfTwo(sum, binaryExponent);
    }

    private static (ReducedFraction Fraction, int Shift) Normalize(ReducedFraction value)
    {
        BigInteger numerator = value.Numerator;
        BigInteger denominator = value.Denominator;
        int shift = (int)(numerator.GetBitLength() - denominator.GetBitLength());
        if (shift >= 0) denominator <<= shift;
        else numerator <<= -shift;
        if (numerator < denominator)
        {
            numerator <<= 1;
            shift--;
        }
        return (new(numerator, denominator), shift);
    }

    private static decimal ScaleByPowerOfTwo(decimal value, int shift)
    {
        var fraction = ToFraction(value);
        return shift >= 0
            ? ToDecimal(new(fraction.Numerator << shift, fraction.Denominator))
            : ToDecimal(new(fraction.Numerator, fraction.Denominator << -shift));
    }

    internal static ReducedFraction ToFraction(decimal value)
    {
        ArithmeticMeanEngine.GetDecimalParts(value, out var numerator, out int scale);
        return new(numerator, SmallDecimalPowers.Get(scale));
    }

    internal static decimal ToDecimal(ReducedFraction value)
    {
        BigInteger magnitude = BigInteger.Abs(value.Numerator);
        if (magnitude > MaximumCoefficient * value.Denominator) throw new OverflowException();

        BigInteger scaled = magnitude * SmallDecimalPowers.Get(28);
        for (int scale = 28; scale >= 0; scale--, scaled /= 10)
        {
            BigInteger coefficient = BigInteger.DivRem(scaled, value.Denominator, out var remainder);
            int midpoint = (remainder * 2).CompareTo(value.Denominator);
            if (midpoint > 0 || (midpoint == 0 && !coefficient.IsEven)) coefficient++;
            if (coefficient > MaximumCoefficient) continue;

            return new decimal(unchecked((int)(uint)(coefficient & uint.MaxValue)),
                unchecked((int)(uint)((coefficient >> 32) & uint.MaxValue)),
                unchecked((int)(uint)(coefficient >> 64)), value.Numerator.Sign < 0, (byte)scale);
        }
        throw new OverflowException();
    }

    internal static string FormatApproximation(ReducedFraction value, string format = "G27")
    {
        try
        {
            decimal number = ToDecimal(value);
            if (number != 0m || value.Numerator.IsZero)
                return number.ToString(format, CultureInfo.CurrentCulture);
        }
        catch (OverflowException) { }

        return value.ToString();
    }
}
