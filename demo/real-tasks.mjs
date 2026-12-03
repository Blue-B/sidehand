// Everyday tasks on the real desktop, done through `sidehand mcp` the way an agent following its tool
// descriptions would, against windows that are already open behind the user's own:
//   node demo/real-tasks.mjs <sidehand folder> <out folder> <tag> <task...>
// The bench folder (SIDEHAND_BENCH_DIR, default C:\tmp\shbench) holds extest\ and vsreal\ (the files the
// Explorer and VS Code tasks work on) next to the <sidehand folder>; its sibling after\ is the build that checks.
// Tasks: excel (a small table and a sum), form (a web form), explorer (rename a file), vscode (replace a
// file's text and save), word (two lines in a document). Each writes <out>/<tag>-<task>.json { done, ms, calls,
// tokens, errors, cpuMs, peakMb } and <tag>-<task>.txt (every call and its output). `done` is checked against
// the app itself (the sheet, the page's own record, the file system), not against what the tool said.
import { spawn, spawnSync } from "node:child_process";
import { appendFileSync, existsSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const [repo, out, tag, ...tasks] = process.argv.slice(2);
const work = process.env.SIDEHAND_BENCH_DIR || "C:\\tmp\\shbench";

class Mcp {
	constructor(log) {
		this.log = log;
		this.p = spawn(process.execPath, [join(repo, "bin", "sidehand.mjs"), "mcp"], { windowsHide: true, env: { ...process.env, SIDEHAND_CONFIRM: "off" } });
		this.buf = "";
		this.next = 1;
		this.wait = new Map();
		this.calls = 0;
		this.outputs = [];
		this.errors = [];
		this.p.stdout.setEncoding("utf8");
		this.p.stdout.on("data", (d) => {
			this.buf += d;
			let i;
			while ((i = this.buf.indexOf("\n")) >= 0) {
				const line = this.buf.slice(0, i).trim();
				this.buf = this.buf.slice(i + 1);
				if (!line.startsWith("{")) continue;
				const m = JSON.parse(line);
				this.wait.get(m.id)?.(m);
				this.wait.delete(m.id);
			}
		});
	}
	request(method, params) {
		const id = this.next++;
		return new Promise((ok) => {
			this.wait.set(id, ok);
			this.p.stdin.write(`${JSON.stringify({ jsonrpc: "2.0", id, method, params })}\n`);
		});
	}
	async start() {
		await this.request("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "real-tasks", version: "1" } });
		this.p.stdin.write(`${JSON.stringify({ jsonrpc: "2.0", method: "notifications/initialized" })}\n`);
	}
	async call(name, args) {
		this.calls++;
		const m = await this.request("tools/call", { name, arguments: args });
		const text = (m.result?.content ?? []).filter((c) => c.type === "text").map((c) => c.text).join("\n") || JSON.stringify(m.error);
		if (m.result?.isError) this.errors.push(`${name} ${args.action ?? ""}: ${text.split("\n")[0].slice(0, 160)}`);
		this.outputs.push(text);
		appendFileSync(this.log, `=== ${name} ${JSON.stringify(args)}\n${text}\n`);
		return text;
	}
	// CPU and peak memory of the server and everything under it (the PowerShell worker, the indicator).
	usage() {
		const ps = `$all = Get-CimInstance Win32_Process; $ids = @(${this.p.pid}); for ($i = 0; $i -lt 4; $i++) { $ids += @($all | Where-Object { $ids -contains $_.ParentProcessId } | ForEach-Object ProcessId) }; $ids = $ids | Select-Object -Unique; $cpu = 0; $mb = 0; foreach ($p in $all | Where-Object { $ids -contains $_.ProcessId }) { $cpu += ($p.KernelModeTime + $p.UserModeTime) / 10000; $mb += $p.PeakWorkingSetSize / 1024 }; "$([int]$cpu) $([int]$mb)"`;
		const r = spawnSync("powershell.exe", ["-NoProfile", "-Command", ps], { encoding: "utf8", windowsHide: true });
		const [cpuMs, peakMb] = r.stdout.trim().split(" ").map(Number);
		return { cpuMs, peakMb };
	}
	close() {
		spawnSync("taskkill", ["/T", "/F", "/PID", String(this.p.pid)], { windowsHide: true });
	}
}

const refOf = (text, rx) => text.match(new RegExp(`^\\s*(e\\d+) ${rx}`, "m"))?.[1] ?? "e0";
// Reads with the same tool the after-check uses, from this repo: never the run's own word.
function check(command, args) {
	const r = spawnSync(process.execPath, [join(repo, "..", "after", "bin", "sidehand.mjs"), command, ...args], { encoding: "utf8", windowsHide: true, env: { ...process.env, SIDEHAND_SESSION: `check-${tag}` } });
	return r.stdout + r.stderr;
}

const run = {
	// Rows `row`..`row+4` of the open workbook: Item, Qty, Price, then a total under Qty.
	async excel(m) {
		const row = tag === "before" ? 10 : 20;
		const data = [["Item", "Qty", "Price"], ["Apple", "3", "1.5"], ["Pear", "5", "2"], ["Plum", "7", "0.5"]];
		for (let i = 0; i < data.length; i++) {
			const r = row + i;
			// An agent sees "truncated at 300 nodes" on a sheet and reads more.
			const t = await m.call("ui_tree", { title: "Excel", filter: `" ${r}`, max_nodes: 3000 });
			for (let c = 0; c < 3; c++) await m.call("ui_act", { ref: refOf(t, `DataItem ""${"ABC"[c]}" ${r}"`), action: "type", value: data[i][c] });
		}
		const t = await m.call("ui_tree", { title: "Excel", filter: `"B" ${row + 4}`, max_nodes: 3000 });
		await m.call("ui_act", { ref: refOf(t, `DataItem ""B" ${row + 4}"`), action: "type", value: `=SUM(B${row + 1}:B${row + 3})` });
		const sheet = ["" + row, "" + (row + 3), `"B" ${row + 4}`].map((f) => check("tree", ["Excel", "--max-nodes", "3000", "--filter", f.startsWith('"') ? f : `" ${f}`])).join("\n");
		return /""A" \d+" value="Item"/.test(sheet) && /""C" \d+" value="0.5"/.test(sheet) && new RegExp(`""B" ${row + 4}" value="15"`).test(sheet);
	},
	// The order request page (form-<tag>.html) in the test Chrome profile.
	async form(m) {
		const title = `Bench ${tag}`;
		const t = await m.call("ui_tree", { title });
		await m.call("ui_act", { ref: refOf(t, 'Edit "Full name"'), action: "type", value: `Kim ${tag}` });
		await m.call("ui_act", { ref: refOf(t, 'Edit "Email"'), action: "type", value: "kim@example.com" });
		await m.call("ui_act", { ref: refOf(t, 'ComboBox "Country"'), action: "select", value: "Korea" });
		await m.call("ui_act", { ref: refOf(t, 'RadioButton "Pro"'), action: "click" });
		await m.call("ui_act", { ref: refOf(t, 'CheckBox "I agree'), action: "check" });
		await m.call("ui_act", { ref: refOf(t, 'Edit "Notes"'), action: "type", value: "Leave at the door" });
		await m.call("ui_act", { ref: refOf(t, 'Button "Submit request"'), action: "click" });
		const after = await m.call("ui_wait", { title, text: "SUBMITTED", timeout_ms: 5000 });
		const list = check("windows", []);
		m.submitted = list.match(new RegExp(`${title} \\|[^\n]*SUBMITTED [^\n]*`))?.[0] ?? after.split("\n")[0];
		return new RegExp(`"name":"Kim ${tag}"`).test(m.submitted) && /"email":"kim@example.com"/.test(m.submitted) && /"country":"Korea"/.test(m.submitted) && /"plan":"pro"/.test(m.submitted) && /"terms":true/.test(m.submitted);
	},
	// Rename report-a.txt in the extest folder window.
	async explorer(m) {
		const t = await m.call("ui_tree", { title: "extest - ", filter: "report-a" });
		await m.call("ui_act", { ref: refOf(t, 'Edit "이름"'), action: "type", value: `report-a-${tag}.txt` });
		await new Promise((r) => setTimeout(r, 800));
		const ok = existsSync(`${work}\\extest\\report-a-${tag}.txt`);
		// Back as it was, for the next run (not part of the task).
		if (ok) spawnSync("cmd.exe", ["/c", "ren", `${work}\\extest\\report-a-${tag}.txt`, "report-a.txt"], { windowsHide: true });
		return ok;
	},
	// Replace app.js in the VS Code window with three lines and save it.
	async vscode(m) {
		const t = await m.call("ui_tree", { title: "Visual Studio Code" });
		const ed = refOf(t, 'Edit "The editor');
		const text = `// ${tag}\nconst total = 1 + 2;\nconsole.log(total);`;
		await m.call("ui_act", { ref: ed, action: "type", value: text });
		await m.call("ui_act", { ref: ed, action: "press", value: "ctrl+s" });
		await new Promise((r) => setTimeout(r, 800));
		const got = readFileSync(`${work}\\vsreal\\app.js`, "utf8").replace(/\r\n/g, "\n");
		return got === text;
	},
	// Two lines at the end of the open Word document.
	async word(m) {
		const t = await m.call("ui_tree", { title: "Word" });
		const page = refOf(t, 'Edit "페이지1콘텐츠"');
		const mark = `BENCH${tag.toUpperCase()}`;
		const r = await m.call("ui_act", { ref: page, action: "type", value: `${mark}\nsecond line` });
		// What an agent does when type is refused: keys at the caret, with the tool it has.
		if (/no value to set/.test(r)) {
			if (/insert/.test(r)) {
				await m.call("ui_act", { ref: page, action: "press", value: "ctrl+End" });
				await m.call("ui_act", { ref: page, action: "insert", value: `\n${mark}\nsecond line` });
			} else await m.call("ui_act", { ref: page, action: "press", value: mark.split("").join(" ") });
		}
		await new Promise((r) => setTimeout(r, 500));
		return check("ocr", ["Word"]).includes(mark);
	},
};

for (const task of tasks) {
	const log = join(out, `${tag}-${task}.txt`);
	writeFileSync(log, "");
	const m = new Mcp(log);
	await m.start();
	const t0 = performance.now();
	let done = false;
	try {
		done = await run[task](m);
	} catch (e) {
		m.errors.push(`fatal: ${e.message}`);
	}
	const ms = Math.round(performance.now() - t0);
	const use = m.usage();
	m.close();
	writeFileSync(join(out, `${tag}-${task}.json`), JSON.stringify({ task, tag, done, ms, calls: m.calls, errors: m.errors, ...use, submitted: m.submitted }, null, 1));
	console.log(`${tag} ${task}: done=${done} ${ms} ms, ${m.calls} calls, cpu ${use.cpuMs} ms, peak ${use.peakMb} MB${m.errors.length ? `, ${m.errors.length} errors` : ""}`);
}
