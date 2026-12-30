using System;
using NUnit.Framework;

namespace HullForge.Tests
{
    [TestFixture]
    public class DecompositionOptionsTests
    {
        [Test]
        public void Default_passes_validation()
        {
            Assert.DoesNotThrow(() => DecompositionOptions.Default.Validate());
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void MaxHulls_below_one_throws(int value)
        {
            var options = DecompositionOptions.Default with { MaxHulls = value };
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
            Assert.That(ex!.ParamName, Is.EqualTo(nameof(DecompositionOptions.MaxHulls)));
        }

        [TestCase(0)]
        [TestCase(3)]
        public void MaxVerticesPerHull_below_four_throws(int value)
        {
            var options = DecompositionOptions.Default with { MaxVerticesPerHull = value };
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
            Assert.That(ex!.ParamName, Is.EqualTo(nameof(DecompositionOptions.MaxVerticesPerHull)));
        }

        [Test]
        public void Negative_resolution_throws()
        {
            var options = DecompositionOptions.Default with { Resolution = 0 };
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
            Assert.That(ex!.ParamName, Is.EqualTo(nameof(DecompositionOptions.Resolution)));
        }

        [Test]
        public void Negative_max_degree_of_parallelism_throws()
        {
            var options = DecompositionOptions.Default with { MaxDegreeOfParallelism = -1 };
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
            Assert.That(ex!.ParamName, Is.EqualTo(nameof(DecompositionOptions.MaxDegreeOfParallelism)));
        }
    }
}
