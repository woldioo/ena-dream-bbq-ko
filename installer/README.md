# 패치 빌드

`Build-Patch.ps1`은 번역 JSON의 변경을 임시 게임 파일에 적용하고, 순정 파일과 비교해 만든 바이너리 변경분을 설치기에 넣습니다. 빌드 결과는 Windows 설치기와 `SHA256SUMS.txt`입니다. 개발자가 빌드할 때는 순정 게임 데이터와 [한국어 패치 v1.1.1 기준 ZIP](https://github.com/woldioo/ena-dream-bbq-ko/releases/tag/v1.1.1)이 필요합니다. 빌드는 두 입력의 해시를 확인합니다.

## 전체 빌드

Windows에서 Node.js 22.2 이상과 .NET Framework C# 컴파일러를 준비합니다. 저장소 루트에서 실행하고 두 입력 경로는 각자의 파일 위치로 바꿉니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Patch.ps1 -BaselineZip "C:\path\ENA-Dream-BBQ-KO-Manual-v1.1.1.zip" -StockData "C:\path\ENA-4-DreamBBQ_Data" -PatchVersion "1.1.2-test"
```

- 기본 출력은 `dist\v1.1.2-test`입니다. `-OutputDirectory`로 상위 출력 경로를 바꿀 수 있습니다. 이미 같은 버전 폴더가 있으면 새 경로를 지정하거나 버전을 바꿉니다.
- 기본 번역 입력은 `translations`입니다. 검수용 복사본은 `-Translations`로 지정합니다. `ko`와 `stored_ko`에 적용할 문구를 적습니다.
- 기본적으로 해시가 고정된 Mono.Cecil 0.11.6을 NuGet에서 가져옵니다. 인터넷 없이 빌드할 때는 같은 패키지의 `lib\net40\Mono.Cecil.dll`을 `-CecilDll`에 지정합니다.

## 번역 반영 범위

`patch/baseline-v1.1.1.json`에는 위치를 검증하기 위한 원문·위치 해시와 기준 한국어 값이 들어 있습니다. 기존 문구의 `ko`를 바꾸면 일반 대사, 컴파일된 택시 대사, Unity 직렬화 UI, DLL의 표시용 문자열과 조회 결과에 반영됩니다. Yarn 번들을 고치면 Addressables의 CRC·파일 크기·캐시 해시를 함께 갱신합니다. 위치에 `source_value`나 `display_hook`이 기록되어 있으면 번역에 쓰이는 경로를 설명하는 참조입니다.

폴더별 항목 추가·삭제, `en` 또는 위치 속성 변경, 기준 문구 불일치, 치환 변수나 입력 아이콘 태그 변경은 오류를 냅니다. 지원 게임 버전·폰트·화면 배치나 새로운 텍스트 위치를 갱신할 때는 Unity 에셋과 DLL의 구조를 확인하고 기준 데이터를 함께 갱신합니다.

임시 패치 파일은 번역 문구 외에 글꼴과 표시 코드가 적용된 기준 ZIP에서 시작합니다. 설치기에는 순정 파일에서 그대로 읽어 올 바이트의 위치와 새로 넣을 바이트가 들어 있습니다. 대사 번들의 경우 설치기가 순정 UnityFS 파일의 LZ4 압축을 풀어 재사용할 바이트를 읽습니다. 설치기는 지원 순정 파일의 해시를 확인하고, 모든 결과 파일을 임시로 만들어 해시를 확인한 뒤 백업과 교체를 진행합니다. 설치에는 기존 기준 ZIP이나 개발 도구가 필요 없습니다.

## 설치기만 빌드

Windows Forms 설치기는 `Installer.cs`에 있습니다. 검수용 패치 파일을 이미 만들어 둔 경우 순정 및 패치 파일이 담긴 각 `ENA-4-DreamBBQ_Data` 폴더를 지정하세요. `-PatchManifest`는 대상 경로와 순정 파일 해시를 기록한 `patch/manifest.tsv`를 기본값으로 사용합니다. `-PatchVersion`에는 만들 설치기의 버전을 지정합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Installer.ps1 -StockData "C:\stock\ENA-4-DreamBBQ_Data" -PatchedData "C:\patched\ENA-4-DreamBBQ_Data" -PatchVersion "1.1.2-test"
```

새 설치기는 테스트용 게임 사본에서 설치, 반복 적용, 직전 복구를 확인합니다. 생성한 파일이 검수용 패치 파일과 일치하는지도 확인합니다. 바뀐 UI는 실제 해상도에서 글자 잘림과 줄바꿈을 확인합니다.
