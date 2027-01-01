# asset tool (AGENTS.md)

> Spine Part Splitter(Avalonia UI, `.NET net10.0` SDK 스타일) 앱/도구 — 게임 모드가 아님.
> Unity 게임에서 뽑은 Spine 텍스처 PNG를 `.atlas` 기준으로 파츠별 PNG로 분리하고 폴더 일괄 처리 및 아틀라스를 재패킹하며, 핵심 로직(`AssetTool.Core`)과 MCP 서버(`AssetTool.Mcp`)가 분리되어 있다.
> 작성일 2026-11-15(최근 파일 수정일 2026-11-05, git 원격 `origin`: `https://github.com/magjangin/asset-tool.git`, `local`: `H:\local-repos\asset tool.git`), 작성 시점 기준 인게임 재검증은 미실시 상태이다.

## 핵심 불변 규칙 (Always-On Invariants)

1. **기존 문서 선(先) 확인:** 작업 전 [README.md](README.md)와 [architecture-and-rationale.md](docs/handover/architecture-and-rationale.md)를 먼저 읽고, 인게임 동작 확인 시 미확인 항목을 실측값으로 갱신한다.
2. **아틀라스 파싱·추출 내성:** 일부 exporter가 추가하는 비표준 key/value나 잘못된 속성은 예외로 전체 파일을 죽이지 않고 무시하며, 이웃 영역에 소유권을 잃은 경우 크롭을 무리하게 지우지 않고 원본 크롭을 유지한다.
3. **일괄 처리·UI 무중단 원칙:** 한 아틀라스에서 오류가 나도 기록 후 다음 아틀라스로 넘어가고, 무거운 작업은 백그라운드에서 실행하며 오류는 앱 종료 대신 상태줄에 표시한다.
4. **오버랩·배경 컷아웃 보존 안전:** 노트 그림자·어두운 외곽선·6x6 눈/하이라이트/해골 마크 같은 정상 파츠가 삭제되지 않도록 겹침 없는 정상 아틀라스는 건드리지 않으며 배경 컷아웃은 폴백으로만 사용한다.
5. **Spine CLI · 스킨 · 프레임 규칙:** CLI 애니메이션 추출은 라이선스된 Spine Pro 3.8.x(`SPINE_CLI` 또는 `spineCliPath`)가 필요하며, 기본 스킨 누락 방지를 위해 `skins: "all"`(기본 스킨 + 해당 스킨 복제) 및 `pick: "largest"` 정책을 유지한다.
   - AssetStudio 추출은 전체 시간으로 끊지 않는다. 큰 게임은 30분을 넘길 수 있어, CPU를 10분 동안 전혀 쓰지 않을 때만 멈춘 것으로 보고 끝낸다(`AssetTools.cs`의 `StallLimit`, 2026-12-26).
6. **Avalonia 초기화 및 패킹/알파 규칙:** `asset tool\Program.cs` 초기화 전 Avalonia/서드파티 API 호출 금지 및 비주얼 디자이너 설정을 보존하고, `RgbaImage`의 투명 픽셀 RGB 프린지 방지 및 `AtlasExtractor`/`AtlasPacker`의 `orig`/`offset` 패딩·최대 페이지 분할을 유지한다.

## 빌드 · 테스트 · 실행

- 솔루션: `asset tool.slnx`
- Release 빌드 명령:
  ```powershell
  dotnet build "asset tool\asset tool.csproj" -c Release
  dotnet build "AssetTool.Core\AssetTool.Core.csproj" -c Release
  dotnet build "AssetTool.Mcp\AssetTool.Mcp.csproj" -c Release
  ```
- MCP 실행/배포 스크립트: `scripts\run-mcp.cmd`
- MCP 도구는 없는 인자를 거절한다(`AssetTool.Mcp/UnknownArguments.cs`, 2026-12-27). SDK는 말없이 버려서 `outputDir`를 잘못 적으면 기본 폴더에 파일을 만들고도 성공으로 알렸다.
- MCP 답은 한글을 그대로 내보낸다(`Program.cs`의 `serializerOptions`, 2026-12-31). SDK 기본값은 `\uXXXX`로 풀어 보내 경로를 읽을 수 없고 답이 몇 배로 길어진다.

- `spineCliPath`로 준 경로가 없으면 오류로 끝낸다(`SpineRenderer.RequireCli`, 2027-01-01). 예전에는 말없이 기본 위치의 Spine을 써서 경로를 잘못 적은 것을 알 수 없었다.
- `spine_render_batch`는 장면마다 `SceneBatch`(`AssetTool.Mcp/Tools/SpineTools.SceneBatch.cs`)가 맡는다. 한 장면이 실패해도 나머지는 계속한다. 아틀라스 하나는 `BatchProcessor.ProcessAtlas`가 맡고, 알릴 말은 `AtlasNotes`에 모은다.

## 상세 문서 라우팅 (docs/handover/)

| 문서 | 설명 |
| :--- | :--- |
| [architecture-and-rationale.md](docs/handover/architecture-and-rationale.md) | 프로젝트 개요·최근 커밋, 주요 소스 파일 목록, 설계 의도 및 우회 사유(14개 근거) |
| [environment-and-build.md](docs/handover/environment-and-build.md) | 런타임(`net10.0`)·`.csproj` 구성, 빌드/배포 명령, 다음 작업자 안내 |
| [dead-ends.md](docs/handover/dead-ends.md) | 시도했다가 실패·주의가 필요한 10개 항목(원문 코드 주석·문서 인용) |
| [README.md](README.md) | 프로젝트 기본 사용법, Spine CLI 설정, 일괄 처리·애니메이션 추출 안내 |

## 화면 모양 (2026-12-23)

- 왼쪽에 할 일을 순서대로 둔다: 1 파일 열기 → 2 파츠로 나누기 → 3 저장. 폴더 일괄 처리는 옆 탭으로 나눴고, 자르는 방식·파일 이름은 두 탭이 함께 쓰므로 탭 밖에 접어 뒀다.
- 강조색 버튼은 언제나 하나, 지금 누를 차례인 것이다(`UpdateActionButtons`).
- `.atlas`·PNG·폴더를 창에 끌어다 놓을 수 있다. 아틀라스 열기와 일괄 처리는 경로를 받는 함수(`OpenAtlasAsync`, `RunBatchAsync`)로 떼어 버튼과 끌어다 놓기가 같은 길을 쓴다.
- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.

## 성능 (2026-12-30)

- **스프라이트 저장(`BatchProcessor.WritePngs`):** 파일 이름은 순서대로 정하고 PNG 압축·저장만 최대 6개씩 병렬로 한다. 이름까지 병렬로 정하면 겹치는 이름의 번호가 실행할 때마다 달라진다.
- 실측: 아틀라스 12개·조각 1,200개 합성 자료(SSD)에서 3.1초 → 1.3초. PNG 1,212개가 바이트까지 같았다.
- 로그는 100 ms마다 모아서 그린다(`BatchProgressBuffer`). 처리 중에는 끝 2만 자, 끝나면 30만 자까지 보인다. 한 줄마다 `TextBox.Text`를 늘리면 줄 수의 제곱으로 느려진다.
- 파츠 목록 갱신은 `ObservableCollection<PartItem>` 일괄 교체(`ReplaceParts`), `.atlas` 파싱과 페이지 PNG 탐색은 `Task.Run` 비동기 실행, 버튼/파일 열기 핸들러는 `_busy` 중복 실행 방어 적용 (2026-12-31).
- 실제 창에서 눌러 보지는 않았다.
