[English](benchmark.md) | **한국어**

# Sidehand 측정 방법

모든 숫자는 Windows 11 PC 한 대(2560x1440)에서 쟀습니다. 아래 작업은 2026-11-30에 배율 125%에서, 앱 읽기는 그 전에 배율 100%에서 쟀습니다. 토큰은 `o200k_base` 기준입니다.

## 모든 도구로 같은 작업

메모 창이 키보드를 가진 채로 계속 입력을 받고, 그 뒤에 주문서(WinForms)가 있습니다. 각 도구가 자기 안내서대로 주문서를 채웁니다: 창 읽기, 고객과 수량 입력, 드롭다운에서 지역 선택, 체크, 제출, 결과 확인. 맨 앞 창과 실제 커서는 따로 기록했습니다. 실제 화면에서 도구마다 한 번씩 쟀습니다.

| 도구 | 완료 | 메모가 키보드를 잃은 시간 | 앞으로 온 창 | 커서 움직임 | 시간 | 토큰 |
|---|:-:|--:|--:|--:|--:|--:|
| Sidehand | ✅ | 0초 | 0 | 0 | 2.5초 | 303 |
| agent-desktop 1.3.1 | ❌ 지역 선택 실패 | 5.2초 | 3 | 0 | 6.9초 | 3,436 |
| Windows-MCP 0.9.0 | ✅ | 8.5초 | 1 | 6 | 20.2초 | 17,420 |
| Terminator 0.24.28 | ✅ | 132.7초 | 8 | 2 | 132.7초 | 2,488 |

- agent-desktop: 드롭다운에 `select`와 `expand`를 하면 `ACTION_NOT_SUPPORTED`를 돌려줬습니다.
- Terminator: `select_option`이 드롭다운을 찾지 못해 클릭으로 열었습니다. `click_element`는 실제 커서를 옮겼다가 되돌려 놓습니다.
- Sidehand: 같은 실행에서 0.6.0은 3.0초, 토큰 277개였습니다. 이제 클릭 결과가 무엇이 바뀌었는지(`Order submitted: ...`) 알려 주어 토큰이 26개 늘었습니다.
- Windows-MCP: 앱을 앞으로 가져온 뒤(`App` switch) 실제 마우스로 클릭합니다. 화면을 읽을 때 데스크톱의 모든 창을 함께 읽어서, 열린 창이 많을수록 토큰이 늘어납니다.
- Cua Driver 0.28.2는 이 작업에서 뺐습니다. 호출할 때마다 사용 통계용 콘솔 창이 떠서 맨 앞 창을 가져갑니다.

스크립트: [demo/compare.ps1](../demo/compare.ps1)이 실행하고, [demo/compare-task.mjs](../demo/compare-task.mjs)에 도구별 호출이 있고, [demo/compare_score.py](../demo/compare_score.py)가 [demo/compare-results.json](../demo/compare-results.json)을 만듭니다.

## 앱 7개 읽기

보이지 않는 테스트 데스크톱에서 같은 창을 세 번씩 읽고 중앙값을 썼습니다. Terminator와 Windows-MCP는 이 데스크톱에서 읽지 못했습니다. Windows-MCP는 조작 표시를 띄우려면 실제 커서가 필요해서, 커서가 없으면 모든 호출을 거부합니다.

2026-12-01에 agent-desktop 1.3.1로, 배율 125%에서 쟀습니다.

| 앱 | 토큰 (Sidehand / agent-desktop) | 찾은 요소 | 읽기 시간 |
|---|--:|--:|--:|
| WinForms 테스트 앱 | 278 / 1,508 | 30 / 24 | 749 / 198 ms |
| WPF 테스트 앱 | 431 / 1,712 | 49 / 33 | 826 / 623 ms |
| 주문서 (데모) | 161 / 715 | 18 / 11 | 700 / 234 ms |
| 문자표 | 263 / 1,105 | 23 / 17 | 777 / 475 ms |
| 시스템 정보 | 1,215 / 1,712 | 105 / 25 | 1,266 / 3,079 ms |
| Edge 웹 페이지 | 580 / 8,052 | 45 / 112 | 1,042 / 763 ms |
| VS Code | 2,003 / 6,916 | 168 / 98 | 1,090 / 805 ms |

찾은 요소는 각 도구가 ref를 붙여 보여 준 개수입니다. Edge 웹 페이지에서는 agent-desktop이 브라우저 자체 버튼까지 포함해 더 많이 찾았고, 나머지 앱에서는 모두 Sidehand가 더 많이 찾았습니다. 읽기 속도는 앱 7개 중 6개에서 agent-desktop이 빨랐습니다. 여기서 Sidehand는 읽을 때마다 PowerShell을 새로 띄웁니다(그중 약 0.5초). MCP 서버와 pi는 하나를 계속 띄워 둡니다.

## 재현

```bash
npm test                           # 보이지 않는 데스크톱, 화면에 아무것도 뜨지 않음, 몇 분
npm test -- -Bench                 # 앱 7개 읽기, test/isolated/bench_score.py로 채점
powershell -File demo/compare.ps1  # 실제 화면: 모든 도구로 같은 작업, 약 4분 동안 PC 비우기
powershell -File demo/measure.ps1  # 실제 화면: WinForms, Edge, VS Code에서 포커스와 커서, 약 3분
powershell -File demo/record.ps1 -Recordly [-Lang ko]   # 데모 영상, 약 3분
python3 demo/benchmark_chart.py    # assets/benchmark.svg 다시 그리기
```

실제 화면 스크립트는 누가 PC를 쓰면 스스로 멈추고, 띄운 프로세스는 모두 함께 닫힙니다.
