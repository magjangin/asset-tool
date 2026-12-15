# 시도했다가 실패한 것들 (Dead Ends)

코드 주석과 기존 문서에서 실패·크래시·금지 관련 문장을 그대로 옮겼다(파일:줄). 같은 방법을 다시 시도하기 전에 해당 위치를 읽을 것.

- `README.md:30` — 한 아틀라스에서 오류가 나도 기록만 하고 다음 아틀라스로 넘어갑니다.
- `README.md:52` — 무거운 작업은 백그라운드에서 돌아서 화면이 멈추지 않습니다. 오류는 프로그램을 끄지 않고 상태줄에 표시합니다.
- `asset tool\Program.cs:8` — Initialization code. Don't use any Avalonia, third-party APIs or any
- `asset tool\Program.cs:15` — Avalonia configuration, don't remove; also used by visual designer.
- `AssetTool.Core\AtlasExtractor.cs:16` — Pad stripped whitespace back using orig/offset, so the PNG has the
- `AssetTool.Core\AtlasOverlapResolver.cs:33` — normally packed atlas (most note/scene atlases) simply don't overlap, and
- `AssetTool.Core\AtlasPacker.cs:11` — Largest page edge. Parts that don't fit go to a further page.
- `AssetTool.Core\AtlasParser.cs:16` — Whitespace stripping: the original image size and where the packed
- `AssetTool.Core\AtlasParser.cs:48` — (some exporters indent attribute lines, some don't): a blank line ends a
- `AssetTool.Core\RgbaImage.cs:32` — (whose RGB is meaningless) don't bleed dark/white fringes into edges.
