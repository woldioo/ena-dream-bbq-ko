# ENA: Dream BBQ 한국어 패치

Steam Windows판 빌드 `18336138`용 비공식 한국어 패치입니다. 설정, 메뉴, 퀘스트·아이템 UI, 조작 안내, 일반 대사와 택시 기사 대사를 포함합니다. 게임은 Steam에서 별도로 설치해야 합니다.

## 자동 적용 (권장)

1. [Releases](../../releases)에서 `ENA-Dream-BBQ-KO-Setup-v1.1.exe`를 받습니다.
2. 게임과 Steam의 업데이트·검사 작업을 종료합니다. 설치기를 실행하고 게임 폴더를 확인합니다. 자동으로 찾지 못하면 Steam에서 게임을 우클릭해 **관리 → 로컬 파일 찾아보기**로 열린 폴더를 지정합니다.
3. **설치 상태 확인**으로 호환성을 확인한 뒤 **한국어 패치 적용**을 누릅니다.
4. 되돌리려면 **직전 적용 복구**를 누릅니다. 교체 전 파일은 게임 폴더의 `ENA-KO-backups`에 저장됩니다.

설치기에 코드 서명이 없습니다. 배포 파일의 해시는 릴리스의 `SHA256SUMS.txt`에서 확인할 수 있습니다.

## 수동 적용

1. 게임을 종료하고 [릴리스](../../releases)의 `ENA-Dream-BBQ-KO-Manual-v1.1.zip`을 풉니다.
2. Steam 빌드가 `18336138`인지 확인합니다. ZIP의 `ENA-4-DreamBBQ_Data` 구조를 기준으로 아래 원본 6개를 다른 폴더에 같은 상대 경로로 백업합니다.
3. ZIP의 `ENA-4-DreamBBQ_Data`를 `ENA-4-DreamBBQ.exe`가 있는 게임 설치 폴더에 복사하여 해당 파일을 덮어씁니다.
4. 복구하려면 게임을 종료하고 수동 백업한 파일 6개를 제자리에 복사합니다. 대사 번들과 `catalog.json`은 항상 함께 적용하고 함께 복구합니다.

| `ENA-4-DreamBBQ_Data` 기준 상대 경로 | 적용 내용 |
|---|---|
| `level2` | 타이틀, 메인 메뉴, 저장 슬롯, 설정 |
| `level11` | 엔딩 컷신 조작 안내 |
| `resources.assets` | 한글 폰트, 인게임 UI, 저장 슬롯 장소명 |
| `Managed/JoelG.ENA4.dll` | 실행 중 생성되는 설정·메뉴·입력 안내 |
| `StreamingAssets/aa/catalog.json` | Addressables 대사 번들 체크섬과 크기 |
| `StreamingAssets/aa/StandaloneWindows64/yarndialogue_assets_all_7acf6b9d978e1fa4d72fa4cb2910adda.bundle` | 일반 대사 1,318개와 택시 기사 대사 |

수동 적용에는 설치기의 호환성 검사와 자동 백업이 없습니다. Steam에서 게임 파일 무결성 검사를 실행하면 수정한 파일이 순정으로 돌아갈 수 있습니다.

## 오류 제보

설치기의 **로그 폴더 열기** 또는 `%LOCALAPPDATA%\ENA-KO\Logs`에서 해당 작업의 로그를 찾을 수 있습니다. 문제를 제보할 때 설치기 버전, 화면에 표시된 오류 코드, 문제 파일 경로를 적어 주세요. 공개 게시물에서는 로그에 포함된 Windows 사용자 이름을 가려도 됩니다.

- `UNSUPPORTED_BUILD` — 현재 게임 빌드에 맞는 패치를 사용합니다.
- `FILE_MISSING` / `FILE_MISMATCH` — 다른 모드의 변경을 먼저 복구하거나 Steam 게임 파일 무결성을 확인합니다.
- `GAME_RUNNING` / `FILE_LOCKED` / `INSTALLER_BUSY` — 게임이나 파일을 사용하는 작업을 끝낸 뒤 다시 실행합니다.
- `READ_ONLY` / `ACCESS_DENIED` / `DISK_SPACE` — 파일 속성, 쓰기 권한, 드라이브 여유 공간을 확인합니다.
- `RECOVERY_REQUIRED` — 직전 적용 복구를 누른 후 다시 적용합니다.
- `ROLLBACK_FAILED` / `BACKUP_INVALID` / `RESTORE_CONFLICT` — 백업을 보관하고 진단 로그에서 문제 파일과 복구 상태를 확인합니다.

## 유지보수

[번역 자료 안내](translations/README.md)와 [설치기 빌드 안내](installer/README.md)를 참고합니다. 패치 파일의 SHA-256과 지원하는 입력 파일 해시는 [패치 매니페스트](patch/manifest.tsv)에 있습니다. 게임 설치본, 플레이테스트 저장 데이터, 테스트 로그와 임시 복사본은 저장소에 포함하지 않습니다.
