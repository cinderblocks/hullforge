using System;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Vhacd
{
    /// <summary>
    /// Direct checks of the ported 256-bit fixed-mantissa arithmetic. The exact orientation predicate
    /// that uses <see cref="Googol"/> only falls back to it for near-degenerate inputs, so a bug here
    /// could otherwise go unnoticed by the hull-level tests for a long time.
    /// </summary>
    [TestFixture]
    public class GoogolTests
    {
        private static readonly double[] RoundTripValues =
        {
            0.0, 1.0, -1.0, 0.5, -0.5, 3.14159265358979, 1.0e-300, 1.0e300, -1.0e300,
            1.0e-10, 123456789.987654321, double.Epsilon, -double.Epsilon,
        };

        [TestCaseSource(nameof(RoundTripValues))]
        public void Double_round_trips_through_construction(double value)
        {
            var g = new Googol(value);
            Assert.That((double)g, Is.EqualTo(value).Within(1e-12).Percent.Or.EqualTo(value));
        }

        [TestCase(2.0, 3.0)]
        [TestCase(-2.0, 3.0)]
        [TestCase(0.1, 0.2)]
        [TestCase(1.0e150, 1.0e150)]
        [TestCase(-7.5, 2.25)]
        public void Addition_matches_double_arithmetic(double a, double b)
        {
            var result = (double)(new Googol(a) + new Googol(b));
            Assert.That(result, Is.EqualTo(a + b).Within(1e-9).Percent.Or.EqualTo(a + b));
        }

        [TestCase(2.0, 3.0)]
        [TestCase(-2.0, 3.0)]
        [TestCase(0.1, 0.2)]
        [TestCase(5.0, 5.0)]
        public void Subtraction_matches_double_arithmetic(double a, double b)
        {
            var result = (double)(new Googol(a) - new Googol(b));
            Assert.That(result, Is.EqualTo(a - b).Within(1e-9).Percent.Or.EqualTo(a - b));
        }

        [TestCase(2.0, 3.0)]
        [TestCase(-2.0, 3.0)]
        [TestCase(0.1, 0.2)]
        [TestCase(1.0e100, 1.0e100)]
        [TestCase(1.0e-100, 1.0e100)]
        public void Multiplication_matches_double_arithmetic(double a, double b)
        {
            var result = (double)(new Googol(a) * new Googol(b));
            Assert.That(result, Is.EqualTo(a * b).Within(1e-9).Percent.Or.EqualTo(a * b));
        }

        [Test]
        public void Subtracting_a_sum_back_out_returns_the_original_value()
        {
            var a = new Googol(123.456);
            var b = new Googol(-78.9);
            var result = (double)(a + b - b);
            Assert.That(result, Is.EqualTo(123.456).Within(1e-9).Percent);
        }

        [Test]
        public void Zero_times_anything_is_zero()
        {
            Assert.That((double)(new Googol(0.0) * new Googol(42.0)), Is.EqualTo(0.0));
            Assert.That((double)(new Googol(42.0) * new Googol(0.0)), Is.EqualTo(0.0));
        }

        [Test]
        public void Random_well_conditioned_products_agree_with_double_arithmetic()
        {
            var rnd = new Random(12345);
            for (int i = 0; i < 500; i++)
            {
                double a = (rnd.NextDouble() - 0.5) * Math.Pow(10, rnd.Next(-20, 20));
                double b = (rnd.NextDouble() - 0.5) * Math.Pow(10, rnd.Next(-20, 20));

                double expected = a * b;
                double actual = (double)(new Googol(a) * new Googol(b));
                Assert.That(actual, Is.EqualTo(expected).Within(1e-9).Percent.Or.EqualTo(expected),
                    $"a={a}, b={b}");
            }
        }
    }
}
