# ENA: Dream BBQ 한국어 패치

Steam Windows판 ENA: Dream BBQ의 대사, 메뉴, 설정, 퀘스트와 조작 안내를 한국어로 번역한 비공식 패치입니다.

**[한국어 패치 v1 설치기 다운로드 (Windows EXE)](https://github.com/woldioo/ena-dream-bbq-ko/releases/download/v1/ENA-Dream-BBQ-KO-Setup-v1.exe)**

지원 게임 버전은 `v1.1.0-f2`입니다. [최신 릴리스](https://github.com/woldioo/ena-dream-bbq-ko/releases/latest)의 **Assets** 목록에서도 설치기를 받을 수 있습니다. 게임이 설치되어 있다면 설치기 하나만 있으면 됩니다. `Source code` 압축 파일은 개발용 소스입니다.

## 설치하기

1. 게임을 완전히 종료합니다.
2. Steam 라이브러리에서 **ENA: Dream BBQ** 항목을 마우스 오른쪽 버튼으로 클릭하고 **관리 → 로컬 파일 찾아보기** 메뉴를 엽니다.
3. `ENA-Dream-BBQ-KO-Setup-v1.exe`를 실행합니다. 설치기에 표시된 경로가 Steam에서 연 폴더와 다르면 **찾아보기** 버튼으로 변경합니다.
4. **설치 상태 확인** 버튼을 누릅니다. 적용할 수 있다는 메시지가 나오면 **한국어 패치 적용** 버튼을 누릅니다.
5. 완료 메시지가 나오면 Steam에서 게임을 실행하고 메뉴와 대사를 확인합니다.

게임 폴더에는 `ENA-4-DreamBBQ.exe`와 `ENA-4-DreamBBQ_Data`가 함께 있습니다. 설치기에는 두 항목이 들어 있는 상위 폴더를 지정하세요.

## 패치 제거하기

게임을 종료하고 설치기에서 같은 게임 폴더를 선택한 뒤 **직전 적용 복구** 버튼을 누릅니다. 설치기는 게임 폴더의 `ENA-KO-backups`에 보관한 파일을 사용합니다. 복구할 예정이라면 이 폴더를 남겨 두세요.

백업이 없다면 Steam에서 게임을 마우스 오른쪽 버튼으로 클릭한 뒤 **속성 → 설치된 파일 → 게임 파일 무결성 검사** 메뉴를 선택하세요. 이 과정에서 다른 모드가 바꾼 파일도 교체될 수 있습니다.

## 문제가 생겼을 때

| 증상 | 확인할 사항 |
| --- | --- |
| Windows에서 게시자를 확인할 수 없다고 나옵니다. | 설치기에 전자 서명이 없습니다. 출처가 불분명하면 실행을 취소하고 위의 GitHub 릴리스에서 다시 받으세요. |
| 설치기가 게임을 찾지 못합니다. | Steam에서 연 폴더에 게임 실행 파일이 있는지 확인하세요. |
| 지원하지 않는 빌드 또는 파일이라고 나옵니다. | 게임 버전을 확인하세요. 다른 패치나 모드가 같은 파일을 바꿨다면 먼저 원래 상태로 복구하세요. |
| 설치가 중간에 멈췄습니다. | 게임을 종료하고 설치기에서 **직전 적용 복구** 후 다시 시도하세요. |
| 파일을 바꿀 수 없습니다. | 설치 드라이브의 여유 공간과 오류에 표시된 파일의 읽기 전용 여부를 확인하세요. |

### 설치기 파일 확인하기

다운로드 폴더에서 PowerShell을 열고 다음 명령을 실행하면 설치기의 SHA-256 값을 확인할 수 있습니다.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\ENA-Dream-BBQ-KO-Setup-v1.exe
```

결과의 `Hash`가 [v1 체크섬 파일](https://github.com/woldioo/ena-dream-bbq-ko/releases/download/v1/SHA256SUMS.txt)의 첫 번째 값과 일치하는지 비교하세요. 영문 대소문자는 구분하지 않습니다. 값이 다르면 실행하지 마세요.

## 오류 제보와 번역 참여

[GitHub Issues](https://github.com/woldioo/ena-dream-bbq-ko/issues)에 다음 내용을 알려 주세요.

- **설치 오류** — 실패한 단계와 오류 코드, 가능하면 설치기의 **로그 폴더 열기** 버튼으로 찾은 해당 작업 로그를 첨부해 주세요. 공개 전에 사용자 이름과 개인 경로는 가려 주세요.
- **오역이나 줄바꿈 문제** — 어느 장면에서 누가 한 말인지, 현재 문구와 수정 의견을 적어 주세요. 화면 캡처도 도움이 됩니다.

직접 수정하려면 [번역 및 줄바꿈 검수 안내](translations/README.md)를 참고하세요. 개발자를 위한 [설치기 빌드 방법](installer/README.md)과 [기준 파일 설명](patch/README.md)도 있습니다.

## 글꼴

이민서(quiple)의 [갈무리11](https://github.com/quiple/galmuri)을 사용했습니다. [SIL Open Font License 1.1 전문](licenses/Galmuri-OFL-1.1.md)은 설치기 하단의 **갈무리11 글꼴 라이선스** 링크에서도 볼 수 있습니다.
