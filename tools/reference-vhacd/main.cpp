// Dumps a native V-HACD 4.1 decomposition of one OBJ fixture to a JSON golden, for comparison against
// HullForge's own port (DESIGN.md section 7.3). Not a general-purpose VHACD front end - see README.md
// for what it deliberately does not expose and why.
#define ENABLE_VHACD_IMPLEMENTATION 1
#include "VHACD.h"

#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

using namespace VHACD;

namespace
{
    struct ObjMesh
    {
        std::vector<Vertex> vertices;
        std::vector<Triangle> triangles;
    };

    // Reads exactly the OBJ subset ObjMesh.Write (tests/HullForge.Reference) produces: "v x y z" and
    // triangular "f i1 i2 i3" lines, 1-based indices, nothing else.
    bool LoadObj(const std::string& path, ObjMesh& mesh)
    {
        std::ifstream in(path);
        if (!in)
        {
            return false;
        }

        std::string line;
        while (std::getline(in, line))
        {
            if (line.empty() || line[0] == '#')
            {
                continue;
            }

            std::istringstream iss(line);
            std::string tag;
            iss >> tag;

            if (tag == "v")
            {
                double x, y, z;
                iss >> x >> y >> z;
                mesh.vertices.emplace_back(x, y, z);
            }
            else if (tag == "f")
            {
                std::string t0, t1, t2;
                iss >> t0 >> t1 >> t2;
                auto parseIndex = [](const std::string& s) -> uint32_t
                {
                    size_t slash = s.find('/');
                    std::string digits = slash == std::string::npos ? s : s.substr(0, slash);
                    return static_cast<uint32_t>(std::stoul(digits)) - 1;
                };
                mesh.triangles.emplace_back(parseIndex(t0), parseIndex(t1), parseIndex(t2));
            }
        }

        return true;
    }

    const char* FillModeName(FillMode mode)
    {
        switch (mode)
        {
            case FillMode::FLOOD_FILL: return "FloodFill";
            case FillMode::SURFACE_ONLY: return "SurfaceOnly";
            case FillMode::RAYCAST_FILL: return "Raycast";
        }
        return "FloodFill";
    }

    std::string FixtureNameFromPath(const std::string& path)
    {
        size_t slash = path.find_last_of("/\\");
        std::string file = slash == std::string::npos ? path : path.substr(slash + 1);
        size_t dot = file.find_last_of('.');
        return dot == std::string::npos ? file : file.substr(0, dot);
    }
}

