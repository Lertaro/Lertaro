<p align="center">
  <img src="../logo.svg" alt="Lertaro logo" width="120">
</p>

# Lertaro

[English](../README.md) | [简体中文](zh-CN.md) | [繁體中文（香港）](zh-HK.md) | [繁體中文（台灣）](zh-TW.md) | [日本語](ja-JP.md) | 한국어 | [Español](es-ES.md)

> [!CAUTION]
> **보안 경고: 공식 소스에서만 Lertaro를 다운로드하세요.** 안전을 위해 Lertaro는 공식 저장소, 공식 웹사이트 및 [GitHub Releases](https://github.com/Lertaro/Lertaro/releases)에서만 다운로드하세요. 확인되지 않은 소스나 저장소의 파일은 다운로드하거나 실행하지 마세요.

Lertaro는 .NET 10 / WPF로 개발된 Windows용 오픈소스 파일 검색 및 생산성 런처입니다. 백그라운드 인덱스를 통해 파일, 폴더, 앱을 빠르게 찾고 검색, 미리보기, 폴더 이동을 일상 작업 흐름에 통합합니다.

[사용자 매뉴얼](https://lertaro.github.io/ko-KR/user-guide/) · [개발자 매뉴얼](https://lertaro.github.io/ko-KR/dev-guide/) · [개인정보 처리방침](https://lertaro.github.io/ko-KR/privacy/) · [릴리스](https://github.com/Lertaro/Lertaro/releases) · [이슈 제보](https://github.com/Lertaro/Lertaro/issues)

## 주요 기능

- **파일 검색**: NTFS에서는 MFT로 인덱스를 구축하고 NTFS / ReFS 변경 사항은 USN 저널로 추적합니다. FAT32 / exFAT 및 네트워크 공유도 지원하며, 퍼지 매칭, 다중 키워드, 경로·유형 필터, 중국어 병음(전체/초성) 검색을 제공합니다.
- **문서 본문 검색**: 콘텐츠 검색 플러그인이 텍스트, Markdown, PDF, Office 문서 본문을 인덱싱하고 일치 스니펫을 표시합니다. 감시 폴더를 설정한 뒤 `cs 키워드`로 검색할 수 있습니다.
- **창 및 폴더 탐색**: 빠른 검색, 전체 검색, 인라인 검색 창이 Windows 열기/저장 대화상자, 파일 탐색기, Total Commander, Directory Opus 등 파일 관리자와 연동되며 빠른 이동과 탐색 메뉴를 제공합니다.
- **파일 작업 및 미리보기**: 복사, 이동, 이름 바꾸기, 삭제, 기본 컨텍스트 메뉴를 지원하며 이미지, 텍스트, 미디어, 폴더를 미리 볼 수 있습니다. 독립 실행형 QuickLook 앱 브리지도 선택적으로 사용할 수 있습니다.
- **즐겨찾기 및 워크스페이스**: 빠른 실행은 고정 항목, 즐겨찾기, 기록을 모아 보여줍니다. 빠른 패널은 폴더, 최근 파일, 드래그 앤 드롭 작업을 워크스페이스로 정리하며 활성 앱에 따라 자동 전환할 수 있습니다.
- **디스크 공간 분석**: 기존 인덱스를 바탕으로 트리맵을 표시하여 대용량 파일과 폴더를 단계별로 탐색할 수 있습니다.
- **생산성 플러그인**: 계산기, 웹 검색, 번역, 브라우저 북마크 및 기록, 프로세스 관리, 창 전환, 사용자 정의 명령 등을 제공합니다. C# 플러그인 SDK와 Flow Launcher 플러그인 브리지로 확장할 수 있습니다.
- **터미널 및 외부 연동**: `lff`로 대화형 선택, 스크립트 검색, JSON 출력을 지원합니다. `lertaro://`로 검색이나 설정을 열 수 있으며, 선택적으로 Everything IPC 호환 서비스도 활성화할 수 있습니다.
- **LAN 전송 및 사용자 지정**: 내장 LocalSend 프로토콜 구현으로 파일, 폴더, 텍스트를 전송합니다. 테마, 언어, 단축키를 사용자 지정하고 설정을 백업·복원할 수 있습니다.

로컬 파일 인덱싱과 검색은 오프라인에서 동작합니다. 웹 검색, 번역, 업데이트 확인은 필요할 때 인터넷을 사용하며, LocalSend는 로컬 네트워크를 사용합니다. 인덱싱 서비스, 데스크톱 UI, 창 통합 도우미는 별도 프로세스로 분리 실행됩니다.

## 다운로드 및 설치

**Windows 10 / 11(x64 및 ARM64)**을 지원합니다. 실행하려면 아키텍처에 맞는 **.NET 10 Desktop Runtime**이 필요합니다. 설치 프로그램은 필요 시 자동으로 감지해 설치하며, 포터블 사용자는 포함된 `install-dotnet-runtime.bat`를 실행할 수 있습니다.

공식 패키지는 [GitHub Releases](https://github.com/Lertaro/Lertaro/releases)에서 다운로드하세요:

| 아키텍처 | 설치 프로그램(권장) | 포터블 |
| --- | --- | --- |
| x64 (Intel / AMD) | [Lertaro-Setup.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup.exe) | [Lertaro-Portable.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable.zip) |
| ARM64 (Windows on ARM) | [Lertaro-Setup-arm64.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup-arm64.exe) | [Lertaro-Portable-arm64.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable-arm64.zip) |

설치 프로그램을 실행하거나 포터블 ZIP 압축을 모두 푼 뒤 `Lertaro.App.exe`를 실행하세요. 첫 실행 시 인덱싱 서비스 설치를 위해 관리자 승인이 필요합니다. 서비스가 설치된 포터블 버전은 업데이트나 폴더 삭제 시에도 관리자 권한이 필요하므로, 폴더를 삭제하기 전에 `portable-cleanup.bat`를 실행해 서비스를 제거하세요. 자세한 내용은 [시작하기](https://lertaro.github.io/ko-KR/user-guide/getting-started)를 참고하세요.

### Scoop 사용

[Scoop](https://scoop.sh/)이 설치되어 있다면 먼저 일반 PowerShell 터미널에서 공식 bucket을 추가하세요:

```powershell
scoop bucket add lertaro https://github.com/Lertaro/Lertaro
```

그런 다음 **동일한 사용자 계정의 관리자 PowerShell 터미널**에서 설치하세요:

```powershell
scoop install --global lertaro/lertaro-np
```

업그레이드 시 관리자 터미널에서 bucket을 갱신한 뒤 패키지를 업데이트하세요:

```powershell
scoop update
scoop update --global lertaro-np
```

제거(관리자 터미널):

```powershell
scoop uninstall --global lertaro-np
```

`lertaro-np`는 공식 설치 프로그램을 실행하여 기존 등록 위치 또는 기본 Program Files에 설치합니다. Scoop 디렉터리에는 설치 프로그램과 패키지 기록이 저장됩니다. 업그레이드 시 설치 디렉터리가 유지되며 제거 시 사용자 설정은 보존됩니다. 시작 메뉴에서 Lertaro를 실행하고, 새 터미널을 열어 `lff`를 사용하세요.

Scoop, 수동 설치, WinGet은 하나의 설치를 공유하므로 한 가지 채널로만 관리하세요. 앱 내 업데이터는 Scoop의 버전 기록을 갱신하지 않습니다. WinGet 등록 상태, 동일 버전 재설치, 설치 로그 안내는 [패키지 관리자 가이드](../dev-docs/package-managers.md)(중국어)를 참고하세요.

## 시작하기

1. `Lertaro.App.exe`를 실행해 서비스 설치를 마치고 **설정 → 서비스 상태**에서 초기 인덱싱 진행 상황을 확인하세요. 인덱스 설정에서 드라이브를 선택하거나 폴더를 추가할 수 있습니다.
2. 같은 `Ctrl` 키를 두 번 눌러 빠른 검색을 엽니다. 파일·앱 이름이나 병음을 입력하고 `↑` / `↓`로 선택한 뒤 `Enter`로 열거나 `Ctrl+Enter`로 위치를 표시합니다.
3. **설정 → 플러그인**에서 확장 기능을 활성화하고 설정하세요. 콘텐츠 검색은 먼저 감시 폴더를 설정해야 합니다.

| 기본 단축키 | 동작 및 위치 |
| --- | --- |
| `Ctrl` 두 번 누르기 | 빠른 검색 표시/숨기기 |
| `Ctrl+F` | 빠른 검색에서 전체 검색 창 열기 |
| `Ctrl+O` | 빠른 검색에서 동작 메뉴 열기(전체 창에서는 우클릭) |
| `Alt+P` | 미리보기를 지원하는 창에서 미리보기 패널 전환 |
| `Ctrl+G` | 파일 대화상자에서 최근 탐색한 폴더로 이동 |
| `Ctrl+F2` | 빠른 패널 열기 |

`lff`를 사용하려면 Lertaro App이 실행 중이어야 합니다. 설치 시 PATH 추가 옵션을 선택(Scoop은 자동 선택)한 뒤 새 터미널을 여세요:

```powershell
lff --search 'report' --limit 20
```

더 알아보기: [검색 문법](https://lertaro.github.io/ko-KR/user-guide/search-syntax) · [단축키](https://lertaro.github.io/ko-KR/user-guide/hotkeys) · [명령줄](https://lertaro.github.io/ko-KR/user-guide/cli) · [문제 해결](https://lertaro.github.io/ko-KR/user-guide/troubleshooting)

## 소스에서 빌드하기

Windows에 .NET 10 SDK를 설치한 뒤 소스를 받아 실행하세요:

```powershell
git clone https://github.com/Lertaro/Lertaro.git
cd Lertaro
.\build_and_run.bat
```

이 스크립트는 실행 중인 Lertaro 앱과 서비스를 중지하고 App, Service, CLI 및 플러그인을 빌드한 뒤 개발 빌드를 실행합니다.

릴리스 패키징은 `make.bat`를 사용하며 추가로 PowerShell 7, 64비트 Inno Setup 7, 업데이터 공개 키와 일치하는 `LERTARO_SIGNING_KEY`가 필요합니다. `dist/`에 두 아키텍처의 설치 프로그램, 포터블 ZIP, 서명 파일을 생성합니다. 구성 방법은 [릴리스 가이드](../dev-docs/gitlab-self-hosted-runner.md)(중국어), 플러그인 개발은 [개발자 매뉴얼](https://lertaro.github.io/ko-KR/dev-guide/)을 참고하세요.

## 피드백 및 기여

[이슈](https://github.com/Lertaro/Lertaro/issues)와 Pull Request를 환영합니다. 버그를 제보할 때는 앱 버전, Windows 버전 및 아키텍처, 설치 방식, 재현 단계, 관련 로그를 함께 포함해 주세요. 기여 전 [유지보수 문서](../dev-docs/README.md)(중국어)를 참고하세요.

## 라이선스

[MIT License](../LICENSE).
