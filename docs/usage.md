# Godot Waterways Usage Guide

English | [中文](usage.zh.md)

### Installation

**Option A: Git submodule (recommended)**

From the root of your Godot 4.8 .NET project:

```bash
git submodule add -b main https://github.com/bakneko/godot-waterways.git addons/godot-waterways
git submodule update --remote addons/godot-waterways
```

The Godot .NET SDK compiles every `.cs` file under the project directory, so no `.csproj` edit is needed.

**Option B: Copy the directory**

Copy this repository (without `.git`) into `addons/<any-folder-name>/` in your project, then run `godot --path . --import` once (editor or CLI) to generate import caches.

**Enable the plugin**

Open **Project → Project Settings → Plugins** and enable **Godot Waterways**. The plugin registers the `RiverManager` and `RiverFloatSystem` custom node types and shows the River toolbar when a `RiverManager` is selected. You can also leave the plugin disabled and attach the scripts manually.

### Quick Start with RiverManager

1. Add a `RiverManager` node to your 3D scene.
2. In the inspector, edit `Curve` (a Bezier `Curve3D`) and `PointWidths` (half-width per control point, default `[1, 1]`).
3. Tune `ShapeStepLengthDivs`, `ShapeStepWidthDivs`, and `ShapeSmoothness` for mesh subdivision and corner smoothing.

> Input invariant note on direct script/API calls: the Inspector ranges above remain unchanged, but for values assigned directly from scripts code (`steps` / `stepLengthDivs` / `stepWidthDivs <= 0`), the mesh generator entry normalizes them to at least `1` so UV/UV2 dimensions never divide by zero; non-finite `ShapeSmoothness` (such as `NaN` or infinity) falls back to default `0.5` during generation. Valid positive inputs are generated identically to before.
4. With the `RiverManager` selected, use the River toolbar above the 3D viewport:
   - Select mode: drag center points, Bezier handles, and width handles;
   - Add mode: click on the curve or near an endpoint to add a point;
   - Remove mode: click a control point to remove it.
5. Use the `River` menu:
   - `Generate MeshInstance3D Sibling`: duplicate the current river mesh as a standalone `MeshInstance3D`;
   - `Re-center River (Clears Undo)`: move the curve center to the node origin and clear that node's undo history;
   - `Fit Curve to Terrain3D`: snap curve point Y values to the Terrain3D surface (undoable).

### Curve Constraints, River Parameters, and Material

**Curve constraints**

The constraint dropdown on the toolbar provides:

| Option | Shortcut | Description |
|---|---|---|
| No Constraints | Press the current constraint shortcut again | Free movement |
| Snap to Colliders | `S` | Snap to physics collider surfaces |
| Axis X / Y / Z | `X` / `Y` / `Z` | Constrain to the matching world axis |
| Plane YZ / XZ / XY | `Shift+X` / `Shift+Y` / `Shift+Z` | Constrain to the matching plane |

Enable `Local Mode` or press `T` to apply constraints along the river node's local axes.

**Main parameters**

| Node | Property | Default | Description |
|---|---|---|---|
| `RiverManager` | `Curve` | Two-point line | River centerline (`Curve3D`) |
| `RiverManager` | `PointWidths` | `[1, 1]` | Half-width per control point |
| `RiverManager` | `ShapeStepLengthDivs` | `3` | Subdivisions along the river length (1–8) |
| `RiverManager` | `ShapeStepWidthDivs` | `5` | Subdivisions across the river width (1–8) |
| `RiverManager` | `ShapeSmoothness` | `0.5` | Corner smoothing (0.1–5.0) |
| `RiverManager` | `ShaderSettings` | Default water material | River material resource (`RiverShaderSettings`) |
| `RiverManager` | `Terrain3DPath` | Empty | Optional Terrain3D node path |
| `RiverManager` | `Terrain3DSurfaceOffset` | `0.05` | Extra height when snapping to Terrain3D |

**Material**

`RiverManager.ShaderSettings` controls the river surface material:

