# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Repository and package scaffolding for `HullForge`, `HullForge.LibreMetaverse` and `HullForge.Cli`.
- Public API surface for the core decomposer, hull tools, mesh validation and the LibreMetaverse
  physics adapter, declared but not yet implemented.
- Mesh validation and repair (`MeshValidator.Validate`/`.Repair`): non-finite vertices, out-of-range
  indices, degenerate triangles, duplicate-vertex welding, boundary/non-manifold edge reporting, and
  flat-or-empty detection.
- `ConvexHull.Compute` and `TryValidate`: a managed port of V-HACD's Jerez convex hull builder, with
  a vertex cap, a distance tolerance, and an exact arbitrary-precision fallback for near-degenerate
  orientation tests.
