# MyNote — 안드로이드 태블릿 다이어리 앱

기획: [doc/다이어리앱_컨셉기획서.md](doc/다이어리앱_컨셉기획서.md)

## 구조

필기 로직과 렌더링을 공통 라이브러리(`MyNote.Core`)에 두고, Android 앱과 WPF 테스트 앱이 같은 코드를 쓴다.
WPF에서 확인한 결과가 Android에서도 같게 나오도록 렌더링은 둘 다 **SkiaSharp**로 한다.

```
MyNote.slnx
├── src/
│   ├── MyNote.Core/      (net10.0)            모델·브러시 계산·렌더러·입력 → mm 좌표 변환
│   ├── MyNote.Wpf/       (net10.0-windows)    Windows 테스트 호스트 (스타일러스/마우스)
│   └── MyNote.Android/   (net10.0-android)    실제 태블릿 앱 (MotionEvent)
└── tests/
    └── MyNote.Core.Tests/ (xUnit)
```

| 폴더 | 내용 |
|---|---|
| `Core/Model` | `Page`(A4 mm), `Stroke`, `InkPoint`(x, y, 시간, 필압, 기울기), `Underlay` |
| `Core/Brushes` | `WidthModel` — 기획서 3.2 굵기 공식 (필압 × 속도, 완만화) |
| `Core/Rendering` | `PageLayout`(mm ↔ px), `PageRenderer`(배경 → 속지 → 필기) |
| `Core/Input` | `StrokeBuilder` — 플랫폼 입력을 mm 획으로 변환 |

새 기능은 가능한 한 `MyNote.Core`에 넣고, 각 플랫폼 프로젝트에는 입력과 화면 연결만 둔다.

## 필요한 도구

- .NET SDK 10 (`dotnet --list-sdks`)
- Android 워크로드: `dotnet workload install android`
- Android SDK (platform 36), JDK 17 — 기본 경로 `%LOCALAPPDATA%\Android\Sdk`
- (선택) Visual Studio 2022 17.14+ / VS Code + C# Dev Kit

## 실행

```powershell
dotnet build MyNote.slnx
dotnet test
dotnet run --project src/MyNote.Wpf
```

Android 태블릿(USB 디버깅 켬)에 설치·실행:

```powershell
dotnet build src/MyNote.Android -t:Run
```

## 입력 규칙

| | WPF 테스트 | Android |
|---|---|---|
| 펜(스타일러스) | 필기, 필압 반영 | 필기, 필압·기울기 반영 |
| 마우스 | 필기 (필압 0.5 고정) | 필기 (에뮬레이터용) |
| 손가락 | 무시 | 무시 (추후 페이지 넘김) |
