# Windows용 한국어 패치 빌드

게임에 패치를 설치하려면 [플레이어용 설치 안내](../README.md)를 보세요. 이 문서는 번역을 설치기로 만드는 개발자를 위한 안내입니다.

## 작업에 필요한 자료

| 할 일 | 필요한 자료 |
| --- | --- |
| 번역 수정 | 저장소의 [번역 JSON](../translations/README.md) |
| 대사 줄바꿈 검수 | 저장소와 Node.js 22.2 이상 |
| 번역을 반영한 전체 빌드 | 저장소, 순정 게임 데이터, 개발용 기준 ZIP, 아래 개발 도구 |
| 이미 패치된 파일로 설치기만 제작 | 저장소, 순정 게임 데이터, 패치된 게임 데이터, Windows PowerShell과 .NET Framework C# 컴파일러 |

**전체 빌드에는 별도로 보관하는 개발용 기준 ZIP이 필요합니다.** 공개 릴리스의 설치기와 GitHub에서 내려받는 소스 ZIP은 이 입력을 대신할 수 없습니다. 기준 ZIP이 없어도 번역과 검수 결과를 기여할 수 있습니다.

## 번역을 반영한 전체 빌드

Windows PowerShell 5.1, .NET Framework C# 컴파일러, Node.js 22.2 이상을 준비하세요. 아래 명령은 모두 저장소 최상위 폴더에서 실행합니다. 예시 경로를 실제 경로로 바꾸세요.

- `-StockData`에는 지원 버전의 순정 `ENA-4-DreamBBQ_Data` 폴더를 지정합니다.
- `-BaselineZip`에는 [기준 자료 안내](../patch/README.md)에 명시된 ZIP 파일을 지정합니다.
- `-PatchVersion`에는 앞의 `v`를 뺀 버전을 넣습니다. 공개 버전 `v1`에 해당하는 값은 `1`입니다.

```powershell
$build = @{
    StockData    = 'C:\Games\ENA\ENA-4-DreamBBQ_Data'
    BaselineZip  = 'C:\Build\ENA-Dream-BBQ-KO-Manual-v1.1.1.zip'
    PatchVersion = '1'
}
.\installer\Build-Patch.ps1 @build
```

스크립트는 DLL 문구 편집에 쓰는 Mono.Cecil 0.11.6을 NuGet에서 받아 해시를 검증합니다. 오프라인에서는 같은 패키지의 `lib\net40\Mono.Cecil.dll`을 `-CecilDll`로 지정하세요. 공개 v1 제작 당시에는 NuGet에 연결할 수 없어 별도 빌드 절차에서 0.11.4를 사용했습니다. 현재 스크립트는 0.11.4를 입력으로 허용하지 않습니다.

기본 번역 폴더는 `translations`입니다. 다른 사본을 검수할 때는 `-Translations`로 폴더를 지정하세요. 빌드는 기준 파일과 번역 위치를 대조하고 임시 파일에 번역을 반영합니다. Yarn 번들이 바뀌면 Addressables의 크기, CRC와 캐시 해시도 갱신합니다.

## 결과 확인

예시 명령은 다음 두 파일을 만듭니다.

- `dist\v1\ENA-Dream-BBQ-KO-Setup-v1.exe` — Windows 설치기
- `dist\v1\SHA256SUMS.txt` — 설치기 검증용 SHA-256

같은 버전의 폴더가 이미 있으면 전체 빌드는 중단됩니다. 다른 출력 상위 폴더를 `-OutputDirectory`로 지정하거나 `1-test.1`처럼 구별되는 테스트 버전을 사용하세요.

## 설치기만 만들기

번역과 글꼴이 이미 적용된 게임 데이터가 있다면 다음 명령으로 순정 파일과의 차이만 묶을 수 있습니다. 이 단계는 번역 JSON을 읽지 않습니다.

```powershell
$package = @{
    StockData       = 'C:\Stock\ENA-4-DreamBBQ_Data'
    PatchedData     = 'C:\Patched\ENA-4-DreamBBQ_Data'
    OutputDirectory = 'C:\Build\Test'
    PatchVersion    = '1-test.1'
}
.\installer\Build-Installer.ps1 @package
```

이 명령은 지정한 폴더에 설치기만 생성합니다. 배포용 체크섬은 별도로 작성하세요.

## 배포 전 점검

1. 테스트용 게임 사본에서 설치 상태 확인, 적용, 중복 적용, 직전 적용 복구를 순서대로 실행합니다.
2. 적용 후에는 패치된 파일과, 복구 후에는 순정 파일과 대상 6개의 SHA-256을 각각 대조합니다.
3. 게임에서 수정한 대사, 통화, 설정과 팝업을 확인합니다. [줄바꿈 보고서](dialogue-review.md)는 실제 화면 검수를 돕는 자료입니다.
