# 확정 사실 누적 (findings) — NexysDraft

규칙: 확정 사실만 기록, 각 항목에 근거. 추정은 UNVERIFIED. 새 세션은 이 파일부터 읽는다.

## 2026-10-29 draft1

### 환경·도구
- .NET SDK 8.0.425(`%LOCALAPPDATA%\Microsoft\dotnet`), Node 24.22, Vite 6.4, WebView2 Evergreen(Edge). Python 3.13(기본)에는 PIL이 없고 `Python312`에 PIL+numpy가 있다(tools/pixel_diff.py는 Python312로 실행).
- LibreDWG 0.14 win64가 latest 릴리스(GitHub API). `dwg2dxf` 읽기 R13~R2018, `dxf2dwg` 쓰기 r12/r14/**r2000(기본)**/r2004, r2007+ 미지원. 상세 docs/libredwg.md.
- dwg2spdf(C:\Projects\dwg2spdf-ralph-starter\dwg2spdf)는 `uv run --no-sync --project <dir> dwg2spdf convert <dwg> --out <dir> --merge --converter libredwg`로 호출. `.dwg`만 입력으로 받는다(cli.py `_stage_files`).

### DXF/DWG 형식
- LibreDWG `dwg2dxf` 출력은 AC1024(2010) 파일도 문자열을 `$DWGCODEPAGE`(ANSI_949) 바이트로 쓴다(UTF-8 아님). 사용자 샘플 7개 모두 ANSI_949. 값 단위로 "ASCII → 엄격 UTF-8 → 코드페이지" 순으로 디코딩하면 한글 깨짐 0건(work/gates/d1_korean.txt).
- MTEXT 서식: 샘플에 `\fGulimChe|b1|i0|c129|p49;`, `\f굴림|…`, `\fHeadline R|…`, `\P`, `\W`, `\T`, `\H…x`, `\U+2460`, `{}`가 실제로 쓰인다. `\M+` 이스케이프는 샘플에 없음.
- `dxf2dwg`(0.14)는 **MTEXT text_height를 0으로 기록**한다(자기 DXF 왕복에서도, u01 187개 전부). 대책: R2000 내보내기 시 `\H<높이>;` 절대 높이 코드 접두.
- `dxf2dwg`는 BLOCK_RECORD 핸들이 0인 블록을 찾지 못해(`Unknown INSERT.block_header`) 블록 내용을 버린다. `$HANDSEED`보다 큰 핸들이 테이블/VERTEX/ATTRIB에 있는 DXF가 있어, 새 핸들은 파일 안의 모든 5/105 코드 최대값+1부터 발급해야 충돌이 없다.
- `dxf2dwg`에 MTEXT 코드 50(회전각)을 주면 "Invalid DXF code 50 for MTEXT"로 실패한다 → 항상 11/21/31(X축 방향)로 쓴다.
- `dxf2dwg` 속도는 파일 크기에 초선형: 200 KB 2 s, 600 KB 109 s, 1.0 MB 278 s, 1.7 MB·21 MB는 300 s 초과.
- 우리 R2000 DXF를 dxf2dwg→dwg2dxf로 돌리면 LINE·LWPOLYLINE·POLYLINE·CIRCLE·ARC·ELLIPSE·INSERT 좌표가 1e-12 이내로 일치한다(사용자 도면 6개, work/gates/d1b_dwg_roundtrip.txt). TEXT는 u01 1개·u05 4개가 사라진다(UNVERIFIED 원인). u06(동적 블록 도면)은 `*U` 표현 블록 내용이 사라져 LINE 752→357.
- 리더는 OCS 법선 (0,0,-1)인 CIRCLE/ARC/LWPOLYLINE/TEXT/INSERT를 읽을 때 WCS로 정규화한다(x 부호 반전, 각도 180-a, bulge 부호 반전).

### 앱·렌더
- WebGL 선 패스(1회 drawArrays, 190만 세그먼트) + Canvas2D 오버레이(텍스트·솔리드 채움·선택·스냅)로 10만 엔티티 팬·줌 중앙값 0.6~1.5 ms(work/selftest/perf/gates.txt). 글꼴은 STYLE의 TTF 파일명→패밀리 매핑, .shx·미상은 'Malgun Gothic' 폴백.
- 10만 엔티티(21.5 MB DXF) 열기 분해: 토큰화 0.31~0.54 s, 엔티티 생성 0.61~0.90 s, JSON 직렬화 0.49~0.65 s(Utf8JsonWriter), 페이지 기하 0.44~0.52 s, 첫 프레임 0.15 s. Server GC(`DOTNET_gcServer=1`)에서 합계 2.08 s(워크스테이션 GC 2.76 s).
- 사용자 경로 셀프테스트(`--selftest`) 전 항목 PASS: 사용자 DWG 열기(LibreDWG 118 ms) → 한글 TEXT/MTEXT 12건 깨짐 0 → 창 선택 4 → MOVE/COPY 명령줄 → 스냅 END → LINE/CIRCLE/PLINE/DLI 그리기(치수 100.00) → 더블클릭 텍스트 편집 "한글 수정 TEXT" → 새 레이어·끄기 → Undo/Redo → DXF 저장·재열기 동일(25=25) → DWG 저장(99 ms)·재열기 좌표 25/25 → PDF(dwg2spdf, 2.0 s) → accent 테두리 0 → WS 187 MB → UI 정지 0.

### 관문 최종 (2026-10-29 저녁)
- xUnit 22/22 통과(13 m 33 s, dxf2dwg 시간 포함). DXF 자체 왕복(a) 12/12 PASS, 좌표 maxErr 0.0. 한글 7,673건 중 422건 한글, 깨짐 0.
- `--stress --iter 20`: 예외 0, 300 ms 정지 0, 메모리 +153 MB(최종, Server GC; 이전 +147) / +113 MB(워크스테이션 GC, 정지 1회); 40회 +165 MB → 20→40회 구간 +18 MB(초기 상승 후 완만, 원인 UNVERIFIED).
- 10만 엔티티 열기 1.86 s(Server GC·QuickJitForLoops off, csproj에 고정), 팬·줌 0.6~1.4 ms.
- 문서 교체 시 강제 gen2 GC(Server GC, 비동시)는 UI 정지 >300 ms로 나타난다 → 제거. Close()의 Optimized 수집만 유지.
- 목업 vs 구현(tools/pixel_diff.py): 헤더 0.87·파일 레일 0.81·푸터 0.97 OK, 우측 레일 0.58·툴바 0.58·명령줄 0.67 DIFF(행 수·자리표시자 차이), 패널 열 경계 좌측 레일 2 px 차이.

## 2026-10-30 draft2

