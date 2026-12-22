# 진행 현황 — NexysDraft

## 2026-12-22 draft5u (전기 도면이 저장되지 않음 · PDF 쪽 고르기 · 선택 부분만 PDF · PDF 쪽 순서)
| 항목 | 판정 | 근거 |
|---|---|---|
| 저장 실패 원인: 같은 이름의 글꼴 스타일이 둘 이상이면 저장 준비 중 오류(`Key: Standard`). 지우기와 무관하게 DXF·DWG 모두 불가. 알림은 상태 줄뿐 | 확인·수정 | v0.4.20 CLI 재현, D5uTests |
| 저장 실패를 창으로 알림(PDF 실패도) | 수정 | MainWindow.SaveOrTell |
| 저장은 되지만 AutoCAD가 거부하던 원인 4가지: 치수 코드 12의 자리, 빠진 글꼴 스타일을 가리키는 치수 스타일, 유리 SPLINE 가중치, REGION | 수정 | TrueView 2027 콘솔로 하나씩 분리, docs/libredwg.md |
| 보고 도면에서 137개를 지우고 저장한 DXF·DWG | TrueView 오류 0, DWG는 창에서 그림 확인 | scratch edxf/edwg |
| 샘플 DWG 7개를 DXF·DWG로 저장(14개) | TrueView 모두 열림 | scratch oth |
| PDF 창: 쪽 썸네일, 전체 선택·선택 해제·Shift 범위, 고른 쪽만 | 추가 | pdf_pick_* 관문 3개 |
| 선택한 객체만 PDF(PDF 창의 탭, 우클릭 메뉴, `--selection`) | 추가 | pdf_selection_only |
| 쪽 순서: 줄 판정에 시트 크기를 섞어 써서 뒤섞임 → 큰 시트 다음에 그 안의 작은 시트, 시트 속 번호가 이어지는 방향 | 수정: 보고 도면 AI1→24, TC1→160 / 샘플 7개는 순서 그대로 | D5uTests 5개 |
| 셀프테스트 / dotnet test | PASS 101 · FAIL 0 / 100 통과 | |
| v0.4.21 배포, 이 PC: Downloads\NexysDraft-v0.4.21-win64에 풀고 --register. 배포본으로 저장 재확인 | 완료 | zip SHA256 62E13266… |

## 2026-12-22 draft5t (PDF 쪽 여백에 이웃 시트의 잘린 조각이 보임)
| 항목 | 판정 | 근거 |
|---|---|---|
| 원인: 쪽을 시트 상자에 맞춰 놓기만 하고 상자 밖(여백 10 mm)을 거르지 않음. 시트가 맞붙어 있으면 이웃 틀이 여백에 그려짐 | 확인 | 보고 PDF 렌더, DrawingPdf.RenderSheet |
| 수정: 이웃 시트의 객체는 빼고, 시트 경계를 넘는 객체만 상자에서 자름. 자기 시트 내용이 빈 곳으로 튀어나온 것은 그대로 | 수정 | D5tTests 3개 |
| 보고 도면 34쪽 비교(0.4.19 → 수정본, 72 dpi): 시트 33쪽의 상자 밖 화소 최대 1,276 → 모두 0 | 확인 | scratch cmp |
| 샘플 DWG 12개 신·구 PDF 비교: 쪽수 같음, 사라진 글자 0 | 확인 | scratch reg |
| 셀프테스트 / dotnet test | PASS 96 · FAIL 0 / 86 통과 | |
| v0.4.20 배포, 이 PC: Downloads\NexysDraft-v0.4.20-win64에 풀고 --register | 완료 | zip SHA256 8D13C768… |

