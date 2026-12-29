using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

// ============================================================================
// 多客户端自动发现与目录管理（v2.8.0 新增）
// 解决问题：
//   1) 用户下载启动器后放在桌面/下载目录直接运行，不在游戏根目录（找不到 Wow.exe）
//   2) 一台电脑上有多个 3.3.5a 客户端（普通端 / 高清端 / 双开小号端），需要下拉切换
// 设计要点：
//   - 启动器自身目录的 launcher.ini 作为「本地引导配置」（game_root / known_game_roots / 窗口尺寸等），
//     不随 Program.RootDir 变化而迁移；切到外部游戏目录后 Program.WriteIni 仍写各客户端自己的 ini。
//   - 多分隔符选用 '|'（Windows 路径非法字符，绝不与盘符或目录名冲突）。
//   - 校验客户端必须是 3.3.5a 巫妖王客户端（Data\lichking.MPQ / common.MPQ / expansion.MPQ 或版本号含 3.3.5/12340），
//     避免误选暴雪正式服高版本 Wow.exe。
//   - 扫描全部有时间预算与深度/数量上限，跳系统目录，后台线程执行不卡 UI。
// ============================================================================
internal static class GameRootManager
{
	private static readonly object IniGate = new object();

	public static string ExeDir
	{
		get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(new char[] { '\\' }) + "\\"; }
	}

	// 用户级配置目录（v2.8.1 起）：不再在 exe 所在目录（桌面/下载目录）生成 launcher.ini
	public static string ConfigDir
	{
		get
		{
			try
			{
				string envOverride = Environment.GetEnvironmentVariable("NORTH_TAVERN_CONFIG_DIR");
				if (!string.IsNullOrWhiteSpace(envOverride)) return envOverride.Trim().TrimEnd(new char[] { '\\', '/' });
			}
			catch { }
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NorthTavern");
		}
	}

	private static string LocalIniPath
	{
		get { return Path.Combine(ConfigDir, "launcher.ini"); }
	}

	// v2.8.0 及更早版本的 exe 同级引导 ini（仅用于只读迁移兼容，不再写入）
	private static string LegacyIniPath
	{
		get { return Path.Combine(ExeDir, "launcher.ini"); }
	}

	public static string ErrorLogPath
	{
		get
		{
			try
			{
				string dir = ConfigDir;
				Directory.CreateDirectory(dir);
				return Path.Combine(dir, "launcher-error.log");
			}
			catch
			{
				return Path.Combine(ExeDir, "launcher-error.log");
			}
		}
	}

	public static string NormalizeDir(string path)
	{
		if (string.IsNullOrWhiteSpace(path)) return "";
		try
		{
			string full = path.Trim().Trim('"');
			if (File.Exists(full) || full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				string parent = Path.GetDirectoryName(full);
				if (!string.IsNullOrEmpty(parent)) full = parent;
			}
			string combined = Path.Combine(full, "_");
			return Path.GetDirectoryName(combined);
		}
		catch
		{
			return path.Trim().TrimEnd(new char[] { '\\' });
		}
	}

	public static bool IsSameDir(string a, string b)
	{
		string na = NormalizeDir(a);
		string nb = NormalizeDir(b);
		if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb)) return false;
		return string.Equals(na.TrimEnd(new char[] { '\\' }), nb.TrimEnd(new char[] { '\\' }), StringComparison.OrdinalIgnoreCase);
	}

	public static string ReadLocalIni(string key, string def)
	{
		lock (IniGate)
		{
			string v;
			if (TryReadIniKey(LocalIniPath, key, out v)) return v;
			// 只读回退：兼容 v2.8.0 写在 exe 同级的旧引导 ini（桌面上的文件不会被修改或删除）
			if (TryReadIniKey(LegacyIniPath, key, out v)) return v;
			return def;
		}
	}

	private static bool TryReadIniKey(string ini, string key, out string value)
	{
		value = null;
		try
		{
			if (!File.Exists(ini)) return false;
			string[] lines = File.ReadAllLines(ini, Encoding.UTF8);
			foreach (string line in lines)
			{
				int eq = line.IndexOf('=');
				if (eq > 0 && string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
				{
					value = line.Substring(eq + 1).Trim();
					return true;
				}
			}
		}
		catch { }
		return false;
	}

	public static void WriteLocalIni(string key, string value)
	{
		Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		kv[key] = value ?? "";
		WriteLocalIniMany(kv);
	}

	public static void WriteLocalIniMany(Dictionary<string, string> values)
	{
		if (values == null || values.Count == 0) return;
		lock (IniGate)
		{
			try
			{
				string ini = LocalIniPath;
				List<string> outLines = new List<string>();
				HashSet<string> written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				// 首次写入时若新配置尚不存在，先把旧 exe 同级 ini 的行完整继承过来
				string seedIni = File.Exists(ini) ? ini : (File.Exists(LegacyIniPath) ? LegacyIniPath : null);
				if (seedIni != null)
				{
					foreach (string line in File.ReadAllLines(seedIni, Encoding.UTF8))
					{
						int eq = line.IndexOf('=');
						if (eq > 0)
						{
							string k = line.Substring(0, eq).Trim();
							string newVal;
							if (values.TryGetValue(k, out newVal) && written.Add(k))
							{
								outLines.Add(k + "=" + newVal);
							}
							else
							{
								outLines.Add(line);
							}
						}
						else if (line.Trim().Length > 0)
						{
							outLines.Add(line);
						}
					}
				}
				foreach (KeyValuePair<string, string> pair in values)
				{
					if (written.Add(pair.Key))
					{
						outLines.Add(pair.Key + "=" + (pair.Value ?? ""));
					}
				}
				Directory.CreateDirectory(ConfigDir);
				File.WriteAllText(ini, string.Join(Environment.NewLine, outLines.ToArray()) + Environment.NewLine, new UTF8Encoding(false));
			}
			catch { }
		}
	}

	// 校验是否为 3.3.5a (12340) 客户端目录（兼容重命名的 Wow.exe，排除正式服 CASC 客户端）
	public static bool IsValidWowClient(string dirOrExe, out string reason)
	{
		reason = "";
		string dir = NormalizeDir(dirOrExe);
		if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
		{
			reason = "目录不存在：" + (dirOrExe ?? "");
			return false;
		}
		string wowExe = Path.Combine(dir, "Wow.exe");
		if (!File.Exists(wowExe))
		{
			reason = "所选文件夹里没有 Wow.exe：" + dir;
			return false;
		}

		bool hasWotlkMpqs =
			File.Exists(Path.Combine(dir, "Data", "lichking.MPQ")) ||
			File.Exists(Path.Combine(dir, "Data", "common.MPQ")) ||
			File.Exists(Path.Combine(dir, "Data", "expansion.MPQ"));

		string verText = "";
		try
		{
			FileVersionInfo vi = FileVersionInfo.GetVersionInfo(wowExe);
			verText = (vi.FileVersion ?? "") + " " + (vi.ProductVersion ?? "");
		}
		catch { }

		if (hasWotlkMpqs || verText.IndexOf("3.3.5", StringComparison.OrdinalIgnoreCase) >= 0 || verText.IndexOf("12340", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return true;
		}

		reason = "未在该目录识别出巫妖王之怒 3.3.5a 客户端特征（缺少 Data\\lichking.MPQ / common.MPQ 等数据文件，或 Wow.exe 不是 3.3.5 版本）。\r\n如果这是正式服/其他高版本客户端，北境酒馆无法使用。";
		return false;
	}

	public static List<string> GetKnownRoots()
	{
		List<string> result = new List<string>();
		string raw = ReadLocalIni("known_game_roots", "");
		string saved = ReadLocalIni("game_root", "");
		if (!string.IsNullOrEmpty(saved)) TryAddRoot(result, saved);

		string[] parts = raw.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string p in parts) TryAddRoot(result, p);
		return result;
	}

	private static void TryAddRoot(List<string> list, string candidate)
	{
		string norm = NormalizeDir(candidate);
		if (string.IsNullOrEmpty(norm)) return;
		foreach (string existing in list)
		{
			if (string.Equals(existing.TrimEnd(new char[] { '\\' }), norm.TrimEnd(new char[] { '\\' }), StringComparison.OrdinalIgnoreCase)) return;
		}
		list.Add(norm);
	}

	public static void RememberRoot(string dir)
	{
		string norm = NormalizeDir(dir);
		if (string.IsNullOrEmpty(norm)) return;
		lock (IniGate)
		{
			List<string> all = GetKnownRootsUnlocked();
			List<string> merged = new List<string>();
			TryAddRoot(merged, norm);
			foreach (string item in all) TryAddRoot(merged, item);

			string joined = string.Join("|", TrimTrailingSlashForStorage(merged).ToArray());
			Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			kv["game_root"] = norm;
			kv["known_game_roots"] = joined;
			WriteLocalIniMany(kv);
		}
	}

	public static List<string> MergeKnownRoots(IEnumerable<string> extraValidRoots, bool pruneInvalid)
	{
		List<string> all = GetKnownRootsUnlocked();
		if (extraValidRoots != null)
		{
			foreach (string d in extraValidRoots) TryAddRoot(all, d);
		}

		List<string> filtered = new List<string>();
		foreach (string d in all)
		{
			if (!pruneInvalid || File.Exists(Path.Combine(d, "Wow.exe")))
			{
				TryAddRoot(filtered, d);
			}
		}

		Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		kv["known_game_roots"] = string.Join("|", TrimTrailingSlashForStorage(filtered).ToArray());
		WriteLocalIniMany(kv);
		return filtered;
	}

	private static List<string> GetKnownRootsUnlocked()
	{
		List<string> result = new List<string>();
		string raw = ReadLocalIni("known_game_roots", "");
		string[] parts = raw.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string p in parts) TryAddRoot(result, p);
		return result;
	}

	private static List<string> TrimTrailingSlashForStorage(List<string> dirs)
	{
		List<string> list = new List<string>();
		foreach (string d in dirs) list.Add(d.TrimEnd(new char[] { '\\' }));
		return list;
	}

	private static readonly string[] SearchKeywords = new string[]
	{
		"wow", "world of warcraft", "warcraft", "魔兽", "wotlk", "巫妖", "3.3", "12340", "客户端", "北境", "酒馆", "私服", "高清"
	};

	private static readonly string[] SkipDirNames = new string[]
	{
		"windows", "$recycle.bin", "system volume information", "recovery", "perflogs", "config.msi", "boot",
		".git", "node_modules", "__pycache__", ".nuget", "packages", ".cache", "temp", "tmp"
	};

	private static bool NameMatchesKeywords(string name)
	{
		if (string.IsNullOrEmpty(name)) return false;
		string lower = name.ToLowerInvariant();
		foreach (string k in SearchKeywords)
		{
			if (lower.Contains(k)) return true;
		}
		return false;
	}

	private static bool IsSkippedDirName(string name)
	{
		if (string.IsNullOrEmpty(name)) return true;
		string lower = name.ToLowerInvariant();
		foreach (string s in SkipDirNames)
		{
			if (lower == s) return true;
		}
		return false;
	}

	private static string[] SafeGetDirectories(string dir)
	{
		try
		{
			return Directory.GetDirectories(dir);
		}
		catch
		{
			return new string[0];
		}
	}

	private static string[] SafeGetShortcutFiles(string dir, string pattern)
	{
		try
		{
			return Directory.GetFiles(dir, pattern, SearchOption.TopDirectoryOnly);
		}
		catch
		{
			return new string[0];
		}
	}

	// 扫描本机所有合法 3.3.5a 客户端目录（按优先级排序：当前目录 -> 已记忆目录 -> 启动器目录 -> 新发现目录）
	public static List<string> ScanClients(bool deep, int maxMs)
	{
		Stopwatch sw = Stopwatch.StartNew();
		int maxMsSafe = maxMs < 200 ? 200 : maxMs;
		List<string> found = new List<string>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		// 1. 优先放入当前根目录、已记忆目录、启动器目录
		TryAddFound(Program.RootDir, found, seen);
		string savedRoot = ReadLocalIni("game_root", "");
		if (!string.IsNullOrEmpty(savedRoot)) TryAddFound(savedRoot, found, seen);
		foreach (string known in GetKnownRoots()) TryAddFound(known, found, seen);
		TryAddFound(ExeDir, found, seen);

		// 2. 快捷方式目标（桌面、开始菜单、任务栏固定项）——既找 Wow.exe 快捷方式，也找指向客户端目录内启动器的快捷方式
		HashSet<string> shortcutDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		CollectShortcutCandidates(shortcutDirs, maxMsSafe / 4, sw);
		foreach (string d in shortcutDirs)
		{
			if (sw.ElapsedMilliseconds > maxMsSafe) break;
			TryAddFound(d, found, seen);
		}

		// 3. 各固定盘目录广度优先扫描（限时、限量、限深，跳过系统目录）
		int visited = 0;
		int maxVisited = deep ? 60000 : 20000;
		int maxDepth = deep ? 4 : 2;
		Queue<DirDepth> queue = new Queue<DirDepth>();

		try
		{
			foreach (DriveInfo drive in DriveInfo.GetDrives())
			{
				try
				{
					if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
					string root = drive.RootDirectory.FullName;
					TryAddFound(root, found, seen);

					foreach (string sub in SafeGetDirectories(root))
					{
						string name = Path.GetFileName(sub.TrimEnd(new char[] { '\\' }));
						if (IsSkippedDirName(name)) continue;
						queue.Enqueue(new DirDepth { Path = sub, Depth = 1 });
					}
				}
				catch { }
			}
		}
		catch { }

		// 补充用户桌面/下载目录一级子文件夹（玩家解压压缩包最常放的位置）
		string[] specialParents = new string[]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
			Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"
		};
		foreach (string parent in specialParents)
		{
			if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) continue;
			foreach (string sub in SafeGetDirectories(parent))
			{
				string name = Path.GetFileName(sub.TrimEnd(new char[] { '\\' }));
				if (!IsSkippedDirName(name)) queue.Enqueue(new DirDepth { Path = sub, Depth = 1 });
			}
		}

		// Program Files 目录也纳入快速检查（避免 Retail 由 MPQ 校验过滤）
		string[] pfRoots = new string[]
		{
			Environment.GetEnvironmentVariable("ProgramFiles") ?? "",
			Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? ""
		};
		foreach (string pf in pfRoots)
		{
			if (string.IsNullOrEmpty(pf) || !Directory.Exists(pf)) continue;
			foreach (string sub in SafeGetDirectories(pf))
			{
				string name = Path.GetFileName(sub.TrimEnd(new char[] { '\\' }));
				if (NameMatchesKeywords(name) || deep) queue.Enqueue(new DirDepth { Path = sub, Depth = 2 });
			}
		}

		while (queue.Count > 0)
		{
			if (sw.ElapsedMilliseconds > maxMsSafe || visited >= maxVisited) break;
			DirDepth cur = queue.Dequeue();
			visited++;

			if (File.Exists(Path.Combine(cur.Path, "Wow.exe")))
			{
				TryAddFound(cur.Path, found, seen);
			}

			if (cur.Depth >= maxDepth) continue;
			string curName = Path.GetFileName(cur.Path.TrimEnd(new char[] { '\\' }));
			bool allowRecurse;
			if (deep) allowRecurse = true;
			else if (cur.Depth == 1)
			{
				// 快速模式下：所有一级目录的二级子目录都检查 Wow.exe（覆盖 D:\Games\任意名\Wow.exe）；
				// 但只有匹配关键字的目录继续往第三层下探，避免在普通资料夹深层浪费预算
				allowRecurse = true;
			}
			else
			{
				allowRecurse = NameMatchesKeywords(curName);
			}
			if (!allowRecurse) continue;

			foreach (string child in SafeGetDirectories(cur.Path))
			{
				string childName = Path.GetFileName(child.TrimEnd(new char[] { '\\' }));
				if (IsSkippedDirName(childName)) continue;
				queue.Enqueue(new DirDepth { Path = child, Depth = cur.Depth + 1 });
			}
		}

		return found;
	}

	private struct DirDepth
	{
		public string Path;
		public int Depth;
	}

	private static void TryAddFound(string dir, List<string> found, HashSet<string> seen)
	{
		string norm = NormalizeDir(dir);
		if (string.IsNullOrEmpty(norm) || seen.Contains(norm)) return;
		seen.Add(norm);
		string reason;
		if (IsValidWowClient(norm, out reason))
		{
			found.Add(norm);
		}
	}

	private static void CollectShortcutCandidates(HashSet<string> dirs, int budgetMs, Stopwatch totalWatch)
	{
		long startMs = totalWatch.ElapsedMilliseconds;
		Type wsType = null;
		object wsObj = null;
		try
		{
			wsType = Type.GetTypeFromProgID("WScript.Shell");
			if (wsType == null) return;
			wsObj = Activator.CreateInstance(wsType);

			List<string> lnkFiles = new List<string>();
			string publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
			string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			string startMenu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
			string userStartMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
			string pinned = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned");

			foreach (string d in new string[] { publicDesktop, userDesktop, startMenu, userStartMenu, pinned })
			{
				if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
				lnkFiles.AddRange(SafeGetShortcutFiles(d, "*.lnk"));
				// 开始菜单 / 固定项各扫一层子文件夹即可
				if (d == startMenu || d == userStartMenu || d == pinned)
				{
					foreach (string sub in SafeGetDirectories(d))
					{
						lnkFiles.AddRange(SafeGetShortcutFiles(sub, "*.lnk"));
					}
				}
			}

			foreach (string lnk in lnkFiles)
			{
				if (totalWatch.ElapsedMilliseconds - startMs > Math.Max(200, budgetMs)) break;
				string target = ResolveShortcutTarget(wsType, wsObj, lnk);
				if (string.IsNullOrEmpty(target)) continue;
				if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
				string dir = Path.GetDirectoryName(target);
				if (string.IsNullOrEmpty(dir)) continue;
				string fileName = Path.GetFileName(target);
				if (string.Equals(fileName, "Wow.exe", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(fileName, "北境酒馆登录器.exe", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(fileName, "北境酒馆WOW.exe", StringComparison.OrdinalIgnoreCase) ||
					fileName.IndexOf("NorthTavern", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					dirs.Add(dir);
				}
			}
		}
		catch
		{
			// 快捷方式解析失败不影响目录扫描
		}
		finally
		{
			try { if (wsObj != null) Marshal.FinalReleaseComObject(wsObj); } catch { }
			wsType = null;
		}
	}

	private static string ResolveShortcutTarget(Type wsType, object wsObj, string lnkPath)
	{
		object sc = null;
		try
		{
			sc = wsType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, wsObj, new object[] { lnkPath });
			object val = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
			return val as string;
		}
		catch
		{
			return null;
		}
		finally
		{
			try { if (sc != null) Marshal.FinalReleaseComObject(sc); } catch { }
		}
	}
}
