# Godot Waterways 使用文档

[English](usage.md) | 中文

### 安装

**方式 A：Git Submodule（推荐）**

在宿主 Godot 4.8 .NET 工程根目录执行：

```bash
git submodule add -b main https://github.com/bakneko/godot-waterways.git addons/godot-waterways
git submodule update --remote addons/godot-waterways
```

Godot .NET SDK 会自动编译工程目录下所有 `.cs`，无需手动修改 `.csproj`。

**方式 B：复制目录**

把本仓库内容复制到宿主工程的 `addons/任意目录名/` 下（删除 `.git`），然后在编辑器或命令行运行一次 `godot --path . --import` 生成导入缓存。

**启用插件**

打开「项目 → 项目设置 → 插件」，勾选 **Godot Waterways**。插件会注册 `RiverManager` 与 `RiverFloatSystem` 两个自定义节点类型，并在选中 `RiverManager` 时显示 River 工具条。插件也可以不启用，直接在场景中挂载脚本使用。

### River 节点快速开始

1. 在 3D 场景中新建 `RiverManager` 节点。
2. 在检查器中编辑 `Curve`（贝塞尔曲线）与 `PointWidths`（每个控制点对应的半宽，默认 `[1, 1]`）。
3. 调整 `ShapeStepLengthDivs`、`ShapeStepWidthDivs` 与 `ShapeSmoothness` 控制网格细分和转角平滑度。

> 直接脚本 / 代码赋参的入口不变量说明：上方 Inspector 滑块范围不变，但当通过脚本直接给 `ShapeStepLengthDivs` / `ShapeStepWidthDivs`（或是传入内部网格函数）赋 `<= 0` 的非正细分值时，网格生成入口处统一将其规范到至少 `1`，保证 UV、UV2 计算不除零；传入非有限 `ShapeSmoothness`（如 `NaN` 或无穷大）时计算阶段回退到默认值 `0.5`。合法有效输入生成的网格结果与原实现完全一致。
4. 选中 `RiverManager` 后使用 3D 视口上方的 River 工具条：
   - 选择模式：拖动中心点、贝塞尔控制点和宽度手柄；
   - 添加模式：在曲线上或端点附近点击添加控制点；
   - 移除模式：点击控制点将其删除。
5. 打开 `River` 菜单：
   - `生成 MeshInstance3D 兄弟节点`：把当前河面网格复制为独立 `MeshInstance3D`；
   - `重新居中河道（清空撤销历史）`：把曲线中心移到节点原点并清空该节点的撤销历史；
   - `贴合曲线到 Terrain3D`：把曲线点 Y 坐标贴合到 Terrain3D 表面（可撤销）。

### 曲线约束、河面参数与材质

**曲线约束**

工具条上的约束下拉框提供：

| 选项 | 快捷键 | 说明 |
|---|---|---|
| 无约束 | 再次按下当前约束快捷键 | 自由拖动 |
| 吸附到碰撞体 | `S` | 吸附到物理碰撞表面 |
| X / Y / Z 轴 | `X` / `Y` / `Z` | 约束到对应世界轴 |
| YZ / XZ / XY 平面 | `Shift+X` / `Shift+Y` / `Shift+Z` | 约束到对应平面 |

勾选 `局部模式` 或按 `T` 可让约束沿河道节点局部坐标轴生效。

**主要参数**

| 节点 | 属性 | 默认 | 说明 |
|---|---|---|---|
| `RiverManager` | `Curve` | 两点直线 | 河道中心线（`Curve3D`） |
| `RiverManager` | `PointWidths` | `[1, 1]` | 各控制点对应的河面半宽 |
| `RiverManager` | `ShapeStepLengthDivs` | `3` | 沿河长度方向细分（1–8） |
| `RiverManager` | `ShapeStepWidthDivs` | `5` | 沿河宽度方向细分（1–8） |
| `RiverManager` | `ShapeSmoothness` | `0.5` | 转角平滑程度（0.1–5.0） |
| `RiverManager` | `ShaderSettings` | 默认水面材质 | 河面材质资源（`RiverShaderSettings`） |
| `RiverManager` | `Terrain3DPath` | 空 | 可选 Terrain3D 节点路径 |
| `RiverManager` | `Terrain3DSurfaceOffset` | `0.05` | 贴合 Terrain3D 表面时的附加高度 |

**材质**

`RiverManager.ShaderSettings` 管理河面材质：