## 2026-12-08 draft5s (DWG는 잘 열리는데 같은 도면의 DXF는 날짜 줄만 보임 — nanoCAD에서는 정상)
| 항목 | 판정 | 근거 |
|---|---|---|
| 파일: FreeCAD 2D 내보내기 R12(AC1009) DXF, 표·블록·엔티티 어디에도 핸들(그룹 5) 없음. 읽기는 정상(1,003개) | 확인 | CLI `query entities` |
| 원인: 화면 문서가 엔티티를 핸들로 묶음(web doc.ts `ents.set(e.h, e)`). 1,003개가 모두 핸들 ""라 마지막 TEXT 하나만 남음(레이어 패널 개수도 TITLEBLOCK 1 외 0) | 확인 | 수정 전 캡처 "0 segs · 1003 texts" |
| 수정: 읽을 때 핸들이 없거나 이미 쓰인 엔티티(블록 안·속성 포함)에 새 핸들, 이때 시작은 100(R2000 라이터가 쓰는 12·1F를 피함). 원본 레코드는 그대로 | 수정: 시트 전체가 보임, DWG 저장 경고 "handle 12 is taken" 없음 | r12_without_handles_all_drawn, D5sTests 4개 |
| 다른 도면 영향: DXF 867개 중 새 핸들이 붙은 것은 핸들 없는 옛 형식 12개뿐(LibreDWG 테스트 데이터 R2.x~R12 9개 + 이 도면 3개) | 확인 | scratch hscan |
| 편집 후 저장: 선 22개 옮겨 DXF·DWG로 저장 → 다시 열어 1,003개 | 확인 | CLI job2 |
| 셀프테스트 / dotnet test | PASS 96 · FAIL 0 / 83 통과 | |
| v0.4.19 배포, 이 PC: Downloads\NexysDraft-v0.4.19-win64에 풀고 --register (.dwg·.dxf → v0.4.19), 설치본으로 다른 rittal DXF도 전체 표시 | 완료 | zip SHA256 536EE03A… |

## 2026-12-08 draft5r (0.4.17에서도 시트 위에 떠 있는 치수 1099·1006)
| 항목 | 판정 | 근거 |
|---|---|---|
| draft5q의 "nanoCAD에도 있으니 문제 아님"은 틀림: nanoCAD도 같은 LibreDWG DXF를 읽음. 원본 DWG를 TrueView 2027로 열면 시트 위는 비어 있음 | 정정 | TrueView 창 PrintWindow 캡처(work/elec2, 비공개) |
| 원인: dwg2dxf가 x나 y가 정확히 0인 치수 블록 이동량(그룹 12)을 빠뜨림 — out_dxf.c FIELD_2RD0의 `x != 0 && y != 0`. 이 도면의 두 치수가 (0, −1445.77) | 확인 | LibreDWG 소스 33bfac15, dwgread JSON clone_ins_pt |
| 수정: 그룹 12가 없고 블록의 Defpoints POINT가 한 성분이 0인 평행 이동으로만 정의점에 맞으면 그 이동을 되돌림 | 수정: 두 치수가 왼쪽 캐비닛 안으로(TrueView와 같음) | dim_shift_dropped_by_dwg2dxf_restored, D5qTests 2개 |
| 잘못 복원 없음: DXF 856개 중 치수 있는 163개, 복원은 보고 도면(과 복사본)뿐 | 확인 | scratch olechk |
| 셀프테스트 / dotnet test | PASS 95 · FAIL 0 / 79 통과 | work/gates/d5r_selftest.txt |
| v0.4.18 배포, 이 PC: Downloads\NexysDraft-v0.4.18-win64에 풀고 --register (.dwg → v0.4.18) | 완료 | zip SHA256 CF215287… |

## 2026-12-08 draft5q (전기도면: RITTAL 로고 OLE 그리기, 아직 미흡한 부분)
| 항목 | 판정 | 근거 |
|---|---|---|
| 근본 원인: 읽기는 하지만 그리지 않던 객체 종류(원본 그룹만 보관) — 보고 도면에 REGION 218·LEADER 5·OLE2FRAME 1·WIPEOUT 5·IMAGE 2 | 확인 | scratch olechk 집계 |
| OLE2FRAME: CFB 안 Ole10Native BMP / OlePres000(DIB·WMF·EMF)에서 그림을 꺼내 화면·PDF에 그림. 위치는 OLE 머리의 틀 모서리(그룹 10/11은 LibreDWG 값이 틀림) | 수정: RITTAL 로고가 nanoCAD와 같은 자리·크기 | ole_picture_drawn, D5qTests 3개, nanoCAD 5 창 비교(work/elec2, 비공개) |
| REGION: ACIS SAT(암호화 텍스트)의 모서리를 선·호로. LibreDWG가 4 KB마다 숫자 중간에서 끊은 레코드를 이어 붙임(안 하면 길이 1e12 선) | 수정: 218개 모두, 긴 선 0개 | region_leader_drawn, D5qTests.Region_Edges_From_Encrypted_Sat_Broken_Inside_A_Number |
| LEADER: 경로 + 채운 화살표(DIMASZ × DIMSCALE) | 수정 | region_leader_drawn, D5qTests.Leader_Is_Its_Path_With_A_Filled_Arrow_Of_Dimasz_Times_Dimscale |
| 셀프테스트 / dotnet test | PASS 94 · FAIL 0 / 77 통과 | work/gates/d5q_selftest.txt |
| 문제 아님: 오른쪽 시트 틀 색(1픽셀 겹침뿐). ~~시트 밖 치수 1099·1006~~ → draft5r에서 틀린 판정으로 정정 | 확인 | 픽셀 표본(비공개) |
| 남음: WIPEOUT·IMAGE(외부 파일)·그리기 순서 | 백로그 | next.md |
| v0.4.17 배포, 이 PC: Downloads\NexysDraft-v0.4.17-win64에 풀고 --register (.dwg → v0.4.17) | 완료 | zip SHA256 9B881729… |

