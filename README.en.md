[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# asset-tool (Spine Part Splitter)

A desktop tool that **cuts Spine textures (PNG) extracted from Unity games such as Muse Dash into per-part PNGs**.
It handles both character and note (scene) atlases, and can batch-process an entire folder at once.
Built with Avalonia UI + SkiaSharp.

## Features

### Splitting with an atlas (.atlas)
- Reads the libgdx/Spine `.atlas` text format. `.atlas.txt` is also supported (files extracted with AssetStudio).
  - Old format: `xy` / `size` / `orig` / `offset` / `index`
  - New format: `bounds` / `offsets`
  - Lines are classified the libgdx way: a line with `:` is a property, and a line without one is a region name. As a result, custom fields do not produce fake regions.
- Rotated regions (`rotate: true` / `90` / `180` / `270`) are rotated back exactly, pixel for pixel.
- When you open an atlas, its page PNG is found in nearby folders and opened automatically. It is found even when the files are split into separate folders such as `TextAsset\` and `Texture2D\`.
- **Removal of neighboring parts that intrude into overlapping regions (default)** — see [Cleanup method](#cleanup-method) below.
- **Restore trimmed whitespace (optional)**: Uses `orig`/`offset` to bring back the transparent margins trimmed during packing and saves parts at their original size. Useful when repacking in Spine.
- **Color-based background removal (legacy, optional)**: An auxiliary feature meant only for when the atlas and the PNG do not match each other. On a correct atlas it can erase parts of a part, so it is off by default.

### Folder batch processing
- Finds every `.atlas` / `.atlas.txt` under the selected folder, automatically pairs each with its page PNG, and splits it.
  - The atlas's own folder is checked first; otherwise the PNG with the most similar path is chosen.
  - Example: `TextAsset\1_rampage\skin1` is paired with `Texture2D\1_rampage\skin1`.
- Multi-page atlases are also processed in one go.
- Output location: `<output>\<atlas folder relative to input>\<atlas name>\<region>.png`
  - Because the folder location is mirrored, atlases with the same name (skin1/skin2) do not get mixed up.
- PNGs not used by any atlas (e.g. Muse Dash `0102_*` long note textures) are copied as is (optional).
- Supports progress display, cancellation, a log view, and a log file (`_split_log.txt`).
- Finds `.skel` files (Spine 3.8) that have skins other than the default skin and warns about them in the log. If a body part such as the torso exists only in a skin, it looks empty in Spine until you select that skin. In MCP results these appear as `skinSkeletons`/`skinNotice`.
- If an error occurs in one atlas, it is only logged and processing moves on to the next atlas.
- Even if the output folder is inside the input folder, the output is not processed again. If the input and output are the same folder, processing does not start.

- **Flatten folders (optional)**: Drops the atlas's original folder and saves to `<output>\<atlas name>\<region>.png`. This is a `TextAsset`-like structure that Spine's image folder import reads. Atlases with the same name get `_2`, `_3` appended, and PNGs not used by any atlas are gathered in `_unused_pngs\`. MCP `extract_and_split` uses this structure by default.
- **When there are two or more textures with the same name**: AssetStudio saves textures with clashing names as `name_#number.png`, keeping both. They can be different images (e.g. a white silhouette and a pink glow version), and the files alone cannot tell which one is the atlas's match. Which one gets the original name also changes with every extraction, so the result used to change from run to run. Now they are sorted by content hash and **all of them are split**: the first goes to `name\`, and the rest to `name_v2\`, `name_v3\`, with a notice in the log. Textures that only share the name but differ in size from the atlas are different images and are excluded. Among 29 Muse Dash bundles, 19 atlases end up with both saved.

### Splitting by automatic PNG detection
- Cuts each blob of non-transparent pixels (alpha 10 or higher) connected in 8 directions into one part.
- Small dots under 4 pixels are ignored.

### Export
- Saves only the checked parts as PNG. You can rename items directly in the list.
- File naming modes (also applied to batch processing):
  - Keep folder structure: `0103/images_air/fx` → `0103\images_air\fx.png` (default, for Spine repacking)
  - Join folders with `_`: `0103_images_air_fx.png`
  - Last name only: `fx.png`
- Name collisions get `_2`, `_3` appended. Invalid characters, `..`, and reserved names (`CON`, etc.) are also cleaned up.
- When existing files are overwritten, the status bar tells you how many were overwritten.

### Other
- You can open an `.atlas`, a PNG or a folder by dropping it onto the window. A folder starts batch processing.
- PNGs are read and written in straight alpha as is, so even the colors of nearly transparent pixels are preserved losslessly.
- A checkerboard background is drawn behind previews and thumbnails so that both white fx lines and dark shadows are visible.
- Heavy work runs in the background so the UI does not freeze. Errors are shown in the status bar without closing the program.

## Cleanup method

Atlases made with Spine's **polygon packing** (Muse Dash character atlases) have region rectangles that overlap one another.
So if you cut along the rectangles, pieces of neighboring parts get mixed in.
Note/scene atlases mostly do not overlap.

`AtlasOverlapResolver` decides the owning region of each pixel **from the atlas coordinates alone**, without looking at colors.

1. An opaque pixel that belongs to only one rectangle belongs to that region. Starting from there, the region grows through adjacent opaque pixels, but only within its own rectangle.
2. A blob not reached from anywhere (such as a small part sitting entirely inside a large hair rectangle) is given to the region with the smallest rectangle that fully contains the blob.
3. Semi-transparent edge pixels follow the owner of the adjacent opaque pixel. Neighboring parts are sometimes connected by a few faint AA pixels with alpha under 32, so ownership is decided by opaque pixels first.

Atlases whose regions do not overlap are not touched at all.
Results verified with 484 regions from Muse Dash note and character atlases:
- 447 are pixel-identical to the original crops.
- The rest lose only the intruding pieces of neighboring parts.
- No region disappears entirely. If cleanup would leave a region completely empty, the uncleaned original is used and this is logged (a few pieces of neighboring parts may remain).

The old color-based background removal mistook transparent corners for a "black background". As a result, it erased whole parts such as a note's `shadow` (a dark ellipse). It has now been fixed to use only opaque corners as the reference color, but it is still off by default.

## Calling from AI (MCP server)

The same logic is also available as an [MCP](https://modelcontextprotocol.io) server (`AssetTool.Mcp`), so an AI such as Claude can call it directly as a tool.
It runs over stdio and is registered in `.mcp.json` at the repository root. The launch script (`scripts/run-mcp.cmd`) builds first every time it starts the server, so after changing the code you only need to restart Claude Code to pick up the latest code.

| Tool | What it does |
| --- | --- |
| `list_atlas_regions` | Reads an `.atlas` and shows the list of pages and regions (writes nothing). |
| `split_atlas_folder` | Splits every atlas in a folder into part PNGs (same as folder batch processing). |
| `split_png_by_alpha` | Splits a single PNG without an atlas into alpha blobs. |
| `extract_unity_bundles` | Extracts Texture2D and TextAsset from Unity bundles with the AssetStudioMod CLI (one subfolder per bundle). |
| `extract_and_split` | Does everything from bundle extraction to part splitting in one go. For each bundle it creates the folders `파츠\` (parts: parts per atlas name), `스프라이트\` (sprites: standalone images without an atlas, such as long notes, collab skin notes, hit points, and backgrounds), and `원본\` (originals: `.atlas`, `.skel`, page PNGs). |
| `repack_parts` | Packs a folder of part PNGs back into a Spine/libgdx atlas (`.atlas` + page PNGs). |
| `spine_contact_sheet` | Renders every animation of a `.skel` with the Spine editor CLI into a contact sheet (one row per animation, with the time shown on each frame). |
| `spine_render_batch` | Renders skeletons from multiple scenes at once (default: `_air`/`_road` of notes 05–08 and 10–17, first frame of `standby`). Crops to the content on a transparent background and saves to `<output>\<scene>\<skeleton>.png`. For enemies floating in the air, the shadow falls hundreds of px below, so distant flat shadow blobs are excluded from the crop (shadows directly under the enemy are kept). |
| `spine_export_animations` | Exports every animation of one skeleton (a boss, etc.) as transparent PNG frames and a sprite sheet per animation (a grid no wider than 8192px). Frames of one animation are cropped to the same size so they line up. Frame count, fps, frame size, and sheet columns/rows are written to `animations.json`. Skeletons with skins (boss 0301 has its body only in the `hexie` (censored) and `origin` (original) skins) are split into a `<output>\<skin>\` folder per skin, and a gray `preview_NN.png` for skimming is created as well. |
| `spine_render_frames` | Renders the frames picked from the sheet (`standby@0.50=cover`) into final PNGs and saves them as `recipe.json`. You can also re-render from the recipe. |

Bundle extraction calls the [AssetStudioMod](https://github.com/aelurum/AssetStudio) CLI. Tell it the path to `AssetStudioModCLI.exe`
through the environment variable `ASSETSTUDIO_CLI` (`env` in `.mcp.json`) or the tool's `cliPath`.

### Repacking (`repack_parts`)

To use edited parts again in a Spine/libgdx runtime, you need an atlas. The tool packs it directly without any external program (MaxRects, no rotation).

- Region names are paths relative to the parts folder. If you pass a folder split with `keep_folders`, the original names (`0103/images_air/fx`) come back.
- Transparent margins are trimmed and recorded with `orig`/`offset` (same as the Spine packer). If you turn on "Restore trimmed whitespace" when splitting, parts return to their original size.
- Pages are made in power-of-two sizes up to 2048 by default, and overflow continues in `name2.png`. Padding between parts is 2px by default.
- Verification: 125 Muse Dash atlases (4681 parts) were split → repacked → split again and compared, and the visible pixels were 100% identical.
- Limitations: Because rotation and polygon packing are not used, pages can be larger than in the original atlas (this can be reduced with `powerOfTwo=false`). Skeletons (`.skel`) are not touched.

### Bosses and notes as single images (`spine_contact_sheet` → `spine_render_frames`)

This replaces, via the CLI, the manual work of opening a skel in the Spine editor, setting the parts path, and moving the marker in the animation tab to capture frames. It requires a **licensed Spine editor (Pro, 3.8.x)**; if it is not at the default path, point to `Spine.com` with the environment variable `SPINE_CLI` or `spineCliPath`.

1. Create `outputDir\sheets\sheet_NN.png` with `spine_contact_sheet`. Each row is one animation, and each frame is labeled `time #number`. The canvas is cropped to the area the animation actually draws. All frames are also kept in `frames\`.
2. Look at the sheet, pick frames, and pass them to `spine_render_frames` as `frames: ["standby@0.50=cover", ...]` (animation@seconds=file name). The results are saved to `picked\<name>.png`, and the selection to `recipe.json`.
3. To re-export the same selection at a different size, give `recipePath` and `exportScalePercent`.

- **Import scale 0.5 (default, changeable)**: Muse Dash part PNGs are half the size the skeleton was built at, so importing them at 1x makes the pieces look scattered. Importing at 0.5 gives the assembled shape you see in the editor (`standby` of boss `0101` is 307×430).
- The parts path automatically uses `<bundle>\파츠\X` next to `<bundle>\원본\X.skel`. If it is different, give `partsDir`. The skel header has no image path and it cannot be set through the CLI either, so internally the skel is converted once skel → project → JSON to fill in the `images` path and then imported again. This project is saved in `outputDir\_spine\` and reused for the same input (about 1 minute on the first run, 20–30 seconds afterward).
- **Shared atlases**: Scene enemies (`0105_air`, etc.) have no atlas of their own and live in a scene-wide shared folder like `파츠\s01_atlas\0105\...`. Automatic parts path lookup picks this folder first.
- **Batch rendering (`spine_render_batch`)**: Skeletons that use the same parts folder are grouped into one project, so one scene takes about 2 minutes (down from 1 minute per skeleton). Select with `scenes: "1-10,12"`, `skeletonPattern` (regular expression), `animation`, and `time`. Skeletons that lack the animation (e.g. `0107` and `0115`, used for boss entrances) appear in `missingAnimation`. Enemy colors are split into blue for `_air` and pink for `_road` (based on 0113).
- **Skins**: Some skeletons, such as `0914`, have their body not in the default skin but only in skins like `origin`/`xiemei` (scene 09) or `Miku`/`RinLen` (scene 10). Exporting them as is produces only the shadow. Because Spine's PNG export draws only the default skin's attachments when other skins remain in the project, `skins: "all"` (default) makes a copy per skin that holds only "default skin + that skin" and saves it as `<skeleton>__<skin>.png`. `<skeleton>.png` is also created only when the default skin already has every slot. If default files from an earlier run remain, they are reported in `stalePlainFiles`.
- **Picking frames (`pick: "largest"`)**: The default is the single frame at `time` of `animation`. Notes 06–08 start their `standby` loop in a squashed pose, note 15 has no `standby`, and in some notes the character has not appeared yet at 0 seconds. `largest` picks, among the sampled frames of `candidateAnimations` (default `stand`/`standby*`), the one with the most drawn pixels, and if there are no candidates it picks among the last frames of each animation excluding `out_*`. The chosen frames appear in the result's `chosenFrames` as `name = animation@seconds`. `_air` and `_road` (of the same skin) are paired to use the same animation. This is because the two skeletons have animations with the same name but different lengths and timing (e.g. `in_up_22` of `0916` is 1.27 seconds for air and 1.63 seconds for road), so picking them separately would capture different moments and the poses would look different.
- **Memory**: Putting about 50 skeletons in one project overflows the Spine heap (8GB), so they are processed in units of about 18, including skin copies.
- Frames of the same animation come out at the same canvas size (the maximum area). This is the same as exporting from the editor.
- If parts are missing, "not found" appears in `warnings` (e.g. `0103_air` uses `0103/images_road/smoke`, which is not in this atlas).

## Build / Run

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download)

```bash
dotnet run --project "asset tool/asset tool.csproj"
```

In Visual Studio, open `asset tool.slnx`.

## Structure

| File | Role |
| --- | --- |
| `asset tool/` | Avalonia desktop app (UI, `PartItem`) |
| `AssetTool.Mcp/` | MCP server (tools for AI) |
| `AssetTool.Core/` | All of the logic below (shared by the app and MCP) |
| `MainWindow.axaml(.cs)` | UI and button actions |
| `SpineRenderer.cs` / `SpineRecipe.cs` / `ContactSheet.cs` | Spine editor CLI rendering, frame selection recipes, contact sheets |
| `AtlasParser.cs` | `.atlas` parser |
| `AtlasPacker.cs` | Packs parts back into an atlas (MaxRects) and writes the `.atlas` text |
| `AtlasExtractor.cs` | Region cutting, rotation, cleanup, and whitespace restoration from a single page |
| `AtlasOverlapResolver.cs` | Overlap cleanup based on atlas coordinates |
| `BatchProcessor.cs` | Folder batch processing |
| `PagePngLocator.cs` | Finds atlas page PNGs |
| `ExportNamer.cs` | Cleans up export file names and handles duplicates |
| `RgbaImage.cs` | Lossless RGBA pixel buffer (decode/encode/crop/rotate) |
| `BackgroundCutout.cs` | Color-based background removal / small blob removal (legacy, optional) |
| `PartSplitter.cs` | Automatic splitting based on alpha blobs |
| `PartItem.cs` | Part list item |

## Known limitations

- Single-file mode splits only the one page that matches the open PNG. For multiple pages, use folder batch processing.
- A small blob that lies only inside an overlapping area is assigned to the "smallest rectangle", so its owner can occasionally be wrong.
- Color-based "small blob removal" can also erase inner details with sharply different colors, such as pupils and highlights.
