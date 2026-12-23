[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# asset-tool (Spine Part Splitter)

这是一款将从 Muse Dash（喵斯快跑）等 Unity 游戏中提取的 **Spine 纹理（PNG）按部件切分成单独 PNG** 的桌面工具。
它可以处理角色和音符（场景）图集，并能对整个文件夹进行批量处理。
使用 Avalonia UI + SkiaSharp 开发。

## 功能

### 按图集（.atlas）拆分
- 读取 libgdx/Spine 的 `.atlas` 文本格式。也支持 `.atlas.txt`（AssetStudio 的提取文件）。
  - 旧格式：`xy` / `size` / `orig` / `offset` / `index`
  - 新格式：`bounds` / `offsets`
  - 行的区分遵循 libgdx 的方式：含有 `:` 的是属性，没有的是区域名称。因此即使存在自定义字段，也不会产生虚假的区域。
- 将旋转过的区域（`rotate: true` / `90` / `180` / `270`）按像素精确地还原。
- 打开图集时，会在附近的文件夹中查找页面 PNG 并自动打开。即使文件分散在 `TextAsset\` 和 `Texture2D\` 这样的不同文件夹中也能找到。
- **去除挤进重叠区域的相邻部件（默认）** — 请参阅下文的[清理方式](#清理方式)。
- **恢复被裁掉的留白（可选）**：利用 `orig`/`offset` 恢复打包时被裁掉的透明留白，以原始尺寸保存。在 Spine 中重新打包时很有用。
- **基于颜色的抠图（旧版，可选）**：仅在图集与 PNG 彼此不匹配时使用的辅助功能。在正常的图集上可能会擦除部件的一部分，因此默认关闭。

### 文件夹批量处理
- 查找所选文件夹下的所有 `.atlas` / `.atlas.txt`，自动与页面 PNG 配对并进行拆分。
  - 先查看图集所在的文件夹，如果没有，则选择路径最相近的 PNG。
  - 例：`TextAsset\1_rampage\skin1` 会与 `Texture2D\1_rampage\skin1` 配对。
- 多页图集也能一次处理完。
- 输出位置：`<输出>\<以输入为基准的图集文件夹>\<图集名>\<区域>.png`
  - 由于沿用原有的文件夹位置，同名图集（skin1/skin2）也不会混在一起。
- 图集中未使用的 PNG（例：Muse Dash 的 `0102_*` 长条纹理）会原样复制（可选）。
- 支持进度显示、取消、日志界面和日志文件（`_split_log.txt`）。
- 查找带有默认皮肤以外皮肤的 `.skel`（Spine 3.8），并在日志中发出警告。如果躯干等部位只存在于某个皮肤中，在 Spine 中选择该皮肤之前看起来是空的。在 MCP 结果中以 `skinSkeletons`/`skinNotice` 显示。
- 即使某个图集出错，也只会记录下来并继续处理下一个图集。
- 即使输出文件夹位于输入文件夹之内，也不会再次处理输出文件。如果输入和输出是同一个文件夹，则不会开始处理。

- **展开文件夹（可选）**：去掉图集原来所在的文件夹，保存为 `<输出>\<图集名>\<区域>.png`。这是与 Spine 图片文件夹导入所读取的 `TextAsset` 相同的结构。同名图集会附加 `_2`、`_3`，图集中未使用的 PNG 会汇总到 `_unused_pngs\` 中。MCP 的 `extract_and_split` 默认使用此结构。
- **存在两个以上同名纹理时**：AssetStudio 会把重名的纹理都保存为 `名称_#编号.png`，但它们可能是不同的图像（例：白色剪影和粉色发光版本），仅凭文件无法判断哪一个才是与图集对应的那张。哪一个获得原始名称在每次提取时也会变化，因此以前每次运行的结果都会不同。现在会按内容哈希排序并**全部拆分**：第一个保存到 `名称\`，其余保存到 `名称_v2\`、`名称_v3\`，并在日志中提示。仅名称相同但尺寸与图集不符的纹理属于不同的图像，会被排除。在 Muse Dash 的 29 个资源包中，两者都会被保存的图集有 19 个。

### 通过 PNG 自动检测拆分
- 将非透明像素（Alpha 10 及以上）按 8 方向相连形成的块切分为一个部件。
- 忽略小于 4 像素的小点。

### 导出
- 只将勾选的部件保存为 PNG。可以直接在列表中修改名称。
- 文件命名方式（也适用于批量处理）：
  - 保留文件夹结构：`0103/images_air/fx` → `0103\images_air\fx.png`（默认，用于 Spine 重新打包）
  - 用 `_` 连接文件夹：`0103_images_air_fx.png`
  - 仅保留最后的名称：`fx.png`
- 名称重复时附加 `_2`、`_3`。也会清理不可用的字符、`..` 以及保留名（`CON` 等）。
- 覆盖现有文件时，会在状态栏中提示覆盖了多少个文件。

### 其他
- 可以把 `.atlas`、PNG 或文件夹拖到窗口上打开。拖入文件夹时会进入批量处理。
- 以 straight-alpha 原样读写 PNG，因此连几乎透明的像素的颜色也能无损保留。
- 预览和缩略图下方铺有棋盘格背景，白色 fx 线条和深色阴影都能看清。
- 繁重的任务在后台运行，因此界面不会卡住。错误会显示在状态栏中，而不会关闭程序。

## 清理方式

用 Spine 的**多边形打包**生成的图集（Muse Dash 角色图集）中，区域矩形之间会相互重叠。
因此如果按矩形裁切，就会混入相邻部件的碎片。
音符/场景图集大多不会重叠。

`AtlasOverlapResolver` 不看颜色，**仅凭图集坐标**来确定每个像素所属的区域。

1. 只属于一个矩形的不透明像素归该区域所有。以此为起点，通过相邻的不透明像素只在自身矩形内向外扩展。
2. 无法从任何地方到达的块（例如完全位于大头发矩形内部的小部件）会分配给能完整包含该块的最小矩形所对应的区域。
3. 半透明的边缘像素跟随相邻不透明像素的归属。相邻部件之间有时会通过几个 Alpha 小于 32 的微弱 AA 像素相连，因此归属优先由不透明像素决定。

区域互不重叠的图集不会做任何改动。
以下是用 Muse Dash 音符和角色图集的 484 个区域验证的结果。
- 447 个与原始裁切在像素级别上完全相同。
- 其余的只去掉了挤进来的相邻部件碎片。
- 没有任何区域会整个消失。如果清理后某个区域会完全变空，则使用未清理的原图并记录到日志中（可能会沾上少量相邻部件的碎片）。

以前基于颜色的抠图会把透明的角落误认为“黑色背景”。因此会把音符的 `shadow`（深色椭圆）这类部件整个擦掉。现在已修正为只使用不透明的角落作为基准色，但默认仍处于关闭状态。

## 从 AI 调用（MCP 服务器）

同样的逻辑也可以作为 [MCP](https://modelcontextprotocol.io) 服务器（`AssetTool.Mcp`）使用，因此 Claude 等 AI 可以将其作为工具直接调用。
它通过 stdio 运行，并已注册在仓库根目录的 `.mcp.json` 中。启动脚本（`scripts/run-mcp.cmd`）每次启动服务器时都会先进行构建，因此修改代码后只需重启 Claude Code 即可应用最新代码。

| 工具 | 功能 |
| --- | --- |
| `list_atlas_regions` | 读取 `.atlas` 并显示页面和区域列表（不写入任何内容）。 |
| `split_atlas_folder` | 将文件夹中的所有图集拆分为部件 PNG（与文件夹批量处理相同）。 |
| `split_png_by_alpha` | 将一张没有图集的 PNG 按 Alpha 块拆分。 |
| `extract_unity_bundles` | 使用 AssetStudioMod CLI 从 Unity 资源包中提取 Texture2D 和 TextAsset（每个资源包一个子文件夹）。 |
| `extract_and_split` | 一次完成从资源包提取到部件拆分的全部流程。为每个资源包创建 `파츠\`（部件：按图集名称分组的部件）、`스프라이트\`（精灵图：没有图集的单张图片，如长条、联动皮肤音符、击打点、背景等）、`원본\`（原始文件：`.atlas`、`.skel`、页面 PNG）文件夹。 |
| `repack_parts` | 将部件 PNG 文件夹重新打包为 Spine/libgdx 图集（`.atlas` + 页面 PNG）。 |
| `spine_contact_sheet` | 使用 Spine 编辑器 CLI 渲染 `.skel` 的所有动画，生成联系表（每个动画一行，每帧标注时间）。 |
| `spine_render_batch` | 一次渲染多个场景的骨骼（默认：音符 05~08、10~17 的 `_air`/`_road`，`standby` 的第一帧）。在透明背景下只裁出内容，保存为 `<输出>\<场景>\<骨骼>.png`。浮在空中的敌人的阴影会落在下方数百 px 处，因此距离较远的扁平阴影块会被排除在裁切之外（敌人正下方的阴影会保留）。 |
| `spine_export_animations` | 将一个骨骼（Boss 等）的所有动画导出为透明 PNG 帧和每个动画的精灵表（宽度不超过 8192px 的网格）。同一动画的帧会裁成相同尺寸并彼此对齐。在 `animations.json` 中写入帧数、fps、帧尺寸和精灵表的列/行。带有皮肤的骨骼（Boss 0301 的躯干只存在于 `hexie`（和谐版）和 `origin`（原版）皮肤中）会按皮肤分到 `<输出>\<皮肤>\` 文件夹中，并同时生成用于快速浏览的灰色 `preview_NN.png`。 |
| `spine_render_frames` | 将从精灵表中选出的帧（`standby@0.50=cover`）渲染为最终 PNG，并保存为 `recipe.json`。也可以根据配方重新渲染。 |

资源包提取会调用 [AssetStudioMod](https://github.com/aelurum/AssetStudio) CLI。请通过环境变量 `ASSETSTUDIO_CLI`（`.mcp.json` 中的 `env`）或工具的 `cliPath`
指定 `AssetStudioModCLI.exe` 的路径。

### 重新打包（`repack_parts`）

修改部件后若要在 Spine/libgdx 运行时中再次使用，就需要图集。本工具无需外部程序即可直接打包（MaxRects，不旋转）。

- 区域名称是以部件文件夹为基准的相对路径。如果传入用 `keep_folders` 拆分的文件夹，就会恢复为原来的名称（`0103/images_air/fx`）。
- 透明留白会被裁掉并通过 `orig`/`offset` 记录（与 Spine 打包器的方式相同）。如果拆分时开启了“恢复被裁掉的留白”，就会恢复为原始尺寸。
- 页面默认最大 2048，以 2 的幂尺寸生成，超出部分会接续到 `名称2.png`。部件之间的间距默认为 2px。
- 验证：将 Muse Dash 的 125 个图集（4681 个部件）拆分 → 重新打包 → 再次拆分后进行比较，可见像素 100% 相同。
- 局限：由于不使用旋转和多边形打包，页面可能比原始图集更大（可以用 `powerOfTwo=false` 缩小）。不会改动骨骼（`.skel`）。

### 将 Boss 和音符输出为完整图片（`spine_contact_sheet` → `spine_render_frames`）

以前需要在 Spine 编辑器中打开 skel、设置部件路径、在动画标签页中移动标记来截取帧，现在改由 CLI 完成。需要**已授权的 Spine 编辑器（Pro，3.8.x）**，如果不在默认路径，请通过环境变量 `SPINE_CLI` 或 `spineCliPath` 指定 `Spine.com` 的位置。

1. 用 `spine_contact_sheet` 生成 `outputDir\sheets\sheet_NN.png`。每一行是一个动画，每一帧上都标有 `时间 #编号`。画布会裁切到动画实际绘制的区域显示。所有帧也会保存在 `frames\` 中。
2. 查看精灵表并选择帧，以 `frames: ["standby@0.50=cover", ...]`（动画@秒=文件名）的形式传给 `spine_render_frames`。结果保存在 `picked\<名称>.png`，选择内容保存在 `recipe.json` 中。
3. 若要以其他尺寸重新导出相同的选择，只需提供 `recipePath` 和 `exportScalePercent`。

- **导入缩放 0.5（默认，可更改）**：Muse Dash 的部件 PNG 只有骨骼制作时尺寸的一半，按 1 倍导入时碎片看起来是散开的。按 0.5 导入才能得到在编辑器中看到的组装后的形状（Boss `0101` 的 `standby` 为 307×430）。
- 部件路径会自动使用 `<资源包>\원본\X.skel` 旁边的 `<资源包>\파츠\X`。如果不同，请提供 `partsDir`。skel 文件头中没有图片路径，CLI 也无法指定，因此内部会先将 skel → 项目 → JSON 转换一次以填入 `images` 路径，然后再重新导入。该项目保存在 `outputDir\_spine\` 中，相同输入会重复使用（首次运行约 1 分钟，之后 20~30 秒）。
- **公用图集**：场景敌人（`0105_air` 等）没有自己的图集，而是位于 `파츠\s01_atlas\0105\...` 这样的场景公用文件夹中。部件路径的自动查找会优先选择该文件夹。
- **批量渲染（`spine_render_batch`）**：将使用同一部件文件夹的骨骼合并到一个项目中，一个场景约 2 分钟即可处理完（缩短了以前每个骨骼各需 1 分钟的耗时）。通过 `scenes: "1-10,12"`、`skeletonPattern`（正则表达式）、`animation`、`time` 进行选择。没有对应动画的骨骼（例：用于 Boss 登场的 `0107`、`0115`）会列在 `missingAnimation` 中。敌人的颜色分为 `_air` 蓝色、`_road` 粉色（以 0113 为准）。
- **皮肤**：有些骨骼（如 `0914`）的躯干不在默认皮肤中，而只存在于 `origin`/`xiemei`（场景 09）、`Miku`/`RinLen`（场景 10）这类皮肤中。直接导出只会得到阴影。由于项目中留有其他皮肤时 Spine 的 PNG 导出只会绘制默认皮肤的附件，`skins: "all"`（默认）会为每个皮肤创建只包含“默认皮肤 + 该皮肤”的副本，并保存为 `<骨骼>__<皮肤>.png`。只有当默认皮肤已经拥有所有插槽时，才会同时生成 `<骨骼>.png`。如果残留有以前运行生成的默认文件，会通过 `stalePlainFiles` 提示。
- **选择帧（`pick: "largest"`）**：默认为 `animation` 在 `time` 时的单帧。音符 06~08 的 `standby` 循环以扭曲的姿势开始，15 号音符没有 `standby`，部分音符在 0 秒时角色还未出现。`largest` 会在 `candidateAnimations`（默认 `stand`/`standby*`）的采样帧中选择绘制像素最多的一帧；如果没有候选，则从除 `out_*` 以外各动画的最后一帧中选择。选中的帧会以 `名称 = 动画@秒` 的形式出现在结果的 `chosenFrames` 中。`_air` 和 `_road`（同一皮肤之间）会配对使用相同的动画进行选择。这是因为两个骨骼虽然拥有同名动画，但长度和时机不同（例：`0916` 的 `in_up_22` 在 air 中为 1.27 秒，在 road 中为 1.63 秒），分开选择会截取到不同的瞬间，动作看起来也会不同。
- **内存**：在一个项目中放入约 50 个骨骼会导致 Spine 堆（8GB）溢出，因此包括皮肤副本在内，以约 18 个为单位分批处理。
- 同一动画的帧会以相同的画布尺寸（最大区域）输出。这与从编辑器中导出时相同。
- 如果缺少部件，`warnings` 中会出现 "not found"（例：`0103_air` 使用了 `0103/images_road/smoke`，但该图集中没有）。

## 构建 / 运行

环境要求：[.NET 10 SDK](https://dotnet.microsoft.com/download)

```bash
dotnet run --project "asset tool/asset tool.csproj"
```

在 Visual Studio 中打开 `asset tool.slnx` 即可。

## 结构

| 文件 | 作用 |
| --- | --- |
| `asset tool/` | Avalonia 桌面应用（界面、`PartItem`） |
| `AssetTool.Mcp/` | MCP 服务器（供 AI 使用的工具） |
| `AssetTool.Core/` | 以下全部逻辑（应用和 MCP 共用） |
| `MainWindow.axaml(.cs)` | 界面和按钮行为 |
| `SpineRenderer.cs` / `SpineRecipe.cs` / `ContactSheet.cs` | Spine 编辑器 CLI 渲染、帧选择配方、联系表 |
| `AtlasParser.cs` | `.atlas` 解析器 |
| `AtlasPacker.cs` | 将部件重新打包为图集（MaxRects）并写出 `.atlas` 文本 |
| `AtlasExtractor.cs` | 从单个页面裁切区域、旋转、清理、恢复留白 |
| `AtlasOverlapResolver.cs` | 基于图集坐标的重叠清理 |
| `BatchProcessor.cs` | 文件夹批量处理 |
| `PagePngLocator.cs` | 查找图集页面 PNG |
| `ExportNamer.cs` | 整理导出文件名并处理重复 |
| `RgbaImage.cs` | 无损 RGBA 像素缓冲区（解码/编码/裁切/旋转） |
| `BackgroundCutout.cs` | 基于颜色的抠图 / 去除小块（旧版，可选） |
| `PartSplitter.cs` | 基于 Alpha 块的自动拆分 |
| `PartItem.cs` | 部件列表项 |

## 已知局限

- 单文件模式只拆分与当前打开的 PNG 相匹配的一个页面。多页请使用文件夹批量处理。
- 只位于重叠区域内的小块会被分配给“最小矩形”，因此偶尔可能归属错误。
- 基于颜色的“去除小块”也可能擦除瞳孔、高光这类颜色差异很大的内部细节。