## 2026-12-08 draft5p (전기도면: 원은 사라졌지만 치수 조각이 엉뚱한 곳에 보인다)
| 항목 | 판정 | 근거 |
|---|---|---|
| 구분: LibreDWG가 만든 DXF를 nanoCAD로 열면 조각이 없다 → 변환이 아니라 NexysDraft의 그리기 문제 | 확인 | nanoCAD 5 창 캡처(work/elec2, 비공개) |
| 원인: DIMENSION의 그룹 12(치수 블록 삽입점)를 무시. 이 도면의 치수 143개 중 131개는 블록 내용이 옛 위치(예: 24,000, −12,000)에 있고 이동량을 12에 들고 있다 → 노란 ㄱ자·빨간 괄호(모형 공간 치수, 12 = 17,286, −538)와 오른쪽 흰 기호(블록 A$C8e04f005 안 치수, 12 = −23,927, 12,195)가 그 거리만큼 밀려 그려짐 | 수정: 화면·PDF·범위 계산이 치수 블록을 12만큼 옮겨 그린다. 이동·회전·복사는 12를 벡터로 변환하고, 치수를 다시 만들면 12를 0으로 | dim_block_offset_drawn_in_place, D5pTests 5개 |
| 통계: 샘플 484개 DXF 중 12가 0이 아닌 치수는 이 도면뿐이고 131개 모두 "12만큼 옮겨야" 정의점에 맞음(그대로가 맞는 경우 0) | 확인 | scratch dimchk.py 결과 |
| 남은 차이: 표제란 RITTAL 로고는 OLE2FRAME(내장 OLE 개체)이라 그리지 않음 | 이번 범위 밖 | findings draft5p |
| 셀프테스트 / dotnet test | PASS 92 · FAIL 0 / 70 | work/gates/d5p_selftest.txt |
| v0.4.16 배포, 이 PC: Downloads\NexysDraft-v0.4.16-win64에 풀고 --register (.dwg/.dxf → v0.4.16) | 완료 | zip SHA256 6BFC98A9… |

## 2026-12-07 draft5o (더블클릭하면 0.4.13이 열린다)
| 항목 | 판정 | 근거 |
|---|---|---|
| 원인: 연결 프로그램 항목은 시작한 exe가 자기 경로로 등록한다. 새 버전을 풀어 두기만 하고 실행하지 않으면 예전 경로 그대로이고, 나중에 옛 버전을 실행하면 다시 옛 경로로 돌아간다 | 확인: 이 PC의 HKCU NexysDraft.dwg = Downloads\NexysDraft-v0.4.13-win64 | |
| 수정: 보통 시작에서는 더 새 버전이 등록돼 있고 그 파일이 있으면 덮어쓰지 않는다. `--register`는 항상 그 복사본으로 | 완료 | assoc_older_copy_does_not_take_over |
| 이 PC: v0.4.15를 Downloads\NexysDraft-v0.4.15-win64에 풀고 --register → .dwg/.dxf 기본 프로그램 = v0.4.15 (AssocQueryString) | 완료 | |
| 셀프테스트 / v0.4.15 배포 | PASS 91 · FAIL 0 / 완료 | work/gates/d5o_selftest.txt |

## 2026-12-07 draft5n (동료 보고: 한 도면이 "원 하나만" 보인다, nanoCAD에서는 정상)
| 항목 | 판정 | 근거 |
|---|---|---|
| 원인 1: 반지름 1.96e13, 각도 범위 1.6e-10°인 ARC(거의 직선인 조각)를 화면 쪽이 "1e-9° 미만 = 완전한 원"으로 그림 → 지름 3.9e13짜리 원, 전체 보기가 그 원만 잡음 | 수정: 각도가 같을 때만 원(엔진 Tess.Arc와 같은 규칙) | arc_near_zero_sweep_is_short, D5nTests.Near_Zero_Sweep_Arc_Is_A_Short_Piece |
| 원인 2: 도면에서 멀리 떨어진 객체(뷰 블록 106개·문자, x 15만·y 23만)가 있어 전체 보기로 열면 도면이 구석의 점 | 수정: 파일에 저장된 뷰가 도면의 일부만 담으면 그 뷰로 연다(nanoCAD·AutoCAD와 같은 화면). 저장된 뷰가 도면 전체를 담으면 전처럼 전체 보기 | open_on_saved_view, open_without_view_frames_extents, D5nTests.Saved_View_Is_Read_In_World_Coordinates, 보고 도면 캡처와 nanoCAD 5 창 비교(work/elec, 비공개) |
| 셀프테스트 / dotnet test | PASS 90 · FAIL 0 / 65 | work/gates/d5n_selftest.txt |
| v0.4.14 배포 | 완료 | |

