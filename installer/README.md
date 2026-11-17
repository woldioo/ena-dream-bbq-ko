# 설치기 빌드

`Installer.cs`는 Windows Forms 설치기 소스입니다. C# 컴파일러는 Windows의 .NET Framework 경로에서 찾으며, 수동 패치 파일을 검증한 뒤 실행 파일에 포함합니다.

[릴리스](https://github.com/woldioo/ena-dream-bbq-ko/releases/latest)에서 저장소의 매니페스트와 같은 버전의 수동 패치 ZIP을 받습니다. 저장소 루트에서 다음 명령을 실행합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Installer.ps1 -ManualZip "C:\path\ENA-Dream-BBQ-KO-Manual-v1.1.1.zip"
```

기본 출력은 `dist\ENA-Dream-BBQ-KO-Setup-v1.1.1.exe`입니다. [매니페스트](../patch/manifest.tsv)의 첫 열은 게임 데이터 폴더 아래의 파일 경로, 둘째 열은 교체 파일의 SHA-256, 나머지 열은 덮어쓸 수 있는 입력 파일의 SHA-256입니다. 빌드 스크립트는 수동 ZIP의 모든 파일을 이 매니페스트와 대조합니다.

설치기를 변경했으면 순정 설치와 기존 패치 설치의 복사본에서 상태 확인, 설치, 재적용, 복구를 각각 확인합니다. 파일을 잠근 상태에서는 일부 교체가 끝난 뒤 실패해도 이전 상태로 돌아오는지 확인합니다.
