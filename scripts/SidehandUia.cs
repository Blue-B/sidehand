// Native UI Automation engine for uia.ps1 (C# 5: compiled by Windows PowerShell's Add-Type).
// The managed System.Windows.Automation client misses most Win32, WinForms and Chromium controls;
// the COM client (IUIAutomation) sees what Narrator sees.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Interop.UIAutomationClient;

public static class SidehandUia {
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
  [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
  [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
  [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int ms, out IntPtr result);
  [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, string l, int flags, int ms, out IntPtr result);
  // Unicode: through PostMessageA a WM_CHAR outside ASCII (Hangul, accents) arrives garbled.
  [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "PostMessageW", SetLastError = true)] static extern bool PostMessageW(IntPtr h, int msg, IntPtr w, IntPtr l);
  // Windows drops a posted message to an app running with higher rights (as administrator) and says so only
  // here: without this check the action would report ok.
  static bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l) {
    if (PostMessageW(h, msg, w, l)) return true;
    if (Marshal.GetLastWin32Error() == 5 /* ACCESS_DENIED */) throw new InvalidOperationException("the app runs with higher rights than sidehand (as administrator), and Windows blocks background input to it; ask the user");
    return false;
  }
  [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h, POINT p, uint flags);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
  [DllImport("user32.dll")] static extern short VkKeyScan(char c);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool LockSetForegroundWindow(uint code);
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] s);
  [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] s);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
  [DllImport("user32.dll")] static extern bool ReleaseCapture();
  [DllImport("user32.dll")] static extern IntPtr GetCapture();
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
  [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
  [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
  [DllImport("kernel32.dll")] static extern uint GetTickCount();
  [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint tid, EnumWindowsProc f, IntPtr l);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
  [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
  [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
  const int RuntimeId = 30000, Bounds = 30001, ControlType = 30003, Name = 30005, Enabled = 30010, NativeHwnd = 30020,
    Password = 30019, Offscreen = 30022, ValueAvail = 30043, ValueValue = 30045, ToggleAvail = 30041,
    ToggleStateId = 30086, ExpandAvail = 30028, ExpandStateId = 30070, SelectAvail = 30036, Selected = 30079;
  const int PInvoke = 10000, PValue = 10002, PExpand = 10005, PSelectItem = 10010, PToggle = 10015,
    PScrollItem = 10017, PLegacy = 10018;

  static readonly string[] Types = { "Button", "Calendar", "CheckBox", "ComboBox", "Edit", "Hyperlink", "Image",
    "ListItem", "List", "Menu", "MenuBar", "MenuItem", "ProgressBar", "RadioButton", "ScrollBar", "Slider",
    "Spinner", "StatusBar", "Tab", "TabItem", "Text", "ToolBar", "ToolTip", "Tree", "TreeItem", "Custom",
    "Group", "Thumb", "DataGrid", "DataItem", "Document", "SplitButton", "Window", "Pane", "Header",
    "HeaderItem", "Table", "TitleBar", "Separator", "SemanticZoom", "AppBar" };
  // Containers that only add nesting; printed only when they carry a name.
  static readonly HashSet<string> Structural = new HashSet<string> { "Pane", "Group", "Custom", "Document",
    "Window", "TitleBar", "ToolBar", "StatusBar", "Header", "ScrollBar", "Thumb", "Separator", "Image",
    "Table", "List", "Tree", "Menu", "MenuBar", "Tab" };

  static readonly IUIAutomation A = new CUIAutomation();

  static IUIAutomationCacheRequest Request() {
    var r = A.CreateCacheRequest();
    foreach (var p in new[] { RuntimeId, Bounds, ControlType, Name, Enabled, NativeHwnd, Password, Offscreen, ValueAvail,
      ValueValue, ToggleAvail, ToggleStateId, ExpandAvail, ExpandStateId, SelectAvail, Selected }) r.AddProperty(p);
    return r;
  }

  static object P(IUIAutomationElement e, int id) { try { return e.GetCachedPropertyValue(id); } catch { return null; } }
  static bool Flag(IUIAutomationElement e, int id) { var v = P(e, id); return v is bool && (bool)v; }
  static int Int(IUIAutomationElement e, int id) { var v = P(e, id); return v is int ? (int)v : -1; }
  static string TypeOf(IUIAutomationElement e) { int i = e.CachedControlType - 50000; return i >= 0 && i < Types.Length ? Types[i] : "Unknown"; }
  static string Short(object o, int n) {
    var s = o as string; if (s == null) return "";
    // Direction marks (Explorer's dates are full of them) cost tokens and show as nothing.
    s = Regex.Replace(Regex.Replace(s, "[\u200e\u200f\u202a-\u202e\u2066-\u2069]", ""), @"\s+", " ").Trim();
    return s.Length > n ? s.Substring(0, n) + "..." : s;
  }

  // One compact line per element, or null for unnamed structural containers and unnamed text.
  static string Describe(IUIAutomationElement e, string id, bool rects) { var b = Body(e, rects, false); return b == null ? null : id + " " + b; }
  // full: the whole name and value (filtered reads), not the first 100 and 80 characters.
  static string Body(IUIAutomationElement e, bool rects, bool full) {
    string type = TypeOf(e), name = Short(e.CachedName, full ? 4000 : 100);
    if (name.Length == 0 && (Structural.Contains(type) || type == "Text")) return null;
    var sb = new StringBuilder(type);
    if (name.Length > 0) sb.Append(" \"").Append(name).Append('"');
    // A grid cell (Excel) carries its content as the value; its name is only the address.
    if ((type == "Edit" || type == "ComboBox" || type == "Spinner" || type == "DataItem") && Flag(e, ValueAvail) && !Flag(e, Password)) {
      var v = Short(P(e, ValueValue), full ? 4000 : 80);
      if (v.Length > 0 && (type != "DataItem" || v != name)) sb.Append(" value=\"").Append(v).Append('"');
    }
    if (Flag(e, ToggleAvail)) { int t = Int(e, ToggleStateId); if (t >= 0 && t <= 2) sb.Append(new[] { " [Off]", " [On]", " [Indeterminate]" }[t]); }
    if ((type == "TreeItem" || type == "ComboBox") && Flag(e, ExpandAvail)) { int s = Int(e, ExpandStateId); if (s == 0) sb.Append(" collapsed"); else if (s == 1) sb.Append(" expanded"); }
    if (Flag(e, SelectAvail) && Flag(e, Selected)) sb.Append(" selected");
    if (rects) {
      var r = e.CachedBoundingRectangle;
      if (r.right > r.left) sb.AppendFormat(" @{0},{1} {2}x{3}", r.left, r.top, r.right - r.left, r.bottom - r.top);
    }
    var en = P(e, Enabled); if (en is bool && !(bool)en) sb.Append(" disabled");
    if (Flag(e, Offscreen)) sb.Append(" offscreen");
    return sb.ToString();
  }

  // --- refs ---------------------------------------------------------------------------------------
  // An e-ref names one element for the whole session (one cache file per SIDEHAND_SESSION), across reads
  // of any window: reading a window again keeps its refs, reading another one adds refs, and a number is
  // never given to a second element, so a ref from an older read either still means its element or fails.
  // The file: "v2<TAB>next number", then "eN<TAB>hwnd<TAB>control type<TAB>locator" per element, oldest first.
  sealed class RefEntry { public string Ref; public long Hwnd; public int Type; public string Loc; }
  sealed class RefStore {
    const int Keep = 8000;
    readonly List<RefEntry> all = new List<RefEntry>();
    readonly Dictionary<string, RefEntry> byKey = new Dictionary<string, RefEntry>(), byRef = new Dictionary<string, RefEntry>();
    int next = 1;
    public static RefStore Load(string path) {
      var s = new RefStore();
      if (!File.Exists(path)) return s;
      var lines = File.ReadAllLines(path);
      if (lines.Length == 0 || !lines[0].StartsWith("v2\t")) return s; // an older version's cache
      s.next = int.Parse(lines[0].Substring(3));
      for (int i = 1; i < lines.Length; i++) {
        var p = lines[i].Split(new[] { '\t' }, 4);
        if (p.Length == 4) s.Add(new RefEntry { Ref = p[0], Hwnd = long.Parse(p[1]), Type = int.Parse(p[2]), Loc = p[3] });
      }
      return s;
    }
    void Add(RefEntry e) { all.Add(e); byKey[e.Hwnd + "|" + e.Loc] = e; byRef[e.Ref] = e; }
    public RefEntry Get(string r) { RefEntry e; return byRef.TryGetValue(r, out e) ? e : null; }
    // The element's ref: the one it got when it was first read, else a new number.
    public string For(long hwnd, int type, string loc) {
      RefEntry e;
      if (byKey.TryGetValue(hwnd + "|" + loc, out e) && e.Type == type) return e.Ref;
      // Another kind of element under a reused id: the old ref stays in the file and fails its type check.
      e = new RefEntry { Ref = "e" + next++, Hwnd = hwnd, Type = type, Loc = loc };
      Add(e);
      return e.Ref;
    }
    // Refs of closed windows are dropped; the newest Keep are kept.
    public void Save(string path) {
      var sb = new StringBuilder("v2\t").Append(next).Append('\n');
      var live = new Dictionary<long, bool>();
      for (int i = Math.Max(0, all.Count - Keep); i < all.Count; i++) {
        var e = all[i]; bool ok;
        if (!live.TryGetValue(e.Hwnd, out ok)) live[e.Hwnd] = ok = IsWindow(new IntPtr(e.Hwnd));
        if (ok) sb.Append(e.Ref).Append('\t').Append(e.Hwnd).Append('\t').Append(e.Type).Append('\t').Append(e.Loc).Append('\n');
      }
      File.WriteAllText(path, sb.ToString());
    }
  }

  // OCR refs (t1, ...) are only points and expire on their own, so they keep a file of their own.
  public static string OcrPath(string cachePath) { return Path.ChangeExtension(cachePath, ".ocr.txt"); }

  // The window a ref points into, 0 when unknown: e-refs from the ref cache, t-refs from the last ocr,
  // @x,y from the last window capture (uia.ps1: SIDEHAND_ALLOW, the isolated desktop, the indicator).
  public static long RefWindow(string cachePath, string pointsPath, string refId) {
    try {
      var file = refId.StartsWith("@") ? pointsPath : refId.StartsWith("t") ? OcrPath(cachePath) : null;
      if (file != null) return File.Exists(file) ? long.Parse(File.ReadAllLines(file)[0]) : 0;
      var e = RefStore.Load(cachePath).Get(refId);
      return e == null ? 0 : e.Hwnd;
    } catch (Exception) { return 0; }
  }

  // The last read of each window as plain lines (no rects, whole names and values), what the change summary after
  // an action compares with. First line: the max nodes and item cap of that read, which the next read reuses.
  static string SnapPath(string cachePath, long hwnd) { return Path.ChangeExtension(cachePath, ".w" + hwnd + ".lines"); }
  static void SaveSnap(string cachePath, long hwnd, Walk w) {
    var sb = new StringBuilder().Append(w.Max).Append('\t').Append(w.ItemCap).Append('\n');
    foreach (var l in w.Snap) sb.Append(l).Append('\n');
    File.WriteAllText(SnapPath(cachePath, hwnd), sb.ToString());
    try { // those of closed windows go
      foreach (var f in Directory.GetFiles(Path.GetDirectoryName(cachePath), Path.GetFileNameWithoutExtension(cachePath) + ".w*.lines")) {
        var m = Regex.Match(f, @"\.w(-?\d+)\.lines$"); long h;
        if (m.Success && long.TryParse(m.Groups[1].Value, out h) && !IsWindow(new IntPtr(h))) File.Delete(f);
      }
    } catch (IOException) { } catch (UnauthorizedAccessException) { }
  }

  class Walk {
    public IUIAutomationTreeWalker W = A.ControlViewWalker;
    public IUIAutomationCacheRequest Req = Request();
    public IUIAutomationCacheRequest Kids = KidsRequest();
    public int Max, Visited, ItemCap, Count; public bool Rects, Full;
    public RefStore Store; public long Hwnd;
    // A Document with something in it: Chromium fills the page in a moment after the first reader asks.
    public bool Content;
    // One cross-process call per container for all its children, instead of one per element.
    // Lists, grids, tables and trees are still walked one by one, so ItemCap and Max bound them
    // even when they hold thousands of rows.
    static IUIAutomationCacheRequest KidsRequest() {
      var r = Request(); r.TreeScope = TreeScope.TreeScope_Element | TreeScope.TreeScope_Children; r.TreeFilter = A.ControlViewCondition;
      return r;
    }
    static bool IsList(IUIAutomationElement e) { int t = e.CachedControlType; return t == 50008 || t == 50028 || t == 50036 || t == 50023; }
    // Lines: what the read prints. Snap: the same without rects and with the whole text, for the change summary.
    public List<string> Lines = new List<string>(), Snap = new List<string>();
    Dictionary<string, int> seen = new Dictionary<string, int>();
    static bool IsItem(IUIAutomationElement e) { int t = e.CachedControlType; return t == 50007 || t == 50029 || t == 50024; } // ListItem, DataItem, TreeItem
    public void Run(IUIAutomationElement el, int indent) {
      if (Visited >= Max) return;
      Visited++;
      int next = indent;
      try {
        string body = Body(el, Rects, Full);
        if (body != null) {
          // Some HWND roots do not return a cached RuntimeId; ask once directly.
          var rid = P(el, RuntimeId) as int[] ?? el.GetRuntimeId() as int[];
          // Custom-drawn UIs (Sciter, e.g. AdGuard) give no RuntimeId: remember type, name and
          // how many same-type, same-name elements came before it, and find it again by that.
          string name = el.CachedName ?? "", key = el.CachedControlType + "|" + name;
          int nth; seen.TryGetValue(key, out nth); seen[key] = nth + 1;
          var id = Store.For(Hwnd, el.CachedControlType, rid != null && rid.Length > 0 ? string.Join(".", rid) : "@" + el.CachedControlType + "." + nth + "." + Uri.EscapeDataString(name));
          var pad = new string(' ', indent * 2);
          Lines.Add(pad + id + " " + body);
          Snap.Add(pad + id + " " + (Full && !Rects ? body : Body(el, false, true)));
          Count++;
          next = indent + 1;
        }
        int mark = Lines.Count;
        bool bulk = !IsList(el);
        var kids = bulk ? el.BuildUpdatedCache(Kids).GetCachedChildren() : null;
        int k = 0;
        var child = bulk ? (kids != null && kids.Length > 0 ? kids.GetElement(k++) : null) : W.GetFirstChildElementBuildCache(el, Req);
        int items = 0, skipped = 0;
        while (child != null && Visited < Max) {
          // Long lists (file rows, search results) cost thousands of tokens; show the first ItemCap.
          if (ItemCap > 0 && IsItem(child) && ++items > ItemCap) { skipped++; Visited++; }
          else Run(child, next);
          child = bulk ? (k < kids.Length ? kids.GetElement(k++) : null) : W.GetNextSiblingElementBuildCache(child, Req);
        }
        if (skipped > 0) Lines.Add(new string(' ', next * 2) + "... " + skipped + " more items (pass filter to find one)");
        if (el.CachedControlType == 50030 /* Document */ && Lines.Count > mark) Content = true;
      } catch (COMException) { } // element vanished mid-walk
    }
  }

  static Walk Read(IntPtr hwnd, int max, bool rects, int itemCap, RefStore store, bool full) {
    var w = new Walk { Max = max, Rects = rects, ItemCap = itemCap, Store = store, Hwnd = hwnd.ToInt64(), Full = full };
    w.Run(A.ElementFromHandleBuildCache(hwnd, w.Req), 0);
    return w;
  }

  // Chromium (browsers, Electron apps) turns its accessibility on when a reader first asks and builds the page
  // a moment later: the first read of such a window found only its frame (VS Code: 5 elements, then 165).
  // A window read before in this session (it has a snapshot) is past that.
  static Walk ReadSettled(IntPtr hwnd, int max, bool rects, int itemCap, RefStore store, bool full, string cachePath) {
    var w = Read(hwnd, max, rects, itemCap, store, full);
    if (w.Content || File.Exists(SnapPath(cachePath, hwnd.ToInt64())) || !HasChildClass(hwnd, "Chrome_RenderWidgetHostHWND")) return w;
    for (int i = 0; i < 6 && !w.Content; i++) { Thread.Sleep(250); w = Read(hwnd, max, rects, itemCap, store, full); }
    return w;
  }

  delegate bool EnumChildProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumChildProc f, IntPtr l);
  static IntPtr ChildOfClass(IntPtr root, string cls) {
    var found = IntPtr.Zero;
    EnumChildWindows(root, (h, l) => { var sb = new StringBuilder(64); GetClassName(h, sb, 64); if (sb.ToString() == cls) { found = h; return false; } return true; }, IntPtr.Zero);
    return found;
  }
  static bool HasChildClass(IntPtr root, string cls) { return ChildOfClass(root, cls) != IntPtr.Zero; }

  static List<string> Matching(List<string> lines, string filter) {
    if (string.IsNullOrEmpty(filter)) return lines;
    return lines.FindAll(l => l.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
  }

  // With a filter every item is read and matching lines show their whole text, not the first 100 characters.
  public static string Tree(long hwnd, string title, int max, bool rects, string filter, string cachePath) {
    var store = RefStore.Load(cachePath);
    bool filtered = !string.IsNullOrEmpty(filter);
    var w = ReadSettled(new IntPtr(hwnd), max, rects, filtered ? 0 : 25, store, filtered, cachePath);
    store.Save(cachePath); SaveSnap(cachePath, hwnd, w);
    var shown = Matching(w.Lines, filter);
    var head = "window: " + title + "  (" + w.Count + " elements";
    if (!string.IsNullOrEmpty(filter)) head += ", " + shown.Count + " match \"" + filter + "\"";
    if (w.Visited >= max) head += ", truncated at " + max + " nodes";
    if (IsIconic(new IntPtr(hwnd))) head += ", minimized: actions fail until window restore, which does not activate it";
    return head + ")\n" + string.Join("\n", shown);
  }

  // Polls until an element line contains `text` (or none does, with gone=true).
  public static string Wait(long hwnd, string title, string text, bool gone, int timeoutMs, int max, string cachePath) {
    var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
    var store = RefStore.Load(cachePath);
    while (true) {
      var w = Read(new IntPtr(hwnd), max, false, 0, store, true);
      var hits = Matching(w.Lines, text);
      if (gone ? hits.Count == 0 : hits.Count > 0) {
        store.Save(cachePath); SaveSnap(cachePath, hwnd, w);
        return gone ? "ok gone: no element matches \"" + text + "\"" : "ok found in " + title + "\n" + string.Join("\n", hits);
      }
      if (DateTime.UtcNow >= deadline) throw new TimeoutException("timed out after " + timeoutMs + " ms waiting for \"" + text + "\"" + (gone ? " to disappear" : ""));
      Thread.Sleep(300);
    }
  }

  static T Pattern<T>(IUIAutomationElement e, int id) where T : class { try { return e.GetCurrentPattern(id) as T; } catch (COMException) { return null; } }

  static IUIAutomationElement Resolve(string cachePath, string refId, out IntPtr hwnd) {
    var e = RefStore.Load(cachePath).Get(refId);
    if (e == null) throw new InvalidOperationException("unknown ref " + refId + "; read the window (tree) and use a ref it prints");
    hwnd = LastWindow = new IntPtr(e.Hwnd);
    if (!IsWindow(hwnd)) throw new InvalidOperationException("the window of " + refId + " is closed");
    IUIAutomationElement el = null;
    if (e.Loc.StartsWith("@")) {
      // shortcut: list items hidden past the 25-item cap are not counted, so a same-name element
      // after such a list can resolve to the wrong one; read with filter to avoid the cap.
      var loc = e.Loc.Substring(1).Split(new[] { '.' }, 3);
      var cond = A.CreateAndConditionFromArray(new[] { A.ControlViewCondition,
        A.CreatePropertyCondition(ControlType, int.Parse(loc[0])), A.CreatePropertyCondition(Name, Uri.UnescapeDataString(loc[2])) });
      var all = A.ElementFromHandle(hwnd).FindAllBuildCache(TreeScope.TreeScope_Subtree, cond, Request());
      int nth = int.Parse(loc[1]);
      if (all != null && all.Length > nth) el = all.GetElement(nth);
    } else {
      var ids = Array.ConvertAll(e.Loc.Split('.'), int.Parse);
      el = A.ElementFromHandle(hwnd).FindFirstBuildCache(TreeScope.TreeScope_Subtree, A.CreatePropertyCondition(RuntimeId, ids), Request());
    }
    // The same id on another kind of element (a list reused its item ids): not the element the ref named.
    if (el == null || el.CachedControlType != e.Type) throw new InvalidOperationException("ref " + refId + " is stale (its element is gone); read the window again");
    return el;
  }

  // OCR refs (uia.ps1 -Op ocr): "t3<TAB>dx,dy<TAB>text", the text's center relative to the window's
  // top-left in physical pixels.
  static POINT ResolveText(string cachePath, string refId, out IntPtr hwnd, out string text) {
    var ocrPath = OcrPath(cachePath);
    if (!File.Exists(ocrPath)) throw new InvalidOperationException("no OCR refs; run ocr first");
    // A t-ref is only a point: once the window scrolled or changed, something else sits there.
    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(ocrPath) > TimeSpan.FromSeconds(60))
      throw new InvalidOperationException("OCR refs expire after 60 s, since other content may be at that spot by now; run ocr again");
    var lines = File.ReadAllLines(ocrPath);
    hwnd = LastWindow = new IntPtr(long.Parse(lines[0]));
    foreach (var l in lines) {
      var parts = l.Split('\t');
      if (parts.Length != 3 || parts[0] != refId) continue;
      RECT r;
      if (!GetWindowRect(hwnd, out r)) throw new InvalidOperationException("the window of " + refId + " is gone");
      if (IsIconic(hwnd)) throw new InvalidOperationException("window is minimized; run window restore first (it puts the window back behind the user's windows without activating it)");
      var d = parts[1].Split(',');
      var p = new POINT { X = r.L + int.Parse(d[0]), Y = r.T + int.Parse(d[1]) };
      if (p.X >= r.R || p.Y >= r.B) throw new InvalidOperationException("ref " + refId + " is outside the window now; run ocr again");
      text = parts[2];
      return p;
    }
    throw new InvalidOperationException("unknown ref " + refId + "; run ocr again");
  }

  // Point refs (@x,y): a pixel of the image the last window capture returned. capture.ps1 writes the
  // window handle, then "winW,winH<TAB>shownW,shownH<TAB>scale": the window's physical size then, the
  // size of the image as the caller showed it, and physical pixels per shown pixel.
  static POINT ResolvePoint(string pointsPath, string refId, out IntPtr hwnd) {
    var m = Regex.Match(refId, @"^@(\d+),(\d+)$");
    if (!m.Success) throw new ArgumentException("a point ref is @x,y, a pixel of the image the last window capture returned (e.g. @120,45)");
    if (!File.Exists(pointsPath)) throw new InvalidOperationException("no window capture to take point refs from; capture the window (mode window) first");
    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(pointsPath) > TimeSpan.FromSeconds(60))
      throw new InvalidOperationException("point refs expire 60 s after the capture, since other content may be at that spot by now; capture again");
    var lines = File.ReadAllLines(pointsPath);
    hwnd = LastWindow = new IntPtr(long.Parse(lines[0]));
    var f = lines[1].Split('\t');
    var size = f[0].Split(','); var shown = f[1].Split(',');
    int x = int.Parse(m.Groups[1].Value), y = int.Parse(m.Groups[2].Value);
    if (x >= int.Parse(shown[0]) || y >= int.Parse(shown[1]))
      throw new InvalidOperationException(refId + " is outside the " + shown[0] + "x" + shown[1] + " image of the last capture");
    RECT r;
    if (!GetWindowRect(hwnd, out r)) throw new InvalidOperationException("the captured window is gone");
    if (IsIconic(hwnd)) throw new InvalidOperationException("window is minimized; run window restore first (it puts the window back behind the user's windows without activating it)");
    if (r.R - r.L != int.Parse(size[0]) || r.B - r.T != int.Parse(size[1]))
      throw new InvalidOperationException("the window was resized since the capture; capture again");
    double scale = double.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture);
    // The middle of the shown pixel.
    return new POINT { X = r.L + (int)((x + 0.5) * scale), Y = r.T + (int)((y + 0.5) * scale) };
  }

  // A ref's control as "<type>\t<name>", for the approval prompts (uia.ps1 -Op target); acts on nothing.
  public static string Describe(string cachePath, string refId) {
    IntPtr hwnd; string text;
    if (refId.StartsWith("t")) { ResolveText(cachePath, refId, out hwnd, out text); return "text\t" + text; }
    var el = Resolve(cachePath, refId, out hwnd);
    return el.CurrentLocalizedControlType + "\t" + el.CurrentName;
  }

  static string Click(IUIAutomationElement el) {
    var inv = Pattern<IUIAutomationInvokePattern>(el, PInvoke); if (inv != null) { inv.Invoke(); return "invoke"; }
    var tog = Pattern<IUIAutomationTogglePattern>(el, PToggle); if (tog != null) { tog.Toggle(); return "toggle"; }
    var sel = Pattern<IUIAutomationSelectionItemPattern>(el, PSelectItem); if (sel != null) { sel.Select(); return "select"; }
    var exp = Pattern<IUIAutomationExpandCollapsePattern>(el, PExpand);
    if (exp != null) {
      if (exp.CurrentExpandCollapseState == ExpandCollapseState.ExpandCollapseState_Collapsed) exp.Expand(); else exp.Collapse();
      return "expand/collapse";
    }
    var leg = Pattern<IUIAutomationLegacyIAccessiblePattern>(el, PLegacy);
    if (leg != null && !string.IsNullOrEmpty(leg.CurrentDefaultAction)) { leg.DoDefaultAction(); return "default action"; }
    throw new InvalidOperationException("element supports no click pattern (Invoke/Toggle/SelectionItem/ExpandCollapse/default action)");
  }

  static string SetChecked(IUIAutomationElement el, bool on) {
    var tog = Pattern<IUIAutomationTogglePattern>(el, PToggle);
    if (tog == null) throw new InvalidOperationException("element has no toggle state");
    var want = on ? ToggleState.ToggleState_On : ToggleState.ToggleState_Off;
    // Browsers publish the new state a moment after Toggle returns; re-reading at once would
    // toggle it straight back.
    for (int i = 0; i < 3 && tog.CurrentToggleState != want; i++) {
      tog.Toggle();
      for (int w = 0; w < 10 && tog.CurrentToggleState != want; w++) Thread.Sleep(50);
    }
    if (tog.CurrentToggleState != want) throw new InvalidOperationException("toggle did not reach " + want);
    return on ? "check" : "uncheck";
  }

  // A WPF menu or popup: a captionless tool window of its own (a borderless main window is no tool window).
  static bool IsWpfPopup(IUIAutomationElement el, IntPtr root) {
    long style = GetWindowLongPtr(root, -16 /* GWL_STYLE */).ToInt64(), ex = GetWindowLongPtr(root, -20 /* GWL_EXSTYLE */).ToInt64();
    return el.CurrentFrameworkId == "WPF" && (style & 0x80000000L /* WS_POPUP */) != 0 && (style & 0x00C00000L /* WS_CAPTION */) != 0x00C00000L
      && (ex & 0x80L /* WS_EX_TOOLWINDOW */) != 0;
  }

  static bool OwnedBy(IntPtr h, IntPtr root) {
    for (int i = 0; i < 16 && h != IntPtr.Zero; i++, h = GetWindow(h, 4 /* GW_OWNER */)) if (h == root) return true;
    return false;
  }

  static string Select(IUIAutomationElement el, string item, IntPtr root) {
    if (string.IsNullOrEmpty(item)) {
      var own = Pattern<IUIAutomationSelectionItemPattern>(el, PSelectItem);
      if (own == null) throw new InvalidOperationException("element is not selectable; pass value=<item name> to pick a child item");
      own.Select(); return "select";
    }
    // Browser drop-downs create their options only while open, sometimes in a popup outside the
    // element: expand, look in the element and then the whole window, pick, collapse.
    var vp = Pattern<IUIAutomationValuePattern>(el, PValue);
    string was = vp == null ? null : vp.CurrentValue, picked = null;
    // A <select> of a Chromium page (browsers, Electron) ignores UI Automation's pick, and like on any page takes
    // the option whose name is typed while it has the focus: focus it and post the name. Only on a desktop the user
    // does not see (launch --isolated): on theirs, Chrome brings its window forward when it takes the focus.
    // Typed first, it is quick; a name that is not the start of an option's puts the old one back.
    bool web = vp != null && el.CurrentFrameworkId == "Chrome" && el.CachedControlType == 50003 /* ComboBox */ && !OnUserDesktop();
    if (web) {
      if (TypeAhead(el, vp, root, item, true)) return "select \"" + Short(vp.CurrentValue, 60) + "\" (typed into the focused drop-down)";
      if (Norm(vp.CurrentValue) != Norm(was) && !string.IsNullOrEmpty(was)) TypeAhead(el, vp, root, was, true);
    }
    for (int attempt = 0; attempt < 4 && picked == null; attempt++) {
      IUIAutomationElementArray items;
      if (attempt < 3) {
        var scope = attempt == 2 ? A.ElementFromHandle(root) : el;
        items = scope.FindAllBuildCache(TreeScope.TreeScope_Descendants, A.CreatePropertyCondition(SelectAvail, true), Request());
      } else {
        // Chromium shows the option list in a top-level popup of the same process, owned by this window;
        // the app's other windows (another browser window, one SIDEHAND_ALLOW hides) are not the target.
        uint pid; GetWindowThreadProcessId(root, out pid);
        var popups = A.GetRootElement().FindAll(TreeScope.TreeScope_Children, A.CreatePropertyCondition(30002 /* ProcessId */, (int)pid));
        items = null;
        for (int k = 0; k < popups.Length && (items == null || items.Length == 0); k++)
          if (OwnedBy(popups.GetElement(k).CurrentNativeWindowHandle, root))
            items = popups.GetElement(k).FindAllBuildCache(TreeScope.TreeScope_Descendants, A.CreateAndCondition(A.CreatePropertyCondition(SelectAvail, true), A.CreatePropertyCondition(Name, item)), Request());
        if (items == null) break;
      }
      for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < items.Length; i++) {
          var it = items.GetElement(i); var n = it.CachedName ?? "";
          if (picked == null && (pass == 0 ? n == item : n.IndexOf(item, StringComparison.OrdinalIgnoreCase) >= 0)) {
            var sip = Pattern<IUIAutomationSelectionItemPattern>(it, PSelectItem);
            try { sip.Select(); } catch (COMException) { } // Qt: "member not found"; the check below tells
            if (attempt > 0) { try { Pattern<IUIAutomationExpandCollapsePattern>(el, PExpand).Collapse(); } catch (Exception) { } }
            // A drop-down shows the pick as its value; some (Qt, a web page's <select>) mark the item selected
            // and keep their value, which used to be reported as done.
            if (Took(vp, was, n, sip)) return "select \"" + Short(n, 60) + "\"";
            picked = n;
          }
        }
      if (picked != null) break;
      var ex = Pattern<IUIAutomationExpandCollapsePattern>(el, PExpand);
      if (ex == null) break;
      if (attempt == 0) { ex.Expand(); Thread.Sleep(500); }
    }
    var want = picked ?? item;
    if (vp != null && vp.CurrentIsReadOnly == 0) {
      try {
        vp.SetValue(want);
        if (Took(vp, was, want, null)) return "select \"" + Short(want, 60) + "\" (value)";
      } catch (COMException) { } // a box whose value cannot be set (Qt)
    }
    // The option's full name, found by part of it.
    if (web && picked != null && TypeAhead(el, vp, root, picked, false)) return "select \"" + Short(picked, 60) + "\" (typed into the focused drop-down)";
    if (picked != null || vp != null)
      throw new InvalidOperationException("the app ignored the selection (it still shows \"" + (vp == null ? "?" : Short(vp.CurrentValue, 60)) + "\")" +
        (el.CurrentFrameworkId == "Chrome" ? "; on your desktop a web page's drop-down cannot be set without bringing the browser forward: ask the user"
         : el.CachedControlType == 50003 ? "; some drop-downs (Qt apps) step through their items with the mouse wheel: wheel on it (down = next item) and read it again" : ""));
    throw new InvalidOperationException("no selectable item named \"" + item + "\" inside this element");
  }

  // Types `name` into a focused Chromium <select>; true when it then shows that option (or one that starts with it).
  [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint tid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h, int index, StringBuilder info, int bytes, out int needed);
  // The user's own desktop is "Default"; sidehand's isolated desktop and the test's hidden one are not.
  static bool OnUserDesktop() {
    var sb = new StringBuilder(256); int needed;
    GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2 /* UOI_NAME */, sb, sb.Capacity * 2, out needed);
    return sb.ToString() == "Default";
  }
  // Sidehand's isolated desktop (launch --isolated): nobody works there, so a window may be told it is active.
  static bool OnIsolatedDesktop() {
    var iso = Environment.GetEnvironmentVariable("SIDEHAND_ISOLATED");
    if (string.IsNullOrEmpty(iso)) return false;
    var sb = new StringBuilder(256); int needed;
    GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2 /* UOI_NAME */, sb, sb.Capacity * 2, out needed);
    return sb.ToString() == iso;
  }
  static DateTime typedAhead = DateTime.MinValue;
  static bool TypeAhead(IUIAutomationElement el, IUIAutomationValuePattern vp, IntPtr root, string name, bool prefix) {
    // Characters within a second of the last ones continue that search instead of starting a new one.
    var wait = typedAhead.AddMilliseconds(1100) - DateTime.UtcNow;
    if (wait > TimeSpan.Zero) Thread.Sleep(wait);
    el.SetFocus(); Thread.Sleep(100);
    foreach (var c in name) { PostMessage(root, 0x0102 /* WM_CHAR */, new IntPtr(c), new IntPtr(1)); Thread.Sleep(20); }
    typedAhead = DateTime.UtcNow;
    for (int w = 0; w < 10; w++) {
      var v = Norm(vp.CurrentValue);
      if (v == Norm(name) || (prefix && name.Length > 0 && v.StartsWith(Norm(name), StringComparison.OrdinalIgnoreCase))) return true;
      Thread.Sleep(50);
    }
    return false;
  }

  // When `el` sits in a list row while other rows are selected too, selects only its row; says so, or "".
  static string OnlyRow(IUIAutomationElement el) {
    try {
      var row = A.ControlViewWalker.GetParentElement(el);
      int t = row == null ? 0 : row.CurrentControlType;
      if (t != 50007 && t != 50029) return "";
      var si = Pattern<IUIAutomationSelectionItemPattern>(row, PSelectItem);
      var box = si == null ? null : si.CurrentSelectionContainer;
      var sel = box == null ? null : Pattern<IUIAutomationSelectionPattern>(box, 10001 /* Selection */);
      var picked = sel == null ? null : sel.GetCurrentSelection();
      if (picked == null || picked.Length < 2) return "";
      si.Select(); Thread.Sleep(100);
      return " (first made its row the only selected one: the app would have renamed all " + picked.Length + " selected rows)";
    } catch (COMException) { return ""; }
  }

  // Whether a pick shows: the box's value is the item (or at least changed), or for a list without a value the
  // item says it is selected.
  static bool Took(IUIAutomationValuePattern vp, string was, string item, IUIAutomationSelectionItemPattern sip) {
    for (int w = 0; w < 10; w++) {
      if (vp != null ? Norm(vp.CurrentValue) == Norm(item) || Norm(vp.CurrentValue) != Norm(was) : sip == null || sip.CurrentIsSelected != 0) return true;
      Thread.Sleep(50);
    }
    return false;
  }

  // --- window-message path -----------------------------------------------------------------------
  // UIA pattern calls on Win32-proxied controls can activate the target window; a plain window
  // message to a classic EDIT/BUTTON/LISTBOX/COMBOBOX never does, and returns in milliseconds.

  static IntPtr Send(IntPtr h, int msg, IntPtr w, IntPtr l) {
    IntPtr r;
    if (SendMessageTimeout(h, msg, w, l, 0x2, 5000, out r) == IntPtr.Zero) throw Unanswered();
    return r;
  }
  static IntPtr Send(IntPtr h, int msg, IntPtr w, string l) {
    IntPtr r;
    if (SendMessageTimeout(h, msg, w, l, 0x2, 5000, out r) == IntPtr.Zero) throw Unanswered();
    return r;
  }
  static Exception Unanswered() {
    return new InvalidOperationException("the app did not answer the window message (hung, or running as administrator)");
  }

  static void NotifyParent(IntPtr h, int code) {
    Send(GetParent(h), 0x0111 /* WM_COMMAND */, new IntPtr((code << 16) | (GetDlgCtrlID(h) & 0xFFFF)), h);
  }

  // A button whose handler opens a dialog (Save, Open, a message box) does not answer BM_CLICK until
  // the dialog closes. Send it from another thread; a window that shows up on the button's thread
  // meanwhile is that dialog (owned or not), so stop waiting and name it for the agent to read next.
  // The foreground watch learns of it at once: a dialog takes the foreground as it shows.
  static string ClickButton(IntPtr h, Foreground fg) {
    uint pid, tid = GetWindowThreadProcessId(h, out pid);
    var before = ThreadWindows(tid);
    Exception failed = null;
    var t = new Thread(() => { try { Send(h, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero); } catch (Exception e) { failed = e; } });
    t.IsBackground = true; t.Start();
    var opened = IntPtr.Zero;
    while (opened == IntPtr.Zero && !t.Join(20)) opened = Opened(tid, before);
    if (opened == IntPtr.Zero && failed != null) opened = Opened(tid, before); // a dialog slower than the 5 s timeout
    if (opened != IntPtr.Zero) {
      fg.Opened = opened;
      var sb = new StringBuilder(256); GetWindowText(opened, sb, 256);
      return "click (it opened a window" + (sb.Length > 0 ? " \"" + Short(sb.ToString(), 60) + "\"" : "") + ")";
    }
    if (failed != null) throw failed;
    return "click";
  }

  static List<IntPtr> ThreadWindows(uint tid) {
    var list = new List<IntPtr>();
    EnumThreadWindows(tid, (w, l) => { if (IsWindowVisible(w)) list.Add(w); return true; }, IntPtr.Zero);
    return list;
  }

  // A visible window of the thread that was not there before, or zero.
  static IntPtr Opened(uint tid, List<IntPtr> before) {
    foreach (var w in ThreadWindows(tid)) if (!before.Contains(w)) return w;
    return IntPtr.Zero;
  }

  // Returns null when the element is not a classic control, so the caller falls back to UIA.
  static string ViaMessage(IUIAutomationElement el, string action, string value, Foreground fg) {
    var hv = P(el, NativeHwnd);
    var h = hv is int ? new IntPtr((int)hv) : IntPtr.Zero;
    if (h == IntPtr.Zero) return null;
    var sb = new StringBuilder(256); GetClassName(h, sb, 256);
    var cls = sb.ToString().ToUpperInvariant();
    bool list = cls.Contains("LISTBOX"), combo = cls.Contains("COMBOBOX");
    bool edit = !combo && cls.Contains("EDIT"), button = cls.Contains("BUTTON");
    if (action == "type" && edit) {
      Send(h, 0x000C /* WM_SETTEXT */, IntPtr.Zero, value ?? "");
      return "set text";
    }
    if (action == "click" && button) return ClickButton(h, fg);
    var tog = Pattern<IUIAutomationTogglePattern>(el, PToggle);
    if ((action == "check" || action == "uncheck") && button && tog != null) {
      // Read the state through UIA (owner-drawn WinForms checkboxes ignore BM_GETCHECK); reading never activates.
      var want = action == "check" ? ToggleState.ToggleState_On : ToggleState.ToggleState_Off;
      for (int i = 0; i < 3 && tog.CurrentToggleState != want; i++) {
        // A checkbox that asks first ("Turn this on?"): the answer decides the state, so stop here.
        var clicked = ClickButton(h, fg);
        if (clicked != "click") return action + clicked.Substring(5);
        Thread.Sleep(50);
      }
      if (tog.CurrentToggleState != want) throw new InvalidOperationException("checkbox did not reach the requested state");
      return action;
    }
    if (action == "select" && (list || combo) && !string.IsNullOrEmpty(value)) {
      int idx = Send(h, list ? 0x01A2 : 0x0158 /* LB_/CB_FINDSTRINGEXACT */, new IntPtr(-1), value).ToInt32();
      if (idx < 0) return null; // let UIA try a substring match
      if (list && Send(h, 0x0186 /* LB_SETCURSEL */, new IntPtr(idx), IntPtr.Zero).ToInt32() < 0)
        Send(h, 0x0185 /* LB_SETSEL (multi-select) */, new IntPtr(1), new IntPtr(idx));
      if (combo) Send(h, 0x014E /* CB_SETCURSEL */, new IntPtr(idx), IntPtr.Zero);
      NotifyParent(h, 1 /* LBN_SELCHANGE / CBN_SELCHANGE */);
      return "select \"" + Short(value, 60) + "\"";
    }
    return null;
  }

  // --- posted mouse and keyboard input -----------------------------------------------------------
  // Posted messages go through the app's own message loop, so buttons, lists, canvases and dialog
  // keys react as to real input, but nothing moves the user's pointer or changes the foreground.
  // Limits: OLE drag and drop between windows, and shortcuts the app checks with GetKeyState
  // (modifier state is not part of a posted message), need real input.

  static readonly HashSet<string> Pointer = new HashSet<string> { "right-click", "double-click", "hover", "wheel", "drag" };

  static POINT Center(IUIAutomationElement el) {
    var r = el.CachedBoundingRectangle;
    if (r.right <= r.left) throw new InvalidOperationException("element has no on-screen rectangle");
    return new POINT { X = (r.left + r.right) / 2, Y = (r.top + r.bottom) / 2 };
  }

  // Deepest visible child window of root under a screen point, even when another app covers it.
  static IntPtr HwndAt(IntPtr root, POINT screen) {
    var h = root;
    while (true) {
      var p = screen; ScreenToClient(h, ref p);
      var c = ChildWindowFromPointEx(h, p, 0x1 | 0x4 /* SKIPINVISIBLE | SKIPTRANSPARENT */);
      if (c == IntPtr.Zero || c == h) return h;
      h = c;
    }
  }

  // Message coordinates in this process's physical pixels: Windows itself rescales posted mouse
  // coordinates for a DPI-unaware target (scaling them here as well put clicks at 80% at 125%).
  static IntPtr XY(IntPtr h, POINT screen, bool client) {
    var p = screen;
    if (client) ScreenToClient(h, ref p);
    return new IntPtr((p.Y << 16) | (p.X & 0xFFFF));
  }

  // WinForms buttons call Focus on WM_LBUTTONDOWN even with WS_EX_NOACTIVATE on the form.
  // Keep just the button from taking focus while it handles that message. Send both messages
  // synchronously so the move arrives first and the guard is not removed before button down.
  static void BeginDrag(IntPtr h, IntPtr at) {
    var cls = new StringBuilder(64);
    GetClassName(h, cls, cls.Capacity);
    if (!cls.ToString().StartsWith("WindowsForms10.BUTTON.", StringComparison.OrdinalIgnoreCase)) {
      PostMessage(h, 0x0200, IntPtr.Zero, at);
      PostMessage(h, 0x0201, new IntPtr(1), at);
      return;
    }
    const int GWL_STYLE = -16, WS_DISABLED = 0x08000000;
    Send(h, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, at);
    long before = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
    if ((before & WS_DISABLED) != 0) throw new InvalidOperationException("cannot drag a disabled button");
    if (SetWindowLongPtr(h, GWL_STYLE, new IntPtr(before | WS_DISABLED)) == IntPtr.Zero)
      throw new InvalidOperationException("could not guard the button against taking focus");
    try {
      Send(h, 0x0201 /* WM_LBUTTONDOWN */, new IntPtr(1), at);
    } finally {
      // Preserve other style changes made by the button during mouse down.
      long current = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
      if ((current & WS_DISABLED) != 0 && SetWindowLongPtr(h, GWL_STYLE, new IntPtr(current & ~WS_DISABLED)) == IntPtr.Zero)
        throw new InvalidOperationException("could not restore the button after mouse down");
    }
  }

  static string ViaPointer(POINT at, IntPtr root, string action, string value, string cachePath, string pointsPath) {
    var h = HwndAt(root, at);
    switch (action) {
      case "click": // OCR refs only: elements click through a pattern or a window message
        PostMessage(h, 0x0200, IntPtr.Zero, XY(h, at, true));
        PostMessage(h, 0x0201, new IntPtr(1), XY(h, at, true));
        PostMessage(h, 0x0202, IntPtr.Zero, XY(h, at, true));
        return "click";
      case "hover":
        // Two moves: an app can drop the first one while it starts tracking the mouse.
        PostMessage(h, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, XY(h, new POINT { X = at.X - 4, Y = at.Y }, true));
        Thread.Sleep(30);
        PostMessage(h, 0x0200, IntPtr.Zero, XY(h, at, true));
        return "hover";
      case "right-click":
        PostMessage(h, 0x0200, IntPtr.Zero, XY(h, at, true));
        PostMessage(h, 0x0204 /* WM_RBUTTONDOWN */, new IntPtr(2), XY(h, at, true));
        PostMessage(h, 0x0205 /* WM_RBUTTONUP */, IntPtr.Zero, XY(h, at, true));
        return "right-click";
      case "double-click":
        PostMessage(h, 0x0200, IntPtr.Zero, XY(h, at, true));
        PostMessage(h, 0x0201 /* WM_LBUTTONDOWN */, new IntPtr(1), XY(h, at, true));
        PostMessage(h, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, XY(h, at, true));
        PostMessage(h, 0x0203 /* WM_LBUTTONDBLCLK */, new IntPtr(1), XY(h, at, true));
        PostMessage(h, 0x0202, IntPtr.Zero, XY(h, at, true));
        return "double-click";
      case "wheel": {
        // Wheel messages carry screen coordinates.
        int delta = WheelDelta(value);
        PostMessage(h, 0x020A /* WM_MOUSEWHEEL */, new IntPtr(delta << 16), XY(h, at, false));
        return "wheel " + delta;
      }
      case "drag": {
        // Every message goes to the window under the start point, as with real input once the app captured the mouse.
        var to = DropPoint(at, value, cachePath, pointsPath);
        BeginDrag(h, XY(h, at, true));
        for (int i = 1; i <= 10; i++) {
          var p = new POINT { X = at.X + (to.X - at.X) * i / 10, Y = at.Y + (to.Y - at.Y) * i / 10 };
          PostMessage(h, 0x0200, new IntPtr(1 /* MK_LBUTTON */), XY(h, p, true));
          Thread.Sleep(15);
        }
        PostMessage(h, 0x0202, IntPtr.Zero, XY(h, to, true));
        return "drag to " + to.X + "," + to.Y;
      }
    }
    return null;
  }

  // Where a drag ends. value: another ref (drop on its center) or "dx,dy" in pixels.
  static POINT DropPoint(POINT at, string value, string cachePath, string pointsPath) {
    var m = Regex.Match(value ?? "", @"^\s*(-?\d+)\s*,\s*(-?\d+)\s*$");
    IntPtr unused;
    if (m.Success) return new POINT { X = at.X + int.Parse(m.Groups[1].Value), Y = at.Y + int.Parse(m.Groups[2].Value) };
    if (Regex.IsMatch(value ?? "", @"^e\d+$")) return Center(Resolve(cachePath, value, out unused));
    if (Regex.IsMatch(value ?? "", @"^t\d+$")) { string s; return ResolveText(cachePath, value, out unused, out s); }
    if ((value ?? "").StartsWith("@")) return ResolvePoint(pointsPath, value, out unused);
    throw new ArgumentException("drag needs value=<ref> (e, t or @x,y) or value=\"dx,dy\"");
  }

  // value: "down 3" / "up" / "-240"
  static int WheelDelta(string value) {
    var parts = (string.IsNullOrEmpty(value) ? "down" : value).Trim().Split(' ');
    int n = parts.Length > 1 ? int.Parse(parts[1]) : 1, delta;
    if (!int.TryParse(parts[0], out delta)) delta = (parts[0].ToLowerInvariant() == "up" ? 120 : -120) * n;
    return delta;
  }

  // WPF drops a posted mouse message unless the real cursor is over its window or the window holds the mouse
  // capture. Wheel and double-click map to UI Automation where they can; right-click, hover, drag (and a
  // double-click with no default action) go in under a borrowed capture (WpfCaptured).
  static string ViaWpfPointer(IUIAutomationElement el, IntPtr root, string action, string value, string cachePath, string pointsPath) {
    if (action == "wheel") {
      int delta = WheelDelta(value), lines = Math.Max(1, Math.Abs(delta) / 120);
      // The element itself or its nearest scrollable ancestor inside the target window.
      for (var e = el; e != null; e = A.ControlViewWalker.GetParentElement(e)) {
        var sp = Pattern<IUIAutomationScrollPattern>(e, 10004 /* Scroll */);
        if (sp != null && sp.CurrentVerticallyScrollable != 0) {
          for (int i = 0; i < lines; i++)
            sp.Scroll(ScrollAmount.ScrollAmount_NoAmount, delta < 0 ? ScrollAmount.ScrollAmount_SmallIncrement : ScrollAmount.ScrollAmount_SmallDecrement);
          return "wheel " + delta + " as scroll " + (delta < 0 ? "down " : "up ") + lines + " line(s) of \"" + Short(e.CurrentName, 60) + "\"";
        }
        if (e.CurrentNativeWindowHandle == root) break;
      }
      throw new InvalidOperationException("WPF ignores background wheel messages and nothing around this element can scroll (no UI Automation ScrollPattern)");
    }
    if (action == "double-click") {
      // Invoke is the element's default action (a grid row begins editing, a button clicks). The
      // LegacyIAccessible default action of WPF list items ("Double Click") does nothing, so it is not used.
      var inv = Pattern<IUIAutomationInvokePattern>(el, PInvoke);
      if (inv == null) return WpfCaptured(root, action, Center(el), Center(el));
      var sel = Pattern<IUIAutomationSelectionItemPattern>(el, PSelectItem);
      if (sel != null) sel.Select(); // what the first click of a double-click does
      inv.Invoke();
      return "double-click as default action (Invoke)";
    }
    // (UIA ShowContextMenu activated the WPF window in testing and opened no menu; WM_CONTEXTMENU is ignored.)
    var at = Center(el);
    return WpfCaptured(root, action, at, action == "drag" ? DropPoint(at, value, cachePath, pointsPath) : at);
  }

  // WPF's mouse (HwndMouseInputProvider) takes a message only while the real cursor is over the window or the
  // window holds the capture. So: join the app's input queue, give its window the capture, send the messages
  // with the button bits WPF reads back (GetKeyState) set in that queue, and let go. The real cursor and the
  // foreground stay as they are: a capture held by a thread that is not in the foreground gets the real mouse
  // only while it is over that window, for the few milliseconds this takes. A menu that opens takes the
  // capture for itself and stays open (read it from the "opened:" line; press Escape on it closes it).
  static void WpfActive(IntPtr root, bool on) {
    IntPtr r, a = new IntPtr(on ? 1 : 0);
    SendMessageTimeout(root, 0x001C /* WM_ACTIVATEAPP */, a, IntPtr.Zero, 2, 2000, out r);
    SendMessageTimeout(root, 0x0086 /* WM_NCACTIVATE */, a, IntPtr.Zero, 2, 2000, out r);
    SendMessageTimeout(root, 0x0006 /* WM_ACTIVATE */, a, IntPtr.Zero, 2, 2000, out r);
    if (on) SendMessageTimeout(root, 0x0007 /* WM_SETFOCUS */, IntPtr.Zero, IntPtr.Zero, 2, 2000, out r);
  }

  static string WpfCaptured(IntPtr root, string action, POINT at, POINT to) {
    // A user holding a mouse button is in the middle of something (a drag): wait for them, then refuse.
    for (int i = 0; GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0; i++) {
      if (i > 100) throw new InvalidOperationException("the user is holding a mouse button; try the " + action + " again in a moment");
      Thread.Sleep(20);
    }
    uint targetPid, fgPid, me = GetCurrentThreadId(), them = GetWindowThreadProcessId(root, out targetPid);
    // With the app in front the capture would be real: the user's next click would land here. Checked again
    // before every message, in case the user switches to it meanwhile.
    Func<bool> userInApp = () => { GetWindowThreadProcessId(GetForegroundWindow(), out fgPid); return fgPid == targetPid; };
    var inFront = "the user is working in this app (its window is in front), so a background " + action + " could take their mouse; ask the user to do it, or to switch to another window first";
    if (userInApp()) throw new InvalidOperationException(inFront);
    if (them == me || !AttachThreadInput(me, them, true)) throw new InvalidOperationException("could not join the app's input queue for the " + action);
    string failed = null;
    try {
      SetCapture(root);
      Action<int, int, POINT> send = (msg, mk, p) => {
        if (failed != null) return;
        if (userInApp()) { failed = inFront + " (it came to the front during the " + action + ", which was stopped)"; return; }
        IntPtr r;
        if (SendMessageTimeout(root, msg, new IntPtr(mk), XY(root, p, true), 2 /* SMTO_ABORTIFHUNG */, 500, out r) == IntPtr.Zero)
          failed = "the app did not take the " + action + " (it is busy or not responding)";
      };
      // Only the mouse button bits are set, and only they are put back: keys another action holds stay as they are.
      Action<int, bool> button = (vk, down) => { var k = new byte[256]; GetKeyboardState(k); k[vk] = (byte)(down ? 0x80 : 0); SetKeyboardState(k); };
      try {
        // Two moves: the first activates WPF's mouse, and it hit-tests only a move that changes the position.
        send(0x0200 /* WM_MOUSEMOVE */, 0, new POINT { X = at.X - 2, Y = at.Y });
        send(0x0200, 0, at);
        switch (action) {
          case "right-click":
            button(2, true); send(0x0204 /* WM_RBUTTONDOWN */, 2, at); button(2, false); send(0x0205 /* WM_RBUTTONUP */, 0, at);
            break;
          case "double-click":
            button(1, true); send(0x0201 /* WM_LBUTTONDOWN */, 1, at); button(1, false); send(0x0202 /* WM_LBUTTONUP */, 0, at);
            button(1, true); send(0x0203 /* WM_LBUTTONDBLCLK */, 1, at); button(1, false); send(0x0202, 0, at);
            break;
          case "drag":
            button(1, true); send(0x0201, 1, at);
            for (int i = 1; i <= 10; i++) send(0x0200, 1 /* MK_LBUTTON */, new POINT { X = at.X + (to.X - at.X) * i / 10, Y = at.Y + (to.Y - at.Y) * i / 10 });
            button(1, false); send(0x0202, 0, to);
            break;
        }
        Thread.Sleep(120);
      } finally {
        button(1, false); button(2, false);
        // A menu that opened has taken the capture: only ours is let go.
        if (GetCapture() == root) ReleaseCapture();
      }
    } finally {
      AttachThreadInput(me, them, false);
    }
    if (failed != null) throw new InvalidOperationException(failed);
    return (action == "drag" ? "drag to " + to.X + "," + to.Y : action) + " under a borrowed mouse capture (WPF)";
  }

  static readonly Dictionary<string, int> Keys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
    { "enter", 0x0D }, { "return", 0x0D }, { "tab", 0x09 }, { "esc", 0x1B }, { "escape", 0x1B }, { "space", 0x20 },
    { "backspace", 0x08 }, { "delete", 0x2E }, { "del", 0x2E }, { "insert", 0x2D }, { "home", 0x24 }, { "end", 0x23 },
    { "pageup", 0x21 }, { "pagedown", 0x22 }, { "left", 0x25 }, { "up", 0x26 }, { "right", 0x27 }, { "down", 0x28 },
    { "ctrl", 0x11 }, { "control", 0x11 }, { "shift", 0x10 }, { "alt", 0x12 }, { "apps", 0x5D }, { "menu", 0x5D } };

  static int Vk(string key) {
    int vk;
    if (Keys.TryGetValue(key, out vk)) return vk;
    var f = Regex.Match(key, @"^[Ff]([1-9]|1[0-2])$");
    if (f.Success) return 0x70 + int.Parse(f.Groups[1].Value) - 1;
    if (key.Length == 1) return VkKeyScan(key[0]) & 0xFF;
    throw new ArgumentException("unknown key \"" + key + "\"");
  }

  static void PostKey(IntPtr h, int vk, bool up, bool alt) {
    uint sc = MapVirtualKey((uint)vk, 0);
    long l = 1 | (sc << 16) | (alt ? 1L << 29 : 0) | (up ? (3L << 30) : 0);
    int msg = alt || vk == 0x12 ? (up ? 0x0105 : 0x0104) /* WM_SYSKEY* */ : (up ? 0x0101 : 0x0100) /* WM_KEY* */;
    PostMessage(h, msg, new IntPtr(vk), new IntPtr(l));
  }

  // value: "Enter", "Down Down Enter", "ctrl+a": space-separated keys or plus-joined combinations.
  static string Press(IntPtr h, string value) {
    if (string.IsNullOrEmpty(value)) throw new ArgumentException("press needs value=<keys>, e.g. Enter, Tab, ctrl+a, \"Down Down Enter\"");
    var combos = value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
    // Check every key before sending any: a misspelt one must not leave half the keys sent.
    foreach (var combo in combos) Array.ConvertAll(combo.Split('+'), Vk);
    // A combination marks Ctrl/Shift/Alt as held on the target's thread. When the user is typing in
    // another window of that same thread (a second browser window), their keys would get it too.
    var front = GetForegroundWindow(); uint frontPid, targetPid;
    if (value.IndexOf('+') >= 0 && front != IntPtr.Zero && GetAncestor(front, 2) != GetAncestor(h, 2)
        && GetWindowThreadProcessId(front, out frontPid) == GetWindowThreadProcessId(h, out targetPid))
      throw new InvalidOperationException("the user is working in another window of this app, and a key combination sent now would mix into their typing; send it when they are in another app (to replace a text, use type)");
    var cls = new StringBuilder(64); GetClassName(h, cls, 64);
    bool word = cls.ToString() == "_WwG";
    foreach (var combo in combos) {
      var keys = combo.Split('+');
      var vks = Array.ConvertAll(keys, Vk);
      bool alt = Array.IndexOf(vks, 0x12) >= 0;
      // Apps read Ctrl/Shift/Alt with GetKeyState, which a posted message does not change. Share
      // the target thread's input state for a moment and mark the modifiers as held there only;
      // the user's own thread and keyboard are untouched.
      bool mods = vks.Length > 1;
      uint me = GetCurrentThreadId(), unusedPid, them = GetWindowThreadProcessId(h, out unusedPid);
      byte[] saved = new byte[256];
      if (mods && AttachThreadInput(me, them, true)) {
        GetKeyboardState(saved);
        var held = (byte[])saved.Clone();
        for (int i = 0; i < vks.Length - 1; i++) held[vks[i]] |= 0x80;
        SetKeyboardState(held);
      } else mods = false;
      try {
      // The app's TranslateMessage turns a posted WM_KEYDOWN into WM_CHAR itself (Enter, Tab,
      // Backspace, space). A single character goes in as WM_CHAR alone instead: from a key press it
      // would come out unshifted ("B" as "b", "@" as "2").
      if (vks.Length == 1 && keys[0].Length == 1) PostMessage(h, 0x0102 /* WM_CHAR */, new IntPtr(keys[0][0]), new IntPtr(1));
      else if (vks.Length == 1 && (vks[0] == 0x0D || vks[0] == 0x09) && word) PostMessage(h, 0x0102, new IntPtr(vks[0] == 0x0D ? 13 : 9), new IntPtr(1)); // see Insert
      else {
        foreach (var vk in vks) PostKey(h, vk, false, alt && vk != 0x12);
        for (int i = vks.Length - 1; i >= 0; i--) PostKey(h, vks[i], true, alt && vks[i] != 0x12);
      }
      Thread.Sleep(mods ? 200 : 30); // the app reads the key state while handling the messages
      if (!(vks.Length == 1 && keys[0].Length == 1)) Drain(h);
      } finally {
        if (mods) { SetKeyboardState(saved); AttachThreadInput(me, them, false); }
      }
    }
    return "press " + value;
  }

  // For the action log (uia.ps1): the window and control the last act or undo worked on.
  public static IntPtr LastWindow;
  public static string LastTarget;

  static string Label(IUIAutomationElement e) {
    var n = Short(e.CachedName, 60);
    return TypeOf(e) + (n.Length > 0 ? " \"" + n + "\"" : "");
  }

  public static string Act(string cachePath, string pointsPath, string refId, string action, string value, bool allowForeground) {
    return Act(cachePath, pointsPath, refId, action, value, allowForeground, null, IntPtr.Zero);
  }

  static bool IsItemType(IUIAutomationElement e) { int t = e.CachedControlType; return t == 50007 || t == 50029 || t == 50024; } // ListItem, DataItem, TreeItem

  // The window that takes keys for `el` without the foreground: its own (classic controls) or the child window
  // that draws it (Word's page, Excel's grid); root when its top-level window draws it (WPF, UWP, Chromium),
  // which takes keys only while focused. Explorer's file list has a window of its own but ignores posted keys.
  static IntPtr KeyWindow(IUIAutomationElement el, IntPtr root) {
    var own = P(el, NativeHwnd);
    if (own is int && (int)own != 0) return new IntPtr((int)own);
    var fw = el.CurrentFrameworkId ?? "";
    var r = el.CachedBoundingRectangle;
    if ((fw != "" && fw != "Win32") || r.right <= r.left || Flag(el, Offscreen)) return root;
    return HwndAt(root, new POINT { X = (r.left + r.right) / 2, Y = (r.top + r.bottom) / 2 });
  }

  // Where a click puts the caret in a field: its middle, or the middle of the nearest container that is on the
  // screen (a code editor's input is a 1-pixel box), refused when it is outside the window (scrolled away).
  static POINT CaretSpot(IUIAutomationElement el, IntPtr root) {
    RECT w; GetWindowRect(root, out w);
    var e = el;
    for (int i = 0; i < 5 && e != null; i++, e = A.ControlViewWalker.GetParentElement(e)) {
      var r = e.CurrentBoundingRectangle;
      if (r.right - r.left < 4 || r.bottom - r.top < 4) continue;
      var p = new POINT { X = (r.left + r.right) / 2, Y = (r.top + r.bottom) / 2 };
      if (p.X < w.L || p.X >= w.R || p.Y < w.T || p.Y >= w.B) break;
      return p;
    }
    throw new InvalidOperationException("the field is not in view, so a background click cannot put the caret there; scroll it into view (scroll) and try again");
  }

  // A text field of a Chromium page (browsers, Electron) takes posted keys once it has the caret, which a posted
  // click puts there while the window stays inactive; one that has the caret already keeps it where it is.
  static void CaretInWebField(IUIAutomationElement el, IntPtr root, string cachePath, string pointsPath) {
    if (el.CurrentHasKeyboardFocus != 0) return;
    ViaPointer(CaretSpot(el, root), root, "click", null, cachePath, pointsPath);
    Thread.Sleep(150);
    // The keys go to whatever has the focus in that window: make sure it is this field
    // (a banner or dialog over it would have taken the click instead).
    for (int i = 0; i < 7 && el.CurrentHasKeyboardFocus == 0; i++) Thread.Sleep(50);
    if (el.CurrentHasKeyboardFocus == 0) throw new InvalidOperationException("a background click did not put the caret in this field (something on the page may cover it), so no key was sent; read the window again, use type for text, or pass the allow-foreground flag (user consent)");
  }
  static bool IsWebField(IUIAutomationElement el) { return el.CurrentFrameworkId == "Chrome" && el.CachedControlType == 50004 /* Edit */; }

  // Text as keystrokes at the caret: WM_CHAR per UTF-16 unit, a newline as Enter, a tab as Tab.
  // web: a Chromium window, which handles a key on another path than a character: the key may land after
  // characters posted right behind it, even once its window has taken it, so give it time.
  static string Insert(IntPtr h, string text, bool web) {
    if (string.IsNullOrEmpty(text)) throw new ArgumentException("insert needs value=<text>");
    int n = 0;
    // Enter and Tab: most apps (Excel, Chromium, classic controls) act on the key; Word's page (and Outlook's mail
    // editor, which is Word) ignores a posted key and takes the character.
    var cls = new StringBuilder(64); GetClassName(h, cls, 64);
    bool asChar = cls.ToString() == "_WwG";
    foreach (var c in text.Replace("\r\n", "\n")) {
      if ((c == '\n' || c == '\r' || c == '\t') && asChar) PostMessage(h, 0x0102, new IntPtr(c == '\t' ? 9 : 13), new IntPtr(1));
      else if (c == '\n' || c == '\r' || c == '\t') { int vk = c == '\t' ? 0x09 : 0x0D; PostKey(h, vk, false, false); PostKey(h, vk, true, false); Drain(h); if (web) Thread.Sleep(150); }
      else PostMessage(h, 0x0102 /* WM_CHAR */, new IntPtr(c), new IntPtr(1));
      if (++n % 16 == 0) Thread.Sleep(10); // a burst of thousands of keys loses some in Chromium
    }
    Thread.Sleep(50);
    return "insert " + text.Length + " characters";
  }

  // The app turns a posted key into its character (Enter, Tab) when it takes the key from its queue, and that
  // character joins the end of the queue: characters posted meanwhile would come first ("con\nst" for "\nconst").
  // Two empty sent messages return only after the app has taken the key: its next GetMessage handles sent
  // messages first and then takes the queue's next posted one.
  static void Drain(IntPtr h) {
    IntPtr r;
    for (int i = 0; i < 2; i++) SendMessageTimeout(h, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero, 0x2 /* ABORTIFHUNG */, 1000, out r);
  }

  // type set a value the field did not take (Excel cells, code editors): Act types it as keys instead.
  sealed class NotTaken : Exception { public readonly string Shows; public NotTaken(string shows) : base("not taken") { Shows = shows; } }
  static string Norm(string s) { return Regex.Replace(s ?? "", @"\s+", " ").Trim(); }
  static string ValueNow(IUIAutomationElement el) { var vp = Pattern<IUIAutomationValuePattern>(el, PValue); return vp == null ? null : vp.CurrentValue; }

  // --- what an action changed ----------------------------------------------------------------------
  // A successful call only says the input was delivered. What the window looks like afterwards tells whether
  // the app did something, and spares the agent reading the whole window again.

  delegate bool TopProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(TopProc f, IntPtr l);
  // Visible top-level windows of a process (dialogs, menus and popups it opens are windows of their own).
  static List<IntPtr> WindowsOf(uint pid) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
    return list;
  }
  static string Opened(uint pid, List<IntPtr> before, IntPtr root, IntPtr dialog) {
    var sb = new StringBuilder(); int n = 0;
    foreach (var h in WindowsOf(pid)) {
      if (before.Contains(h) || h == root || h == dialog) continue;
      RECT r; GetWindowRect(h, out r);
      if (r.R - r.L < 8 || r.B - r.T < 8) continue; // shadows and tracking windows
      var t = new StringBuilder(256); GetWindowText(h, t, 256);
      var c = new StringBuilder(64); GetClassName(h, c, 64);
      var what = t.Length > 0 ? "window \"" + Short(t.ToString(), 60) + "\"" : c.ToString() == "#32768" ? "a menu" : "an untitled popup";
      if (n++ < 4) sb.Append("\nopened: ").Append(what).AppendFormat(" (0x{0:X}); read it with tree title=0x{0:X}", h.ToInt64());
    }
    return sb.ToString();
  }

  // How the window's controls changed since its last read (the snapshot), by ref; the acted element's own line
  // is in the result already. Reads it again, so its refs and snapshot are current afterwards. Null: never read.
  static string TreeChanges(string cachePath, IntPtr hwnd, string actedRef, bool waitIfNone, out bool none) {
    none = false;
    var snapPath = SnapPath(cachePath, hwnd.ToInt64());
    if (!File.Exists(snapPath) || !IsWindow(hwnd)) return null;
    var old = File.ReadAllLines(snapPath);
    var head = old[0].Split('\t');
    int max = int.Parse(head[0]), cap = int.Parse(head[1]);
    var store = RefStore.Load(cachePath);
    var w = Read(hwnd, max, false, cap, store, false);
    var before = new Dictionary<string, string>();
    for (int i = 1; i < old.Length; i++) { var l = old[i].Trim(); int sp = l.IndexOf(' '); if (sp > 0) before[l.Substring(0, sp)] = l.Substring(sp + 1); }
    List<string> plus = null, gone = null; bool acted = false;
    for (int pass = 0; pass < 2; pass++) {
      plus = new List<string>(); acted = false;
      var now = new HashSet<string>();
      foreach (var raw in w.Snap) {
        var l = raw.Trim(); int sp = l.IndexOf(' '); if (sp <= 0) continue;
        string r = l.Substring(0, sp), body = l.Substring(sp + 1), was;
        now.Add(r);
        if (!before.TryGetValue(r, out was)) plus.Add("+ " + l);
        else if (was != body) { if (r == actedRef) acted = true; else plus.Add("~ " + l); }
      }
      gone = new List<string>();
      foreach (var kv in before) if (!now.Contains(kv.Key)) gone.Add("- " + kv.Key + " " + kv.Value);
      // Apps react in their own time: when nothing moved yet, look once more a little later.
      if (pass == 0 && waitIfNone && plus.Count == 0 && gone.Count == 0 && !acted) { Thread.Sleep(350); w = Read(hwnd, max, false, cap, store, false); }
      else break;
    }
    store.Save(cachePath); SaveSnap(cachePath, hwnd.ToInt64(), w);
    // An element made anew just as it was (Explorer rebuilds its rows after a rename, pages their text) is no news.
    var goneBodies = new Dictionary<string, int>();
    foreach (var g in gone) { var b = g.Substring(g.IndexOf(' ', 2) + 1); int c; goneBodies.TryGetValue(b, out c); goneBodies[b] = c + 1; }
    var again = new Dictionary<string, int>();
    plus.RemoveAll(l => {
      if (!l.StartsWith("+ ")) return false;
      var b = l.Substring(l.IndexOf(' ', 2) + 1); int c;
      if (!goneBodies.TryGetValue(b, out c) || c == 0) return false;
      goneBodies[b] = c - 1; int k; again.TryGetValue(b, out k); again[b] = k + 1; return true;
    });
    gone.RemoveAll(g => { var b = g.Substring(g.IndexOf(' ', 2) + 1); int k; if (!again.TryGetValue(b, out k) || k == 0) return false; again[b] = k - 1; return true; });
    // One made anew in the same place with other text (a page's status or log): a change of that one.
    var prior = new Dictionary<string, string>(before);
    Func<IEnumerable<string>, Dictionary<string, string>> prevOf = lines => {
      var d = new Dictionary<string, string>(); string last = "";
      foreach (var raw in lines) { var l = raw.Trim(); int sp = l.IndexOf(' '); if (sp <= 0) continue; var r = l.Substring(0, sp); d[r] = last; last = r; }
      return d;
    };
    var prevOld = prevOf(new List<string>(old).GetRange(1, old.Length - 1)); var prevNew = prevOf(w.Snap);
    Func<string, string> typeOf = body => body.Substring(0, Math.Max(0, body.IndexOf(' ')));
    for (int i = 0; i < plus.Count; i++) {
      if (!plus[i].StartsWith("+ ")) continue;
      int sp = plus[i].IndexOf(' ', 2); string body = plus[i].Substring(sp + 1), pr, pn = plus[i].Substring(2, sp - 2);
      if (!prevNew.TryGetValue(pn, out pr) || pr == "") continue;
      int j = gone.FindIndex(g => { int gs = g.IndexOf(' ', 2); string po; return prevOld.TryGetValue(g.Substring(2, gs - 2), out po) && po == pr && typeOf(g.Substring(gs + 1)) == typeOf(body); });
      if (j < 0) continue;
      prior[plus[i].Substring(2, sp - 2)] = gone[j].Substring(gone[j].IndexOf(' ', 2) + 1);
      plus[i] = "~" + plus[i].Substring(1); gone.RemoveAt(j);
    }
    // Browsers repeat the window's title in its pane, document and tab: the window's own line says it once.
    if (w.Snap.Count > 0) {
      var root = w.Snap[0].Trim(); int q1 = root.IndexOf('"'), q2 = root.LastIndexOf('"');
      var title = q2 > q1 ? root.Substring(q1 + 1, q2 - q1 - 1) : "";
      int dash = title.LastIndexOf(" - "); if (dash > 0) title = title.Substring(0, dash);
      var rootRef = root.Substring(0, Math.Max(0, root.IndexOf(' ')));
      if (title.Length >= 8) plus.RemoveAll(l => l.StartsWith("~ ") && !l.StartsWith("~ " + rootRef + " ") && l.IndexOf(title, StringComparison.Ordinal) >= 0);
    }
    int total = plus.Count + gone.Count;
    if (total == 0) { none = !acted; return ""; }
    // Most of the window is new (another page, a dialog over everything): all of it, as a read would print it.
    if (total * 10 > Math.Max(before.Count, w.Snap.Count) * 6 && w.Snap.Count <= 150)
      return "\nthe window changed; it now reads:\n" + string.Join("\n", w.Lines);
    var sb = new StringBuilder("\nchanged in the window:");
    for (int i = 0; i < plus.Count && i < 30; i++) sb.Append('\n').Append(Shown(plus[i], prior));
    for (int i = 0; i < gone.Count && i < 8; i++) sb.Append('\n').Append(Shown(gone[i], prior));
    if (plus.Count > 30 || gone.Count > 8) sb.Append("\n... and ").Append(Math.Max(0, plus.Count - 30) + Math.Max(0, gone.Count - 8)).Append(" more; read the window for all");
    return sb.ToString();
  }

  // A summary line as printed: long text cut, and for a changed one the part around where it changed (a status
  // line or log that grows at its end changes past what a read shows).
  static string Shown(string line, Dictionary<string, string> before) {
    int sp = line.IndexOf(' ', 2);
    string head = line.Substring(0, sp + 1), body = line.Substring(sp + 1), was;
    if (body.Length <= 200) return line;
    if (!line.StartsWith("~ ") || !before.TryGetValue(line.Substring(2, sp - 2), out was)) return head + body.Substring(0, 200) + "...";
    int type = body.IndexOf(' ');
    // Text added at the end (the old text's end is still there, with more after it): from shortly before it.
    var core = was.LastIndexOf('"') > was.IndexOf('"') ? was.Substring(0, was.LastIndexOf('"')) : was; // without the closing quote and flags
    var tail = core.Substring(Math.Max(0, core.Length - 30));
    int p = tail.Length >= 10 ? body.LastIndexOf(tail, StringComparison.Ordinal) : -1;
    if (p >= 0 && p + tail.Length < body.Length) {
      int from = Math.Max(type + 1, p + tail.Length - 40);
      return head + body.Substring(0, type) + " ..." + (body.Length - from > 160 ? body.Substring(from, 160) + "..." : body.Substring(from));
    }
    int i = 0; while (i < was.Length && i < body.Length && was[i] == body[i]) i++;
    int start = Math.Max(type + 1, i - 40);
    if (start <= type + 1 + 20) return head + body.Substring(0, 200) + "...";
    return head + body.Substring(0, type) + " ..." + body.Substring(start, Math.Min(160, body.Length - start)) + (start + 160 < body.Length ? "..." : "");
  }

  // What the window shows, as pixels (PrintWindow, also while covered), for actions the tree cannot see
  // (posted input on a canvas, a game, a custom-drawn app). Null when it cannot be captured.
  [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
  [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, [Out] int[] bits, ref BITMAPINFOHEADER bi, uint usage);
  static int[] Picture(IntPtr root) {
    try { return Pixels(root); } catch (Exception) { return null; }
  }
  // The client area only: a title bar turning grey when another window is activated is no change of the app.
  static int[] Pixels(IntPtr root) {
    RECT r; if (!GetClientRect(root, out r) || IsIconic(root)) return null;
    int w = r.R - r.L, h = r.B - r.T;
    if (w <= 0 || h <= 0 || (long)w * h > 40000000) return null;
    IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, h);
    try {
      var old = SelectObject(dc, bmp);
      bool ok = PrintWindow(root, dc, 0x1 | 0x2 /* PW_CLIENTONLY | PW_RENDERFULLCONTENT */);
      SelectObject(dc, old);
      if (!ok) return null;
      var bi = new BITMAPINFOHEADER { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
      var bits = new int[w * h + 1];
      bits[w * h] = w;
      return GetDIBits(dc, bmp, 0, (uint)h, bits, ref bi, 0) == h ? bits : null;
    } finally { DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
  }
  // Pixels that differ clearly; -1 when the pictures cannot be compared (the window was resized).
  static int PictureChange(int[] a, int[] b) {
    if (a == null || b == null || a.Length != b.Length) return -1;
    int n = 0;
    for (int i = 0; i < a.Length - 1; i++) {
      int x = a[i], y = b[i];
      if (x != y && (Math.Abs((x & 0xFF) - (y & 0xFF)) > 24 || Math.Abs(((x >> 8) & 0xFF) - ((y >> 8) & 0xFF)) > 24 || Math.Abs(((x >> 16) & 0xFF) - ((y >> 16) & 0xFF)) > 24)) n++;
    }
    return n;
  }

  // `given`: the element undo restores, found already; nothing is remembered for undo then.
  static string Act(string cachePath, string pointsPath, string refId, string action, string value, bool allowForeground, IUIAutomationElement given, IntPtr hwnd) {
    if (action == "focus" && !allowForeground)
      throw new InvalidOperationException("focus takes the user's foreground and keyboard; needs the allow-foreground flag (user consent)");
    IUIAutomationElement el = given;
    var spot = new POINT(); string text = null;
    // An OCR or point ref is only a point on the window: mouse messages are all that reach it.
    bool drawn = refId.StartsWith("t") || refId.StartsWith("@");
    if (drawn && action != "click" && !Pointer.Contains(action))
      throw new InvalidOperationException("an OCR or point ref takes click, double-click, right-click, hover, wheel or drag");
    if (refId.StartsWith("@")) spot = ResolvePoint(pointsPath, refId, out hwnd);
    else if (drawn) spot = ResolveText(cachePath, refId, out hwnd, out text);
    else if (given == null) el = Resolve(cachePath, refId, out hwnd);
    else LastWindow = hwnd;
    LastTarget = refId.StartsWith("@") ? "Point " + refId : drawn ? "Text \"" + Short(text, 60) + "\"" : Label(el);
    var change = drawn || given != null ? null : Remember(el, hwnd, refId, action, value);
    bool keys = action == "press" || action == "insert";
    bool posted = drawn || Pointer.Contains(action) || keys;
    uint targetPid; GetWindowThreadProcessId(hwnd, out targetPid);
    var root = GetAncestor(hwnd, 2 /* GA_ROOT */);
    if (root == IntPtr.Zero) root = hwnd;
    // For the change summary: the app's windows, and for pointer input (which a canvas takes without any
    // change in the tree) the window's picture.
    var windowsBefore = given == null ? WindowsOf(targetPid) : null;
    var picBefore = given == null && (drawn || Pointer.Contains(action)) ? Picture(root) : null;
    var fg = new Foreground();
    // The user agreed to this window taking the foreground: focus keeps it, press borrows it for the keys.
    bool consent = action == "focus" || (action == "press" && allowForeground), borrowed = false;
    // An app can bring itself forward while it handles the action: an explicit SetForegroundWindow
    // ignores WS_EX_NOACTIVATE. The watch hands the foreground back within milliseconds.
    // (Not LockSetForegroundWindow, as launch does: with it the hidden-desktop `hover` case fails.)
    // One action at a time per window, across agents: another one's guard bit or held Ctrl must not mix into this.
    var turn = new Mutex(false, "Local\\SidehandAct-" + root.ToInt64());
    bool mine;
    try { mine = turn.WaitOne(15000); } catch (AbandonedMutexException) { mine = true; }
    if (!mine) { turn.Dispose(); throw new InvalidOperationException("another agent has been acting on this window for 15 s; try again when it is done"); }
    if (!consent) fg.Watch(root, targetPid);
    string done, via = "window message";
    bool wpfKeys = false;
    try {
    done = posted ? null : ViaMessage(el, action, value, fg);
    bool wpf = !drawn && Pointer.Contains(action) && el.CurrentFrameworkId == "WPF";
    if (done == null) {
      via = posted && !wpf ? "posted input" : "UI Automation";
      // Apps activate themselves while handling a pattern call or a click (WPF/XAML peers call
      // Focus(), menus want the foreground). WS_EX_NOACTIVATE on the top-level window turns that
      // into a no-op while the call itself still lands (the guard Cua Driver uses). Only the bit
      // we add is cleared.
      long ex = GetWindowLongPtr(root, -20 /* GWL_EXSTYLE */).ToInt64();
      bool guard = action != "focus" && !(action == "press" && allowForeground) && (ex & 0x08000000 /* WS_EX_NOACTIVATE */) == 0;
      if (guard) SetWindowLongPtr(root, -20, new IntPtr(ex | 0x08000000));
      try {
        if (keys) {
          // Keys go to the element's own window, or to the child window that draws it; windowless elements
          // (WPF, Chromium) get keyboard focus inside their window first, which the guard keeps from activating it.
          var kh = KeyWindow(el, root);
          var inv = action == "press" && kh == root && !allowForeground && Regex.IsMatch(value ?? "", @"^\s*(enter|return)\s*$", RegexOptions.IgnoreCase) ? Pattern<IUIAutomationInvokePattern>(el, PInvoke) : null;
          if (inv != null) {
            // Enter on a focused button or link presses it: same as its Invoke, which needs no focus.
            inv.Invoke(); done = "press Enter as the element's default action (Invoke)"; via = "UI Automation";
          } else if (action == "press" && kh == root && !allowForeground && IsWpfPopup(el, root) && Regex.IsMatch(value ?? "", @"^\s*(esc|escape)\s*$", RegexOptions.IgnoreCase)) {
            // Escape on an open WPF menu or popup closes it; WM_CANCELMODE does the same without the focus.
            IntPtr r; SendMessageTimeout(root, 0x001F /* WM_CANCELMODE */, IntPtr.Zero, IntPtr.Zero, 2, 2000, out r);
            done = "press Escape as cancel mode"; via = "window message"; // the summary says whether it closed
          } else {
            if (kh == root) {
              // Windowless controls (WPF, Chromium) take keys only while their window has the focus.
              // WPF does not expose its default (IsDefault) button to UI Automation, so Enter in a text box cannot be mapped.
              if (allowForeground) { el.SetFocus(); borrowed = true; }
              // A text field in a Chromium window (browsers, Electron) is the exception.
              else if (IsWebField(el)) CaretInWebField(el, root, cachePath, pointsPath);
              // On the isolated desktop a WPF window is told it is active (messages only: on the user's desktop this
              // brings it forward, there it touches nobody) and its element takes the keyboard focus.
              else if (el.CurrentFrameworkId == "WPF" && OnIsolatedDesktop()) { WpfActive(root, true); wpfKeys = true; el.SetFocus(); Thread.Sleep(50); }
              else throw new InvalidOperationException("this control takes keys only while its window is focused (without focus: Enter on a button or link, and any keys in a text field of a browser or Electron window, an Office document or grid, or a classic control); use type for text, or pass the allow-foreground flag (user consent)");
            } else if (!(P(el, NativeHwnd) is int) || (int)P(el, NativeHwnd) == 0) {
              // A cell or a file in a list takes the keys once it is the selected one.
              var si = IsItemType(el) ? Pattern<IUIAutomationSelectionItemPattern>(el, PSelectItem) : null;
              if (si != null && si.CurrentIsSelected == 0) { si.Select(); Thread.Sleep(80); }
            }
            done = action == "press" ? Press(kh, value) : Insert(kh, value, kh == root && IsWebField(el));
          }
        } else if (wpf) {
          done = ViaWpfPointer(el, root, action, value, cachePath, pointsPath);
          if (done.Contains("borrowed mouse capture")) via = "window message";
        }
        else if (posted) done = ViaPointer(drawn ? spot : Center(el), root, action, value, cachePath, pointsPath);
        else {
          try { done = ViaUia(el, action, value, root); }
          catch (NotTaken nt) {
            // The field kept its value (Excel cells, code editors ignore a set value): type it as keys, the way
            // a user would, where keys reach it without the foreground. Nothing was typed before, so no doubling.
            var kh = KeyWindow(el, root);
            bool cell = kh != root && IsItemType(el), web = kh == root && IsWebField(el);
            if (!cell && !web) throw new InvalidOperationException("the app did not take the text: the field still shows \"" + Short(nt.Shows, 60) + "\"" + (kh != root ? "; to type at its caret as keys, use insert" : ""));
            if (cell) {
              var si = Pattern<IUIAutomationSelectionItemPattern>(el, PSelectItem);
              if (si != null && si.CurrentIsSelected == 0) { si.Select(); Thread.Sleep(80); }
              Insert(kh, (value ?? "") + "\n", false); // Enter ends the cell's edit, as in a spreadsheet
            } else {
              CaretInWebField(el, root, cachePath, pointsPath);
              Press(root, "ctrl+a");
              if (!string.IsNullOrEmpty(value)) Insert(root, value, true); else Press(root, "Delete");
            }
            done = "type as keys (the field ignored a set value)"; via = "posted input";
          }
        }
        if (guard) Thread.Sleep(250); // late activations land inside the guard
      } finally {
        if (wpfKeys) { Thread.Sleep(150); WpfActive(root, false); }
        if (guard) SetWindowLongPtr(root, -20, new IntPtr(GetWindowLongPtr(root, -20).ToInt64() & ~0x08000000L));
      }
    }

    Thread.Sleep(150); // let the app react before reading back
    } catch (Exception e) {
      fg.StopWatch();
      // A press that borrowed the foreground and then failed must not leave the app in front.
      if (borrowed && fg.GiveBack(true)) fg.Returned++;
      if (fg.Returned > 0) throw new InvalidOperationException(e.Message + " (the target app had come forward; the user's window was put back in front)", e);
      throw;
    } finally { fg.StopWatch(); turn.ReleaseMutex(); turn.Dispose(); }
    if (change != null) {
      try { change.After = State(change.El, action); } catch (COMException) { }
      if (change.After != null && change.After != change.Before) { Changes.Add(change); if (Changes.Count > 20) Changes.RemoveAt(0); }
    }
    string after;
    if (drawn) after = refId + (text != null ? " \"" + text + "\"" : "") + " at " + spot.X + "," + spot.Y;
    else try { after = Describe(el.BuildUpdatedCache(Request()), refId, false) ?? refId; } catch (COMException) { after = refId + " (element gone after action)"; }
    var result = "ok " + done + " via " + via + ": " + after;
    // The user's window first: reading what changed takes a moment.
    var fgAfter = GetForegroundWindow(); uint fgPid; GetWindowThreadProcessId(fgAfter, out fgPid);
    bool front = fgAfter != fg.Before && fgPid == targetPid;
    // Only focus keeps the foreground; a press that borrowed it returns it once the keys are in.
    if (front && action != "focus" && fg.GiveBack(true)) { fg.Returned++; front = false; }
    string fgNote = front ? "\nWARNING: the target app came to the foreground; the user's keystrokes now go to it"
      : fg.Returned > 0 && borrowed ? "\nnote: the window had the foreground for the keys; the user's window was put back in front"
      : fg.Returned > 0 ? "\nnote: the target app came forward while handling this" + (fg.Ms >= 0 ? " (for at most " + fg.Ms + " ms)" : "") + "; the user's window was put back in front"
      : "";
    if (given == null) {
      // Never turns a delivered action into an error: an agent would repeat it.
      try {
        var opened = Opened(targetPid, windowsBefore, root, fg.Opened);
        result += opened;
        // A menu or popup closes once it is used: that is the change.
        Func<bool> closed = () => !IsWindow(root) || !IsWindowVisible(root);
        if (closed()) return result + "\nthe window closed after the action" + fgNote;
        // Whether something happened: the window's controls for elements, its picture for drawn refs (and for
        // pointer input that left the controls as they were).
        bool none = false, waited = action == "click" || action == "double-click" || keys || Pointer.Contains(action);
        var tree = drawn ? null : TreeChanges(cachePath, hwnd, refId, waited, out none);
        if (opened.Length > 0) none = false;
        if (closed()) return result + "\nthe window closed after the action" + fgNote;
        if (tree != null) result += tree;
        if (picBefore != null && (drawn || none)) {
          int px = PictureChange(picBefore, Picture(root));
          if (drawn && px >= 0 && px < 50) { Thread.Sleep(350); px = PictureChange(picBefore, Picture(root)); }
          if (px >= 50) { none = false; result += "\nthe window's picture changed after the action"; }
          else if (px >= 0) none = true;
        }
        // type, check, select and the like show their effect on the element's own line above.
        if (none && waited) result += "\nno visible change in the window 0.5 s after the action: the app may have ignored it or may still be busy; read it again (or ocr) before repeating the action";
      } catch (Exception) { } // the window went away meanwhile, or the cache could not be written
    }
    result += fgNote;
    return result;
  }

  // --- undo ----------------------------------------------------------------------------------------
  // The state before each type, check, uncheck and select of this session (one process: the MCP or pi
  // worker), newest last. In memory only, so earlier field values never reach the disk.
  sealed class Change { public IntPtr Hwnd; public IUIAutomationElement El; public string Ref, Action, Target, Before, After; }
  static readonly List<Change> Changes = new List<Change>();

  // What undo restores: the text for type, the toggle state for check/uncheck, the selected item(s) of the
  // list for select. null: nothing to restore (a password field, no readable value).
  static string State(IUIAutomationElement el, string action) {
    if (action == "check" || action == "uncheck") {
      var tog = Pattern<IUIAutomationTogglePattern>(el, PToggle);
      return tog == null ? null : tog.CurrentToggleState.ToString();
    }
    if (action == "select") {
      var sp = Pattern<IUIAutomationSelectionPattern>(el, 10001 /* Selection */);
      if (sp != null) {
        var sel = sp.GetCurrentSelection(); var names = new List<string>();
        for (int i = 0; sel != null && i < sel.Length; i++) names.Add(sel.GetElement(i).CurrentName ?? "");
        return string.Join("\n", names);
      }
    } else if (action != "type" || Flag(el, Password)) return null;
    var vp = Pattern<IUIAutomationValuePattern>(el, PValue);
    return vp == null ? null : vp.CurrentValue ?? "";
  }

  // select on an item changes its list: the list is what undo puts back.
  static Change Remember(IUIAutomationElement el, IntPtr hwnd, string refId, string action, string value) {
    if (action != "type" && action != "check" && action != "uncheck" && action != "select") return null;
    try {
      var target = el;
      if (action == "select" && string.IsNullOrEmpty(value)) {
        var si = Pattern<IUIAutomationSelectionItemPattern>(el, PSelectItem);
        target = si == null ? null : si.CurrentSelectionContainer;
        if (target == null) return null;
        target = target.BuildUpdatedCache(Request());
      }
      var before = State(target, action);
      return before == null ? null : new Change { Hwnd = hwnd, El = target, Ref = refId, Action = action, Target = Label(target), Before = before };
    } catch (COMException) { return null; }
  }

  // Puts back the latest remembered change through the same path as act, if the control still exists and
  // nobody changed it since (restoring would overwrite their change).
  public static string Undo() {
    if (Changes.Count == 0) throw new InvalidOperationException("nothing to undo in this session (type, check, uncheck and select are remembered; password fields are not)");
    var c = Changes[Changes.Count - 1];
    Changes.RemoveAt(Changes.Count - 1);
    LastWindow = c.Hwnd; LastTarget = c.Target;
    var what = c.Action + " on " + c.Target;
    string now = null;
    try { if (IsWindow(c.Hwnd)) now = State(c.El, c.Action); } catch (COMException) { }
    if (now == null) throw new InvalidOperationException("could not undo " + what + ": the control is gone");
    if (now != c.After) throw new InvalidOperationException("did not undo " + what + ": it changed since (by the user or the app), and restoring would overwrite that");
    string action = c.Action, value = c.Before;
    if (action == "check" || action == "uncheck") {
      if (c.Before == ToggleState.ToggleState_Indeterminate.ToString()) throw new InvalidOperationException("could not undo " + what + ": it was indeterminate before, which a toggle cannot set back");
      action = c.Before == ToggleState.ToggleState_On.ToString() ? "check" : "uncheck"; value = null;
    } else if (action == "select" && (c.Before.Length == 0 || c.Before.Contains("\n")))
      throw new InvalidOperationException("could not undo " + what + ": " + (c.Before.Length == 0 ? "nothing" : "several items") + " was selected before");
    string r;
    try { r = Act(null, null, c.Ref, action, value, false, c.El, c.Hwnd); }
    catch (Exception e) { throw new InvalidOperationException("could not undo " + what + ": " + e.Message, e); }
    return "ok undo " + c.Action + ": " + r.Substring(3);
  }

  // Remembers the user's foreground window when an operation starts. If an app took it meanwhile,
  // GiveBack returns it without injecting input and puts the app just behind it. `ours`: the window
  // that came forward is the app being operated or launched, so the user (who may be typing in
  // their own window) did not switch to it; otherwise only when they have not touched the input since.
  public sealed class Foreground {
    public IntPtr Before;
    public readonly uint Since;
    public int Returned;   // times the foreground was handed back
    public long Ms = -1;   // how long the app had it at most (since the last check that saw it elsewhere)
    Thread watch; volatile bool stop;
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); long backAt;
    public Foreground() : this(GetForegroundWindow(), GetTickCount()) { }
    // The background launch watcher continues the launch call's watch.
    public Foreground(IntPtr before, uint since) { Before = before; Since = since; }

    // Keeps checking the real foreground while an action runs. The operated window
    // coming forward is the app's doing: hand the foreground back at once, not when the action
    // ends. A visible window of another app is where the user went, and becomes the one to hand
    // back to. A dialog the click opened (Opened) is handed back the same way. Other windows of the
    // operated app (the Explorer taskbar when the target is an Explorer window) are left to the check
    // at the end of the action.
    // root zero (launch): any window of the started process counts as the app coming forward.
    public void Watch(IntPtr root, uint appPid) { Watch(root, appPid, null, null); }
    // also: a window of a process with that name counts as the launched app's when it was not there before
    // (`before`): Explorer opens a folder in its own, already running process, so the launch has no process.
    public void Watch(IntPtr root, uint appPid, string also, HashSet<long> before) {
      if (Before == root) return; // the user is working in that window
      watch = new Thread(() => {
        timeBeginPeriod(1); // Sleep(1) lasts up to 15 ms otherwise (and may still, for a hidden process)
        long ok = clock.ElapsedMilliseconds;
        try {
          while (!stop) {
            var now = GetForegroundWindow(); uint pid = 0;
            if (now != IntPtr.Zero && now != Before) {
              GetWindowThreadProcessId(now, out pid);
              bool ours = root != IntPtr.Zero ? now == root || now == Opened
                : (appPid != 0 && pid == appPid) || (also != null && !before.Contains(now.ToInt64()) && ProcessName(pid) == also);
              if (ours) {
                if (!GiveBack(true)) break; // not possible (an elevated or minimized window): the caller warns
                Returned++; Ms = backAt - ok;
              } else if (pid != appPid && IsWindowVisible(now)) Before = now;
            }
            ok = clock.ElapsedMilliseconds;
            Thread.Sleep(1);
          }
        } finally { timeEndPeriod(1); }
      });
      watch.IsBackground = true; watch.Start();
    }
    public void StopWatch() { stop = true; if (watch != null) watch.Join(); }
    // A dialog the action opened: the watch hands it back like the operated window.
    public volatile IntPtr Opened;

    public bool GiveBack(bool ours) {
      var now = GetForegroundWindow();
      // A window the user minimized or closed meanwhile is not somewhere to send their keys.
      if (now == Before || Before == IntPtr.Zero || !IsWindow(Before) || !IsWindowVisible(Before) || IsIconic(Before)) return false;
      var li = new LASTINPUTINFO(); li.cbSize = (uint)Marshal.SizeOf(li);
      if (!ours && (!GetLastInputInfo(ref li) || (int)(li.dwTime - Since) > 0)) return false;
      // Sharing the foreground thread's input state lets this background process hand the
      // foreground over; no input is synthesized.
      uint unusedPid, me = GetCurrentThreadId(), them = now == IntPtr.Zero ? 0 : GetWindowThreadProcessId(now, out unusedPid);
      bool attached = them != 0 && them != me && AttachThreadInput(me, them, true);
      try { BringWindowToTop(Before); SetForegroundWindow(Before); }
      finally { if (attached) AttachThreadInput(me, them, false); }
      if (GetForegroundWindow() != Before) return false;
      backAt = clock.ElapsedMilliseconds;
      if (now != IntPtr.Zero) SetWindowPos(now, Before, 0, 0, 0, 0, 0x0010 | 0x0002 | 0x0001 /* NOACTIVATE | NOMOVE | NOSIZE */);
      return true;
    }
  }

  // --- windows and apps ---------------------------------------------------------------------------

  // move "x,y" | resize "w,h" | minimize | restore | close. Nothing here activates the window; a
  // restored window goes to the bottom of the z-order so it does not cover the user's app either.
  public static string Window(long hwndValue, string title, string action, string value) {
    var h = new IntPtr(hwndValue);
    const uint NoActivate = 0x0010, NoZOrder = 0x0004, NoSize = 0x0001, NoMove = 0x0002;
    var m = Regex.Match(value ?? "", @"^\s*(-?\d+)\s*,\s*(-?\d+)\s*$");
    switch (action) {
      case "move":
        if (!m.Success) throw new ArgumentException("move needs value=\"x,y\"");
        SetWindowPos(h, IntPtr.Zero, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), 0, 0, NoActivate | NoZOrder | NoSize); break;
      case "resize":
        if (!m.Success) throw new ArgumentException("resize needs value=\"width,height\"");
        SetWindowPos(h, IntPtr.Zero, 0, 0, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), NoActivate | NoZOrder | NoMove); break;
      case "minimize": ShowWindow(h, 7 /* SW_SHOWMINNOACTIVE */); break;
      case "restore":
        ShowWindow(h, 4 /* SW_SHOWNOACTIVATE */);
        SetWindowPos(h, new IntPtr(1) /* HWND_BOTTOM */, 0, 0, 0, 0, NoActivate | NoSize | NoMove); break;
      case "close": PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero); return "ok asked " + title + " to close";
      default: throw new ArgumentException("unknown window action " + action);
    }
    RECT r; GetWindowRect(h, out r);
    return "ok " + action + ": " + title + (IsIconic(h) ? " (minimized)" : string.Format(" @{0},{1} {2}x{3}", r.L, r.T, r.R - r.L, r.B - r.T));
  }

  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  struct SHELLEXECUTEINFO {
    public int cbSize; public uint fMask; public IntPtr hwnd; public string lpVerb, lpFile, lpParameters, lpDirectory;
    public int nShow; public IntPtr hInstApp, lpIDList; public string lpClass; public IntPtr hkeyClass; public uint dwHotKey;
    public IntPtr hIcon, hProcess;
  }
  [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO i);
  [DllImport("kernel32.dll")] static extern uint GetProcessId(IntPtr h);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(int flags, int str, string assoc, string extra, StringBuilder outStr, ref int outLen);

  // The program that opens a URL scheme ("https") or file type (".docx"), or "" when none is registered.
  public static string AssocExe(string assoc) {
    var sb = new StringBuilder(1024); int n = sb.Capacity;
    // ASSOCF_INIT_IGNOREUNKNOWN: an unknown type gives an error, not the "Open with" program; 2 = ASSOCSTR_EXECUTABLE
    return AssocQueryString(0x400, 2, assoc, null, sb, ref n) == 0 ? sb.ToString() : "";
  }

  // Starts an app (path, App Paths name, document or URL) shown without activation, and keeps
  // foreground changes locked while it starts. Returns the process id, or 0 when an existing
  // instance took the request over.
  public static int LaunchGaveBack; // times the last Launch handed the foreground back to the user
  static string ProcessName(uint pid) { try { return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant(); } catch (Exception) { return ""; } }
  public static int Launch(string file, string args) { return Launch(file, args, null); }
  // name: the process name ("chrome", "explorer") whose new windows count as this launch's: a single-instance
  // app hands the request to its running process, and Explorer opens a folder in its own.
  public static int Launch(string file, string args, string name) {
    var i = new SHELLEXECUTEINFO { lpFile = file, lpParameters = string.IsNullOrEmpty(args) ? null : args, nShow = 4 /* SW_SHOWNOACTIVATE */, fMask = 0x40 /* SEE_MASK_NOCLOSEPROCESS */ };
    i.cbSize = Marshal.SizeOf(i);
    var fg = new Foreground();
    int pid = 0;
    var before = new HashSet<long>();
    if (!string.IsNullOrEmpty(name)) EnumWindows((h, l) => { before.Add(h.ToInt64()); return true; }, IntPtr.Zero);
    bool locked = LockSetForegroundWindow(1 /* LSFW_LOCK */);
    try {
      if (!ShellExecuteEx(ref i)) throw new InvalidOperationException("could not start " + file + " (error " + Marshal.GetLastWin32Error() + ")");
      if (i.hProcess != IntPtr.Zero) { pid = (int)GetProcessId(i.hProcess); CloseHandle(i.hProcess); }
      // An app started from the user's own foreground app (an agent in their terminal) may come
      // forward despite the lock and SW_SHOWNOACTIVATE: hand the foreground back as it happens.
      if (pid != 0 || !string.IsNullOrEmpty(name)) fg.Watch(IntPtr.Zero, (uint)pid, string.IsNullOrEmpty(name) ? null : name, before);
      Thread.Sleep(1500); // first window shows inside the lock
    } finally {
      fg.StopWatch();
      if (locked) LockSetForegroundWindow(2 /* LSFW_UNLOCK */);
    }
    LaunchGaveBack = fg.Returned;
    return pid;
  }

  static string ViaUia(IUIAutomationElement el, string action, string value, IntPtr root) {
    string done;
    switch (action) {
      case "click": done = Click(el); break;
      case "type": {
        var vp = Pattern<IUIAutomationValuePattern>(el, PValue);
        // A document or editor without a value to set (Word's page) still takes keys at its caret: insert.
        if (vp == null) throw new InvalidOperationException("element has no value to set" + (KeyWindow(el, root) != root || IsWebField(el) ? "; to type at its caret as keys, use insert" : ""));
        if (vp.CurrentIsReadOnly != 0) throw new InvalidOperationException("element is read-only");
        string was = vp.CurrentValue ?? "", want = value ?? "";
        // A cell of a grid its own child window draws (Excel): its set value shows in UI Automation but never
        // reaches the sheet, so it is typed as keys.
        if (el.CachedControlType == 50029 /* DataItem */ && KeyWindow(el, root) != root) throw new NotTaken(was);
        // A row's name field (Explorer) renames every selected row at once: make its row the only selected one.
        string only = OnlyRow(el);
        vp.SetValue(want);
        if (Flag(el, Password)) { done = "set value (a password field does not show it, so it is not read back)"; break; }
        // Read it back: some fields report success and keep their value (Excel cells, code editors, date parts).
        string got = was; bool gone = false;
        try {
          for (int i = 0; i < 10; i++) { got = vp.CurrentValue ?? ""; if (Norm(got) == Norm(want) || Norm(got) != Norm(was)) break; Thread.Sleep(50); }
          el.BuildUpdatedCache(Request());
        } catch (COMException) { gone = true; }
        if (Norm(got) == Norm(want)) done = "set value" + only;
        // A field that goes away once set (Explorer's name field after a rename) cannot be read back.
        else if (gone) done = "set value (the field closed, so it was not read back)" + only;
        else if (Norm(got) != Norm(was)) done = "set value (the field changed it to \"" + Short(got, 60) + "\")";
        else throw new NotTaken(was);
        break;
      }
      case "check": done = SetChecked(el, true); break;
      case "uncheck": done = SetChecked(el, false); break;
      case "select": done = Select(el, value, root); break;
      case "expand":
      case "collapse": {
        var ep = Pattern<IUIAutomationExpandCollapsePattern>(el, PExpand);
        if (ep == null) throw new InvalidOperationException("element cannot expand or collapse");
        if (action == "expand") ep.Expand(); else ep.Collapse();
        done = action; break;
      }
      case "scroll": {
        var sp = Pattern<IUIAutomationScrollItemPattern>(el, PScrollItem);
        if (sp == null) throw new InvalidOperationException("element cannot be scrolled into view");
        sp.ScrollIntoView(); done = "scroll into view"; break;
      }
      case "focus": el.SetFocus(); done = "focus"; break;
      default: throw new ArgumentException("unknown action " + action);
    }
    return done;
  }
}