## 2026-11-13 draft5m (흑백 PDF / 굵은 선이 화면에 안 나옴 / 연결 프로그램)
| 항목 | 판정 | 근거 |
|---|---|---|
| PDF 흑백 옵션: PDF 버튼 → 옵션 창의 체크 하나(기억됨). CLI `pdf … --mono` | 완료 | D5mTests.Pdf_Monochrome_Has_Only_Black, pdf_options_dialog, pdf_monochrome_export |
| 굵은 선: 원인 = 폭이 있는 폴리선(LWPOLYLINE 43 / 40·41)의 폭을 그리지 않음. 화면은 채운 윤곽(모서리 마이터, 테이퍼 포함), PDF는 그 폭으로 인쇄 | 완료 | wide_polyline_filled, D5mTests.Wide_Polyline_Is_Printed_At_Its_Width, 사용자 도면 캡처(work/thick, 비공개) |
| 연결 프로그램: 실행하면 HKCU에 .dwg/.dxf "연결 프로그램" 후보로 등록, 기본 프로그램이 아니면 시작 때 질문(다시 묻지 않기) → Windows 설정의 NexysDraft 화면 | 완료 | assoc_register_open_with, assoc_default_question, 개발 PC에서 --register / --unregister 레지스트리 확인 |
| 셀프테스트 / dotnet test | PASS 87 · FAIL 0 / 63 | work/gates/d5m_selftest.txt |
| v0.4.13 배포 | 완료 | |
| UNVERIFIED | 설정 화면 바로가기(ms-settings:defaultapps?registeredAppUser=)는 Windows 11 기준. 실제 설정 화면에서의 선택은 사람 손으로 확인 필요. 선 가중치(370)는 화면에 그리지 않는다(PDF에는 반영) | |

## 2026-11-13 draft5l (사용자 확인: 트림 좋음 — 표준 모드의 드래그 모양만 사각형으로)
| 항목 | 판정 | 근거 |
|---|---|---|
| 표준 모드(와 C 옵션)에서 끌 때 자유형 선 대신 일반 선택 사각형 표시, 사각형 테두리에 걸친 객체를 자름. 빠른 모드·F 옵션은 자유형 그대로 | 완료 | trim_standard_drag_is_a_rectangle |
| 셀프테스트 | PASS 82 · FAIL 0 (work/gates/d5l_selftest.txt) | dotnet test는 다시 돌리지 않음(Core 변경 없음) |
| v0.4.12 배포 | 완료 | |
| UNVERIFIED | 사각형 안에 완전히 들어간 객체는 테두리와 만나지 않아 잘리지 않는다 — 사용 중 불편하면 보완 | |

## 2026-11-12 draft5k (동료 보고: 저장한 DWG가 TrueView·nanoCAD에서 안 열린다 / 그립 편집 / 트림 방식 / 클릭)
| 항목 | 판정 | 근거 |
|---|---|---|
| 재현: 저장한 DWG·DXF가 nanoCAD 5와 TrueView 2027에서 빈 화면 | 완료 | work/dwgrep (tools/nanocheck.py, tools/trueview_gui.ps1 캡처) |
| 원인: 저장할 때 모형 뷰를 헤더의 낡은 범위($EXTMIN/$EXTMAX)로 새로 만듦 → 도면이 점 크기 | 수정: 원본 뷰 유지(중심 + 목표점), 안 보이는 뷰면 실제 도형 범위 | D5kTests 3건, 사용자 도면 7/7 + 새 도면 nanoCAD GOOD (work/gates/d5k_nanocad.txt) |
| 그립 편집(선 끝 늘이기·줄이기, 중간 = 이동, 원 사분점 = 반지름, 호 끝 = 각도, 폴리선 꼭짓점) | 완료 | grip_* 관문 3건, D5kTests |
| TRIM / EXTEND 기본을 표준 모드로(기준 선택 → Enter → 연속 클릭, Esc까지 유지) | 완료 | trim_standard_* |
| 클릭: 급한 탭(220 ms 안, 18 px까지 미끄러져도 클릭), 커서 아래 객체 강조 | 완료 | click_hurried_tap_is_a_click, click_rollover_highlight |
| 클릭 비용 측정(--perf): u03 25,652객체 클릭 처리 중앙값 16 ms, 프레임 3.5 ms | 측정 | work/perf_k |
| 셀프테스트 / dotnet test | PASS 81 · FAIL 0 / 61 | work/gates/d5k_selftest.txt |
| v0.4.11 배포 | 완료 | docs/report-draft5k.md |

