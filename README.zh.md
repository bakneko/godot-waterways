# Godot Waterways

<p align="center"><img src="icons/logo.svg" width="96" height="96" alt="Godot Waterways"></p>

[English](README.md) | 中文

一个自包含的 Godot 4.8 Mono（C#）河道插件：用贝塞尔曲线生成带流向的河面网格，提供水面高度与流向查询，并可选对接 Terrain3D。

本仓库根目录即插件目录（含 `plugin.cfg`），不包含 `project.godot` 或 `.csproj`，可直接作为 Git Submodule 挂载到任意 Godot 4.8 .NET 工程。

## 功能概览

- **贝塞尔曲线河道**：通过 `RiverManager` 节点编辑中心线与各点宽度，自动生成带 UV 流向的河面网格。
- **内置水流着色器**：`shaders/river.gdshader` 支持反射/折射、流向贴图、泡沫与 LOD，参数自动分组到检查器。
- **水流查询**：`RiverFloatSystem` 生成水面碰撞体，提供 `GetWaterHeight` 与 `GetWaterFlowDirection`。
- **可选 Terrain3D 贴合**：通过 `ClassDB` 动态访问 Terrain3D，不产生编译期依赖；未安装时照常运行。
- **自包含示例**：`example/river_example.tscn` 可直接运行，`example/smoke_test.tscn` 提供无头冒烟测试。
- **中英文双语界面**：编辑器工具条、菜单、提示与警告根据当前语言环境自动切换。

详细说明见 [docs/usage.zh.md](docs/usage.zh.md)。

## 安装

**方式 A：Git Submodule（推荐）**

在宿主 Godot 4.8 .NET 工程根目录执行：

```bash
git submodule add -b main https://github.com/bakneko/godot-waterways.git addons/godot-waterways
```

更新插件：

```bash
git submodule update --remote addons/godot-waterways
```

**方式 B：复制目录**

将本仓库内容（去掉 `.git`）复制到宿主工程的 `addons/任意目录名/`，运行一次 `godot --path . --import` 生成导入缓存。

启用插件：打开「项目 → 项目设置 → 插件」，勾选 **Godot Waterways**。

## 快速开始

1. 在 3D 场景中新建 `RiverManager` 节点。
2. 在检查器中编辑 `Curve` 与 `PointWidths`，按需调整 `ShapeStepLengthDivs`、`ShapeStepWidthDivs`、`ShapeSmoothness`。
3. 选中 `RiverManager` 后，使用 3D 视口上方的 River 工具条增删控制点、拖动手柄或启用约束（`S` 吸附碰撞体，`X/Y/Z` 轴向，`Shift+X/Y/Z` 平面，`T` 局部模式）。
4. 在 `River` 菜单中可生成独立 `MeshInstance3D`、重新居中河道，或把曲线贴合到 Terrain3D。
5. 需要水流查询时，在 `RiverManager` 下添加 `RiverFloatSystem` 子节点：

```csharp
var floatSystem = GetNode<RiverFloatSystem>("RiverManager/RiverFloatSystem");
float height = floatSystem.GetWaterHeight(worldPosition);        // 未命中返回 DefaultHeight
Vector3 flow = floatSystem.GetWaterFlowDirection(worldPosition); // 归一化全局流向
```

## 节点与参数

| 节点 / 资源 | 属性 | 默认 | 说明 |
|---|---|---|---|
| `RiverManager` | `Curve` | 两点直线 | 河道中心线（`Curve3D`） |
| `RiverManager` | `PointWidths` | `[1, 1]` | 各控制点对应的河面半宽 |
| `RiverManager` | `ShapeStepLengthDivs` | `3` | 沿河长度方向细分（1–8） |
| `RiverManager` | `ShapeStepWidthDivs` | `5` | 沿河宽度方向细分（1–8） |
| `RiverManager` | `ShapeSmoothness` | `0.5` | 转角平滑程度（0.1–5.0） |
| `RiverManager` | `ShaderSettings` | 默认水面材质 | 河面材质资源（`RiverShaderSettings`） |
| `RiverManager` | `Terrain3DPath` | 空 | 可选 Terrain3D 节点路径 |
| `RiverManager` | `Terrain3DSurfaceOffset` | `0.05` | 贴合 Terrain3D 表面时附加的高度 |
| `RiverFloatSystem` | `MaxDepth` | `25` | 向下探测水面的最大深度 |
| `RiverFloatSystem` | `DefaultHeight` | `0` | 未命中水面时的返回值 |
| `RiverFloatSystem` | `FlowBakeInterval` | `0.25` | 流向最近点查询的烘焙间隔，越小越精确 |
| `RiverFloatSystem` | `FloatLayer` | `256` | 水面碰撞体使用的物理层 |

`GetWaterFlowDirection` 只按最近的中心线返回近似流向，不检查水面碰撞；运行时修改 `FlowBakeInterval` 需等待下一次网格刷新。闭合接缝、重复点与非均匀缩放等限制见 [docs/usage.zh.md](docs/usage.zh.md#水流查询)。

材质由 `RiverManager.ShaderSettings` 管理，`MatShaderType` 可选 `Water`（内置）、`None` 或 `Custom`；着色器参数按 `albedo_`、`emission_`、`transparency_`、`normal_`、`flow_`、`foam_`、`custom_` 前缀自动分组。

## 运行示例

在隔离的临时宿主工程中运行（不污染插件目录）：

```powershell
powershell -ExecutionPolicy Bypass -File tools/run_example.ps1
# 无头冒烟测试：
powershell -ExecutionPolicy Bypass -File tools/run_example.ps1 -Headless -Scene example/smoke_test.tscn -QuitAfter 120
```

或挂进宿主工程后直接运行：

```bash
dotnet build
godot --path . res://addons/godot-waterways/example/river_example.tscn
godot --headless --path . res://addons/godot-waterways/example/smoke_test.tscn
```

示例场景中按空格/回车（`ui_select`）会在上游生成漂浮方块；冒烟测试成功时输出 `WATERWAYS_SMOKE_PASS`。

## 目录结构

```
plugin.cfg                   插件清单
WaterwaysPlugin.cs           编辑器插件入口：注册节点类型与 River 工具条
common/                      共享数据、路径解析与双语文本辅助
river/                       RiverManager、网格生成与 RiverFloatSystem
ui/                          River 工具条、Gizmo 与交互状态
util/                        曲线、网格、着色器与 Terrain3D 辅助
shaders/river.gdshader       默认河面着色器
textures/                    法线、泡沫与流动噪声贴图
icons/                       节点与工具条图标、插件 logo
example/                     示例场景与无头冒烟测试
docs/usage.zh.md             完整使用文档（中文）
tools/run_example.ps1        在隔离临时宿主工程里运行示例
```

## 许可证

MIT License，见 [LICENSE](LICENSE)（包含本项目及上游 Waterways、waterways-net 与可选 Terrain3D 集成的第三方许可说明）。
