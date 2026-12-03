**English** | [한국어](benchmark.ko.md)

# How Sidehand was measured

All numbers come from one Windows 11 PC (2560x1440). The task below ran on 2026-11-30 at 125% scale; the reads were measured earlier at 100%. Tokens are counted with `o200k_base`.

## The same task with every tool

A note window holds the keyboard and receives simulated typing for the whole run. Behind it sits an order form (WinForms). Each tool fills it in the way its own instructions say: read the window, type a customer and a quantity, pick a region from a drop-down, tick a box, submit, read the result. A monitor records the foreground window and the real cursor. One run per tool, on the real desktop.

| Tool | Done | Note without keyboard | Windows that came forward | Cursor moves | Time | Tokens |
|---|:-:|--:|--:|--:|--:|--:|
| Sidehand | ✅ | 0 s | 0 | 0 | 2.5 s | 303 |
| agent-desktop 1.3.1 | ❌ region not set | 5.2 s | 3 | 0 | 6.9 s | 3,436 |
| Windows-MCP 0.9.0 | ✅ | 8.5 s | 1 | 6 | 20.2 s | 17,420 |
| Terminator 0.24.28 | ✅ | 132.7 s | 8 | 2 | 132.7 s | 2,488 |

- agent-desktop: `select` and `expand` on the drop-down returned `ACTION_NOT_SUPPORTED`.
- Terminator: `select_option` did not find the drop-down, so it clicked it open; `click_element` moves the real cursor and puts it back.
- Sidehand: 0.6.0 took 3.0 s and 277 tokens in the same run; now the click's result says what changed (`Order submitted: ...`), 26 tokens more.
- Windows-MCP: brings the app forward (`App` switch) and clicks with the real mouse. Its snapshot lists every window on the desktop, so its token count grows with what you have open.
- Cua Driver 0.28.2 is not in this task: its telemetry opens a console window on every call, and that window takes the foreground.

Scripts: [demo/compare.ps1](../demo/compare.ps1) runs it, [demo/compare-task.mjs](../demo/compare-task.mjs) holds each tool's calls, [demo/compare_score.py](../demo/compare_score.py) writes [demo/compare-results.json](../demo/compare-results.json).

## Reading seven apps

On a hidden test desktop, each tool reads the same window three times (median time). Terminator and Windows-MCP cannot read on a hidden desktop: Windows-MCP needs a real cursor for its control overlay and refuses every call without one.

Measured on 2026-12-01 with agent-desktop 1.3.1, at 125% scale.

| App | Tokens (Sidehand / agent-desktop) | Elements found | Read time |
|---|--:|--:|--:|
| WinForms test app | 278 / 1,508 | 30 / 24 | 749 / 198 ms |
| WPF test app | 431 / 1,712 | 49 / 33 | 826 / 623 ms |
| Order form (demo) | 161 / 715 | 18 / 11 | 700 / 234 ms |
| Character Map | 263 / 1,105 | 23 / 17 | 777 / 475 ms |
| System Information | 1,215 / 1,712 | 105 / 25 | 1,266 / 3,079 ms |
| Edge, a web page | 580 / 8,052 | 45 / 112 | 1,042 / 763 ms |
| VS Code | 2,003 / 6,916 | 168 / 98 | 1,090 / 805 ms |

Elements found counts what each tool lists as a ref. agent-desktop found more on the Edge page (it lists the browser's own toolbar buttons); Sidehand found more everywhere else. agent-desktop read faster on six of the seven apps. Each Sidehand read here starts a new PowerShell (about 0.5 s of it); the MCP server and pi keep one running.

## Reproduce

```bash
npm test                           # hidden desktop, nothing appears on screen, a few minutes
npm test -- -Bench                 # the seven-app reads, scored by test/isolated/bench_score.py
powershell -File demo/compare.ps1  # real desktop: the same task with every tool, about 4 minutes idle
powershell -File demo/measure.ps1  # real desktop: focus and cursor in WinForms, Edge and VS Code, about 3 minutes idle
powershell -File demo/record.ps1 -Recordly [-Lang ko]   # the demo video, about 3 minutes idle
python3 demo/benchmark_chart.py    # redraws assets/benchmark.svg
```

The real-desktop scripts stop by themselves if someone uses the PC, and every process they start is closed with them.