## 2026-11-11 draft5j (사용자 요청: TRIM / EXTEND를 보통 CAD 방식으로, 파일 없이 시작하면 새 도면)
| 항목 | 판정 | 근거 |
|---|---|---|
| TRIM / EXTEND 빠른 모드·표준 모드(O), 옵션 T / F / C / R / U | 완료 | trim_standard_edges_first, trim_standard_enter_selects_all, extend_modes_and_erase_option |
| 빠른 모드: 빈 곳 두 번 클릭 = 울타리, 드래그 = 자유 곡선 울타리, 아무것과도 안 만나는 객체는 지움 | 완료 | trim_quick_two_click_fence, trim_quick_erases_uncut |
| 미리보기가 지정한 기준 객체를 무시하던 결함 | 수정 (주석에 삼켜진 코드) | view.ts trimHover |
| 파일 없이 실행하면 빈 새 도면으로 시작, 새 도면 버튼·Ctrl+N·NEW | 완료 | new_drawing_button, 창 제목 "untitled — NexysDraft 0.4.10" |
| 셀프테스트 | PASS 76 · FAIL 0 (draft5i까지 보고한 68·73은 PASS라는 글자가 든 줄을 센 값 — 관문 수로는 65·70이었다) | work/gates/d5j_selftest.txt |
| v0.4.10 배포 | 완료 | docs/report-draft5j.md |

## 2026-11-11 draft5i (사용자 보고: 빠르게 클릭·드래그하면 클릭이 씹힌다)
| 항목 | 판정 | 근거 |
|---|---|---|
| 객체 선택을 버튼을 누르는 순간에 판정(전에는 뗄 때), 클릭/드래그 구분 4 → 6 px | 완료 | click_press_picks_despite_slide, click_burst_of_ten, click_small_slide_is_a_click |
| 객체 위에서 시작한 진짜 드래그는 여전히 상자 선택 | 완료 | click_drag_from_object_boxes |
| 캔버스 클릭마다 툴바·패널을 다시 만들던 것 제거(내용이 같으면 건너뜀), 레이어 개수 세기 캐시 | 완료 | click_panels_not_rebuilt |
| 셀프테스트 | PASS 73 · FAIL 0 | work/gates/d5i_selftest.txt |
| v0.4.9 배포 | 완료 | docs/report-draft5i.md |

## 2026-11-02 draft5e → v0.4.4 (기본 도형)

| 항목 | 판정 | 근거 |
|---|---|---|
| REC·A·EL·POL·PO·DT·T + 툴바 + CLI | **완료** | 셀프테스트 shape_* 9개 PASS, d5e_basic_shapes 2/2 |
| 새 도면 DXF 저장 구조 | **수정** | 구조 검사 0, ezdxf 0 |
| 셀프테스트 FATAL → 종료 코드 1 | **수정** | blockers #27 |

## 2026-11-02 draft5d → v0.4.3 (AutoCAD에서 저장 파일이 안 열림)

| 항목 | 판정 | 근거 |
|---|---|---|
| 빈 XDICTIONARY 묶음 수정 | **완료** | ezdxf 읽기 실패 5/7 → 0/7 |
| DWG에서 연 도면 → R2000 재생성 저장 | **완료** | d5d_autocad_structure.txt 13/13 |
| DXF 직접 저장에 OBJECTS 골격 | **완료** | ODA 판독 13/13, ezdxf 0 오류 |
| 실제 AutoCAD 확인 | **대기** | §사용자 확인 |

## 2026-10-31 draft5c (run-draft5c.md) → v0.4.2

| 항목 | 판정 | 근거 |
|---|---|---|
| 헤더 로고 = Nexys 제품군 Logo.png | **완료** | 로고 영역 상관 라이트 1.00 · 다크 1.00(대조군 0.21), docs/screens/50·51 |
| 창·작업표시줄 아이콘 원본 확인 | **완료(변경 없음)** | AppIcon.ico/png MD5가 VIEW·Bus와 같음 |
| 테스트·셀프테스트·zip 스모크 | **완료** | 37/37, PASS 40, i4c_smoke.txt |

