# 한영픽스 (HanEngFix)

영문/한글 입력 상태를 잘못 두고 친 글(`dkssudgktpdy` → `안녕하세요`, `ㅗ디ㅣㅐ` → `hello`)을 **단축키 한 번으로 되돌리는 Windows 유틸리티**입니다. 인터넷을 쓰지 않고, 입력한 글을 저장하거나 보내지 않습니다.

- 소개·다운로드: https://keisoft.kr/hanengfix/
- Windows 10 / 11 (x64), WPF (.NET 10), NuGet 패키지 없음

![한영픽스 화면](docs/screenshot.png)

[![소개 영상 (22초)](docs/intro-poster.jpg)](docs/intro-short.mp4)

## 기능

- **양방향 변환**: 영타 ↔ 한글 자동 감지. 표준 두벌식 (복모음, 겹받침, 연음 규칙)
- **커서 앞 단어 자동 변환**: 선택이 없으면 `Shift+Home`으로 줄 앞부분을 잡고, 마지막 공백·괄호 뒤 단어만 변환
- **마지막 구간만 변환**: `안녕하세요(ㅗ디ㅣㅐ`처럼 앞이 정상이면 뒤 구간만 변환 (옵션)
- **입력 상태 자동 전환**: 변환 후 한/영 키를 한 번 눌러 입력 상태를 맞춤
- **단축키**: 한/영 키 두 번(기본), `Ctrl+Shift+K`, `Alt+Space`, `Ctrl+Alt+Space`, `F9`, 직접 지정
- 트레이 상주, Windows 시작 시 자동 실행(기본 켜짐), 다크 모드
- 설정은 `%APPDATA%\HanEngFix\settings.json`

## 빌드

[.NET 10 SDK](https://dotnet.microsoft.com/)가 필요합니다. UI는 공용 `ZipRushTheme`(`ZipRushTheme.xaml`, `ZipRushDark.cs`)를 링크로 가져오는데 이 저장소에는 들어 있지 않으므로, 저장소 루트의 `_Shared\ZipRushTheme\` 폴더에 두어야 빌드됩니다.

```powershell
dotnet run --project HanEngFix
```

단일 실행 파일로 배포하려면:

```powershell
dotnet publish HanEngFix -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

## 구조

```
HanEngFix/Services/HangulConverter.cs     두벌식 변환 엔진
HanEngFix/Services/HotkeyService.cs       전역 단축키 (RegisterHotKey, 한/영 키 두 번은 저수준 훅)
HanEngFix/Services/TextReplaceService.cs  클립보드 + SendInput으로 선택 영역 치환
HanEngFix/Services/TrayIconService.cs     트레이 아이콘
HanEngFix/Services/StartupService.cs      시작 프로그램 등록
HanEngFix/Models/AppSettings.cs           설정 (JSON)
docs/                                     README용 화면·소개 영상
```

한/영 키 두 번 단축키는 키보드 훅을 설치하지만 한/영 키 외의 입력은 보지 않고 그대로 통과시킵니다.
