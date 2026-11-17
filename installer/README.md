# 패치 빌드

`Build-Patch.ps1`은 번역 JSON의 변경을 게임 파일에 적용하고 수동 ZIP, 설치 EXE, `manifest.tsv`, `SHA256SUMS.txt`를 만듭니다. 순정 게임 데이터와 [한국어 패치 v1.1.1 수동 ZIP](https://github.com/woldioo/ena-dream-bbq-ko/releases/tag/v1.1.1)이 필요합니다. 빌드는 기준 ZIP과 순정 대상 파일의 해시를 확인합니다.

## 전체 빌드

Windows에서 Node.js 22.2 이상과 .NET Framework C# 컴파일러를 준비합니다. 저장소 루트에서 실행하고 두 입력 경로는 각자의 파일 위치로 바꿉니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Patch.ps1 -BaselineZip "C:\path\ENA-Dream-BBQ-KO-Manual-v1.1.1.zip" -StockData "C:\path\ENA-4-DreamBBQ_Data" -PatchVersion "1.1.2-test"
```

- 기본 출력은 `dist\v1.1.2-test`입니다. `-OutputDirectory`로 상위 출력 경로를 바꿀 수 있습니다. 이미 같은 버전 폴더가 있으면 새 경로를 지정하거나 버전을 바꿉니다.
- 기본 번역 입력은 `translations`입니다. 검수용 복사본은 `-Translations`로 지정합니다. `ko`와 `stored_ko`에 적용할 문구를 적습니다.
- 기본적으로 해시가 고정된 Mono.Cecil 0.11.6을 NuGet에서 가져옵니다. 인터넷 없이 빌드할 때는 같은 패키지의 `lib\net40\Mono.Cecil.dll`을 `-CecilDll`에 지정합니다.
- 이 스크립트로 만든 이전 배포본 위에 덮어쓰기를 지원하려면 이전 빌드의 `manifest.tsv`를 `-PreviousManifest`로 지정합니다. 이 옵션에는 배포한 신뢰 가능한 매니페스트만 사용합니다. 복수 경로는 PowerShell에서 스크립트를 직접 호출하며 배열로 넘깁니다.

## 번역 반영 범위

`patch/baseline-v1.1.1.json`에는 위치를 검증하기 위한 원문·위치 해시와 기준 한국어 값이 들어 있습니다. 기존 문구의 `ko`를 바꾸면 일반 대사, 컴파일된 택시 대사, Unity 직렬화 UI, DLL의 표시용 문자열과 조회 결과에 반영됩니다. Yarn 번들을 고치면 Addressables의 CRC·파일 크기·캐시 해시를 함께 갱신합니다. 위치에 `source_value`나 `display_hook`이 기록되어 있으면 번역에 쓰이는 경로를 설명하는 참조입니다.

폴더별 항목 추가·삭제, `en` 또는 위치 속성 변경, 기준 문구 불일치, 치환 변수나 입력 아이콘 태그 변경은 오류를 냅니다. 지원 게임 버전·폰트·화면 배치나 새로운 텍스트 위치를 갱신할 때는 Unity 에셋과 DLL의 구조를 확인하고 기준 데이터를 함께 갱신합니다.

변경이 없는 패치 파일은 기준 ZIP에서 그대로 가져옵니다. 같은 실행 환경과 입력에서 수동 ZIP과 매니페스트를 재현할 수 있습니다. Windows C# 컴파일러가 생성한 EXE는 빌드 시점에 따라 SHA-256이 달라질 수 있습니다.

## 설치기만 빌드

Windows Forms 설치기는 `Installer.cs`에 있습니다. 이미 빌드한 ZIP으로 설치기만 재빌드하려면 ZIP과 같은 빌드에서 나온 매니페스트와 버전을 지정합니다. `-PatchManifest`와 `-PatchVersion`을 생략하면 v1.1.1 기준값을 사용합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Installer.ps1 -ManualZip "C:\path\ENA-Dream-BBQ-KO-Manual-v1.1.2-test.zip" -PatchManifest "C:\path\manifest.tsv" -PatchVersion "1.1.2-test"
```

새 배포본은 테스트용 게임 사본에서 설치·반복 적용·직전 복구를 확인합니다. 바뀐 UI는 실제 해상도에서 글자 잘림과 줄바꿈을 확인합니다.