산출물: docs/report-draft5c.md, 태그 v0.4.2.

## 2026-10-31 draft5b (run-draft5b.md) → v0.4.1

| 항목 | 판정 | 근거 |
|---|---|---|
| 우클릭 시간 감지(TIMED 기본/ENTER/MENU) | **완료** | 셀프테스트 rightclick_timed_short_enter_long_menu PASS |
| 선택 색(창 파랑·교차 초록, 캔버스 토큰) | **완료(draft5 그대로)** | styles.css cv-light/cv-dark 토큰 |
| PDF 단일 쪽 → 합본만, CLI 플래그 우선 | **완료** | i3_pdf_set.txt: u05 12 · u01 1 · u01 플래그 지정 3 |
| RE = REGEN, R = REDRAW | **완료** | alias_re_regen_r_redraw PASS, docs/keys.md |
| F10·Alt 셸 가로채기 | **완료** | host_keys_f10_alt_sendinput PASS(SendInput 실제 키) |
| 글꼴 매트릭스 사용자 확인 | **종료** | nanoCAD 5에서 A~G 모두 한글 → 모드 C 확정 |

산출물: docs/report-draft5b.md, 태그 v0.4.1.

## 2026-10-31 draft5 (run-draft5.md)

| 블록 | 판정 | 근거 |
|---|---|---|
| I1 AutoCAD 조작 | **완료** | Shift 임시 직교·F8/F10/F3/F7/F9·상태줄 알약·명령줄(Space=Enter, 글자 입력 시 명령줄로, `@길이<각도`, 직접 거리)·휠 더블클릭·Z A/E/W/P·RE·LA·PR·DI·ID·우클릭 설정. 셀프테스트 (a)~(f) 전부 PASS(work/gates/i1_i2_selftest.txt), docs/keys.md |
| I2 캔버스 테마 | **완료** | BG 버튼(AUTO/LIGHT/DARK, layout.json), 캔버스 토큰, 색 7 반전 + 어두운 배경 명도 하한. 4조합 캡처, 대비 17.03 / 18.46:1 |
| I3 PDF 구성 | **완료** | 합본 + 쪽별 개별(`__rest`) + 개요, CLI `--merged/--sheets/--overview`, 상태줄·result.json 파일 목록. u05 12개·u01 3개(i3_pdf_set.txt), docs/pdf-output.md |
| I4 패키지 | **완료** | test 37/37, selftest·skilltest PASS, zip 스모크 PASS(i4_smoke.txt), app\dist 손대지 않음, Release v0.4.0 |

산출물: docs/report-draft5.md, docs/keys.md, docs/pdf-output.md, docs/screens/40~44, next.md, 태그 v0.4.0.

## 2026-10-30 draft4 (run-draft4.md)

| 블록 | 판정 | 근거 |
|---|---|---|
| H0 글꼴 매트릭스 | **완료 — 사람 확인 대기** | font_matrix.dxf·.dwg(변형 A~F + 진단 G). 기록 바이트 표는 docs/font_matrix.md, ODA 오류 0, 한글 14/14. 매트릭스를 만들다 dxf2dwg가 ACAD xdata를 핸들 0x12로 고정해 쓰는 결함을 찾아 수정. u04 감사(TEXT 516 / 한글 38, Standard·돋움 사용, 인라인 `\f` 없음). 기본 치환 C(`gulim.ttc` + `Gulim`), 상수 `FontCompat.DefaultMode` 한 줄 |
| H1 DXF 버전 | **완료** | 저장 대화상자·CLI `--ver r2000\|keep`. 원본이 AC1027보다 새면 R2000, 결과에 version·reason. 관문 7/7(h1_dxf_version.txt: $ACADVER ≤ AC1027, ODA 오류 0, 모형 수·레이어·글자·한글·페이퍼 동일) |
| H2 결정 반영 | **완료(10만 열기는 부하 의존)** | "IMAGE n개 제외하고 DWG 저장" 버튼, u06 관문 PASS(h2_u06_noimage.txt). PDF 1.5 mm는 보고만(코드 관문 없었음). 10만 열기 관문 ≤2 s로 바꿈 — 이번 측정은 CPU 52 % 부하에서 2.26~3.78 s(v0.3.0도 같은 조건 2.08~3.72 s). zip에서 dwgread.exe 제외, 0.3.1 |
| H3 패키지·검증 | **완료** | dotnet test 36/36, --selftest·--skilltest PASS, 새 폴더 zip 스모크 3종 PASS(h3_smoke.txt), work/d4_user_check 5개 파일, GitHub Release v0.3.1 |

