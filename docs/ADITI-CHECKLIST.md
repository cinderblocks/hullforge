# Manual test checklist: Second Life beta grid (Aditi)

For the owner to run by hand. Nothing in this repository logs in or
uploads. Uploads on Aditi cost test L$, which the beta grid provides.

Preparation

- [ ] Official Second Life viewer (Havok build) and one open-source build
      with the V-HACD back end (current Firestorm or Alchemy) installed and
      logged in to Aditi on the same account.
- [ ] A LibreMetaverse-based uploader (Radegast once integrated, or a small
      console program) built against the HullForge packages under test.
- [ ] Test models exported as Collada and glTF from the HullForge fixture
      generators (`hullforge export-fixtures`, M10) plus at least one real
      model: box, torus, L-bracket, hollow cylinder, two disjoint boxes,
      open hemisphere, 65k-vertex sphere.
- [ ] A sandbox region on Aditi where you can rez and inspect objects.

For each model, record a row: model, uploader, Analyze settings, hull
count, total hull vertices, upload fee, server `physics_cost` from the fee
quote, in-world physics weight, physics shape type after rez, and notes.

Base hull only (no Analyze)

- [ ] Upload with LibreMetaverse + HullForge base hull. Rez. Set physics
      shape type to Convex Hull. Enable Develop > Render Metadata > Physics
      Shapes. The displayed hull should wrap the model with no gaps.
- [ ] Upload the same model with the official viewer, no Analyze. Compare
      the rendered hulls and the physics weight in the object editor.
- [ ] Walk an avatar against both; both should block the same way.

Decomposition, open-source viewer parity

- [ ] In Firestorm or Alchemy, Physics tab, Step 1 pick the same LOD the
      HullForge run used, Step 2 Fill Mode Flood, Resolution Normal,
      Hulls per Mesh 8, Vertices per hull 32, Error tolerance 1. Analyze.
      Note hull count and vertex total from the results panel.
- [ ] Run HullForge `Analyze` with the matching `AnalyzeOptions`. Hull
      count should be equal; vertex totals within a few percent.
- [ ] Upload both. Rez both. Physics shape type must read Prim. Render
      physics shapes; the hull sets should look the same.
- [ ] Compare server `physics_cost` from both fee quotes and the physics
      weight in-world. Record the difference.
- [ ] Repeat with Fill Mode Raycast on the open hemisphere and Surface Only
      on the hollow cylinder.

Decomposition versus the official (Havok) viewer

- [ ] Official viewer: Analyze with Method Solid, Quality Preview, Smooth
      default, no Close Holes. Then Simplify with Retain 50 percent. Note
      hulls and vertices.
- [ ] HullForge: `AnalyzeOptions.FromHavokStyle(Solid, Preview, false)`
      then `Simplify(RetainPercent 0.5)`. Note hulls and vertices.
- [ ] Upload both, rez, compare physics shapes visually and the physics
      weight. Differences are expected; record them so the mapping table in
      DESIGN.md section 4 can be tuned.
- [ ] Repeat with Method Wrap plus Close Holes on the open hemisphere.

Limits and rejection behaviour

- [ ] Upload a decomposition with exactly 256 hulls (HullForge can force
      `MaxHulls` 256 on the 65k sphere). Expect acceptance. Confirm the
      rezzed object's physics shape renders all hulls.
- [ ] Upload a hull of exactly 256 vertices (`HullList` byte 0). Expect
      acceptance and a correct shape (not a 0-point hull).
- [ ] With the limits validation deliberately bypassed in a test build,
      try 257 hulls and a 257-vertex hull. Record whether the simulator
      rejects the upload, truncates, or accepts. This settles the
      "assumed" item in STATUS.md.
- [ ] Upload a model whose hull would be flat (thin plate) and confirm the
      domain-expansion path produces a usable thin box in-world.

Multi-object uploads

- [ ] Upload a two-prim linkset where each prim has its own decomposition.
      After rez, each child's physics shape should match its own hulls
      (not the root's), and each should read shape type Prim.
- [ ] Upload a linkset where one prim has hulls and the other only a base
      hull; confirm shape types Prim and Convex Hull respectively.

Round trip

- [ ] Download the uploaded asset with LibreMetaverse (`AssetMesh`), decode
      `physics_convex` with `PhysicsConvexCodec.Decode` and with
      `MeshFoundry.MeshSubMeshAsConvexHulls`, and compare to what was sent
      in quantized space. Zero differences expected.

Sign-off

- [ ] Table filled in for every model and both viewers.
- [ ] Any simulator rejection message captured verbatim and filed in
      STATUS.md.