### ODA File Converter (개발 PC 검증 전용)
- 27.1.0이 `C:\Program Files\ODA\ODAFileConverter 27.1.0\`에 있다(Program Files 탐색·레지스트리 Uninstall·시작 메뉴 .lnk 세 경로 모두 일치, where.exe에는 없음). config/dev.json에 기록, tools/oda.py·OdaGateTests가 사용. 더미 변환 DXF→DXF 1.2 s.
- ODA는 폴더 단위 변환이며 `.err` 파일로 오류를 돌려준다. 읽기 실패 시 0바이트 출력 파일이 남는 경우가 있다(u01·u07 DWG 1차).

### DXF 호환 (F1)
- nanoCAD는 AC1015/AC1018/AC1024 DXF의 cp949 바이트 문자열을 "??"로 보인다(사용자 실측) → 라이터는 모든 비ASCII를 `\U+XXXX`로 쓰는 순수 ASCII 출력으로 바꿨다. ODA DXF→DXF 재변환: 사용자 도면 7개 + 생성 5개 + selftest 모두 읽기 오류 0, 엔티티 수·레이어 수(ODA가 추가하는 Defpoints 제외) 일치, 한글 문자열(글자만 비교) 동일(work/gates/f1_oda_dxf.txt).
- ODA는 MTEXT 줄 끝 공백을 지우고 `\S1^2;`를 `\S1<U+FFF2>;`로 다시 쓴다. 치수가 있으면 Defpoints 레이어를 만든다.
- nanoCAD "24/25": ODA 재변환에서는 25/25(INSERT 16·ATTRIB 16·DIMENSION 4·HATCH 1·LINE·CIRCLE·LWPOLYLINE·TEXT) — 빠진 엔티티 미특정(UNVERIFIED).

### DWG 쓰기 (F2) — docs/libredwg.md 표
- ODA는 LibreDWG 0.14 dxf2dwg의 기본 출력(LAYOUT/PLOTSETTINGS 포함)을 하나도 읽지 못한다. OBJECTS를 루트 DICTIONARY 하나로 줄이고 BLOCK_RECORD 340 링크를 빼면 읽는다(varE). nanoCAD RECOVER 원인("AcDbLayout ModelType flag invalid")과 같은 뿌리로 추정(UNVERIFIED — nanoCAD 재확인 필요).
- 소스의 낮은 핸들(`*Paper_Space` ENDBLK 1F)이 dxf2dwg 내부 핸들과 충돌해 ODA가 0바이트를 낸다 → BLOCK/ENDBLK 핸들 재발급.
- dxf2dwg는 엣지형 HATCH 경계를 버린다(폴리라인·타원 루프는 유지) → R2000 내보내기에서 엣지 루프를 폴리라인 루프로 테셀레이션. dxf2dwg 왕복 뒤 MTEXT rect_width가 1.0이 된다 → PDF·페이지 렌더는 폭 < 2×높이를 "줄바꿈 없음"으로.
- draft1 리더 결함: HATCH 루프를 붙이지 않아 파일의 해치가 전부 경계 0개였다(nanoCAD 해치 미표시의 원인 일부). 수정.
- u06(동적 블록) DWG는 우회 후에도 ODA "Object improperly read"(blockers #9). u03은 dxf2dwg 300 s 초과(SKIP).

### PDF 내장 (F3)
- 자체 PDF 1.4 라이터(Pdf/PdfWriter·TrueTypeFont·SheetDetector·DrawingPdf): 맑은 고딕(C:\Windows\Fonts\malgun.ttf, 13 MB) 글리프 제로잉 서브셋(CIDFontType2·Identity-H·ToUnicode), Flate 콘텐츠. dwg2spdf 의존 제거.
- 시트 감지: 블록 인서트 ≥2(겹침 ≤5 %, 중심 포함 ≥60 %) 또는 같은 크기 사각형 반복. u05 9시트+rest 10쪽, u04 3쪽, u07 2쪽, 나머지 1쪽.
- pdftotext 추출률(work/gates/f3_pdf.txt): u01 99.25 %, u02 100 %, u03 100 %, u04 99.75 %, u05 99.52 %, u06 96.0 %, u07 99.01 %, selftest 100 %. 1 MB 도면(u05) 2.1 s, 1.7 MB(u03) 1.7 s. PDF 크기 28 KB~943 KB.
- Malgun Gothic OS/2 sCapHeight 기준 글꼴 크기 = 높이/CapHeightEm(≈0.72 em).

### CLI·스킬 (F4)
- `--script` 러너(ScriptRunner): 명령 19종, result.json(줄별 result/error/ms), exit 0/1/2, `AttachConsole`로 stdout. `--skilltest`: SKILL.md 예시 2 실행 → PDF 1쪽·텍스트 2 → pdftotext "600"·"2000" 발견, 0.63 s.

### 최종 관문 (2026-10-30 저녁)
- F1 ODA DXF→DXF: 12/12 PASS(읽기 오류 0, 엔티티 동일, 레이어 집합 동일, 한글 글자 동일). 리더가 모든 문자열의 U+ 이스케이프를 읽을 때 풀도록 바꿈(레이어·블록명 포함).
- F2 ODA DWG→DXF: u02(238 s)·u04(136 s, HATCH 54/54)·g01·g02·g03·selftest PASS. u01 0바이트(무오류), u06·u07 BlockBegin owner invalid, u05 타임아웃, u03 SKIP, g04 SPLINE 소실.
- F3 pdftotext: 11/12 ≥99 %(u06 96 %). g02 68.75 → 100 %(MTEXT 범위 추정).
- `--selftest` 전 항목 PASS(UI 정지 0 — 감시자를 페이지 준비 뒤에 시작), `--skilltest` 8/8, `--stress --iter 40`: 20→40회 +20.8 MB(관문 100 MB PASS), 정지 1회 439 ms(테스트 스위트의 dxf2dwg와 동시 실행 중).
- dist: app/dist/NexysDraft.exe 211 MB + tools/libredwg + wwwroot, `--shot`·`--script` 스모크 OK.
- F5: 새 clone(github.com/Kim-Hakseong/nexysdraft, private) 빌드 → dotnet test 26/26(15 s) → --selftest PASS → 태그 v0.2.0-draft2. 추적 파일에 사용자 도면·회사명 0건.

## 2026-10-30 draft3

### LibreDWG (G0) — docs/libredwg.md, docs/libredwg-build.md
- MSYS2(winget) + mingw64로 LibreDWG master `33bfac15`(0.14.8679) 정적 빌드 1회차 성공. 패치 없음. 번들 교체.
- ODA 대리 관문(사용자 도면 7개): 0.14 **1/7**(u04 126 s, u02·u03·u05 300 s 초과) → master **6/7**, 최대 1.7 s(u03 10 MB). u05 0.67 s. 10만 엔티티 R2000 DXF(21.5 MB) 6.4 s, ODA 읽기 정상.
- draft2에서 "dxf2dwg 0.14 결함(UNVERIFIED)"로 남긴 u01·u07 빈 출력의 원인은 **원본 ByLayer 선종류 핸들 `B`** (이분 탐색: 엔티티 0개로도 실패, LTYPE 항목 제거 시 통과, B만 바꾸면 통과). 0.14에서도 같은 수정으로 u01 통과. 라이터가 표준 선종류 3개에 새 핸들을 준다.
- u06 실패는 IMAGE 1개(핸들 5F). g04 스플라인 소실은 표본의 매듭 수 오류(10개, 9개여야 함).

### 공간·글꼴 (G1)
- 7개 도면 모형/페이퍼 엔티티 수가 ODA와 일치(work/gates/g1_spaces.txt). u04는 페이퍼 스페이스 엔티티가 없다(ODA도 Layout1 빈 배치).
- u04 "모형 뷰의 도곽"은 페이퍼 스페이스가 아니라, LibreDWG가 이름을 잃은 블록(LINE 2,255개)을 이름 "" 로 내보내고 INSERT도 "" 를 가리켜 8.6배로 그려진 것. 리더가 이름 없는 블록을 `*NONAME~n`으로 분리 → u04 범위 = 두 시트 범위(폭 비 1.129, 높이 비 1.000, work/gates/g1_u04_extents.txt).
- 현재 R2000 라이터(OBJECTS = 루트 사전)로 페이퍼 스페이스 엔티티가 dxf2dwg→ODA에서 보존됨(g06_paper 8/8, u05 2/2). LAYOUT 객체를 다시 넣을 필요 없음.
- 글꼴 호환: 한글을 실제로 쓰는 스타일 중 PC에 없는 글꼴만 치환(u01 0, u02 0, u03 2, u04 3, u05 3, u06 1, u07 1; 치환 후 없는 글꼴 참조 0, work/gates/g1_fonts.txt).

### 저장 정책 (G2)
- 사전 점검의 "읽기 불가 예상"(IMAGE·R2000 이후 객체·시간 초과)이 ODA 결과와 **7/7 일치**(work/gates/g2_check.txt). 동적 블록(u02·u03)은 읽히지만 정책상 DXF 기본.
- 이름 없는 블록·해석 불가 삽입은 막지 않고 손실 안내(라이터가 빼고, u04는 ODA 통과).

### PDF (G3)
- 용지 자동: 모델 플롯 설정 → 최근접 ISO, 없으면 A3. u01·u03·u04·u05·u07 A3 가로, u02·u06 A4 가로. 추출률 99.25~100 %, u04 2쪽, u05 10쪽(work/gates/g3_pdf.txt).
- 사용자 도면의 용지상 글자 높이 중앙값 0.28~1.74 mm — "≥1.5 mm" 와 "A3" 를 함께 만족할 수 없다(blockers #18).
- MTEXT 파서 결함: 절대 `\H4;` 뒤의 상대 `\H1.5x;`가 절대 표시를 지워 기본 높이의 6배로 그렸다(g02 "큰 글자"). 수정.

## 2026-10-30 draft4

### nanoCAD 실측 (사용자, d3_user_check)
- u01·u07 .nexys.dwg: 오류 없음, 한글 정상. selftest_saved.dwg 25/25(blockers #11 해소).
- u04 .nexys.dwg: 오류 없음, 두 시트 정상, 한글 "???"(글꼴 호환 ON).
- u04 .nexys.dxf: "This version of file format is not supported". 원본 AC1032 그대로 저장한 것이 원인이고, nanoCAD 5는 AC1027까지만 연다.

### DWG의 ACAD xdata (H0, 확정)
- LibreDWG dxf2dwg(master 33bfac15)는 DXF의 `1001 ACAD` xdata APPID 참조를 DWG에 **항상 핸들 0x12**로 쓴다.
  - 근거: `dwgread -O JSON`의 STYLE eed handle `[5,1,18]`. u04(ACAD = 0x20), u01·u07(ACAD = 0x26)에서 같았다. APPID 표 순서, ACAD만 남기기, ACAD 핸들 0xFFFF0 모두 0x12였다.
  - ACAD가 아닌 앱 이름은 0으로 쓴다(u04 266개 → ODA `_APP0`).
  - 예외: 생성 도면(매트릭스)에서 APPID 표를 STYLE 앞에 두면 실제 핸들로 풀렸다. u04에서는 효과가 없었다.
- draft3 DWG(u01·u04·u07)의 STYLE 패밀리 xdata는 모두 없는 객체를 가리켰다(ODA: `1001 _APP12`).
- 수정: R2000 라이터가 ACAD APPID에 핸들 12를 준다. 12가 이미 쓰이면 경고를 남기고 예전대로 쓴다. 이후 u04 DWG의 Standard·돋움·굴림은 ODA에서 `1001 ACAD`로 읽힌다(work/gates/h0_u04_styles.txt).
- draft3에서 이 결함을 못 본 이유: `tools/oda.py`가 `x.dwg`와 `x.dxf`의 결과를 같은 `x.oda.dxf`로 써서 DWG 결과가 덮어쓰였다. 이제 `x.dwg.oda.dxf`로 쓴다.

### u04 글꼴 (H0)
- TEXT는 모형 516개(블록 포함 974개)이고, 모형의 한글 TEXT 38개는 Standard 31개, 돋움 7개다. MTEXT는 모형에 1개, 인라인 `\f`는 0개다.
  - 치환 대상은 Standard·돋움·굴림 3개로 맞다(원본 `Gulim.ttf`·`Dotum.ttf`는 PC에 없음, Windows에는 gulim.ttc). 치환 누락은 없다.
- draft3가 실제로 쓴 형식은 **B**(그룹 3 비움 + xdata `Gulim`/`Dotum`, 1071 = 33074)이고, 지시서의 A(`\U+` 한글 패밀리)가 아니다.
- u01 'PDF Arial'(그룹 3 비움 + `Arial`, 336)도 draft3 DWG에서 xdata가 끊겨 있었는데 nanoCAD에서 한글이 보였다. 그래서 u04 "???"가 끊긴 xdata 탓인지는 **UNVERIFIED**이고, 매트릭스 확인으로 판정한다.
- 기본 치환을 C(그룹 3 `gulim.ttc` + xdata `Gulim`)로 바꿨다. 한글 패밀리 이름을 가진 스타일도 치환 대상에 넣고, 글꼴 문자열은 ASCII만 쓴다(docs/font_matrix.md).
- 매트릭스 DWG를 LibreDWG dwg2dxf로 읽으면 D·E에 `ACAD malgun 34` xdata가 하나 더 붙는다. ODA로 읽으면 쓴 그대로다. dwg2dxf 쪽 산물이다.

### DXF 캐럿 (H0)
- DXF 문자열의 `^X`는 제어 문자 부호다. u04의 SHX 한글(스타일 SHS, ses+shs, 이름 없는 블록 안 30개 중 17개에 `^`)은 LibreDWG dwg2dxf가 `^*`처럼 부호 없이 내보낸다.
  - 우리가 그것을 그대로 쓰면 ODA는 U+FFEA 같은 문자로 읽었다(d3 DXF).
  - 이제 쓰기에서 `^` → `^ `, 읽기에서 `^ ` → `^`로 처리한다. ODA 재읽기에서 30/30이 같았다.
  - 이 텍스트는 이름 없는 블록 안에 있어 R2000 저장에서는 원래 빠진다.

### DXF 버전 (H1)
- 기본 DXF 저장: 원본 > AC1027이면 R2000 모델 라이터, 아니면 원본 유지. 사용자 도면 7개 중 u04·u05가 AC1032 → AC1015로 저장된다.
- 7/7: $ACADVER ≤ AC1027, ODA 오류 0, 모형 엔티티 수·레이어·글자 수·한글·페이퍼 수가 같다(work/gates/h1_dxf_version.txt).

### IMAGE 제외 DWG (H2)
- u06(IMAGE 1개, 핸들 5F)을 IMAGE를 빼고 DWG로 저장했다. dxf2dwg 245 ms, ODA 오류 0, 나머지 모형 엔티티 수와 한글 16/16이 같다(work/gates/h2_u06_noimage.txt).

### 10만 엔티티 열기 (H2)
- 관문을 ≤2 s로 바꿨다. 이번 측정은 다른 프로그램 부하(CPU 52 %)에서 2.26~3.78 s였다.
- 같은 조건에서 v0.3.0 배포본은 2.08~3.72 s였다. 열기 경로에서 바뀐 코드는 캐럿 처리 한 줄뿐이다(문자열 값 67만 개에 짧은 IndexOf, 10~20 ms로 추정). 그래서 회귀가 아니라 측정 환경 탓이다.
- draft3의 1.86 s는 부하가 낮을 때 잰 값이다.

## 2026-10-31 draft5

### 입력 (I1)
- 페이지의 keydown은 document 리스너 하나로 처리한다. draft4까지는 캔버스 자체의 keydown 리스너도 Enter/Space에서 `key()`를 불러서, 캔버스에 포커스가 있으면 확정·반복이 두 번 실행될 수 있었다.
- 점 입력 순서: 객체 스냅(F3)이 잡히면 그 점, 아니면 그리드 스냅(F9)을 적용한 뒤 직교(F8, Shift를 누르면 반대) 또는 극좌표 추적(F10, ±5°)을 적용한다. 직교는 기준점의 x 또는 y를 그대로 써서 각도 오차가 0이다(관문 (a)(b), 선 20개).
- 셀프테스트는 페이지 안의 DOM KeyboardEvent·PointerEvent로 검사한다. OS 수준의 실제 키 입력(특히 Windows 메뉴 키인 F10)은 확인하지 못했다(UNVERIFIED).

### 캔버스 테마 (I2)
- 색 7 SOLID와 배경의 대비: 밝은 배경 #17181A/#FBFAF8 17.03:1, 어두운 배경 #FFFFFF/#121416 18.46:1. 캡처 PNG 픽셀로 쟀고, 4조합 모두 앱 테마와 무관했다.

### PDF (I3)
- u05의 합본은 10쪽이고, 시트는 9개다(나머지 1쪽 포함). u01은 시트가 감지되지 않아 도면 전체 1쪽이다.
- 개별 파일을 "합본의 쪽마다 1개"로 정리하자 u05 12개, u01 3개가 됐다(work/gates/i3_pdf_set.txt). 나머지 쪽 파일(`__rest.pdf`)의 추출 글자는 12자다.

## 2026-10-31 draft5b
- 사용자 확인: nanoCAD 5에서 글꼴 매트릭스 DWG·DXF의 A~G가 모두 한글로 보였다. `FontCompat.DefaultMode` = C를 확정한다.
- F10과 Alt 단독은 WebView2 WPF 컨트롤이 셸의 `PreviewKeyDown`으로 다시 올려 준다(Key.System, SystemKey F10/LeftAlt). 셸에서 가로채 F10을 `hostkey`로 페이지에 넘기자 SendInput 실제 키 입력에서 F10 → POLAR 전환, 이어진 Z가 명령줄로 들어갔다. Alt 단독 뒤의 Z도 들어갔다(host_keys_f10_alt_sendinput, 셸 전달 2회). 대조군(가로채기 없는 빌드)은 돌리지 않았다.
- Windows는 셀프테스트 프로세스가 전경을 가져가는 것을 막는다. 전경 스레드에 `AttachThreadInput`으로 잠깐 붙어서 `SetForegroundWindow`를 하자 전경을 얻었다.
- 우클릭 시간 감지는 놓을 때(pointerup) 누른 시간으로 정한다. 250 ms 미만이면 Enter, 그 이상이면 메뉴다.

## 2026-10-31 draft5c
- Nexys 제품군 헤더 로고: diadem(Nexys VIEW)·nexys-view·nexys-bus 모두 `app/web/public/brand/Logo.png`(MD5 2e4a3722773dd9268311033e3ce05b79)를 18 px 높이로 쓰고, 다크 테마는 `brightness(1.15)`다. AppIcon.ico(b2a3abd9…)·AppIcon.png(91d77b77…)도 세 제품과 NexysDraft가 같다.
- 차이: VIEW 헤더는 로고 + 버전 줄뿐이고, NexysBus는 로고 + 굵은 제품명 + 버전 줄이다. NexysDraft는 지시서 예시에 따라 Bus 방식(제품명 줄 있음)으로 했다.
- 로고 영역 픽셀 상관: VIEW 대비 라이트·다크 모두 1.00, 이전 "N" 원 헤더는 0.21(work/gates/d5c_header_logo.txt).

## 2026-11-02 draft5d
- LibreDWG dwg2dxf의 DXF 출력은 AutoCAD 규칙에 맞지 않는다. u04는 중복 핸들 5,210개와 끊어진 포인터 376개, u01은 루트 사전이 첫 객체가 아니고 중복 핸들 2개다(work/d5e/raw, strict.py·ezdxf). 이 객체를 옮겨 쓰는 저장은 AutoCAD에서 열릴 수 없다. DWG에서 연 도면은 항상 R2000으로 새로 생성해서 저장한다.
- `DxfWriter.Common`의 102 그룹 단축 평가 버그로 빈 `{ACAD_XDICTIONARY }`가 쓰였다. 사용자 도면 R2000 저장 7개 중 5개를 ezdxf가 읽지 못했고, 수정 뒤에는 7개 모두 audit 수정 0·오류 0이다.
- ezdxf 1.4.5(scratchpad venv)를 AutoCAD 대용 검사기로 쓸 수 있다. ODA File Converter는 이 결함들을 모두 받아들여서 AutoCAD 호환성 검증에는 부족했다.

## 2026-11-02 draft5e
- `Document.CreateNew()`에서 만든 새 도면을 원본 유지 모드로 저장하면 OBJECTS가 비고, BLOCK/ENDBLK의 330이 존재하지 않는 레코드(103·106)를 가리켰다(D5dTests.Check). 원본 구조가 없는 도면은 R2000으로 생성해야 한다(`DxfSave.Choose`).
- 기본 도형 7종을 실제 명령줄 입력으로 그렸을 때 좌표가 기대값과 1e-9 안에서 같았다(셀프테스트 shape_*).

## 2026-11-10 draft5f
- DWG TrueView 2027에는 콘솔 엔진 `accoreconsole.exe`가 들어 있다. `/i 파일 /s 스크립트`로 창 없이 DWG·DXF를 열고, 결함을 글로 보고한다(Git Bash에서는 `MSYS_NO_PATHCONV=1` 필요, 출력은 UTF-16).
- LibreDWG dxf2dwg는 DWG를 자기 `*Model_Space` 레코드(핸들 1F)로 시작한다. 넘긴 DXF의 모형 공간 레코드가 1F가 아니면 1F짜리가 주인 없이 남는다(v0.4.4 저장본 8개 중 6개). 다른 객체가 1F를 쓰면 TrueView가 "Duplicate handle(s) ignored. Drawing needs recovery"를 낸다(u04).
- AutoCAD는 AC1015+ DXF의 LAYER에 390(플롯 스타일)이 없으면 도면을 버린다("Did not receive PlotStyleName"). ezdxf audit·ODA·nanoCAD는 이 결함을 통과시켰다.
- HATCH의 47(pixel size)은 경계 경로에 derived 비트(92 & 4)가 있을 때만 있어야 한다. 있으면 안 될 때 있으면 "expected group code 98", 있어야 할 때 없으면 "expected group code 47"이다.
- 폴리라인 VERTEX 플래그 8은 스플라인 맞춤으로 생긴 곡선 위의 점이고, 16이 프레임 제어점이다. 8까지 버려서 스플라인 맞춤 폴리라인이 정점 0개가 됐었다.
- LAYOUT 객체를 포함한 DXF를 dxf2dwg(0.14.8679)에 넘기면 TrueView 2027이 "Damaged File"로 거부한다. 루트 사전만 넘긴 DWG(LAYOUT 없음)는 연다.
- 동료가 본 `INTERNAL ERROR: !dbspace.cpp@2194: eOk`는 TrueView 2027에서 재현되지 않았다(UNVERIFIED: 구버전에서 주인 없는 `*Model_Space`가 원인인지).

## 2026-11-11 draft5g
- 창/교차 선택과 극좌표 추적은 v0.4.1부터 있었지만 동료가 "없다"고 느꼈다. 선택 상자는 드래그로만 열렸고(AutoCAD는 클릭–이동–클릭), 극좌표 추적은 기본이 꺼져 있었다(AutoCAD는 켜짐). 기능이 있어도 기본값과 조작 방식이 다르면 없는 것과 같다.
- 브리지 메시지는 `{ id, cmd, ...args }`라서 인자 이름이 `id`면 요청 번호를 덮어써 응답이 돌아오지 않는다(`edit.offset`은 응답을 안 써서 드러나지 않았다). 응답이 필요한 명령은 인자를 `id`로 짓지 않는다.
- F8(직교)을 켜면 극좌표 추적이 꺼지고, 직교를 꺼도 극좌표는 돌아오지 않는다(AutoCAD와 같음).
- WPF(창 프로그램)라서 파워셸은 `& NexysDraft.exe --script …`의 종료를 기다리지 않는다. 출력을 파이프(`| Out-String`)하거나 cmd·bash에서 실행하면 기다린다.
- Claude Code·Gemini CLI·Antigravity CLI는 같은 SKILL.md 형식을 읽는다. 사용자 폴더는 각각 `~/.claude/skills`, `~/.gemini/skills`(또는 `~/.agents/skills`), `~/.gemini/config/skills`다. Gemini CLI 문서에는 2026-06-18에 Antigravity CLI로 대체됐다는 안내가 붙어 있다.
- Antigravity CLI 1.1.12는 `agy -p "요청" --dangerously-skip-permissions`로 창 없이 실행된다. 같은 요청에서 Claude는 3점 호로, Antigravity는 원 2개 + `tr`로 장공을 그렸고 결과는 같았다(객체 11개).

## 2026-11-11 draft5h
- v0.4.7까지는 선 종류가 화면과 PDF에 그려지지 않았다(전부 실선). 무늬 해치도 테두리만 그렸다. DXF에는 그대로 보존되고 있었다.
- 해치 무늬 정의는 HATCH의 78(선 무리 수) 뒤에 53(각도)·43/44(기준점)·45/46(다음 선까지의 벡터)·79/49(대시)로 온다. 45/46은 "선 방향 이동 + 선에 수직인 간격"을 선 각도만큼 돌린 벡터다.
- 새로 만든 무늬 해치(다각형·원 경계, 섬 포함), 지름·반지름 치수, 선 종류가 있는 레이어를 dxf2dwg 0.14.8679로 DWG로 바꾼 것이 DWG TrueView 2027에서 보고 없이 열린다. DWG를 다시 읽어도 HATCH·DIMENSION 개수와 선 종류가 남는다.
- 선 종류를 화면에서 대시로 자르면 선택·스냅용 기하가 끊긴다. 기하(segs)는 그대로 두고 그리는 데이터(draw)만 따로 만들어야 점선의 빈 곳도 선택된다.
- 선 종류 표는 도면을 처음 보낼 때만 화면으로 갔다. 편집 중에 선 종류가 추가되면 화면이 모르므로 상태(state)에도 실어 보낸다.
- 에이전트가 쇄선을 짧은 선으로 흉내 내면 같은 도면이 객체 338개, 선 종류를 쓰면 179개다.

## draft5i — 클릭이 씹히던 원인 (2026-11-11, 확정: 코드 + 셀프테스트)
- 선택이 버튼을 **뗄 때** 판정됐고, 누른 곳에서 4 px 이상 움직이면 드래그 상자로 처리했다. 급한 클릭은 누르고 떼는 사이 몇 px 미끄러지므로 "몇 px짜리 창 선택 = 아무것도 안 잡힘 + 기존 선택 해제"가 됐다 (view.ts pointerup). → 누르는 순간 객체가 있으면 바로 선택. 관문 click_press_picks_despite_slide, click_burst_of_ten(10/10).
- 캔버스를 클릭할 때마다 `select` → 엔진 상태 전체 → 페이지가 툴바·헤더·파일·레이어 패널의 innerHTML을 통째로 다시 썼다. 버튼을 누른 뒤 떼기 전에 그 버튼이 새로 만들어지면 click 이벤트가 나지 않는다. → 내용이 같으면 다시 쓰지 않음(util.ts `H`). 관문 click_panels_not_rebuilt.
- 레이어 패널이 상태 메시지마다 전체 객체를 세었다(객체 수에 비례하는 지연). → 도면이 바뀔 때만 센다.
- UNVERIFIED: 실제 손으로 빠르게 조작했을 때의 체감(자동 시험은 이벤트를 연속으로 넣어 확인). 큰 도면에서 클릭 한 번당 걸리는 시간은 재지 않았다.

## draft5j — TRIM / EXTEND 모드, 새 도면 (2026-11-11, 확정: 셀프테스트)
- AutoCAD 2021+의 TRIM / EXTEND에는 모드가 둘 있다(TRIMEXTENDMODE). 빠른 모드(기본): 모든 객체가 기준, 바로 클릭 / 끌기 / 빈 곳 두 번 클릭(울타리), 아무것과도 만나지 않는 객체는 지운다. 표준 모드: 기준 객체를 먼저 고르고 Enter(선택 없이 Enter = 전부). NexysDraft는 draft5g에서 빠른 모드 일부만 구현했었다(두 번 클릭 울타리·지우기·모드 전환 없음).
- 엔진: `TrimExtend(..., eraseUncut)` — 자르기에서 기준과 만나는 점이 0개인 객체를 지운다(연장에는 적용 안 함). 한 명령 = 한 번의 실행 취소 유지.
- 미리보기 결함: trimHover에서 `if (this.pending.edges) args.edges = …`가 같은 줄의 주석 뒤에 붙어 실행되지 않았다 → 기준 객체를 지정해도 미리보기는 전체 객체 기준으로 나왔다. 수정.
- 파일 없이 실행하면 Engine.New()로 시작한다(셀프테스트 모드는 예전처럼 빈 상태로 시작). 저장하지 않은 변경이 있으면 새 도면 전에 묻는다.
- 셀프테스트 수 정정: gates.txt에서 "PASS" 글자를 센 값(68, 73)을 보고해 왔는데 설명 문장 안의 PASS 3건이 포함돼 있었다. 탭으로 구분된 판정 칸으로 세면 draft5h 65, draft5i 70, draft5j 76. FAIL은 어느 쪽으로 세어도 0.
- UNVERIFIED: AutoCAD 실물과 나란히 놓고 비교하지 않았다(설치돼 있지 않음. 동작은 공개 문서 기준). 교차(C) 상자는 상자 테두리가 객체와 만나는 점을 찍는 방식으로 근사했다.

## draft5k — 저장한 파일이 다른 CAD에서 "안 열린다" (2026-11-12, 확정: nanoCAD 5.0 · TrueView 2027 화면)
- 증상의 실체는 빈 화면이다. 파일은 열리고 객체도 다 있는데, 열었을 때의 모형 뷰가 도면보다 수십 배 넓어 도면이 점으로 보인다. DWG와 DXF 모두 같았다.
- 원인: DxfWriter가 VPORT *Active를 헤더 $EXTMIN/$EXTMAX로 새로 만들었다. 실제 도면의 헤더 범위는 낡아 있다(u06: 헤더 36,842 폭, 실제 약 1,000 폭).
- 수정: 원본의 *Active 뷰를 유지한다. 중심 12/22는 목표점 17/27에서 잰 값이므로 둘을 더해 쓴다(u04: −1800,−2337 + 5680,697). 평면 뷰가 아니거나 도형이 하나도 안 보이는 뷰면 실제 도형 범위(Bounds.Of)로 맞춘다. 원본 뷰가 없으면(새 도면) 도형 범위.
- 결과: 사용자 도면 7개 + 새 도면을 열기 → DWG 저장 → nanoCAD: 모두 도면이 화면을 채움(원본과 같은 채움 비율: u01 0.368/0.610 = 원본, u02 0.481/0.797 = 원본, u03 0.436/0.819 = 원본). TrueView 2027 창: u06·u04 화면 확인.
- draft5f의 TrueView 검사는 오류 창 유무만 봤고 화면을 보지 않았다. 그래서 빈 화면을 놓쳤다. 이제 창 내용을 PrintWindow로 받아 그림으로 판정한다(화면 복사 금지: 사용자의 다른 창이 찍히고 포커스를 빼앗는다).
- 실험 주의: dxf2dwg는 `--as r2000` 없이 부르거나 DXF 저장본(DWG 저장용 중간 파일과 다름)을 넣으면 다른 DWG를 만든다. 그런 DWG는 nanoCAD가 열지 못했다(제품 경로와 무관).
- nanoCAD 5는 AC1032(2018) 원본을 열지 못한다(u04·u05 원본). NexysDraft가 R2000으로 저장한 것은 연다.
- UNVERIFIED: 동료 PC의 TrueView 버전·도면에서의 재확인. 동료가 본 증상이 빈 화면이 아니라 오류 창이었다면 다른 원인이 남아 있다.

## draft5k — 그립, 클릭 (확정: 셀프테스트)
- 그립은 엔진의 Grips / SetGrip 위에 MoveGrip 하나로 구현: 선 끝 = 그 점만 이동, 선 중간 = 이동, 원 중심 = 이동 / 사분점 = 반지름, 호 끝 = 각도 / 중간 = 반지름, 폴리선 꼭짓점 = 그 점 / 변 중간 = 그 변, 문자·블록 = 이동. 한 번 = 실행 취소 한 단계.
- 클릭 처리 시간은 병목이 아니다(--perf: u03 클릭 처리 16 ms, 프레임 3.5 ms, 10만 객체 2.1 ms / 0.9 ms). 남은 "씹힘"은 판정 문제로 보고 급한 탭 규칙(220 ms·18 px)과 롤오버 강조를 넣었다. UNVERIFIED: 사람 손 체감.

## draft5m — 굵은 선, 흑백 PDF, 연결 프로그램 (2026-11-13)
- 확정: 다른 CAD에서 굵게 보이던 도면 틀은 선 가중치가 아니라 **폭이 있는 폴리선**이다(해당 도면: LWPOLYLINE 1개, 코드 43 = 14.06, $LWDISPLAY 0). 리더는 폭을 읽고 있었지만 화면과 PDF가 그리지 않았다.
- 화면: 폭이 이어지는 구간마다 윤곽 다각형 하나(모서리 마이터 한계 4배, 끝은 직각), 한 폭의 닫힌 폴리선은 고리. 블록 안의 폴리선도 같다. 페이지 레코드에 "ws"(구간별 시작·끝 폭) 추가.
- PDF: 한 폭이면 그 폭으로 스트로크(닫힌 것은 닫힌 경로), 테이퍼는 조각별 사변형 채움.
- 흑백 PDF: 색 연산자가 0 0 0 하나뿐임을 시험으로 확인(합본·시트별·개요 모두).
- 연결 프로그램: Windows 10/11은 프로그램이 기본 앱을 스스로 바꾸지 못하게 막는다(UserChoice 보호). 그래서 후보 등록(HKCU\Software\Classes의 ProgID·OpenWithProgids·Applications, RegisteredApplications + Capabilities)까지만 자동이고, 기본 설정은 Windows 설정 화면에서 사용자가 한 번 고른다. 관리자 권한 불필요. `NexysDraft.exe --unregister`로 제거.
- 확정: DWG 저장에 ODA File Converter는 쓰이지 않는다. 제품 코드에 호출이 없고(주석 1곳뿐), 변환은 zip에 들어 있는 LibreDWG(app\tools\libredwg)가 한다.
- UNVERIFIED: 선 가중치(370) 화면 표시는 하지 않는다. 설정 화면 바로가기의 Windows 10 동작.

## draft5n — 도면이 "원 하나"로 열림 (2026-12-07, 확정: 보고 도면, nanoCAD 5 창 비교)
- 보고 도면(AC1015, 24,721 객체)에는 ARC 하나가 중심 x 19,639,270,152,027, 반지름 19,639,270,170,348, 시작 179.9999999999444° / 끝 180.0000000001077°로 들어 있다. 실제 모양은 x ≈ −18,321에 있는 길이 약 55의 거의 직선인 조각이다(볼록률이 0에 가까운 폴리선 조각을 호로 바꾼 흔적으로 보임 — 추정).
- 페이지의 arcPts는 `|끝 − 시작| < 1e-9°`이면 360°로 바꿨다. 그래서 지름 3.9e13의 원이 그려지고 전체 보기가 그 원을 화면에 맞췄다. 엔진(Tess.Arc, 범위·PDF)은 끝 ≤ 시작일 때만 한 바퀴를 더하므로 맞았다. 페이지를 엔진과 같게 했다.
- 같은 도면에는 시트에서 멀리 떨어진 객체도 있다(AME_VW 뷰 블록 등 106개 INSERT와 문자, x 약 15만 · y 약 23만). nanoCAD·AutoCAD는 파일의 VPORT *Active 뷰(중심 −15,580, 10,246, 높이 34,128)로 열기 때문에 시트가 보인다. NexysDraft는 항상 전체 보기로 열었다.
- 수정: DxfWriter.SavedView(저장된 뷰를 세계 좌표로: 중심 12/22 + 목표점 17/27)를 저장과 열기가 함께 쓴다. 열 때는 저장된 뷰가 도면 일부를 보여 주되 전체를 담지 않으면 그 뷰로, 전체를 담으면(대부분의 도면: u01·u04·u06) 전체 보기로 연다 — 꽉 찬 화면은 그대로.
- 확인: 보고 도면의 NexysDraft 화면과 nanoCAD 5 창의 화면 구성이 같다(시트 5장 + 위쪽 가로선 + 오른쪽 작은 문자).

## draft5p — 치수 블록 이동량(DIMENSION 그룹 12) (2026-12-08, 확정: 보고 도면, nanoCAD 5 창 비교, 샘플 484개 통계)
- DIMENSION의 그룹 12(DXF 참조서: "clone용 삽입점", OCS)는 대부분 0이다. 0이 아니면 그 치수의 익명 블록(*D…)은 그만큼 옮겨서 그려야 한다. 근거: 보고 도면의 치수 131개 모두 블록 내용 + 12가 정의점(10·13·14)과 문자 위치(11)에 맞는다. 예: 블록 A$C8e04f005 안 치수 *D366은 내용이 (23,992, −11,954) 부근이고 12 = (−23,927, 12,195), 더하면 (65.6, 240.1)로 블록 안 사각형 모서리(56.6…233.6 × 63…240)에 붙는다. 문자 177의 위치도 11과 같다(88.26, 151.56).
- 그 이동량을 무시하면 치수 조각이 원래 자리에서 수만 단위 떨어진 곳에 그려진다. 모형 공간 치수(12 = 17,286, −538)는 시트 왼쪽의 노란 ㄱ자·빨간 괄호로, 블록 안 치수는 오른쪽 흰 기호 8개로 보였다. 그 대신 nanoCAD에서 캐비닛 위에 있던 빨간 치수가 비어 있었다.
- 편집 규칙: 이동량은 위치가 아니라 이동량이므로 변환의 선형 부분만 받는다(블록 내용은 전체 변환). 치수를 다시 만들면(그립·늘리기·문자 크기) 블록이 세계 좌표로 다시 만들어지므로 12 = 0.
- 확인: 샘플 DXF 484개 가운데 12가 0이 아닌 치수는 보고 도면에만 있다(143개 중 131개). 131개 모두 옮겨야 맞고, 그대로 두는 편이 맞는 경우는 0이다.
- 별개: 표제란 RITTAL 로고는 블록 안 OLE2FRAME(25,728바이트 OLE 데이터)이다. NexysDraft는 OLE 개체를 그리지 않는다.


## draft5q — 그리지 않던 객체: OLE2FRAME·REGION·LEADER (2026-12-08, 확정: 보고 도면, nanoCAD 5 창 비교, 합성 데이터 관문)
- 보고 도면에서 원본 그룹만 보관하고 그리지 않던 객체: REGION 218, LEADER 5, OLE2FRAME 1, WIPEOUT 5, IMAGE 2. 앞의 셋을 이번에 그린다(저장은 전처럼 원본 그대로).
- OLE2FRAME: 그룹 310의 데이터는 128바이트 머리 + 복합 문서(CFB)다. 그림은 `\x01Ole10Native`(4바이트 크기 + BMP, 그림판 개체) 또는 `\x02OlePres000`(MS-OLEDS 표시 데이터: DIB, 또는 WMF/EMF 안의 가장 큰 DIB)에서 꺼낸다. 보고 도면의 로고는 56 × 93 24비트 BMP.
- **틀 위치는 그룹 10/11이 아니다.** LibreDWG가 쓴 DXF의 10/11은 (30.1, −19.0)–(35.3, −22.4)로 엉뚱하다. AutoCAD는 CFB 앞 머리에 2바이트 표지 다음 좌상·우상·우하·좌하 모서리(x y z double)를 둔다: (−1391.7, 998.2)–(−1247.0, 758.3), 145 × 240 — 가로세로 비 0.603이 그림 56/93 = 0.602와 같고, nanoCAD 창에서 로고가 그 자리에 있다. 머리에 평행사변형이 없으면 10/11을 쓴다.
- REGION: 그룹 1/3이 ACIS SAT 텍스트. AutoCAD는 "암호화"(문자 c → 159 − c, 공백 이하 그대로)해서 쓰고, 'A'가 '^'가 되므로 파일에는 캐럿 이스케이프 "^ "로 나온다(읽기 단계에서 이미 '^'로 복원). 모서리(edge)는 꼭짓점 두 개와 곡선: straight-curve는 직선, ellipse-curve는 중심·법선·장축·비율로 호(edge의 reversed면 방향 반대), 시작 = 끝 꼭짓점이면 한 바퀴.
- **LibreDWG는 SAT를 4 KB 단위로 끊어 그룹 1을 새로 시작한다 — 숫자 한가운데서도.** 보고 도면에서 레코드 22개가 누적 4,014–4,034자 지점에서 끊긴다. 예: `point $-1 -43.849999999998545 …`가 "…-43.8499" / "999999998545 11.5 4943 #"로 나뉘어, 줄마다 따로 읽으면 x = 999,999,998,545인 점이 생겨 캐비닛에서 오른쪽으로 끝없이 뻗는 선이 됐다(블록 aa32232324432). 레코드가 '#'으로 끝나지 않은 줄은 다음 줄에 이어 붙인다.
- LEADER: AcDbLeader 뒤 그룹 10 꼭짓점을 잇고, 71 ≠ 0이면 첫 점에 채운 삼각형(길이 DIMASZ × DIMSCALE, 반폭 1/6). 크기는 객체 xdata DSTYLE(1070 41/40) → 치수 스타일 표 → 헤더 → 2.5 순서.
- 확인(보고 도면): 218개 REGION 모두 그려지고 길이 300 넘는 선 0개(수정 전 4개, 길이 1e12). 표제란 로고 위치·크기가 nanoCAD 창과 같다. PDF에도 56 × 93 이미지 1개(흑백 PDF는 DeviceGray).
- 같은 도면에서 문제가 아니었던 것: 오른쪽 시트 틀의 색 차이는 확대하면 같은 색이고 1픽셀 겹침·안티에일리어싱 차이뿐이다(픽셀 표본). ~~시트 밖에 떠 있는 치수(1099·1006)는 nanoCAD에서도 같은 자리에 있다~~ → **틀린 판정**, 아래 draft5r.
- 남은 것: WIPEOUT(가림 — 그리기 순서 처리 필요), IMAGE(외부 그림 파일), SORTENTSTABLE 그리기 순서. 보고 도면에서 이 셋으로 인한 눈에 띄는 차이는 찾지 못함(추정, UNVERIFIED: 전 영역 비교는 아님).

## draft5r — 시트 위에 떠 있던 치수 1099·1006 (2026-12-08, 확정: LibreDWG 소스, 원본 DWG의 dwgread JSON, DWG TrueView 2027 창)
- draft5q에서 "nanoCAD에도 있으니 문제 아님"으로 판정한 것은 틀렸다. nanoCAD도 LibreDWG가 만든 같은 DXF를 읽기 때문에 같은 변환 결함을 공유한다. 원본 DWG를 TrueView 2027로 열면 시트 위는 비어 있고 두 치수는 왼쪽 캐비닛 윗부분 안에 있다.
- 원인: 모형 공간 치수 7D78BB(1006)·7D78D3(1099)의 DWG clone_ins_pt = (0, −1445.770258…)인데 dwg2dxf가 그룹 12를 쓰지 않았다(docs/libredwg.md draft5q: FIELD_2RD0의 &&). 두 치수의 익명 블록 *D330·*D331은 블록 '속판 SIZE' 안 치수(12 = (−1.5e-11, −5110.34), x가 0이 아니라 쓰임)와 공유되며, 내용은 y ≈ 11,478에 있고 정의점은 y ≈ 10,032 — 1,446만큼 위에 그려졌다.
- 수정: 그룹 12가 없는 치수는 블록 안 Defpoints POINT가 정의점 10·13·14에 한 번의 평행 이동으로 맞고 그 이동의 한 성분이 0일 때(그 결함이 빠뜨리는 모양만) 그 이동을 12로 되돌린다. 복원값 (0, −1445.77026)이 DWG 값과 1e-11 이내. 저장하면 12가 쓰이므로 저장한 파일은 nanoCAD에서도 맞게 보인다.
- 잘못 복원되지 않는지: 샘플·작업 DXF 856개(치수 있는 파일 163개)에서 복원은 보고 도면과 그 복사본의 2개씩뿐.

## draft5s — 핸들 없는 R12 DXF가 날짜 줄 하나만 보임 (2026-12-08, 확정: 수정 전후 캡처, 셀프테스트, DXF 867개 검사)
- FreeCAD 2D 내보내기 DXF는 R12(AC1009)이고 그룹 5(핸들)가 하나도 없다(R12에서 핸들은 선택, $HANDLING 0). LINE 868·TEXT 71·CIRCLE 48·SOLID 16을 읽는 것은 정상이었다.
- 화면 문서(web doc.ts)는 엔티티를 핸들로 묶는다. 1,003개가 모두 "" 하나로 겹쳐 마지막 TEXT만 남았다 — 사용자가 본 "날짜만"은 표제란의 마지막 줄(FILE: … / DATE …). 상태줄 "0 segs · 1003 texts", 레이어 패널 개수 TITLEBLOCK 1 외 0이 같은 증상이다. 선택·편집도 같은 이유로 듣지 않았을 것(추정, UNVERIFIED: 수정 전 선택은 시험하지 않음).
- 수정: 읽기가 끝나면 핸들이 없거나 앞 엔티티가 이미 가진 핸들인 엔티티(블록 안 포함, INSERT 속성 포함)에 새 핸들을 준다. 핸들이 전혀 없는 파일은 시드가 1이라 12(ACAD xdata)·1F(*Model_Space)를 차지하게 되므로 이때는 100부터 준다. 원본 레코드는 건드리지 않아 손대지 않은 엔티티는 읽은 그대로.
- 핸들 있는 도면은 그대로: 샘플·작업 DXF 867개에서 새 핸들이 붙은 파일은 핸들 없는 옛 형식 12개뿐이다.
- R12 원본은 저장하면 R2000으로 완성해서 쓴다(이전부터의 설계: "no source structure to keep"). 선 22개를 옮겨 DXF·DWG로 저장한 뒤 다시 열면 1,003개 그대로.

## draft5t — PDF 쪽 여백의 이웃 시트 조각 (2026-12-22, 확정: 보고 PDF, 같은 도면의 신·구 출력 34쪽 화소 비교)
- PDF 쪽은 시트 상자를 여백 10 mm 안에 맞춰 놓고, 상자와 겹치거나 닿는 객체를 모두 자르지 않고 그렸다. 시트가 맞붙은 도면에서는 이웃 틀(INSERT 하나)이 닿기만 해도 통째로 그려져 여백에 테두리·표제란 조각이 보였다.
- 보고 도면의 틀은 폭 344인데 간격은 334.7이라 옆 시트끼리 9.3씩 겹친다. 상자로 자르기만 하면 이웃 틀의 세로선이 안쪽에 남으므로, 이웃 시트 안에 온전히 든 객체는 그 쪽에서 뺀다. 큰 시트 안에 놓인 작은 시트(002 안의 003 …)는 큰 시트의 내용이라 그대로 그린다.
- 시트 경계를 정말 넘는 객체는 양쪽 쪽에 경계까지 그린다(클리핑). 글자는 자르지 않고 가운데가 있는 시트에만 둔다. 상자 밖의 글자는 PDF에 쓰지 않는다(보이지 않는 글자가 검색되는 것을 막음).
- "나머지" 쪽에서는 그 범위에 일부만 걸친 시트의 내용을 뺀다. 통째로 들어 있는 시트는 전처럼 함께 보인다.

## draft5u — 저장이 안 되거나 AutoCAD가 거부하는 DWG/DXF, PDF 쪽 순서 (2026-12-22, 확정: 보고 도면, TrueView 2027 콘솔에서 객체 종류별 분리)
- STYLE 이름은 유일하지 않을 수 있다(모양 파일 스타일이 "Standard"로 나온다). R2000은 이름마다 하나만 쓰고, 빠진 핸들을 가리키는 참조(DIMSTYLE 340 등)는 남긴 것으로 옮긴다. 끊긴 340 하나로 AutoCAD가 DWG 전체를 거부한다.
- DIMENSION 그룹 12는 AcDbDimension 안(11 다음)에 와야 한다. AcDbAlignedDimension 뒤에 두면 AutoCAD가 DXF를 버린다("Unexpected DXF group code: 12").
- REGION의 SAT 줄은 온전해야 한다(끊긴 줄은 "Cannot restore object from ShapeManager representation"). dxf2dwg가 만든 REGION은 하나만 있어도 AutoCAD가 DWG를 거부하므로 DWG에는 외곽선(LWPOLYLINE)으로 쓴다. DXF에는 REGION으로 남는다.
- 저장본 검사는 LibreDWG·nanoCAD로 다시 여는 것으로는 부족하다. 위 네 가지는 우리 프로그램에서는 모두 정상으로 열렸다.
- TrueView 창 검사(tools/trueview_gui.ps1)는 DOTNET_ROOT가 설정돼 있으면 ".NET Installation Required"가 떠서 도면을 열지 않는다 — unset 하고 실행한다.
- PDF 쪽 순서: 큰 시트 → 그 안의 작은 시트. 나란한 시트는 줄 단위(왼→오, 위→아래)가 기본이고, 시트에 적힌 번호("AI1", "TC01~08", "3/12")가 세로로 더 잘 이어지면 세로 단위.
