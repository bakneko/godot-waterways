# Godot Waterways

<p align="center"><img src="icons/logo.svg" width="96" height="96" alt="Godot Waterways"></p>

English | [中文](README.zh.md)

A self-contained Godot 4.8 Mono (C#) river plugin: generate river meshes with flow UVs from Bezier curves, query water height and flow direction, and optionally snap to Terrain3D.

The repository root is the plugin directory (it contains `plugin.cfg` and has no `project.godot` or `.csproj`), so it can be mounted directly as a Git submodule in any Godot 4.8 .NET project.

## Features

- **Bezier river curves**: edit the centerline and per-point widths on `RiverManager` to generate river meshes with flow UVs.
- **Built-in water shader**: `shaders/river.gdshader` supports reflection/refraction, flow maps, foam, and LOD, with parameters grouped automatically in the inspector.
- **Water queries**: `RiverFloatSystem` builds a water surface collider and exposes `GetWaterHeight` and `GetWaterFlowDirection`.
- **Optional Terrain3D snapping**: accesses Terrain3D dynamically through `ClassDB` with no compile-time dependency; works normally when Terrain3D is absent.
- **Self-contained examples**: run `example/river_example.tscn` directly, or use `example/smoke_test.tscn` as a headless smoke test.
- **Bilingual UI**: editor toolbar, menus, tooltips, and warnings switch between Chinese and English based on the active locale.

See [docs/usage.md](docs/usage.md) for full documentation.

## Installation

**Option A: Git submodule (recommended)**

From the root of your Godot 4.8 .NET project:

```bash
git submodule add -b main https://github.com/bakneko/godot-waterways.git addons/godot-waterways
```

Update the plugin:

```bash
git submodule update --remote addons/godot-waterways
```

**Option B: Copy the directory**

Copy this repository (without `.git`) into `addons/<any-folder-name>/` in your project, then run `godot --path . --import` once to generate import caches.

Enable the plugin in **Project → Project Settings → Plugins** by checking **Godot Waterways**.

## Quick Start

1. Add a `RiverManager` node to a 3D scene.
2. Edit `Curve` and `PointWidths` in the inspector, and tune `ShapeStepLengthDivs`, `ShapeStepWidthDivs`, and `ShapeSmoothness` as needed.
3. With `RiverManager` selected, use the River toolbar above the 3D viewport to add/remove control points, drag handles, or enable constraints (`S` snap to colliders, `X/Y/Z` axes, `Shift+X/Y/Z` planes, `T` local mode).
4. The `River` menu can generate a standalone `MeshInstance3D`, re-center the river, or fit the curve to Terrain3D.
5. For water queries, add a `RiverFloatSystem` child under `RiverManager`:

```csharp
var floatSystem = GetNode<RiverFloatSystem>("RiverManager/RiverFloatSystem");
float height = floatSystem.GetWaterHeight(worldPosition);        // returns DefaultHeight when no water is hit
Vector3 flow = floatSystem.GetWaterFlowDirection(worldPosition); // normalized global flow direction
```

## Nodes and Parameters

| Node / Resource | Property | Default | Description |
|---|---|---|---|
| `RiverManager` | `Curve` | Two-point line | River centerline (`Curve3D`) |
| `RiverManager` | `PointWidths` | `[1, 1]` | Half-width per control point |
| `RiverManager` | `ShapeStepLengthDivs` | `3` | Subdivisions along the river length (1–8) |
| `RiverManager` | `ShapeStepWidthDivs` | `5` | Subdivisions across the river width (1–8) |
| `RiverManager` | `ShapeSmoothness` | `0.5` | Corner smoothing (0.1–5.0) |
| `RiverManager` | `ShaderSettings` | Default water material | River material resource (`RiverShaderSettings`) |
| `RiverManager` | `Terrain3DPath` | Empty | Optional Terrain3D node path |
| `RiverManager` | `Terrain3DSurfaceOffset` | `0.05` | Extra height when snapping to Terrain3D |
| `RiverFloatSystem` | `MaxDepth` | `25` | Maximum depth probed downward for water |
| `RiverFloatSystem` | `DefaultHeight` | `0` | Value returned when no water is hit |
| `RiverFloatSystem` | `FlowBakeInterval` | `0.25` | Bake interval for nearest-point flow lookups; smaller is more accurate |
| `RiverFloatSystem` | `FloatLayer` | `256` | Physics layer used by the water collider |

`GetWaterFlowDirection` queries only the nearest centerline point and does not test water collision; changing `FlowBakeInterval` at runtime takes effect after the next mesh refresh. See [docs/usage.md](docs/usage.md#water-flow-queries) for closed-seam, duplicate-point, and non-uniform-scaling limitations.

Materials are managed by `RiverManager.ShaderSettings`: `MatShaderType` can be `Water` (built-in), `None`, or `Custom`, and shader parameters are grouped automatically by the `albedo_`, `emission_`, `transparency_`, `normal_`, `flow_`, `foam_`, and `custom_` prefixes.

## Running the Examples

Run in an isolated temporary host project (does not pollute the plugin directory):

```powershell
powershell -ExecutionPolicy Bypass -File tools/run_example.ps1
# Headless smoke test:
powershell -ExecutionPolicy Bypass -File tools/run_example.ps1 -Headless -Scene example/smoke_test.tscn -QuitAfter 120
```

Or run directly after mounting the plugin in a host project:

```bash
dotnet build
godot --path . res://addons/godot-waterways/example/river_example.tscn
godot --headless --path . res://addons/godot-waterways/example/smoke_test.tscn
```

In the example scene, press Space/Enter (`ui_select`) to spawn a floating cube upstream; the smoke test prints `WATERWAYS_SMOKE_PASS` on success.

## Directory Structure

```
plugin.cfg                   Plugin manifest
WaterwaysPlugin.cs           Editor plugin entry: registers node types and the River toolbar
common/                      Shared data, path resolution, and bilingual text helper
river/                       RiverManager, mesh generation, and RiverFloatSystem
ui/                          River toolbar, gizmo, and interaction state
util/                        Curve, mesh, shader, and Terrain3D helpers
shaders/river.gdshader       Default river surface shader
textures/                    Normal, foam, and flow noise textures
icons/                       Node and toolbar icons, plugin logo
example/                     Example scenes and headless smoke test
docs/usage.md                Full usage guide (English)
tools/run_example.ps1        Runs examples in an isolated temporary host project
```

## License

MIT License, see [LICENSE](LICENSE) (includes third-party notices for this project, upstream Waterways, waterways-net, and the optional Terrain3D integration).
