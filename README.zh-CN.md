# figma-graph

[English](README.md) / [简体中文](README.zh-CN.md)

在 C# 中处理 Figma 的路径、绘制属性、蒙版和特效，无需引用 Unity。几何模块负责生成网格，独立的 Node.js 编译器将指定节点的特效打包为 `LGPK` 文件。实际绘制由接入方完成。

## 编译样例并在 C# 中读取

使用 Node.js 22 或更高版本，安装 .NET SDK、.NET 8 运行时和目标包。在仓库根目录执行以下命令。[设计样例](Tools~/render-html/fixtures/rich.design.json) 包含节点 `22:3`。

```sh
node Tools~/render-html/tools/canon-to-lgpack.mjs Tools~/render-html/fixtures/rich.design.json sample.lgpk --root 22:3 --report sample.report.json
dotnet run --project Tools~/lgpack-e2e -- sample.lgpk
npm test
```

[C# 校验程序](Tools~/lgpack-e2e/Program.cs) 读取 `HOTB` 段，验证 `LGV1` 数据解码再编码后字节不变，并运行几何测试。成功时输出 `lgpack-e2e: PASS`。[测试](Tools~/render-html/tools/test-pack.test.mjs) 还会对同一输入编译两次，逐字节比较输出。

[编译器](Tools~/render-html/tools/canon-to-lgpack.mjs) 必须指定 `--root`。默认的 `effect-local` 保留所选节点的局部上下文。只需要特效值时使用 `--profile effect-values`。接入渲染器前，可在报告中查看所需能力。

## 接入运行时

Unity 2021.3 或更高版本可通过 [package.json](package.json) 添加本地包并引用 `FigmaGraph`。[程序集](FigmaGraph.asmdef) 不依赖引擎。脱离 Unity 时，可参照[测试工程](Tools~/figma-graph-test/figma-graph-test.csproj) 编译根目录下的 C# 文件。

```csharp
var bytes = System.IO.File.ReadAllBytes("sample.lgpk");
var graph = FigmaGraph.PackedGraph.FromContainer(bytes);
```

[PackedGraph](PackedGraph.cs) 也可通过 `FromHotPayload` 读取已提取的数据段。处理几何时可查阅[路径](Path.cs)、[矢量网格](VectorMesh.cs)或[矩形描边](RectStroke.cs)。[绘制属性](Paint.cs)、[蒙版](Mask.cs)、[特效边界](EffectBounds.cs)和[裁剪规则](EffectSemantics.cs)可独立使用。

脱离 Unity 检查设计稿时，[预览工具](Tools~/render-html/tools/render.mjs) 的 `--format` 可选 `md`、`svg`、`png` 或 `all`。输出 PNG 时需要 Chromium，可用 `CHROME_PATH` 指定可执行文件。
