# 🚀 YouTubeHomeTool 빌드 및 배포 가이드

본 문서는 **YouTubeHomeTool**의 개발 환경 구축, 소스 빌드, .NET 10 기반의 Self-Contained 단일 실행 파일(`.exe`) 배포 절차 및 배포 후 잔여 파일 정리 방법을 안내합니다.

---

## 💻 요구 사양 (System Requirements)

- **운영체제**: Windows 10 (버전 1809 이상) 또는 Windows 11 (x64)
- **개발 환경 / SDK**:
  - [.NET 10 SDK](https://dotnet.microsoft.com/download)
  - Visual Studio 2026 / Visual Studio Code (C# Dev Kit)
- **런타임 종속성**:
  - **Microsoft Edge WebView2 런타임** (Windows 10/11 기본 탑재 또는 Evergreen 런타임)
  - 애플리케이션이 Self-Contained로 패키징되므로 타겟 PC에 별도의 .NET 런타임 설치가 필요하지 않습니다.

---

## 🛠️ 개발 환경 빌드 및 실행

### Visual Studio 솔루션 실행
솔루션 파일인 [`YouTubeHomeTool.slnx`](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool.slnx)를 Visual Studio에서 열고 `F5` 키를 눌러 디버깅 모드로 실행합니다.

### CLI (명령 프롬프트 / PowerShell) 빌드
```powershell
cd "h:\source\repos\youtube home tool\YouTubeHomeTool"
dotnet build -c Debug
dotnet run -c Debug
```

---

## 📦 단일 실행 파일 (Single-File) 배포

YouTubeHomeTool은 타겟 PC에서 단 하나의 실행 파일만으로 동작할 수 있도록 Self-Contained 단일 파일 패키징 옵션이 [`YouTubeHomeTool.csproj`](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/YouTubeHomeTool.csproj)에 설정되어 있습니다.

### 배포 명령어

프로젝트 루트에서 다음 명령어를 실행하여 `publish/` 디렉터리에 독립 실행형 바이너리를 생성합니다:

```powershell
cd "h:\source\repos\youtube home tool\YouTubeHomeTool"
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "../publish"
```

### 주요 CSPROJ 배포 설정 설명

| 속성 | 설정값 | 역할 및 설명 |
| :--- | :---: | :--- |
| `<PublishSingleFile>` | `true` | 모든 관리 어셈블리를 하나의 `.exe` 파일로 번들링합니다. |
| `<SelfContained>` | `true` | .NET 10 런타임을 포함하여 타겟 PC에 .NET이 없어도 실행됩니다. |
| `<RuntimeIdentifier>` | `win-x64` | 64비트 Windows 타겟으로 네이티브 AOT/호스트를 빌드합니다. |
| `<IncludeNativeLibrariesForSelfExtract>` | `true` | SQLite(`e_sqlite3.dll`) 및 WebView2 등의 네이티브 C++ 라이브러리를 번들에 포함합니다. |
| `<IncludeAllContentForSelfExtract>` | `true` | 앱 아이콘 및 어셋 리소스 파일을 번들에 포함합니다. |
| `<EnableCompressionInSingleFile>` | `true` | 실행 파일 내부의 번들 데이터를 압축하여 파일 크기를 크게 줄입니다. |
| `<DebugType>`, `<DebugSymbols>` | `none` / `false` | 디버그 심볼을 제거하여 최종 바이너리 크기를 최적화합니다. |

---

## 🧹 배포 후 잔여 파일 정리 스크립트

배포 완료 후 `publish` 디렉터리에 생성된 디버그 심볼(`.pdb`)이나 XML 문서 주석(`.xml`)을 제거하여 순수한 실행 파일과 필수 파일만 남길 수 있습니다:

```powershell
# publish 폴더 내 불필요 파일 정리
$publishDir = "h:\source\repos\youtube home tool\publish"
Get-ChildItem -Path $publishDir -Include *.pdb, *.xml -Recurse | Remove-Item -Force -Verbose
```

---

## 🔍 실행 파일 및 데이터 저장 경로

- **실행 파일**: `publish\YouTubeHomeTool.exe`
- **데이터베이스 저장 위치**:  
  `%LOCALAPPDATA%\YouTubeHomeTool\archive.db`
- **캐시된 썸네일 폴더**:  
  `%LOCALAPPDATA%\YouTubeHomeTool\thumbnails\`
- **크래시 및 오류 로그**:  
  `%LOCALAPPDATA%\YouTubeHomeTool\crash.log`
- **기본 내보내기 폴더**:  
  `%USERPROFILE%\Downloads\YouTube_Archives\`

---

## ⚠️ 트러블슈팅

### 1. 포트 5210 충돌
- **증상**: 앱 실행 시 상태창에 `[서버 오류] 시작 실패: ... 이미 사용 중인 주소` 메시지가 출력됨.
- **원인**: 이전 프로세스가 비정상 종료되어 포트가 점유되어 있거나 다른 프로세스가 5210 포트를 사용 중인 경우.
- **해결**:
  ```powershell
  Get-Process -Name YouTubeHomeTool -ErrorAction SilentlyContinue | Stop-Process -Force
  ```

### 2. WebView2 런타임 오류
- **증상**: 앱 실행 시 흰 화면만 나타나거나 충돌 발생.
- **해결**: 최신 [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/ko-kr/microsoft-edge/webview2/)을 다운로드하여 설치합니다.
