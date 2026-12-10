# Code Outline (VS 2019 확장)

VS Code의 "개요"처럼 가벼운 C# 개요 창입니다. CodeMaid Spade 대신 쓰려고 만들었습니다.

## 단축키·마우스 조작

| 조작 | 동작 |
|---|---|
| 클릭 | 그 기호가 있는 줄로 이동 (포커스는 개요에 남음) |
| 더블클릭 | 접힌 region·메서드를 펼치고 코드 전체 선택, 편집기로 포커스 |
| Ctrl+클릭 | 편집기에서 그 메서드·region 블록 접기/펼치기 토글 |
| ▶ 클릭 | 개요 트리만 펼치기/접기 (코드에는 영향 없음) |
| Enter | 선택한 기호로 이동하고 편집기로 포커스 |
| → / ← | 개요 트리 펼치기 / 접기 (접혀 있으면 부모로) |
| ↑ / ↓ | 개요 항목 이동 |
| 목록에서 글자 입력 | 필터 상자로 입력됨 |
| Esc | 필터 지우기 |
| 툴바 | 모두 펼치기 · 모두 접기 · 커서 따라가기(기본 켜짐) · 정렬(위치/이름/종류) |

## 기능

- `#region` → 클래스 → 멤버 트리 (메서드는 파라미터까지, 필드·상수·속성·이벤트는 ` : 타입`까지 표시)
- region은 테두리 없는 `#` 표시
- 클릭: 해당 줄로 이동 / Enter: 이동하고 편집기로 포커스
- 더블클릭: 접혀 있던 region·메서드를 펼치고 그 기호의 코드 전체 선택 (메서드는 선언~닫는 중괄호, region은 `#region`~`#endregion`) 후 편집기로 포커스
- Ctrl+클릭(토글): 편집기에서 그 기호의 코드 블록을 접기/펼치기. 접혀 있거나 감싼 region이 접혀 있으면 그 블록과 감싼 region만 펼침 (안쪽의 다른 접힘은 그대로). region 항목도 대상 (메서드는 메서드 본문, region은 `#region` 블록)
- 편집기로 포커스할 때 디자이너 탭이면 코드 보기로 전환
- ▶ 화살표로만 펼치기/접기, 모두 접기/모두 펼치기 버튼
- 필터 상자 (목록에서 바로 타이핑해도 필터로 들어감, Esc로 지우기)
- 커서 따라가기 토글(기본 켜짐, 메서드·region 단위), 정렬(위치/이름/종류) — 설정은 저장됨
- 입력이 멈추고 0.5초 뒤 백그라운드에서 문법 트리만 분석 (저장과 무관, 창이 숨겨져 있으면 분석 안 함)

## 설치

1. Visual Studio를 모두 닫습니다.
2. `CodeOutline.vsix`를 더블클릭해 설치합니다.
3. VS 실행 후 **보기 > 다른 창 > Code Outline**.

제거: **확장 > 확장 관리 > 설치됨 > Code Outline > 제거**.

## 빌드

VS 확장 개발 워크로드 없이 NuGet(Microsoft.VSSDK.BuildTools)으로 빌드합니다.

```powershell
& "C:\Program Files (x86)\Microsoft Visual Studio\2019\Community\MSBuild\Current\Bin\MSBuild.exe" src\CodeOutline\CodeOutline.csproj -restore -p:Configuration=Release
```

결과: `src\CodeOutline\bin\Release\CodeOutline.vsix`

새로 빌드해 배포할 때마다 버전을 올려야 합니다. 같은 버전이면 VSIX 설치 시 "이미 설치되어 있습니다" 오류가 납니다. 고칠 곳은 두 군데입니다.

- `src\CodeOutline\source.extension.vsixmanifest`의 `Identity Version`
- `src\CodeOutline\Properties\AssemblyInfo.cs`의 `AssemblyVersion` / `AssemblyFileVersion`

그리고 아래 버전 기록에 한 줄 추가합니다.

## 버전 기록