- `MatShaderType` can be `Water` (built-in `shaders/river.gdshader`), `None` (empty material), or `Custom` (custom shader).
- For a slow stream, enable **Material → Flow → Calm Creek** on a Water resource or call `river.ShaderSettings.Material.SetShaderParameter("flow_calm_creek", true)`. It starts disabled. The preset multiplies UV tiling and playback speed by 0.55. In quiet areas it scales normal strength by 0.32 and uses a 0.12 detail weight. Steep slopes and flow-map foam masks restore local turbulence. Switching it off restores the original settings.
- `LodLod0Distance` is depth along the camera axis, in metres. The second normal layer and its foam modulation fade over the last 30% of this range (35–50 m by default). Set `foam_amount` to zero to disable foam.
- Run `powershell -ExecutionPolicy Bypass -File tools/run_example.ps1 -Scene example/water_detail_check.tscn -QuitAfter 120` with a rendering device. The GPU test prints `WATERWAYS_DETAIL_PASS` after checking both camera projections.
- Built-in shader parameters are grouped automatically in the inspector by prefix: `albedo_`, `emission_`, `transparency_`, `normal_`, `flow_`, `foam_`, and `custom_`.
- Parameters whose names contain `curve` are shown as easing curves; `mat4` parameters whose names contain `color` are shown as gradients.
- A custom shader can follow the same prefix rules to appear in the matching inspector groups.

### Water Flow Queries

Add a `RiverFloatSystem` child under `RiverManager`. It builds a water surface collider after the river mesh updates (default physics layer 256) and exposes:

```csharp
var floatSystem = GetNode<RiverFloatSystem>("RiverManager/RiverFloatSystem");
float height = floatSystem.GetWaterHeight(worldPosition);        // returns DefaultHeight when no water is hit
Vector3 flow = floatSystem.GetWaterFlowDirection(worldPosition); // normalized global flow direction
```

| Property | Default | Description |
|---|---|---|
| `MaxDepth` | `25` | Maximum depth probed downward for the water surface |
| `DefaultHeight` | `0` | Value returned when no water surface is hit |
| `FlowBakeInterval` | `0.25` | Bake interval for nearest-point flow lookups; smaller is more accurate |
| `FloatLayer` | `256` | 3D physics layer used by the water surface collider |

`GetWaterFlowDirection` returns the normalized approximate tangent direction (in global space) at the centerline point nearest to the query:

- The query does not test whether the position is inside the water collider, so points off the river can still return a direction. Combine it with `GetWaterHeight` or a physics query when an in-water check is required.
- Nearest-point lookup, curve length and tangent sampling all use the same curve baked with `FlowBakeInterval`. Changing `FlowBakeInterval` at runtime takes effect after the next river mesh refresh (`MeshUpdated`).
- The current implementation assumes an open curve with non-zero length and no consecutive duplicate points. Leave a small gap at the seam for closed loops; non-uniform scaling yields an approximate direction.

`example/river_example.tscn` demonstrates floating cubes drifting with the flow and water height queries; press Space or Enter (`ui_select`) to spawn a new cube upstream.

### Terrain3D Integration

Terrain3D is an **optional** integration. The plugin does not bundle or depend on its GDExtension and still compiles and runs when Terrain3D is absent.

- Set `Terrain3DPath` on `RiverManager` to a Terrain3D node; when empty, the first Terrain3D node in the edited/current scene is used.
- Call `RiverManager.SnapCurveToTerrain3D()` or use `Fit Curve to Terrain3D` from the `River` menu to set each curve point's Y to the Terrain3D surface height at that XZ plus `Terrain3DSurfaceOffset`.
- The return value is the number of points updated; points outside loaded regions or on holes stay unchanged and a warning is printed.
- This only aligns the water surface; it does not sculpt the terrain.

### FAQ and Troubleshooting

- **The custom nodes are missing from "Add Node"**: make sure the plugin is enabled in Project Settings and that the C# project has been built once.
- **Nodes do not update after script changes**: run `dotnet build`, then reopen the editor or reload the project.
- **The river surface is invisible or the material looks wrong**: check that `ShaderSettings.MatShaderType` is `Water` or a valid `Custom` shader, and that `Curve` has at least two points.
- **`RiverFloatSystem` queries always return `DefaultHeight`**: make sure it is a direct child of `RiverManager`, wait at least one physics frame after mesh updates, and query within the river's horizontal extent.
- **Terrain3D snapping returns 0**: make sure a Terrain3D node exists or `Terrain3DPath` points to the right node, and that the curve points lie inside loaded regions.
- **Undo history was cleared**: `Re-center River (Clears Undo)` intentionally clears the node's UndoRedo history.
- **Headless example run**: `powershell -ExecutionPolicy Bypass -File tools/run_example.ps1 -Headless -Scene example/smoke_test.tscn -QuitAfter 120` prints `WATERWAYS_SMOKE_PASS` on success.