산출물: docs/report-draft4.md, docs/font_matrix.md, next.md, 태그 v0.3.1.

## 2026-10-30 draft3 (run-draft3.md)

| 블록 | 판정 | 근거 |
|---|---|---|
| G0 LibreDWG 재빌드 | **완료 — 교체** | MSYS2 + master 33bfac15 빌드 1회차 성공. 사용자 도면 ODA 6/7(0.14는 1/7), u05 0.71 s. 원인 셋 확정(ByLayer 핸들 B·IMAGE·표본 매듭 수). docs/libredwg.md, libredwg-build.md |
| G1 페이퍼·글꼴 | **완료** | 모형/페이퍼 수 7/7 ODA 일치, 페이퍼 스페이스 DXF·DWG 보존, u04 범위 = 두 시트(이름 없는 블록이 원인), 글꼴 치환 후 없는 글꼴 0·u01 변경 0. g1_*.txt |
| G2 저장 정책 | **완료** | 사전 점검 예측 7/7 일치, 대화상자(사유·핸들·더블클릭 줌·글꼴 체크박스·beta), 셀프테스트 두 경로 PASS. g2_check.txt |
| G3 PDF | **완료(글자 ≥1.5 mm 미달)** | 용지 자동(u01·u05·u07 A3, u04 2쪽), 추출률 ≥99 %, 색·MTEXT run, CLI 2.5 mm. 사용자 도면 글자 0.28~1.74 mm → §결정 필요. g3_*.txt |
| G4 패키지 | **완료** | NexysDraft-v0.3.0-win64.zip, 새 폴더 스모크 3종 PASS, GitHub Release v0.3.0. app/dist exe는 사용자 창이 잡고 있어 미갱신 |
| G5 측정 | **완료** | 스트레스 40회 메모리 +30.6 MB, UI 멈춤 0(문서 전송 방식 수정), 유형별 표 25/25 |
| G6 cad-skills | **완료** | skills/cad-headless/SKILL.md, KiCad·FreeCAD 레시피 실행 |

산출물: docs/report-draft3.md, docs/screens/30~35, next.md, 태그 v0.3.0.

## 2026-10-30 draft2 (run-draft2.md, 11:10 시작)