| 버전 | 변경 내용 |
|---|---|
| 1.0.15 | 마켓플레이스 준비: 아이콘·미리보기 이미지, 영문 설명, 라이선스·태그·저장소 주소를 매니페스트에 추가 |
| 1.0.14 | 상자 선택 → 다중 커서 기능(1.0.6에서 추가)을 제거하고 Code Edit Plus로 옮김 · README 상단에 단축키 표 추가 |
| 1.0.13 | Ctrl+클릭을 접기/펼치기 토글로 변경, region 항목도 토글 (안쪽에 접힌 메서드가 있어도 region 자체를 접음) |
| 1.0.12 | 접기를 트리플클릭 대신 Ctrl+클릭으로 변경 |
| 1.0.11 | 더블클릭 토글을 되돌림: 더블클릭은 항상 펼치고 전체 선택, 접기는 다시 트리플클릭 |
| 1.0.10 | 긴급 수정: 개요에서 메서드 이름 글자를 클릭·더블클릭하면 VS가 강제 종료되던 문제 (1.0.9에서 생김). 행 클릭 처리 전체에 예외 방어 추가 |
| 1.0.9 | 버그 수정: ▶ 버튼을 빠르게 두 번 눌러도 코드가 접히거나 선택되지 않음 · 감싼 region이 접혀 있을 때 첫 더블클릭에 region과 메서드를 함께 펼침 (이전엔 안 보이는 메서드만 접어서 헛돌았음) |
| 1.0.8 | 트리플클릭 접기를 없애고 더블클릭을 토글로 변경: 펼쳐져 있으면 접고, 접혀 있으면 펼친 뒤 코드 전체 선택 |
| 1.0.7 | 개요 항목 트리플클릭 시 편집기에서 그 메서드(또는 region) 블록을 접음 |
| 1.0.6 | 휠클릭(Alt+드래그) 상자 선택에서 방향키·Home/End·Ctrl+방향키를 누르면 줄마다 커서로 풀어 모든 커서가 함께 이동 |
| 1.0.5 | 커서 따라가기가 region도 따라감 (메서드 밖·region 안이면 region 선택) · 커서 따라가기 기본값을 켜짐으로 변경 |
| 1.0.4 | 더블클릭으로 코드 전체를 선택할 때, 코드에서 접혀 있던 region·메서드 등(선택 범위 안과 감싼 영역)을 펼침 |
| 1.0.3 | region 표시를 테두리 없는 `#`으로 변경 (글자 크기 14) |
| 1.0.2 | region 아이콘을 폴더 대신 `#` 표시로 변경 · 필드·상수·속성·이벤트에 ` : 타입` 표시 · 모두 펼치기 버튼 추가 |
| 1.0.1 | 더블클릭으로 기호의 코드 전체 선택 · 재분석 시 스크롤 위치 유지 |
| 1.0.0 | 첫 버전: region/클래스/멤버 트리(파라미터 표시), 클릭 이동, 필터, 커서 따라가기, 정렬, 모두 접기, 0.5초 디바운스 백그라운드 분석 |

## 파서만 VS 밖에서 확인

```powershell
dotnet run --project tests\OutlineDump -c Release -- "<파일.cs>" [커서줄]
```

## 구조

| 파일 | 역할 |
|---|---|
| `OutlineModel.cs` | Roslyn 문법 트리 → 개요 노드 (region 포함 관계 계산, 커서 위치의 기호 찾기) |
| `OutlineControl.xaml(.cs)` | 도구 창 UI, 문서 추적, 디바운스 분석, 이동, 필터, 커서 따라가기 |
| `OutlineRow.cs` | 화면 한 줄 (들여쓰기, 아이콘, 필터 강조) |
| `ActiveViewTracker.cs` | 마지막으로 포커스된 편집기 추적 (MEF) |
| `CodeOutlinePackage.cs/.vsct` | 패키지, 보기 > 다른 창 메뉴 |

## 마켓플레이스 게시

`marketplace/` 폴더에 게시용 파일이 있습니다: `overview.md`(마켓 소개 페이지, 영문), `publishManifest.json`(VsixPublisher 설정).

- 웹: [marketplace.visualstudio.com/manage](https://marketplace.visualstudio.com/manage) → 게시자 `kimhans` → New extension → Visual Studio → VSIX 업로드, 소개에 `overview.md` 내용 붙여넣기
- 명령줄: `VsixPublisher.exe publish -payload <VSIX> -publishManifest marketplace\publishManifest.json -personalAccessToken <Azure DevOps PAT>`
  (VsixPublisher.exe는 Microsoft.VSSDK.BuildTools NuGet 패키지의 `tools\vssdk\bin` 안에 있음)
## 라이선스

MIT. [LICENSE](LICENSE) 참고.

