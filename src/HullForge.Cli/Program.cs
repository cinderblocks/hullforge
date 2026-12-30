using System;

namespace HullForge.Cli
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 0 || args[0] is "-h" or "--help")
            {
                Console.WriteLine("hullforge decompose <in.obj|in.gltf|in.glb> --out <hulls.obj|hulls.json> [options]");
                return 0;
            }

            Console.Error.WriteLine("The decompose command is implemented in milestone M10.");
            return 1;
        }
    }
}
