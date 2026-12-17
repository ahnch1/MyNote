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
| `Core/Model` | `Page`(A4 mm), `Stroke`(펜촉 각도·스프레이 조절값 포함), `InkPoint`(x, y, 시간, 필압, 기울기), `LineStyle`, `Underlay`, `Cover` |
| `Core/Brushes` | `BrushCatalog`(브러시 31종 특성), `NibShape`(펜촉 모양), `TextureStyle`·`SprayStyle`, `WidthModel` — 기획서 3.2 굵기 공식 |
| `Core/Geometry` | `StrokeSampler`(보간·굵기·속도·뾰족한 끝), `LinePattern`(점선·대시), `HitTest`, `Rng`·`Noise`(재현 가능한 난수·잡음) |
| `Core/Rendering` | `PageLayout`(mm ↔ px), `StrokePainter`(연속선·연필) + `NibPainter`·`TexturePainter`·`SprayPainter`, `PageRenderer`(비트맵 캐시, 형광펜은 글자 아래), `UnderlayRenderer`, `CoverRenderer`, `PageExporter`(PDF·PNG), `ThumbnailCache` |
| `Core/Editing` | `EditorSession`(한 페이지의 입력·지우개·실행 취소), `NotebookSession`(페이지 이동·추가·삭제·순서 바꾸기), `ToolSettings`, `UndoStack` |
| `Core/Storage` | `.dnote` 형식(`InkCodec`, `NotebookSerializer`, `DnotePackage`), `Workspace`(자동 저장·복구), `NotebookLibrary`(노트 목록·삭제·휴지통·백업) |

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