| 블록 | 판정 | 근거 |
|---|---|---|
| F0 ODA 자동 탐색 | **완료** | Program Files·레지스트리·시작 메뉴 세 경로에서 27.1.0 발견, 더미 변환 OK, config/dev.json(.gitignore), tools/oda.py, docs/libredwg.md |
| F1 DXF 라이터 호환 | **완료** | 순수 ASCII(`\U+XXXX`) 출력, 새 도면 Standard = malgun.ttf, ODA DXF→DXF 관문 work/gates/f1_oda_dxf.txt(읽기 오류 0·개수 일치·한글 동일). 24/25는 ODA에서 재현 불가(UNVERIFIED, blockers #11) |
| F2 DWG 쓰기 | **완료(조건부)** | OBJECTS 최소화·핸들 재발급·해치 폴리라인 루프로 ODA 읽기 오류 0(사용자 도면 4/6 + 생성 4 + selftest; u03 SKIP, u06 UNVERIFIED). 백그라운드 저장+경과/예상+취소. LibreDWG 재빌드는 불가(blockers #8). work/gates/f2_oda_dwg.txt |
| F3 PDF 내장 | **완료** | 자체 PDF 라이터(맑은 고딕 서브셋·ToUnicode·시트 분할·per-sheet 파일), dwg2spdf 의존 제거. pdftotext 추출률 사용자 7개 중 6개 ≥99 %(u06 96 %), u05 10쪽 2.1 s. work/gates/f3_pdf.txt |
| F4 CLI + 스킬 | **완료** | `--script`(명령 19종, result.json, exit code), skills/nexysdraft/SKILL.md 예시 3개, `--skilltest` PASS(랙 패널 → PDF → pdftotext 600·2000) |
| F5 실사용·저장소 | **완료** | 드롭·Ctrl+S·닫기 경고(draft1)·최근 10개, git 저장소 + GitHub Kim-Hakseong/nexysdraft private, 새 clone 빌드·테스트·셀프테스트, 태그 v0.2.0-draft2, 회사명 문자열 0건 |

산출물: docs/report-draft2.md, docs/libredwg.md(결함·우회 표), docs/blockers.md #8~#12, docs/findings.md, docs/screens/20~23, skills/nexysdraft/SKILL.md, tools/oda.py, config/dev.json, next.md.

## 2026-10-29 draft1 (run-draft1.md)

레벨: D1 포맷 / D2 렌더 / D3 편집 / D4 UI / D5 출력·검증·배포.

| 블록 | 판정 | 근거 |
|---|---|---|
| D1 포맷 | 완료 (DWG 왕복은 6/7 UNVERIFIED 항목 있음) | DXF 파서/라이터(Preserve·R2000), 코드페이지·MTEXT 파서, LibreDWG CLI 래퍼, R2000 손실 감지. 관문 (a) work/gates/d1a_dxf_roundtrip.txt, (b) d1b_dwg_roundtrip.txt, 한글 d1_korean.txt |
| D2 렌더 | 완료 (열기 ≤1 s 관문 미달: 1.9 s) | WebGL 선 + Canvas2D 텍스트/채움, 레이어, 줌·팬·FIT, 스냅, 글꼴 폴백. 팬·줌 0.6~1.5 ms |
| D3 편집 | 완료 | 선택, MOVE/COPY/ERASE/ROTATE/STRETCH/OFFSET/MIRROR, 텍스트 편집, LINE/PLINE/CIRCLE, DLI, 레이어, Undo/Redo, 명령줄 |
| D4 UI | 완료 (순서 역전: 구현 뒤 목업) | design/mockup/draft.html·png, tools/pixel_diff.py, 라이트/다크 |
| D5 출력·검증·배포 | 완료 | PDF(당시 dwg2spdf), `--selftest`, `--stress`, app/dist/NexysDraft.exe, docs/report-draft1.md |

## 2026-11-11 draft5h (명령줄: 선 종류·지름/반지름 치수·해치, 예제 도면)
| 항목 | 판정 | 근거 |
|---|---|---|
| 선 종류(레이어·객체·LTSCALE) + 화면·PDF에 대시로 그리기 | 완료 | D5hTests, draft_linetype_dashes_on_screen, draft_ltscale |
| 지름·반지름 치수, 선형 치수 문자 지정(`--text Ø<>`) | 완료 | D5hTests, draft_diameter_radius_dims |
| 해치(무늬 7종, 섬) + 화면·PDF에 무늬 선 그리기 | 완료 | D5hTests, draft_hatch_pattern_on_screen |
| TrueView 2027에서 DXF·DWG 열림 | 완료 | work/gates/d5h_draft.txt |
| 예제 도면 examples/flange (zip 포함), v0.4.8 | 완료 | docs/report-draft5h.md |

## 2026-11-11 draft5g (자르기·연장, 추적 가이드, 선택 상자, 패널, 한/영, 에이전트 스킬)
| 항목 | 판정 | 근거 |
|---|---|---|
| TRIM / EXTEND (엔진 + 화면 + 명령줄) | 완료 | D5gTests 8개, 셀프테스트 aid_trim_*·aid_extend_* |
| 극좌표 추적 기본 켜짐 + 객체 스냅 추적(F11) | 완료 | aid_polar_tracking_default_on, aid_object_snap_tracking |
| 클릭–클릭 창/교차 선택 상자 | 완료 | aid_box_click_click, aid_window_inside_crossing_touching |
| 좌우 패널 숨기기, 툴바 줄바꿈 | 완료 | panels_hide_show, toolbar_narrow_window_all_tools_visible |
| 한국어(기본)/영어 | 완료 (엔진 상태 문구는 영어로 남음) | lang_default_korean, lang_switch_english_keeps_drawing |
| 에이전트 스킬 설치(`--install-skill`), Claude Code·Antigravity CLI 실행 확인 | 완료 (예전 Gemini CLI는 UNVERIFIED) | work/gates/d5g_agents.txt, docs/agents.md |
| v0.4.6 배포 | 완료 | docs/report-draft5g.md |

## 2026-11-10 draft5f (동료 보고: 저장한 DWG가 DWG TrueView에서 중단)
| 항목 | 판정 | 근거 |
|---|---|---|
| TrueView로 재현·측정 | 완료 (오류 문구 자체는 재현 못 함) | DWG TrueView 2027 설치, accoreconsole·창으로 저장본 열기 |
| 결함 4종 수정 (모형 공간 1F, LAYER 390, HATCH 47, 스플라인 맞춤 폴리라인) | 완료 | work/gates/d5f_trueview.txt 13/13, dotnet test 45/45 |
| v0.4.5 배포 | 완료 | docs/report-draft5f.md |
