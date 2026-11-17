# 패치 기준 자료

- `manifest.tsv`는 v1.1.1 배포본의 파일 경로와 SHA-256을 기록합니다. 첫 열은 `ENA-4-DreamBBQ_Data` 아래의 상대 경로, 둘째 열은 배포 파일 해시, 셋째 열은 순정 파일 해시입니다. 이후 열은 교체를 허용하는 기존 패치 해시입니다.
- `baseline-v1.1.1.json`은 v1.1.1 파일 해시와 각 번역 ID의 위치 검증 해시, 그 시점의 `ko`, 위치 번호별 `stored_ko`를 기록합니다. 문구 수정은 [번역 JSON](../translations/README.md)에서 작업합니다.
- 새 빌드의 매니페스트는 `dist`의 해당 버전 폴더에서 ZIP·EXE와 함께 생성됩니다. 빌드 및 이전 버전 해시 추가 방법은 [패치 빌드](../installer/README.md)에 있습니다.