- `MatShaderType` 可选 `Water`（内置 `shaders/river.gdshader`）、`None`（空材质）或 `Custom`（自定义着色器）。
- 缓流溪面可在内置 Water 资源中勾选 **Material → Flow → Calm Creek**，或调用 `river.ShaderSettings.Material.SetShaderParameter("flow_calm_creek", true)`。该选项默认关闭。开启后，纹理平铺频率和播放速度变为原值的 0.55 倍。平缓水面的法线强度变为原值的 0.32 倍，细波权重为 0.12。陡坡和流图泡沫掩膜会恢复局部扰动。关闭后恢复原设置。
- `LodLod0Distance` 表示沿相机视轴的深度，单位为米。细波法线及其对泡沫的调制在最后 30% 的范围内淡出，默认从 35 米到 50 米。将 `foam_amount` 设为零可关闭泡沫。
- 使用带图形设备的 Godot 运行 `powershell -ExecutionPolicy Bypass -File tools/run_example.ps1 -Scene example/water_detail_check.tscn -QuitAfter 120`。两种相机投影下的 GPU 回归通过后会输出 `WATERWAYS_DETAIL_PASS`。
- 内置着色器的参数按前缀自动分组到检查器：`albedo_`、`emission_`、`transparency_`、`normal_`、`flow_`、`foam_`、`custom_`。
- 参数名包含 `curve` 时在检查器中显示为缓动曲线；名称包含 `color` 的 `mat4` 参数显示为渐变。
- 自定义着色器遵循相同的前缀规则即可自动出现在对应分组中。

### 水流查询

在 `RiverManager` 下添加 `RiverFloatSystem` 子节点。它会在河道网格更新后生成水面碰撞体（默认物理层 256），并提供：

```csharp
var floatSystem = GetNode<RiverFloatSystem>("RiverManager/RiverFloatSystem");
float height = floatSystem.GetWaterHeight(worldPosition);        // 未命中水面返回 DefaultHeight
Vector3 flow = floatSystem.GetWaterFlowDirection(worldPosition); // 归一化后的全局流向
```

| 属性 | 默认 | 说明 |
|---|---|---|
| `MaxDepth` | `25` | 向下探测水面的最大深度 |
| `DefaultHeight` | `0` | 未命中水面时的返回值 |
| `FlowBakeInterval` | `0.25` | 流向最近点查询的烘焙间隔，越小越精确 |
| `FloatLayer` | `256` | 水面碰撞体使用的 3D 物理层 |

`GetWaterFlowDirection` 返回距离查询点最近的中心线近似切线方向（全局空间归一化向量）：

- 该查询不检查查询点是否位于河面碰撞体内，岸外或未命中水面的位置仍可能返回方向；需要判断是否在水中时请结合 `GetWaterHeight` 或物理查询。
- 最近点、长度与切线采样统一使用 `FlowBakeInterval` 烘焙出的同一条曲线；运行时修改 `FlowBakeInterval` 后，需等待下一次河道网格刷新（`MeshUpdated`）才生效。
- 当前假设河道是长度非零的开放曲线，且没有连续重复控制点；闭合环请在接缝处留出小缺口，非均匀缩放下方向为近似值。

`example/river_example.tscn` 演示了漂浮方块随水流漂动与高度查询；按空格或回车（`ui_select`）会在上游生成新的漂浮方块。

### Terrain3D 对接

Terrain3D 为**可选**集成，插件不打包也不依赖其 GDExtension，未安装时照常编译运行。

- 在 `RiverManager` 上设置 `Terrain3DPath` 指向 Terrain3D 节点；留空时自动在当前/编辑场景中查找第一个 Terrain3D 节点。
- 调用 `RiverManager.SnapCurveToTerrain3D()` 或使用 `River` 菜单中的 `贴合曲线到 Terrain3D`，把每个曲线点的 Y 设为该处 Terrain3D 表面高度加上 `Terrain3DSurfaceOffset`。
- 返回值为实际更新的控制点数量；位于未加载区域或空洞上的点保持不变并输出警告。
- 该操作只对齐水面高度，不会雕刻地形。

### 常见问题与排错

- **插件节点在“添加节点”里找不到**：确认已在项目设置中启用插件，并完成一次 C# 编译。
- **修改脚本后节点不更新**：先执行 `dotnet build`，再重新打开编辑器或重新加载项目。
- **河面不可见或材质异常**：检查 `ShaderSettings.MatShaderType` 是否为 `Water` 或有效的 `Custom` 着色器，并确认 `Curve` 至少有两个点。
- **`RiverFloatSystem` 查询总是返回 `DefaultHeight`**：确认它是 `RiverManager` 的直接子节点、已等待至少一帧物理更新，并且查询点的水平位置位于河面范围内。
- **Terrain3D 贴合返回 0**：确认场景中存在 Terrain3D 节点或 `Terrain3DPath` 指向正确节点，且曲线点位于已加载区域。
- **撤销历史被清空**：`重新居中河道（清空撤销历史）` 会主动清空当前节点的 UndoRedo 历史，这是预期行为。
- **无头运行示例**：`powershell -ExecutionPolicy Bypass -File tools/run_example.ps1 -Headless -Scene example/smoke_test.tscn -QuitAfter 120`，成功时输出 `WATERWAYS_SMOKE_PASS`。
