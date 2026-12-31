## [Unreleased]

<!-- 后续 PR 请在此节下按日期/PR 编号追加条目，不要删除既有条目 -->

### Refactor / 内部重构

- `refactor`（分支 `refactor/curve-geometry-and-mesh-invariants`）：从最近河道段搜索中抽取共用的 `internal` 纯函数 `FindClosestParameterOnSegment`（32 步粗采样 + 15 次黄金分割），并在 `GenerateCurvePlaneMesh` 公开入口集中归一非正细分参数与有限性兜底；**保持正常输入下行为不变**（特征化哈希断言与逐像素零差异对比图证明）。/ Extracted an internal single-segment closest-parameter helper (`FindClosestParameterOnSegment`) and centralized mesh-entry subdivision and non-finite smoothness normalization; normal-input behavior is preserved (verified by characterization hashes and pixel-identical renders).

## 2026-12-31（第一轮维护）

- `fix` [#3](https://github.com/bakneko/godot-waterways/pull/3) 修正 `GenerateWidthValues` 采样分母与末端参数覆盖，使末端半宽精确等于 PointWidths 终值，并防御非正细分参数 NaN。合并 commit `d5f4c41`。
- `fix` [#4](https://github.com/bakneko/godot-waterways/pull/4) 修复非闭环河道 `GetClosestPosition` 命中虚假首尾闭合线段，统一命中位置与控制段归属，增加空/单点曲线守卫。合并 commit `459d275`。

## 上一轮维护（截至 2026-12-30）

- `fix` [#2](https://github.com/bakneko/godot-waterways/pull/2) 复制河道后隔离材质与网格资源。合并 commit `1601cdd`。
- `fix` [#1](https://github.com/bakneko/godot-waterways/pull/1) 修正弯道处水流方向查询偏差。合并 commit `670f027`。
