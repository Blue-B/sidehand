<p align="center">
  <img src="assets/logo.png" width="104" alt="Sidehand 로고">
</p>

<h1 align="center">Sidehand</h1>

<p align="center"><b>AI 에이전트는 뒤에서 Windows 앱을 다루고, 나는 하던 일을 계속합니다.</b></p>

<p align="center">
  <a href="https://www.npmjs.com/package/sidehand"><img src="https://img.shields.io/npm/v/sidehand?color=2563eb" alt="npm"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-PolyForm%20Shield%201.0.0-2563eb" alt="PolyForm Shield 1.0.0 라이선스"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-2563eb" alt="Windows 10, 11">
  <img src="https://img.shields.io/badge/MCP-server-2563eb" alt="MCP 서버">
</p>

[![Indexed on TensorBlock MCP Index](https://mcp-index.tensorblock.co/v1/servers/github-blue-b-sidehand-d1df00ee/badge.svg)](https://www.tensorblock.co/mcp/servers/github-blue-b-sidehand-d1df00ee)

<p align="center"><a href="README.md">English</a> | <b>한국어</b> | <a href="README.zh-CN.md">简体中文</a></p>

![다른 AI 도구에서는 내가 치던 글자가 엑셀에, AI가 친 숫자가 내 문서에 들어가고, Sidehand에서는 각자 자기 창에 들어가는 모습](assets/demo.ko.gif)

Sidehand는 Claude, Codex, Cursor 같은 MCP 클라이언트가 지금 쓰고 있는 창 뒤의 Windows 앱을 읽고 조작하게 해 줍니다. 입력, 클릭, 목록 선택, 화면 읽기를 하면서도 내 마우스를 움직이거나 키보드를 가져가지 않습니다.

## 왜 Sidehand인가

- **AI가 일해도 내 키보드와 마우스는 그대로입니다.** 다른 AI 도구는 작업할 창을 맨 앞으로 끌어와서, 내가 치던 글자가 엉뚱한 창에 들어갑니다. 같은 작업을 시켜 보니 Sidehand는 창을 한 번도 앞으로 띄우지 않았고 마우스도 움직이지 않았습니다. 다른 도구는 창을 최대 8번 앞으로 띄우고 키보드를 2분 넘게 가져갔습니다([측정 방법](docs/benchmark.ko.md)).
- **내 창 뒤에 가려진 창에서 일합니다.** 나는 앞에 있는 창을 계속 씁니다.
- **빠르고 토큰을 적게 씁니다.** 같은 작업을 2.5초, 토큰 303개로 끝냈습니다. 작업을 끝낸 다른 도구인 Windows-MCP와 Terminator는 20.2초와 132.7초, 토큰 17,420개와 2,488개였습니다. 화면을 스크린샷이 아니라 짧은 글로 읽어서, 창 하나를 읽을 때 agent-desktop보다 토큰을 3.5배에서 14배 적게 씁니다.

## 시작하기

Windows 10 또는 11과 Node 18.3 이상이 필요합니다. MCP 클라이언트에 서버를 추가합니다.

```json
{
  "mcpServers": {
    "sidehand": { "command": "npx", "args": ["-y", "sidehand", "mcp"] }
  }
}
```

| 클라이언트 | 넣는 곳 |
|---|---|
| Claude Code | `claude mcp add sidehand -- npx -y sidehand mcp` |
| Cursor | `~/.cursor/mcp.json` |
| Codex | `codex mcp add sidehand -- npx -y sidehand mcp` |
| Claude Desktop | 설정 › 개발자 › 구성 편집 |
| pi | `pi install git:github.com/Blue-B/sidehand` |

네이티브 Windows의 Claude Desktop, Cursor, Codex는 `cmd /c npx`로 실행해야 합니다. 이 설정과 Codex TOML, CLI, Claude Code guard 훅, `SIDEHAND_ALLOW`는 [docs/setup.md](docs/setup.md)(영어)에 있습니다.

AI 에이전트에게 아래 문장을 붙여 넣으면 에이전트가 직접 설정합니다.

```text
Sidehand(https://github.com/Blue-B/sidehand)를 너 자신에게 설치해 줘. 네 MCP 설정에 이름이 "sidehand"이고
command가 "npx", args가 ["-y", "sidehand", "mcp"]인 MCP 서버를 추가해.
네가 Claude Code라면 `npm install -g sidehand`도 실행하고 그 저장소의 docs/setup.md에 있는
`sidehand guard` PreToolUse 훅도 추가해. 끝나면 내가 너를 다시 시작해야 하는지 알려 줘.
```

설치 상태는 `sidehand doctor`(또는 `npx -y sidehand doctor`)로 확인합니다.

## 다른 도구와 비교

| | Sidehand | [Claude computer use](https://code.claude.com/docs/en/desktop#let-claude-use-your-computer) | [ChatGPT computer use](https://developers.openai.com/codex/app/computer-use) | [agent-desktop](https://github.com/vercel-labs/agent-desktop) |
|---|:-:|:-:|:-:|:-:|
| 작업 중에도 내가 계속 입력 | ✅ | ❌ Windows에서는 다른 창을 숨김 | ❌ Windows에서는 포인터를 움직이고 맨 앞 창을 가져감 | ❌ 창이 3번 앞으로 나옴 |
| 가려진 창에서 작업 | ✅ | ❌ Windows에서는 안 됨 | ❌ Windows에서는 안 됨 | ✅ |
| 화면을 텍스트로 읽기 | ✅ | 스크린샷 | 스크린샷 | ✅ |

Sidehand와 agent-desktop은 직접 측정했고([docs/benchmark.ko.md](docs/benchmark.ko.md)), computer use 칸은 링크한 각 회사 문서의 내용입니다. 다른 도구와 전체 출처는 [docs/comparison.md](docs/comparison.md)(영어)에 있습니다.

## 사용법

```console
$ sidehand tree "Contoso Orders"
window: Contoso Orders  (18 elements)
  e4 Edit "Customer"
  e12 Button "Submit order"

$ sidehand act e4 type "Blue-B Studio"
$ sidehand act e12 click
```

| 명령 | 하는 일 |
|---|---|
| `tree <제목>` | 창의 컨트롤을 텍스트로, 각각 ref(`e4`)와 함께 |
| `act <ref> <동작> [값]` | `type`, `insert`, `click`, `select`, `check`, `press`, `wheel`, `drag` 등 |
| `ocr <제목>` | 직접 그리는 창(게임, Qt, 캔버스)의 글자를 Windows OCR로 읽음, `act`로 누를 수 있는 ref(`t1`)와 함께 |
| `act @x,y <동작>` | 마지막 `capture window` 이미지의 아무 픽셀이나 클릭, 드래그, 스크롤: 아이콘, 캔버스, 3D 화면 |
| `wait <제목> <글자>` | 그 글자가 있는 컨트롤이 나타날 때까지(또는 `--gone`) 기다림 |
| `window`, `launch` | 창 이동, 크기 조절, 되돌리기, 닫기, 포커스를 가져가지 않게 앱 실행(`--isolated`는 실험 기능으로, 보이지 않는 별도 데스크톱에서 실행) |
| `log` | 로컬 작업 기록의 최근 동작 |
| `capture`, `mask` | 가려진 창 스크린샷, 지정한 영역을 검정, 모자이크, 흐림으로 가림 |
| `doctor` | 설치 상태 확인 |

MCP와 pi에서는 같은 기능을 도구로 씁니다(`ui_tree`, `ui_ocr`, `ui_act` 등). 에이전트가 바꾼 글자, 체크, 선택을 최근 것부터 되돌리는 `ui_undo`도 있습니다. 모든 명령과 옵션은 [docs/usage.md](docs/usage.md)(영어)에 있습니다.

### 결정은 사용자가

- 에이전트가 어떤 앱을 처음 건드리기 전에 허용 안 함, 이번만 허용, 항상 허용, 항상 차단 중에서 고릅니다. 삭제, 보내기, 결제 같은 버튼과 창 닫기는 한 번 더 묻습니다(elicitation을 지원하는 MCP 클라이언트와 pi).
- 작업하는 동안 화면 구석의 작은 띠가 무엇을 하는지 보여 줍니다. Stop 버튼(또는 Ctrl+Alt+Pause)을 누르면 Resume을 누를 때까지 모든 에이전트가 멈춥니다. 이 띠는 포커스를 가져가지 않습니다.
- 모든 동작은 `%LOCALAPPDATA%\sidehand\actions.log`에 남고, 입력한 글자는 남지 않습니다.

자세한 설정은 [docs/setup.md](docs/setup.md#approvals)(영어)에 있습니다.

### 스크린샷 개인정보 가리기

블로그 글, 이슈, 채팅에 스크린샷을 붙이기 전에 이메일, API 키, 얼굴을 가리세요. 에이전트에게 "이 스크린샷에서 이메일 가려줘"라고 말하면 대신 해 줍니다.

![가상 계정 스크린샷에서 이메일, 전화번호, 계정 ID, API 키를 검게 가리는 모습](assets/mask-demo.gif)

[검정, 모자이크, 흐림 비교](assets/mask-example.png)

```console
$ sidehand mask shot.png "170,185,180,26;170,331,256,22" --style pixelate
```

## 뒤에서 되는 것

| | Win32, WinForms | WPF | Chrome, Edge | VS Code | Excel, Word |
|---|:-:|:-:|:-:|:-:|:-:|
| 입력, 클릭, 체크, 선택, 펼치기 | ✅ | ✅ | ✅ (`<select>` 제외) | ✅ 입력, 클릭 | ✅ 셀, 본문 입력 |
| 휠, 더블클릭 | ✅ | ✅ | ✅ | - | - |
| 우클릭, 호버, 드래그 | ✅ | ✅ | ✅ | - | - |
| 키와 단축키 | ✅ | 버튼이나 링크에서 Enter, 나머지는 허락 필요 | 입력칸 키 입력, 버튼이나 링크에서 Enter. 나머지는 허락 필요 | ✅ 편집기 안에서 | ✅ Word 본문에서 |

파일 탐색기는 이름 칸에 입력해서 파일 이름을 바꿉니다. 파일 목록은 보낸 키(F2, Delete 등)를 무시합니다.

"허락"은 앱이 맨 앞으로 나와도 된다는 `--allow-foreground`입니다.
마우스 입력을 직접(raw input) 읽는 게임은 메시지로 보낸 클릭을 무시하지만, `capture`와 `ocr`은 됩니다.
관리자 권한으로 실행된 앱은 에이전트도 관리자 권한으로 실행해야 합니다. 자세한 내용은 [docs/usage.md](docs/usage.md#what-works-in-the-background)(영어)에 있습니다.

## 문제 해결

먼저 `sidehand doctor`를 실행하세요. Node, WSL, PowerShell, 실행 정책, 엔진, OCR 언어를 확인하고 창은 건드리지 않습니다.

- 네이티브 Windows에서 `spawn npx ENOENT`: 서버를 `cmd /c npx`로 실행합니다([docs/setup.md](docs/setup.md#native-windows-claude-desktop-cursor-codex)).
- Codex 시작 시간 초과: `[mcp_servers.sidehand]` 아래에 `startup_timeout_sec = 60`을 넣습니다.
- "이 시스템에서 스크립트를 실행할 수 없으므로": 그룹 정책이 실행 정책을 정한 경우로, 관리자만 바꿀 수 있습니다.
- `ocr`이 설치된 언어가 없다고 알림: Windows OCR 언어 팩을 추가합니다.
- 관리자 권한으로 실행된 앱이 반응하지 않음: 에이전트도 관리자 권한으로 실행합니다.

나머지는 [docs/troubleshooting.md](docs/troubleshooting.md)(영어)에 있습니다.

## 보안

다른 창에서 읽은 글자는 에이전트에게 그대로 전달되므로 웹 페이지 내용처럼 다뤄야 합니다. 페이지나 메시지가 에이전트에게 지시를 내리려 할 수 있습니다.
그런 지시처럼 보이는 줄에는 ⚠ 표시가 붙습니다. 흔한 표현을 잡아내는 것이라 모든 공격을 막지는 못합니다.
`SIDEHAND_ALLOW`로 보이는 창을 제한할 수 있고, PowerShell로 넘기는 모든 문자열은 따옴표로 감싸거나 거절합니다.

## 라이선스

[PolyForm Shield 1.0.0](LICENSE). 회사 업무를 포함해 어떤 용도로든 무료로 쓸 수 있습니다. 다만 Sidehand, 또는 Blue-B가 Sidehand로 제공하는 제품과 경쟁하는 제품을 만들거나 제공하는 것은 무료든 유료든 안 됩니다.
특허 라이선스가 포함되어 있으며, Sidehand가 특허를 침해한다고 주장하는 사람은 그 특허 라이선스를 잃습니다.
상업용 라이선스가 필요하면 이슈를 남겨 주세요.