int main(int argc, char** argv)
{
    if (argc < 3)
    {
        std::fprintf(stderr,
                      "Usage: reference-vhacd <fixture.obj> <golden.json> [-r resolution] [-e minVolumeErrorPercent] "
                      "[-d maxRecursionDepth] [-s shrinkWrap true/false] [-f flood|surface|raycast] "
                      "[-v maxVerticesPerHull] [-l minEdgeLength] [-p findBestPlane true/false] [-m maxConvexHulls]\n");
        return 1;
    }

    const std::string inputPath = argv[1];
    const std::string outputPath = argv[2];

    ObjMesh mesh;
    if (!LoadObj(inputPath, mesh))
    {
        std::fprintf(stderr, "Failed to load '%s'.\n", inputPath.c_str());
        return 1;
    }

    IVHACD::Parameters params;
    params.m_asyncACD = false; // DESIGN.md's M5 is explicitly single-threaded; M7 covers threading.
    // Unmerged by default (no -m given): this is what DESIGN.md section 10's M5 entry checks against
    // ("hull count before merge equals the golden"). M6 adds -m to let a golden also record the
    // MERGED result for a given cap, dumped alongside a second, always-unmerged pass's hull count
    // (see below) so a merged golden still states its own honest pre-merge baseline.
    params.m_maxConvexHulls = 0xFFFFFFFFu;

    for (int i = 3; i + 1 < argc; i += 2)
    {
        std::string opt = argv[i];
        std::string val = argv[i + 1];
        if (opt == "-r") params.m_resolution = static_cast<uint32_t>(std::stoul(val));
        else if (opt == "-e") params.m_minimumVolumePercentErrorAllowed = std::stod(val);
        else if (opt == "-d") params.m_maxRecursionDepth = static_cast<uint32_t>(std::stoul(val));
        else if (opt == "-s") params.m_shrinkWrap = (val == "true");
        else if (opt == "-f")
        {
            if (val == "flood") params.m_fillMode = FillMode::FLOOD_FILL;
            else if (val == "surface") params.m_fillMode = FillMode::SURFACE_ONLY;
            else if (val == "raycast") params.m_fillMode = FillMode::RAYCAST_FILL;
        }
        else if (opt == "-v") params.m_maxNumVerticesPerCH = static_cast<uint32_t>(std::stoul(val));
        else if (opt == "-l") params.m_minEdgeLength = static_cast<uint32_t>(std::stoul(val));
        else if (opt == "-p") params.m_findBestPlane = (val == "true");
        else if (opt == "-m") params.m_maxConvexHulls = static_cast<uint32_t>(std::stoul(val));
        else
        {
            std::fprintf(stderr, "Unknown option '%s'.\n", opt.c_str());
            return 1;
        }
    }

    bool merging = params.m_maxConvexHulls != 0xFFFFFFFFu;

    std::vector<double> flatPoints;
    flatPoints.reserve(mesh.vertices.size() * 3);
    for (const Vertex& v : mesh.vertices)
    {
        flatPoints.push_back(v.mX);
        flatPoints.push_back(v.mY);
        flatPoints.push_back(v.mZ);
    }

    std::vector<uint32_t> flatIndices;
    flatIndices.reserve(mesh.triangles.size() * 3);
    for (const Triangle& t : mesh.triangles)
    {
        flatIndices.push_back(t.mI0);
        flatIndices.push_back(t.mI1);
        flatIndices.push_back(t.mI2);
    }

    IVHACD* iface = CreateVHACD();
    bool ok = iface->Compute(flatPoints.data(),
                              static_cast<uint32_t>(mesh.vertices.size()),
                              flatIndices.data(),
                              static_cast<uint32_t>(mesh.triangles.size()),
                              params);
    if (!ok)
    {
        std::fprintf(stderr, "VHACD::Compute failed or was canceled.\n");
        iface->Release();
        return 1;
    }

    FILE* out = std::fopen(outputPath.c_str(), "wb");
    if (!out)
    {
        std::fprintf(stderr, "Could not open '%s' for writing.\n", outputPath.c_str());
        iface->Release();
        return 1;
    }

    uint32_t hullCount = iface->GetNConvexHulls();

    // When merging, the public interface has already discarded the pre-merge hull set by the time
    // Compute() returns, so the only way to record an honest baseline is a second, always-unmerged
    // pass over the same input. Not needed (and not run) in the default, unmerged case: there,
    // `hullCount` above already IS the pre-merge count.
    uint32_t hullCountBeforeMerge = hullCount;
    if (merging)
    {
        IVHACD::Parameters unmergedParams = params;
        unmergedParams.m_maxConvexHulls = 0xFFFFFFFFu;

        IVHACD* baseline = CreateVHACD();
        bool baselineOk = baseline->Compute(flatPoints.data(),
                                            static_cast<uint32_t>(mesh.vertices.size()),
                                            flatIndices.data(),
                                            static_cast<uint32_t>(mesh.triangles.size()),
                                            unmergedParams);
        if (!baselineOk)
        {
            std::fprintf(stderr, "VHACD::Compute (unmerged baseline pass) failed or was canceled.\n");
            baseline->Release();
            iface->Release();
            return 1;
        }

        hullCountBeforeMerge = baseline->GetNConvexHulls();
        baseline->Release();
    }

    // Diagnostic only - never touches the JSON golden. Flags any hull whose output triangles include
    // a near-zero-area face, to check whether HullForge's own validation failures on a few Sphere/
    // HollowCylinder leaf hulls are a port defect or an inherent property of this algorithm's output.
    {
        uint32_t degenerateHulls = 0;
        for (uint32_t i = 0; i < hullCount; i++)
        {
            IVHACD::ConvexHull hull;
            iface->GetConvexHull(i, hull);
            for (const Triangle& t : hull.m_triangles)
            {
                VHACD::Vect3 a = hull.m_points[t.mI0];
                VHACD::Vect3 b = hull.m_points[t.mI1];
                VHACD::Vect3 c = hull.m_points[t.mI2];
                VHACD::Vect3 n = (b - a).Cross(c - a);
                double n2 = n.GetX() * n.GetX() + n.GetY() * n.GetY() + n.GetZ() * n.GetZ();
                if (n2 < 1e-12)
                {
                    std::fprintf(stderr, "degenerate: hull %u tri (%u,%u,%u) |n|^2=%.17g\n",
                                 i, t.mI0, t.mI1, t.mI2, n2);
                    degenerateHulls++;
                    break;
                }
            }
        }

        std::fprintf(stderr, "degenerate-face scan: %u / %u hulls flagged (threshold |n|^2<1e-12)\n", degenerateHulls, hullCount);
    }

    std::fprintf(out, "{\n");
    std::fprintf(out, "  \"fixture\": \"%s\",\n", FixtureNameFromPath(inputPath).c_str());
    std::fprintf(out, "  \"resolution\": %u,\n", params.m_resolution);
    std::fprintf(out, "  \"minVolumeErrorPercent\": %.17g,\n", params.m_minimumVolumePercentErrorAllowed);
    std::fprintf(out, "  \"maxRecursionDepth\": %u,\n", params.m_maxRecursionDepth);
    std::fprintf(out, "  \"shrinkWrap\": %s,\n", params.m_shrinkWrap ? "true" : "false");
    std::fprintf(out, "  \"fillMode\": \"%s\",\n", FillModeName(params.m_fillMode));
    std::fprintf(out, "  \"maxVerticesPerHull\": %u,\n", params.m_maxNumVerticesPerCH);
    std::fprintf(out, "  \"minEdgeLength\": %u,\n", params.m_minEdgeLength);
    std::fprintf(out, "  \"findBestPlane\": %s,\n", params.m_findBestPlane ? "true" : "false");
    std::fprintf(out, "  \"maxConvexHulls\": %u,\n", params.m_maxConvexHulls);
    std::fprintf(out, "  \"hullCountBeforeMerge\": %u,\n", hullCountBeforeMerge);
    std::fprintf(out, "  \"hullCount\": %u,\n", hullCount);
    std::fprintf(out, "  \"hulls\": [\n");
    for (uint32_t i = 0; i < hullCount; i++)
    {
        IVHACD::ConvexHull hull;
        iface->GetConvexHull(i, hull);
        std::fprintf(out, "    { \"vertexCount\": %zu, \"volume\": %.17g }%s\n",
                      hull.m_points.size(), hull.m_volume, (i + 1 < hullCount) ? "," : "");
    }
    std::fprintf(out, "  ]\n");
    std::fprintf(out, "}\n");
    std::fclose(out);

    iface->Release();
    std::printf("Wrote '%s': %u hulls.\n", outputPath.c_str(), hullCount);
    return 0;
}
