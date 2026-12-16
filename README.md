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
├── tests/
│   └── MyNote.Core.Tests/ (xUnit)
├── assets/               앱 공용 이미지 (생성물: 필기구 아이콘, WPF 창 아이콘)
└── tools/AssetGen/       doc/ 원본 → assets/·Android 런처 아이콘 생성 (솔루션 밖)
```

| 폴더 | 내용 |
|---|---|
| `Core/Model` | `Page`(A4 mm), `Stroke`, `InkPoint`(x, y, 시간, 필압, 기울기), `LineStyle`, `Underlay` |
| `Core/Brushes` | `BrushCatalog`(브러시 6종 특성), `WidthModel` — 기획서 3.2 굵기 공식 |
| `Core/Geometry` | `StrokeSampler`(보간·굵기·뾰족한 끝), `LinePattern`(점선·대시), `HitTest`, `Rng`(재현 가능한 난수) |
| `Core/Rendering` | `PageLayout`(mm ↔ px), `StrokePainter`, `PageRenderer`(비트맵 캐시, 형광펜은 글자 아래) |
| `Core/Editing` | `EditorSession`(한 페이지의 입력·지우개·실행 취소), `NotebookSession`(페이지 이동·추가·삭제), `ToolSettings`, `UndoStack` |
| `Core/Storage` | `.dnote` 형식(`InkCodec`, `NotebookSerializer`, `DnotePackage`), `Workspace`(자동 저장·복구), `NotebookLibrary` |

새 기능은 가능한 한 `MyNote.Core`에 넣고, 각 플랫폼 프로젝트에는 입력과 화면 연결만 둔다.

## 필요한 도구

- .NET SDK 10 (`dotnet --list-sdks`)
- Android 워크로드: `dotnet workload install android`
- Android SDK (platform 36), JDK 17 — 기본 경로 `%LOCALAPPDATA%\Android\Sdk`
- (선택) Visual Studio 2022 17.14+ / VS Code + C# Dev Kit

## 이미지 리소스

원본은 `doc/Logo.png`(앱 아이콘)와 `doc/drawing_icon_set/png/`(필기구 분류 아이콘)이다.
원본을 바꾸면 아래 명령으로 다시 만든다. Android 런처 아이콘(`Resources/mipmap-*`), `assets/` 이미지가 갱신된다.

```powershell
dotnet run --project tools/AssetGen
```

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

## 저장

`.dnote`는 기획서 5장 구조의 ZIP 파일이다 (manifest.json, pages/*.json, pages/*.ink, thumbs/*.webp, cover/cover.json).

| | WPF | Android |
|---|---|---|
| 노트 파일 | `문서\MyNote\*.dnote` (열기·다른 이름으로 저장 가능) | 앱 내부 저장소 `files/notebooks` (가져오기·내보내기) |
| 작업 폴더 | `%LOCALAPPDATA%\MyNote\work` | `files/work` |

- 획을 끝내고 1.5초 뒤 바뀐 페이지만 작업 폴더에 저장한다.
- 창을 닫거나 노트를 바꿀 때(Android는 백그라운드로 갈 때) `.dnote`로 묶는다. 임시 파일을 다시 읽어 검증한 뒤 교체한다.
- 묶기 전에 꺼졌으면 다음 실행 때 작업 폴더에서 복구한다. 마지막 노트와 페이지로 다시 연다.
- `.ink`는 획마다 원본 입력점과 조절값을 담은 이진 형식이다. 머리·점 길이를 함께 적어 다음 버전에서 값을 덧붙여도 읽을 수 있다.

## 입력 규칙

| | WPF 테스트 | Android |
|---|---|---|
| 펜(스타일러스) | 필기, 필압·기울기 반영 | 필기, 필압·기울기 반영 |
| 펜 뒤쪽 | 지우개 | 지우개 |
| 마우스 | 필기 (필압 0.5 고정) | 필기 (에뮬레이터용) |
| 손가락 | 무시 | 무시 (손바닥이 먼저 닿아도 펜만 따라감, 추후 페이지 넘김) |

WPF 단축키: `1`~`6` 브러시, `E` 지우개, `Ctrl+Z`/`Ctrl+Y` 실행 취소/다시 실행, `PageUp`/`PageDown`(또는 ←/→) 페이지 넘김.
Android: 손가락 한 개로 좌우로 밀어 넘김. 펜이 닿아 있거나 가까이 있는 동안과 뗀 직후 0.5초는 무시한다.
