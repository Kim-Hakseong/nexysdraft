# next — NexysDraft 다음 런 후보 (draft5u 종료 시점, 2026-12-22, v0.4.21)

## 사용자 확인이 먼저
- docs/report-draft5h.md §사용자 확인: 평소 도면의 점선·해치 모양, 예제 도면 수준과 표제란 양식.
- docs/report-draft5g.md §사용자 확인: 자르기·연장·추적 가이드·선택 상자의 체감(추적 10픽셀·획득 0.35초), 한국어 문구.
- **동료 PC의 TrueView에서 열리는지**(docs/report-draft5f.md): v0.4.21 이상으로 다시 저장한 DWG. 그래도 중단되면 TrueView/AutoCAD 버전과 그 파일.
- 예전 Gemini CLI(`gemini`)에서 스킬이 잡히는지(이 PC에는 없음 — Antigravity CLI로만 확인).
- docs/report-draft5b.md: 실제 키보드 F10·Alt, 우클릭 시간 감지 체감. 헤더 이름 줄(제품군 통일) 결정.

## 백로그
- 아직 그리지 않는 객체: WIPEOUT(가림, 그리기 순서와 함께), IMAGE(외부 그림 파일), SORTENTSTABLE 그리기 순서(LibreDWG DXF는 소유 블록을 빼먹어 구성원으로 추정해야 함). REGION은 평면 모서리만(3DSOLID·BODY는 위에서 본 모서리).
- 필렛·모따기·배열(F·CHA·AR), SC, 동적 입력(커서 옆 좌표), 레이아웃 탭, 블록 삽입 UI.
- 자르기·연장: 타원·스플라인 대상, 블록 안의 선을 기준으로, 만나지 않는 객체 지우기(빠른 모드) 선택.
- 객체 스냅 추적을 극좌표 각도로도, 추적 거리 설정.
- 엔진 상태 문구·저장 점검 사유의 한국어화.
- 명령줄: 각도·정렬 치수, 지시선, PDF 용지·축척. 화면: 선 종류 고르기, 해치 영역 클릭, 지름/반지름 치수 도구.
- 사내 표제란 양식을 블록/템플릿으로(에이전트가 `examples`처럼 매번 그리지 않게).
- 이전 백로그: 동적 블록 → 정적 변환, 자체 DWG R2000 라이터, 설치판(Inno Setup), 바이너리 전송(10만 열기).

## 기술 부채·관찰
- 브리지 인자 이름 `id`는 요청 번호를 덮어쓴다(`edit.offset`·`edit.text`가 그렇게 쓰고 있어 응답이 없다).
- 단위 시험이 samples/gen/g05_100k.dxf를 고쳐 쓴다(끝나면 `git checkout --`).
- dxf2dwg가 ACAD 외 앱 xdata를 핸들 0으로 쓴다(u04 266개).
- app\dist는 사용자가 쓰는 창이 열고 있을 수 있다 — 갱신은 `package.ps1 -RefreshDist`로, 창을 닫은 뒤에.
