# 설치기 빌드

`Installer.cs`는 Windows Forms 설치기 소스입니다. 패치 데이터는 빌드할 때 EXE의 리소스로 포함합니다.

1. [Releases](../../../releases)에서 같은 버전의 수동 패치 ZIP을 받습니다.
2. Windows PowerShell에서 저장소 루트로 이동해 아래 명령을 실행합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Installer.ps1 -ManualZip "C:\path\ENA-Dream-BBQ-KO-Manual-v1.1.zip"
```

빌드 스크립트는 ZIP 안에 매니페스트와 일치하는 파일만 있는지 검증합니다. SHA-256이 일치하면 파일을 임베드하여 `dist\ENA-Dream-BBQ-KO-Setup-v1.1.exe`를 생성합니다. Windows의 .NET Framework C# 컴파일러가 필요합니다.

`patch/manifest.tsv` 각 행의 첫 열은 `ENA-4-DreamBBQ_Data` 아래 상대 경로, 둘째 열은 패치된 파일의 SHA-256, 나머지 열은 덮어쓸 수 있는 순정 또는 기존 테스트 패치의 SHA-256입니다.