`.dnote`는 기획서 5장 구조의 ZIP 파일이다 (manifest.json, pages/*.json, pages/*.ink, assets/*.webp, thumbs/*.webp, cover/cover.json).

| | WPF | Android |
|---|---|---|
| 노트 파일 | `문서\MyNote\*.dnote` (열기·다른 이름으로 저장 가능) | 앱 내부 저장소 `files/notebooks` (가져오기·내보내기) |
| 작업 폴더 | `%LOCALAPPDATA%\MyNote\work` | `files/work` |

- 획을 끝내고 1.5초 뒤 바뀐 페이지만 작업 폴더에 저장한다.
- 창을 닫거나 노트를 바꿀 때(Android는 백그라운드로 갈 때) `.dnote`로 묶는다. 임시 파일을 다시 읽어 검증한 뒤 교체한다.
- 묶기 전에 꺼졌으면 다음 실행 때 작업 폴더에서 복구한다. 마지막 노트와 페이지로 다시 연다.
- 넣은 이미지는 방향을 바로잡고 긴 변 2480px 이하로 줄여 `assets/`에 WebP로 복사한다. 원본을 지워도 노트는 그대로다. 어느 페이지에서도 쓰지 않는 이미지는 묶을 때 지운다.
- `.ink`는 획마다 원본 입력점과 조절값을 담은 이진 형식이다. 머리·점 길이를 함께 적어 다음 버전에서 값을 덧붙여도 읽을 수 있다.

## 노트와 페이지 관리 (기획서 3.5, 8장 6단계)

| 기능 | WPF | Android |
|---|---|---|
| 페이지 목록 | 아래쪽 **목록**, 쪽 번호 클릭, `Ctrl+L` | 아래쪽 **목록**, 쪽 번호 누르기, 노트 ▾ |
| 페이지 삭제 | 아래쪽 **페이지 삭제**, 페이지 목록의 **삭제** | 같음 |
| 노트 삭제 | 책장 카드의 **삭제** | 책장 카드의 **삭제**, 노트 ▾ → 이 노트 삭제 |
| PDF·PNG | **내보내기 ▾**: PDF(모든 페이지), PNG(이 페이지·모든 페이지) | 노트 ▾: PDF(모든 페이지), PNG(이 페이지) |
| 백업 | **내보내기 ▾** → 백업 만들기·백업에서 가져오기 | 노트 ▾ → 같음 |

- **페이지 목록**: 미리보기 격자. 누르면 그 쪽으로 간다. ◀ ▶로 순서를 바꾸고, 보던 쪽은 그대로 보여 준다. 미리보기는 페이지가 바뀔 때만 다시 그린다.
- **페이지 삭제**: 확인 후 삭제. 직후 6초 동안 아래쪽 막대의 **되돌리기**로 같은 자리에 되살린다 (그 페이지의 실행 취소 기록도 이어진다). 마지막 한 쪽은 지울 수 없다.
- **노트 삭제**: 확인 후 작업 폴더의 `trash/`로 옮기고 30일 뒤 앱을 열 때 비운다. 책장에서 바로 **되돌리기**할 수 있다. 지금 연 노트를 지우면 가장 최근의 다른 노트(없으면 새 노트)를 먼저 연다.
- **PDF**: A4(595×842pt), 획·속지는 벡터. **PNG**: 200dpi(1654×2339px), 이름은 `제목_03.png`.
- **백업**: 모든 노트(.dnote)를 `MyNote_백업_yyyyMMdd_HHmm.zip` 하나로 묶는다. 가져올 때는 노트마다 검증해 보관 폴더에 넣고, 이미 있는 노트는 덮어쓰지 않고 번호를 붙인다. 읽을 수 없는 항목은 건너뛴다.

## 브러시 (기획서 3.1)

| 분류 | 브러시 | 그리는 방식 |
|---|---|---|
| 펜 | 볼펜, 젤펜, 마른 볼펜, 만년필 | 연속선 (마른 볼펜은 잉크가 갈라지는 질감) |
| 연필 | 연필 | 흑연 입자 질감, 기울이면 넓게 |
| 붓 | 가는 붓펜, 굵은 붓펜, 낡은 깃펜, 거친 깃펜 | 연속선 / 깃펜은 가장자리가 거칠고 잉크가 갈라짐 |
| 캘리그라피 펜촉 | Concave 45, Concave Grit 45, Bow 45, Extra Fine 45, Medium 45, Wave 45, Comb 45, Oval 45, Dip | 펜촉 모양을 경로를 따라 이어 찍기 |
| 스프레이 | Splatter, Burst, Cloud, Smoke spray, Wild smoke, Scatter, Poof, Clumps, Open scatter, Pow, Dust, Dust spray | 입자 흩뿌리기 |
| 형광펜 | 형광펜 | 반투명, 글자 아래 |

- 도구 막대에는 분류만 있고, 선택된 분류를 다시 누르면 견본과 함께 브러시 목록이 열린다.
- **펜촉 각도**(0~180°, 기본 45°): 펜촉 날과 같은 방향의 획은 가늘고, 수직인 획은 굵다. 설정(⋯)에서 바꾼다.
- **스프레이 조절값**: 밀도, 입자 크기, 흩어짐, 불투명도 (설정 ⋯). 필압이 셀수록 많이·크게 뿌리고, 빠르게 그으면 성기다. 선 타입 무늬는 쓰지 않는다.
- 질감·입자는 획마다 저장한 시드와 위치별 난수로 그려, 저장했다 다시 열어도 같은 모양이 나온다.
- 펜촉 각도와 스프레이 조절값은 `.ink` 획 머리 뒤에 덧붙여 저장한다. 이전 파일은 기본값(45°, 배수 1)으로 연다.

## 꾸미기 (기획서 6장)

- **속지**: `doc/notebook_underlay_samples`의 17종을 벡터로 다시 그린 것 + 대학노트, 모두 18종. 종류별로 줄·칸 간격, 선 색, 종이색, 그림일기 그림 영역·칸 크기, 원고지 색(적·녹·회)을 바꾼다. 이 페이지 또는 모든 페이지에 적용(실행 취소 가능), 새 페이지 기본값으로 지정.
- **표지**: 단색, 줄무늬, 물방울, 체크, 가죽, 천, 사용자 사진. 제목·연도 라벨의 위치와 색. `cover/cover.json`과 `cover/` 이미지로 저장한다.
- **책장**: 노트 커버를 격자로 보여 주고, 누르면 그 노트를 연다.

## 이미지 (기획서 3.4)

- **사진 넣기**: PNG·JPG·WEBP. WPF는 파일 대화상자 외에 파일을 끌어다 놓거나 `Ctrl+V`(캡처한 그림·복사한 파일)로도 넣을 수 있다.
- 넣으면 **이미지 편집** 모드로 바뀌고 선택된다. 이 모드에서는 필기하지 않는다.
  - 이미지를 끌어 옮기기, 모서리 손잡이로 크기 조절(비율 유지), 위쪽 동그라미로 회전(0·90·180·270° 근처에서 맞춤)
  - 빈 곳을 누르면 선택 해제, `Delete` 또는 **이미지 삭제**로 삭제. 모두 실행 취소된다.
  - Android는 이미지 편집 모드에서 손가락으로도 옮길 수 있고, 빈 곳을 민 손가락은 페이지를 넘긴다.
- 이미지는 언더레이 위, 필기 아래에 그린다.

## 입력 규칙

| | WPF 테스트 | Android |
|---|---|---|
| 펜(스타일러스) | 필기, 필압·기울기 반영 | 필기, 필압·기울기 반영 |
| 펜 뒤쪽 | 지우개 | 지우개 |
| 마우스 | 필기 (필압 0.5 고정) | 필기 (에뮬레이터용) |
| 손가락 | 무시 | 무시 (손바닥이 먼저 닿아도 펜만 따라감, 추후 페이지 넘김) |

WPF 단축키: `1`~`6` 분류(펜·연필·붓·펜촉·스프레이·형광펜), `E` 지우개, `I` 이미지 편집, `Ctrl+V` 이미지 붙여 넣기, `Ctrl+L` 페이지 목록, `Delete` 이미지 삭제, `Ctrl+Z`/`Ctrl+Y` 실행 취소/다시 실행, `PageUp`/`PageDown`(또는 ←/→) 페이지 넘김.
Android: 손가락 한 개로 좌우로 밀어 넘김. 펜이 닿아 있거나 가까이 있는 동안과 뗀 직후 0.5초는 무시한다.