// The activity indicator (uia.ps1 -Op indicator): "Sidehand: <what>" with a Stop/Resume button in the
// corner of the primary work area, one per desktop. It never takes the foreground or the keyboard:
// no-activate, topmost tool window (no taskbar button), shown with SetWindowPos(NOACTIVATE), clicks
// answered MA_NOACTIVATE, and no child controls that could take focus. State is in two files that
// every Sidehand process on the desktop reads: the stop file (exists while stopped) and the activity
// file (text; its write time is when the action ended, or a minute ahead while it runs).
public static class SidehandIndicator {
  delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  struct WNDCLASS { public uint style; public WndProc proc; public int clsExtra, wndExtra; public IntPtr inst, icon, cursor, background; public string menu, name; }
  [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint msg; public IntPtr w, l; public uint time; public int x, y; }
  [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)]
  struct PAINTSTRUCT { public IntPtr dc; public bool erase; public RECT rc; public bool restore, incUpdate; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] reserved; }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
  [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
  [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
  [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
  [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
  [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr f);
  [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
  [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr r, bool erase);
  [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PAINTSTRUCT p);
  [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PAINTSTRUCT p);
  [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref RECT r, IntPtr brush);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int DrawText(IntPtr dc, string s, int n, ref RECT r, uint format);
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint p, out RECT r, uint ini);
  [DllImport("user32.dll")] static extern uint GetDpiForSystem();
  [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, IntPtr id);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
  [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint rgb);
  [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint rgb);
  [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  static extern IntPtr CreateFont(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);

  static WndProc proc; // referenced here so the collector never frees what the window calls
  static string activityPath, stopPath, text = "";
  static bool shown, stopped;
  static int idleTicks, width, height, scale;
  static IntPtr font, back, stopBrush, resumeBrush;

  public static void Run(string mutexName, string activity, string stop) {
    bool first;
    using (new Mutex(true, mutexName, out first)) {
      if (!first) return; // another Sidehand process shows it already
      activityPath = activity; stopPath = stop; proc = Proc;
      var c = new WNDCLASS { proc = proc, inst = GetModuleHandle(null), cursor = LoadCursor(IntPtr.Zero, new IntPtr(32512) /* IDC_ARROW */), name = "SidehandIndicator" };
      RegisterClass(ref c);
      scale = (int)GetDpiForSystem();
      width = 380 * scale / 96; height = 36 * scale / 96;
      font = CreateFont(-13 * scale / 96, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5 /* CLEARTYPE */, 0, "Segoe UI");
      back = CreateSolidBrush(0x202020); stopBrush = CreateSolidBrush(0x2828C0); resumeBrush = CreateSolidBrush(0x308030);
      RECT work; SystemParametersInfo(0x30 /* SPI_GETWORKAREA */, 0, out work, 0);
      int margin = 12 * scale / 96;
      var h = CreateWindowEx(0x08000000 | 0x8 | 0x80 /* NOACTIVATE | TOPMOST | TOOLWINDOW */, "SidehandIndicator", "", 0x80000000 /* WS_POPUP */,
        work.R - width - margin, work.B - height - margin, width, height, IntPtr.Zero, IntPtr.Zero, c.inst, IntPtr.Zero);
      // Ctrl+Alt+Pause; with Ctrl held, Pause arrives as VK_CANCEL (Break). A hotkey needs no focus.
      RegisterHotKey(h, 1, 0x4003 /* CONTROL | ALT | NOREPEAT */, 0x13 /* VK_PAUSE */);
      RegisterHotKey(h, 2, 0x4003, 0x03 /* VK_CANCEL */);
      SetTimer(h, new IntPtr(1), 200, IntPtr.Zero);
      Tick(h);
      MSG m;
      while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
    }
  }

  static RECT Button() { int p = 6 * scale / 96; return new RECT { L = width - 80 * scale / 96, T = p, R = width - p, B = height - p }; }

  static IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l) {
    switch (msg) {
      case 0x0021: return new IntPtr(3); // WM_MOUSEACTIVATE: MA_NOACTIVATE
      case 0x0113: Tick(h); return IntPtr.Zero; // WM_TIMER
      case 0x0312: SetStopped(true); Tick(h); return IntPtr.Zero; // WM_HOTKEY: stop only
      case 0x0202: { // WM_LBUTTONUP
        int x = (short)(l.ToInt64() & 0xFFFF), y = (short)((l.ToInt64() >> 16) & 0xFFFF);
        var b = Button();
        if (x >= b.L && x < b.R && y >= b.T && y < b.B) { SetStopped(!stopped); Tick(h); }
        return IntPtr.Zero;
      }
      case 0x000F: Paint(h); return IntPtr.Zero;
      case 0x0002: PostQuitMessage(0); return IntPtr.Zero; // WM_DESTROY
    }
    return DefWindowProc(h, msg, w, l);
  }

  static void SetStopped(bool on) {
    try { if (on) File.WriteAllText(stopPath, DateTime.Now.ToString("s")); else File.Delete(stopPath); }
    catch (IOException) { } catch (UnauthorizedAccessException) { }
  }

  static void Tick(IntPtr h) {
    bool wasStopped = stopped; string was = text;
    stopped = File.Exists(stopPath);
    var until = File.GetLastWriteTimeUtc(activityPath); // 1601 when there is none
    try { text = File.ReadAllText(activityPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    bool show = stopped || DateTime.UtcNow < until.AddSeconds(3);
    if (show != shown) {
      SetWindowPos(h, new IntPtr(-1) /* TOPMOST */, 0, 0, 0, 0, 0x10 | 0x2 | 0x1 | (show ? 0x40u : 0x80u) /* NOACTIVATE | NOMOVE | NOSIZE | SHOW or HIDE */);
      shown = show;
    }
    if (stopped != wasStopped || text != was) InvalidateRect(h, IntPtr.Zero, true);
    idleTicks = show ? 0 : idleTicks + 1;
    if (idleTicks > 150) DestroyWindow(h); // 30 s without activity: the next action starts it again
  }

  static void Paint(IntPtr h) {
    PAINTSTRUCT ps; var dc = BeginPaint(h, out ps);
    var all = new RECT { R = width, B = height };
    FillRect(dc, ref all, back);
    SelectObject(dc, font); SetBkMode(dc, 1 /* TRANSPARENT */); SetTextColor(dc, 0xFFFFFF);
    var b = Button();
    var t = new RECT { L = 10 * scale / 96, R = b.L - 6 * scale / 96, B = height };
    const uint Line = 0x20 | 0x4 | 0x800; // SINGLELINE | VCENTER | NOPREFIX
    DrawText(dc, stopped ? "Sidehand stopped: agents must ask you first" : "Sidehand: " + text, -1, ref t, Line | 0x8000 /* END_ELLIPSIS */);
    FillRect(dc, ref b, stopped ? resumeBrush : stopBrush);
    DrawText(dc, stopped ? "Resume" : "Stop", -1, ref b, Line | 0x1 /* CENTER */);
    EndPaint(h, ref ps);
  }
}
