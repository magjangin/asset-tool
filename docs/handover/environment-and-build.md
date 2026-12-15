# 환경, 런타임 및 빌드 가이드

## 게임 버전 및 고정 여부

- 게임 모드가 아니므로 해당 없음.

## 런타임 백엔드 및 프로젝트 구성

- 게임 모드가 아님. 런타임/언어: .NET (`net10.0`)
- 모드/앱 프로젝트 `asset tool\asset tool.csproj` 타깃 프레임워크: `net10.0` (SDK 스타일)
- 모드/앱 프로젝트 `AssetTool.Core\AssetTool.Core.csproj` 타깃 프레임워크: `net10.0` (SDK 스타일)
- 모드/앱 프로젝트 `AssetTool.Mcp\AssetTool.Mcp.csproj` 타깃 프레임워크: `net10.0` (SDK 스타일)

## 빌드 명령 및 배포 경로

- 솔루션: `asset tool.slnx`
- `asset tool\asset tool.csproj`:
  ```powershell
  dotnet build "asset tool\asset tool.csproj" -c Release
  ```
- `AssetTool.Core\AssetTool.Core.csproj`:
  ```powershell
  dotnet build "AssetTool.Core\AssetTool.Core.csproj" -c Release
  ```
- `AssetTool.Mcp\AssetTool.Mcp.csproj`:
  ```powershell
  dotnet build "AssetTool.Mcp\AssetTool.Mcp.csproj" -c Release
  ```
- 빌드/배포 스크립트: `scripts\run-mcp.cmd`

## 다음 작업자에게

- 작업 전 기존 문서(개요/라우팅의 [README.md](../../README.md) 및 [architecture-and-rationale.md](architecture-and-rationale.md))부터 읽는다.
- 인게임 동작을 확인하면 [architecture-and-rationale.md](architecture-and-rationale.md)의 설계 의도 및 [dead-ends.md](dead-ends.md)의 **미확인** 항목을 실제 내용으로 바꾼다.
