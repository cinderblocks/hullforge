using NUnit.Framework;

namespace HullForge.LibreMetaverse.Tests
{
    [TestFixture]
    public class AnalyzeOptionsTests
    {
        [TestCase(HavokMethod.Solid, FillMode.FloodFill)]
        [TestCase(HavokMethod.Surface, FillMode.SurfaceOnly)]
        [TestCase(HavokMethod.Wrap, FillMode.Raycast)]
        public void Method_maps_to_the_documented_fill_mode(HavokMethod method, FillMode expected)
        {
            var options = AnalyzeOptions.FromHavokStyle(method, HavokQuality.Preview, closeHoles: false);
            Assert.That(options.FillMode, Is.EqualTo(expected));
        }

        [Test]
        public void Close_holes_forces_raycast_fill_regardless_of_method()
        {
            var options = AnalyzeOptions.FromHavokStyle(HavokMethod.Solid, HavokQuality.Preview, closeHoles: true);
            Assert.That(options.FillMode, Is.EqualTo(FillMode.Raycast));
        }

        [TestCase(HavokQuality.Preview, VoxelResolution.Low)]
        [TestCase(HavokQuality.High, VoxelResolution.High)]
        public void Quality_maps_to_the_documented_resolution(HavokQuality quality, VoxelResolution expected)
        {
            var options = AnalyzeOptions.FromHavokStyle(HavokMethod.Solid, quality, closeHoles: false);
            Assert.That(options.Resolution, Is.EqualTo(expected));
        }
    }
}
