using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// ============================================================================
// 补丁中心（v2.8.0 新增）
// - 服务端 JSON 清单驱动：https://wow.0910.men/launcher/patches-manifest.json
// - 清单拉不到时使用内置兜底（取自 ClientPatchManager 的最新常量，保证补丁本体始终可装）
// - 新增补丁只需在服务端清单里追加一项（不必重编启动器），支持以后多款自研 MPQ 补丁
// - 全流程自动：下载(.part 断点续传) -> SHA256/大小校验 -> 写入 Data\zhCN -> 清 Cache
// - 停用：把 MPQ 移入游戏根目录 _patch_backup 备份（不删除文件，方便恢复），再清 Cache
// ============================================================================

internal class PatchItem
{
	public string Id;
	public string Name;
	public string FileName;
	public string Version;
	public long SizeBytes;
	public string Sha256;
	public string Url;
	public string Tag;
	public string Description;
	public string Detail;
	public bool AutoInstall; // v2.8.1 起补丁已全部改手动安装，此字段仅保留解析兼容，不再触发自动下载
	public bool IncompatibleWithHd; // true 时与 Project Reforged 高清包 DBC 冲突，高清客户端禁止启用
}

internal static class PatchCatalog
{
	public const string DefaultManifestUrl = "https://wow.0910.men/launcher/patches-manifest.json";

	private static readonly object Sync = new object();
	private static List<PatchItem> lastList;

	public static string ActiveUrl
	{
		get
		{
			string custom = Program.ReadIni("patch_manifest_url", "");
			return string.IsNullOrWhiteSpace(custom) ? DefaultManifestUrl : custom.Trim();
		}
	}

	public static List<PatchItem> GetCachedOrBuiltin()
	{
		lock (Sync)
		{
			if (lastList != null && lastList.Count > 0)
			{
				List<PatchItem> copy = new List<PatchItem>();
				copy.AddRange(lastList);
				return copy;
			}
		}
		return GetBuiltin();
	}

	public static List<PatchItem> GetBuiltin()
	{
		List<PatchItem> list = new List<PatchItem>();
		list.Add(new PatchItem
		{
			Id = "movcast-autoface",
			Name = "移动施法 + 自动面向补丁",
			FileName = ClientPatchManager.PatchFileName,
			Version = ClientPatchManager.PatchVersion,
			SizeBytes = ClientPatchManager.PatchSizeBytes,
			Sha256 = ClientPatchManager.PatchSha256,
			Url = ClientPatchManager.PatchUrl,
			Tag = "本站自研",
			AutoInstall = false,
			IncompatibleWithHd = false,
			Description = "让移动中奥术飞弹、唤醒、灼烧、稳固射击可以边走边读条/引导，施法自动转身面向目标，装完直接提升手感。",
			Detail = "【解决的问题】\r\n服务端已放行移动施法，但 3.3.5a 客户端本地预检仍会拦截「移动奥术飞弹、唤醒、灼烧、稳固射击」，且背对目标施法会被客户端拒绝。本补丁改写本地预检，并补上自动面向与移动引导动作。\r\n\r\n【包含效果】\r\n1. 移动奥术飞弹、唤醒：可边移动边引导，播放上半身施法动作。\r\n2. 灼烧、稳固射击：支持移动中读条施法。\r\n3. 背对目标施法：本地放行并由客户端自动转身面向目标。\r\n\r\n【安装位置与安全性】\r\n已合并进 Data\\zhCN\\patch-zhCN-6.MPQ，同名替换不增加 MPQ 文件数量。登录器启动后与启动游戏前会自动校验更新此补丁，旧版备份到 _patch_backup。\r\n下载完成后自动做 SHA256 校验并自动清理 Cache，退出并重新进入游戏即可生效。\r\n不需要时可在补丁中心点「删除选中补丁」直接从本地删除文件，下次需要随时一键重新安装。\r\n\r\n【高清客户端说明】旧独立 patch-zhCN-7.MPQ 与高清包冲突已合并进 patch-6，登录器会把本站旧版 patch-7 移入 _patch_backup。"
		});
		return list;
	}

	public static List<PatchItem> FetchLatest(out bool fromRemote, out string error)
	{
		fromRemote = false;
		error = null;
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ActiveUrl);
			req.Timeout = 6000;
			req.ReadWriteTimeout = 6000;
			req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
			req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			string json;
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
			{
				json = sr.ReadToEnd();
			}
			List<PatchItem> list = ParseManifest(json);
			if (list.Count == 0)
			{
				error = "服务端补丁清单为空或格式不正确，已使用内置列表。";
			}
			else
			{
				fromRemote = true;
				lock (Sync)
				{
					lastList = list;
				}
				return list;
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
		}
		lock (Sync)
		{
			if (lastList != null && lastList.Count > 0)
			{
				List<PatchItem> cached = new List<PatchItem>();
				cached.AddRange(lastList);
				return cached;
			}
		}
		return GetBuiltin();
	}

	private static List<PatchItem> ParseManifest(string json)
	{
		List<PatchItem> result = new List<PatchItem>();
		string arr = ExtractArray(json, "patches");
		if (string.IsNullOrEmpty(arr)) return result;
		foreach (Match m in Regex.Matches(arr, "\\{([^}]*)\\}", RegexOptions.Singleline))
		{
			string obj = m.Groups[1].Value;
			string id = MatchStr(obj, "id");
			string fileName = MatchStr(obj, "file_name");
			if (string.IsNullOrEmpty(fileName)) fileName = MatchStr(obj, "filename");
			string url = MatchStr(obj, "url");
			// 安全约束：只接受纯文件名 .MPQ，防路径穿越；必须有下载地址与唯一 id
			if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(fileName) || string.IsNullOrEmpty(url)) continue;
			if (fileName.IndexOfAny(new char[] { '\\', '/', ':' }) >= 0 || fileName.Contains("..")) continue;
			if (!fileName.EndsWith(".mpq", StringComparison.OrdinalIgnoreCase)) continue;

			PatchItem item = new PatchItem
			{
				Id = id,
				Name = DefaultIfEmpty(MatchStr(obj, "name"), fileName),
				FileName = fileName,
				Version = DefaultIfEmpty(MatchStr(obj, "version"), "1.0.0"),
				SizeBytes = MatchLong(obj, "size_bytes"),
				Sha256 = MatchStr(obj, "sha256").Trim().ToLowerInvariant(),
				Url = url,
				Tag = DefaultIfEmpty(MatchStr(obj, "tag"), "本站自研"),
				Description = DefaultIfEmpty(MatchStr(obj, "description"), MatchStr(obj, "desc")),
				Detail = MatchStr(obj, "detail"),
				AutoInstall = MatchBool(obj, "auto_install", false),
				IncompatibleWithHd = MatchBool(obj, "incompatible_hd", false)
			};
			if (string.IsNullOrWhiteSpace(item.Description)) item.Description = "本站自研客户端 MPQ 补丁，一键安装后重进游戏即可生效。";
			result.Add(item);
		}
		return result;
	}

	private static string DefaultIfEmpty(string v, string def)
	{
		return string.IsNullOrEmpty(v) ? def : v;
	}

	private static string ExtractArray(string json, string key)
	{
		Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[", RegexOptions.Singleline);
		if (!m.Success) return null;
		int start = m.Index + m.Length;
		int depth = 1;
		bool inStr = false;
		for (int i = start; i < json.Length; i++)
		{
			char c = json[i];
			if (inStr)
			{
				if (c == '\\') i++;
				else if (c == '"') inStr = false;
				continue;
			}
			if (c == '"') inStr = true;
			else if (c == '[') depth++;
			else if (c == ']')
			{
				depth--;
				if (depth == 0) return json.Substring(start, i - start);
			}
		}
		return null;
	}

	private static string Unescape(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		StringBuilder sb = new StringBuilder(s.Length);
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if (c == '\\' && i + 1 < s.Length)
			{
				char n = s[++i];
				if (n == 'n') sb.Append('\n');
				else if (n == 'r') sb.Append('\r');
				else if (n == 't') sb.Append('\t');
				else if (n == 'u' && i + 4 < s.Length)
				{
					int code;
					if (int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, null, out code))
					{
						sb.Append((char)code);
						i += 4;
					}
					else sb.Append(n);
				}
				else sb.Append(n);
			}
			else sb.Append(c);
		}
		return sb.ToString();
	}

	private static string MatchStr(string obj, string key)
	{
		Match m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.Singleline);
		return m.Success ? Unescape(m.Groups[1].Value) : "";
	}

	private static long MatchLong(string obj, string key)
	{
		Match m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(\\d+)");
		long v;
		return m.Success && long.TryParse(m.Groups[1].Value, out v) ? v : 0L;
	}

	private static bool MatchBool(string obj, string key, bool def)
	{
		Match m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
		if (!m.Success) return def;
		return m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
	}
}

internal static class PatchInstaller
{
	private static readonly Dictionary<string, object> PatchLocks = new Dictionary<string, object>();
	private static readonly object HashCacheLock = new object();
	private static readonly Dictionary<string, KeyValuePair<long, string>> ShaCache = new Dictionary<string, KeyValuePair<long, string>>();

	public static string PatchDir
	{
		get { return Path.Combine(Program.RootDir, "Data", "zhCN"); }
	}

	public static string BackupDir
	{
		get { return Path.Combine(Program.RootDir, "_patch_backup"); }
	}

	public static string GetTargetPath(PatchItem p)
	{
		return Path.Combine(PatchDir, p.FileName);
	}

	public static string GetBackupPath(PatchItem p)
	{
		return Path.Combine(BackupDir, p.FileName);
	}

	// 判断是否为 Project Reforged 等高清包客户端：Data 下存在 patch-A.mpq 这类单字母补丁（官方 3.3.5a 只有 patch.MPQ / patch-2.MPQ / patch-4.MPQ 等数字编号）
	public static bool IsHdOrReforgedClient(string root)
	{
		try
		{
			string dataDir = Path.Combine(root ?? "", "Data");
			if (!Directory.Exists(dataDir)) return false;
			foreach (string f in Directory.GetFiles(dataDir, "patch-*.mpq"))
			{
				string name = Path.GetFileName(f);
				if (Regex.IsMatch(name ?? "", "^patch-[A-Za-z]\\.mpq$")) return true;
			}
			return false;
		}
		catch { return false; }
	}

	public static bool IsIncompatibleWithHdClient(PatchItem p)
	{
		if (p == null) return false;
		bool bad = p.IncompatibleWithHd;
		return bad && IsHdOrReforgedClient(Program.RootDir);
	}

	public const string HdConflictReason = "当前选中的是 Project Reforged 高清客户端（检测到 Data\\patch-A.mpq 等高清补丁）。本站该自研补丁与高清包文件存在冲突，实测装入后启动游戏会报 ERROR #132 崩溃（移出后恢复正常）。为保护游戏，高清客户端不提供安装；切换到普通 3.3.5a 客户端即可正常一键安装。";

	public static bool IsInstalled(PatchItem p)
	{
		string path = GetTargetPath(p);
		if (!File.Exists(path)) return false;
		if (p.SizeBytes <= 0) return true;
		try { return new FileInfo(path).Length == p.SizeBytes; }
		catch { return false; }
	}

	// 后台哈希缓存：按 文件长度+最后修改时间 缓存结果，避免每次刷新都重复读 4.5MB 文件
	public static bool VerifyInstalledSha(PatchItem p)
	{
		string path = GetTargetPath(p);
		if (!File.Exists(path)) return false;
		try
		{
			FileInfo fi = new FileInfo(path);
			if (p.SizeBytes > 0 && fi.Length != p.SizeBytes) return false;
			string hash = ComputeShaCached(path, fi.Length, fi.LastWriteTimeUtc.Ticks);
			return !string.IsNullOrEmpty(p.Sha256) && string.Equals(hash, p.Sha256, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	public static string ComputeSha256(string path)
	{
		using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
		using (SHA256 sha = SHA256.Create())
		{
			byte[] hash = sha.ComputeHash(fs);
			StringBuilder sb = new StringBuilder(hash.Length * 2);
			foreach (byte b in hash) sb.Append(b.ToString("x2"));
			return sb.ToString();
		}
	}

	private static string ComputeShaCached(string path, long len, long ticks)
	{
		string key = path.ToLowerInvariant();
		lock (HashCacheLock)
		{
			KeyValuePair<long, string> kv;
			if (ShaCache.TryGetValue(key, out kv) && kv.Key == ticks) return kv.Value;
		}
		string computed = ComputeSha256(path);
		lock (HashCacheLock)
		{
			ShaCache[key] = new KeyValuePair<long, string>(ticks, computed);
		}
		return computed;
	}

	private static object GetPatchLock(string id)
	{
		lock (PatchLocks)
		{
			object o;
			if (!PatchLocks.TryGetValue(id, out o))
			{
				o = new object();
				PatchLocks[id] = o;
			}
			return o;
		}
	}

	public static bool EnsureInstalled(PatchItem p, Action<string, int> progress, out string error)
	{
		error = null;
		if (IsIncompatibleWithHdClient(p))
		{
			error = HdConflictReason;
			return false;
		}
		lock (GetPatchLock(p.Id))
		{
			try
			{
				ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
				string targetPath = GetTargetPath(p);
				string partPath = targetPath + ".part";

				// 已安装且哈希一致：无需重复下载，直接返回
				if (File.Exists(targetPath) && (p.SizeBytes <= 0 || new FileInfo(targetPath).Length == p.SizeBytes))
				{
					if (string.IsNullOrEmpty(p.Sha256))
					{
						return true;
					}
					Report(progress, "正在校验已安装文件…", 100);
					if (VerifyInstalledSha(p)) return true;
				}

				if (Program.IsWowRunning())
				{
					error = "Wow.exe 正在运行，请先退出游戏后再安装补丁（否则文件占用无法替换且缓存不生效）。";
					return false;
				}

				Directory.CreateDirectory(PatchDir);

					string backupPath = GetBackupPath(p);

								// 1. 断点续传下载到 .part
				bool done = DownloadPart(p, partPath, progress);
				if (!done)
				{
					error = "补丁下载失败，请检查网络或官网下载链接后重试。";
					return false;
				}

				// 2. 大小 + SHA256 校验
				Report(progress, "下载完成，正在校验 SHA256…", 100);
				FileInfo pf = new FileInfo(partPath);
				if (p.SizeBytes > 0 && pf.Length != p.SizeBytes)
				{
					try { File.Delete(partPath); } catch { }
					error = "文件大小校验失败（期望 " + p.SizeBytes + " 字节，实际 " + pf.Length + " 字节），已删除临时文件。";
					return false;
				}
				if (!string.IsNullOrEmpty(p.Sha256))
				{
					string actual = ComputeSha256(partPath);
					if (!string.Equals(actual, p.Sha256, StringComparison.OrdinalIgnoreCase))
					{
						try { File.Delete(partPath); } catch { }
						error = "SHA256 校验不一致，安装包可能已更新，请点「刷新」重新获取清单后再试。";
						return false;
					}
				}

				// 3. 落位到 Data\zhCN 并自动清缓存
				if (File.Exists(targetPath)) File.Delete(targetPath);
				File.Move(partPath, targetPath);
				if (File.Exists(backupPath))
				{
					try { File.Delete(backupPath); } catch { }
				}
				RecordInstalled(p);
				Program.ClearCache();
				return true;
			}
			catch (Exception ex)
			{
				error = ex.Message;
				return false;
			}
		}
	}

	private static void RecordInstalled(PatchItem p)
	{
		SafeIni.Set("patch_ver_" + p.Id, p.Version ?? "");
		SafeIni.Set("patch_sha_" + p.Id, p.Sha256 ?? "");
	}

	private static bool DownloadPart(PatchItem p, string partPath, Action<string, int> progress)
	{
		long existing = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
		if (p.SizeBytes > 0 && existing > p.SizeBytes)
		{
			File.Delete(partPath);
			existing = 0;
		}
		// 若残片已经下满但校验没通过，下次循环会删除重下；这里若已下满且大小正确，直接交给上层校验
		if (p.SizeBytes > 0 && existing == p.SizeBytes) return true;

		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(p.Url);
		req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
		req.Timeout = 20000;
		req.ReadWriteTimeout = 60000;
		if (existing > 0) req.AddRange(existing);

		using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
		{
			bool append = existing > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
			if (!append) existing = 0;
			long total = p.SizeBytes > 0 ? p.SizeBytes : (resp.ContentLength > 0 ? existing + resp.ContentLength : 0L);
			using (Stream src = resp.GetResponseStream())
			using (FileStream dst = new FileStream(partPath, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 65536))
			{
				byte[] buf = new byte[65536];
				long received = existing;
				long lastReport = Environment.TickCount;
				int n;
				while ((n = src.Read(buf, 0, buf.Length)) > 0)
				{
					dst.Write(buf, 0, n);
					received += n;
					if (Environment.TickCount - lastReport >= 150)
					{
						lastReport = Environment.TickCount;
						int pct = total > 0 ? (int)Math.Min(99L, received * 100L / total) : -1;
						Report(progress, "下载中 " + FormatMb(received) + (total > 0 ? " / " + FormatMb(total) : ""), pct);
					}
				}
			}
		}
		return File.Exists(partPath);
	}

	public static string FormatMb(long bytes)
	{
		return (bytes / 1048576.0).ToString("0.00") + " MB";
	}

	// ---------------- 本地 MPQ 全览：实地扫描 Data / Data\zhCN / _patch_backup ----------------
	public class LocalMpqEntry
	{
		public string FileName;
		public string FullPath;
		public string SubDir; // Data / Data\zhCN / _patch_backup
		public string Category;
		public long SizeBytes;
		public DateTime LastWriteTime;
		public bool IsOfficial;
		public bool IsBackup;
		public PatchItem CatalogItem;
		public string StatusText;
		public Color StatusColor;
	}

	private static bool IsOfficialMpq(string fileName)
	{
		if (string.IsNullOrEmpty(fileName)) return false;
		string n = fileName.ToLowerInvariant();
		switch (n)
		{
			case "common.mpq":
			case "common-2.mpq":
			case "expansion.mpq":
			case "lichking.mpq":
			case "patch.mpq":
			case "patch-2.mpq":
			case "patch-3.mpq":
			case "patch-4.mpq":
			case "patch-5.mpq":
			case "alternate.mpq":
			case "base-zhcn.mpq":
			case "locale-zhcn.mpq":
			case "patch-zhcn.mpq":
			case "patch-zhcn-2.mpq":
			case "patch-zhcn-5.mpq":
			case "backup-zhcn.mpq":
			case "expansion-locale-zhcn.mpq":
			case "lichking-locale-zhcn.mpq":
				return true;
		}
		return Regex.IsMatch(n, "^(expansion-|lichking-)?speech-zhcn\\.mpq$");
	}

        private static string FormatMpqSizeFriendly(long bytes) {
            if (bytes >= 1048576L) return HdPackManager.FormatBytes(bytes);
            return Math.Max(1, (bytes + 1023) / 1024).ToString() + " KB";
        }

	public static List<LocalMpqEntry> ListLocalMpqs()
	{
		List<LocalMpqEntry> list = new List<LocalMpqEntry>();
		string root = Program.RootDir;
		HashSet<string> activeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		bool hd = IsHdOrReforgedClient(root);
		List<PatchItem> catalog = PatchCatalog.GetCachedOrBuiltin();

		CollectMpqsInDir(Path.Combine(root, "Data"), "Data", hd, catalog, activeNames, list);
		CollectMpqsInDir(Path.Combine(root, "Data", "zhCN"), "Data\\zhCN", hd, catalog, activeNames, list);
		CollectBackups(Path.Combine(root, "_patch_backup"), activeNames, list);

		list.Sort(delegate(LocalMpqEntry a, LocalMpqEntry b)
		{
			int ra = LocalMpqSortRank(a), rb = LocalMpqSortRank(b);
			if (ra != rb) return ra.CompareTo(rb);
			int sd = string.Compare(a.SubDir, b.SubDir, StringComparison.OrdinalIgnoreCase);
			if (sd != 0) return sd;
			return string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
		});
		return list;
	}

	private static int LocalMpqSortRank(LocalMpqEntry e)
	{
		if (e.IsOfficial && !e.IsBackup) return 5; // 官方原版排最后，先看自定义与备份
		if (e.IsBackup) return 4;
		if (e.CatalogItem != null) return 1;       // 本站自研最前
		if (e.Category == "高清包补丁") return 3;
		return 2; // 第三方自定义
	}

	private static void CollectMpqsInDir(string dir, string subDir, bool hd, List<PatchItem> catalog, HashSet<string> activeNames, List<LocalMpqEntry> output)
	{
		if (!Directory.Exists(dir)) return;
		string[] files;
		try { files = Directory.GetFiles(dir, "*.mpq"); }
		catch { return; }
		foreach (string f in files)
		{
			FileInfo fi = new FileInfo(f);
			string fn = fi.Name;
			activeNames.Add(fn);
			LocalMpqEntry e = new LocalMpqEntry { FileName = fn, FullPath = f, SubDir = subDir, SizeBytes = fi.Length, LastWriteTime = fi.LastWriteTime };
			foreach (PatchItem p in catalog)
			{
				if (string.Equals(p.FileName, fn, StringComparison.OrdinalIgnoreCase)) { e.CatalogItem = p; break; }
			}
			if (IsOfficialMpq(fn))
			{
				e.IsOfficial = true;
				e.Category = "官方原版";
				e.StatusText = "已启用 · 暴雪原版文件（锁定保护）";
				e.StatusColor = UiTheme.Muted;
			}
			else
			{
				if (e.CatalogItem != null) e.Category = "本站自研";
				else if (Regex.IsMatch(fn, "^patch-[A-Za-z]\\.mpq$")) e.Category = "高清包补丁";
				else e.Category = "第三方/自定义";

				bool hdClash = hd && string.Equals(fn, "patch-zhCN-7.MPQ", StringComparison.OrdinalIgnoreCase);
				if (hdClash)
				{
					e.StatusText = "⚠ 启用中 · 与高清包 DBC 冲突（致 #132 崩溃，建议停用）";
					e.StatusColor = UiTheme.Red;
				}
				else if (hd && subDir == "Data\\zhCN")
				{
					e.StatusText = "已启用 · 自定义补丁（编号大则优先覆盖高清包同名表）";
					e.StatusColor = UiTheme.Accent;
				}
				else
				{
					e.StatusText = "已启用（自定义补丁）";
					e.StatusColor = UiTheme.Green;
				}
			}
			output.Add(e);
		}
	}

	private static void CollectBackups(string bakDir, HashSet<string> activeNames, List<LocalMpqEntry> output)
	{
		if (!Directory.Exists(bakDir)) return;
		string[] files;
		try { files = Directory.GetFiles(bakDir, "*.mpq"); }
		catch { return; }
		foreach (string f in files)
		{
			FileInfo fi = new FileInfo(f);
			if (activeNames.Contains(fi.Name)) continue; // 同名已在启用中的不再重复列出
			LocalMpqEntry e = new LocalMpqEntry
			{
				FileName = fi.Name,
				FullPath = f,
				SubDir = "_patch_backup",
				SizeBytes = fi.Length,
				LastWriteTime = fi.LastWriteTime,
				IsBackup = true,
				IsOfficial = false,
				Category = "已停用备份"
			};
			foreach (PatchItem p in PatchCatalog.GetCachedOrBuiltin())
			{
				if (string.Equals(p.FileName, fi.Name, StringComparison.OrdinalIgnoreCase)) { e.CatalogItem = p; break; }
			}
			e.StatusText = "已停用 · 备份在 _patch_backup（可恢复）";
			e.StatusColor = UiTheme.Muted;
			output.Add(e);
		}
	}

	// enable=false：把非官方 MPQ 移入 _patch_backup 备份（不删除）；enable=true：从 _patch_backup 移回原目录
	public static bool SetLocalMpqEnabled(LocalMpqEntry e, bool enable, out string error)
	{
		error = null;
		if (e == null) { error = "请先选择一项补丁。"; return false; }
		if (e.IsOfficial) { error = "「" + e.FileName + "」属于暴雪官方原版文件，受保护锁定，不允许停用或移动。"; return false; }
		if (Program.IsWowRunning()) { error = "Wow.exe 正在运行，请先完全退出游戏后再操作 MPQ 补丁。"; return false; }
		try
		{
			if (!enable)
			{
				if (!File.Exists(e.FullPath)) { error = "文件已不在原位置：" + e.FullPath; return false; }
				Directory.CreateDirectory(BackupDir);
				string dst = Path.Combine(BackupDir, e.FileName);
				if (File.Exists(dst)) dst = Path.Combine(BackupDir, Path.GetFileNameWithoutExtension(e.FileName) + "-bak-" + DateTime.Now.ToString("HHmmss") + ".mpq");
				Program.WriteIni("mpq_origin_" + e.FileName, e.SubDir);
				File.Move(e.FullPath, dst);
				if (e.CatalogItem != null)
				{
					SafeIni.Set("patch_ver_" + e.CatalogItem.Id, "");
					SafeIni.Set("patch_sha_" + e.CatalogItem.Id, "");
				}
				Program.ClearCache();
				return true;
			}
			else
			{
				if (!File.Exists(e.FullPath)) { error = "备份文件已不存在：" + e.FullPath; return false; }
				string rel = Program.ReadIni("mpq_origin_" + e.FileName, "");
				string destDir;
				if (rel == "Data") destDir = Path.Combine(Program.RootDir, "Data");
				else if (rel == "Data\\zhCN") destDir = Path.Combine(Program.RootDir, "Data", "zhCN");
				else if (e.CatalogItem != null || e.FileName.IndexOf("zhCN", StringComparison.OrdinalIgnoreCase) >= 0) destDir = Path.Combine(Program.RootDir, "Data", "zhCN");
				else destDir = Path.Combine(Program.RootDir, "Data");

				string dest = Path.Combine(destDir, e.FileName);
				if (File.Exists(dest)) { error = "目标目录已存在同名文件（" + dest + "），为避免覆盖未恢复。"; return false; }
				Directory.CreateDirectory(destDir);
				File.Move(e.FullPath, dest);
				Program.ClearCache();
				return true;
			}
		}
		catch (Exception ex) { error = ex.Message; return false; }
	}

	// v2.8.3：彻底删除本地补丁文件（不做备份保留），同时清理历史备份与临时残片
	public static bool DeleteFiles(PatchItem p, out string error)
	{
		error = null;
		lock (GetPatchLock(p.Id))
		{
			try
			{
				if (Program.IsWowRunning())
				{
					error = "Wow.exe 正在运行，请先退出游戏后再删除补丁文件。";
					return false;
				}
				string targetPath = GetTargetPath(p);
				if (File.Exists(targetPath)) File.Delete(targetPath);
				string partPath = targetPath + ".part";
				if (File.Exists(partPath)) File.Delete(partPath);
				string backupPath = GetBackupPath(p);
				if (File.Exists(backupPath)) { try { File.Delete(backupPath); } catch { } }
				SafeIni.Set("patch_ver_" + p.Id, "");
				SafeIni.Set("patch_sha_" + p.Id, "");
				Program.ClearCache();
				return true;
			}
			catch (Exception ex)
			{
				error = ex.Message;
				return false;
			}
		}
	}

	public static bool Disable(PatchItem p, out string error)
	{
		error = null;
		lock (GetPatchLock(p.Id))
		{
			try
			{
				if (Program.IsWowRunning())
				{
					error = "Wow.exe 正在运行，请先退出游戏后再停用补丁。";
					return false;
				}
				string targetPath = GetTargetPath(p);
				if (File.Exists(targetPath))
				{
					Directory.CreateDirectory(BackupDir);
					string backupPath = GetBackupPath(p);
					if (File.Exists(backupPath)) File.Delete(backupPath);
					File.Move(targetPath, backupPath);
				}
				string partPath = targetPath + ".part";
				if (File.Exists(partPath)) File.Delete(partPath);
				SafeIni.Set("patch_ver_" + p.Id, "");
				Program.ClearCache();
				return true;
			}
			catch (Exception ex)
			{
				error = ex.Message;
				return false;
			}
		}
	}

	// v2.8.1 起取消一切补丁自动下载安装：后台维护只负责把旧版误装进高清客户端的冲突补丁移回 _patch_backup 保护性停用
	public static bool HealHdConflictPatches(Action<string> stageText)
	{
		if (!IsHdOrReforgedClient(Program.RootDir)) return false;
		if (Program.IsWowRunning()) return false; // 游戏运行中不强行动补丁文件，等下次关闭游戏后再自愈
		bool healedAny = false;
		foreach (PatchItem p in PatchCatalog.GetCachedOrBuiltin())
		{
			if (!IsIncompatibleWithHdClient(p)) continue;
			string target = GetTargetPath(p);
			if (!File.Exists(target)) continue;
			// 只处理确认是启动器装过的（ini 有安装记录）或哈希与官方补丁完全一致的文件；用户自放的其他同名文件不擅自移动
			bool ours = !string.IsNullOrEmpty(Program.ReadIni("patch_ver_" + p.Id, ""));
			if (!ours && !string.IsNullOrEmpty(p.Sha256))
			{
				try { ours = string.Equals(ComputeSha256(target), p.Sha256, StringComparison.OrdinalIgnoreCase); } catch { }
			}
			if (!ours) continue;
			string derr;
			if (Disable(p, out derr))
			{
				healedAny = true;
				SafeIni.Set("patch_sha_" + p.Id, "");
				if (stageText != null) stageText("高清客户端保护：已自动移出与高清包冲突的自研补丁（已备份到 _patch_backup）并清理缓存");
			}
		}
		return healedAny;
	}

	private static void Report(Action<string, int> cb, string text, int pct)
	{
		if (cb != null) cb(text, pct);
	}
}

// 补丁中心 UI 控件（v2.8.3 重构：与插件管理一致的列表布局；只展示官网 patches-manifest 自研补丁，不混入第三方/高清包/官方 MPQ）
internal class PatchCenterControl : UserControl
{
	public event Action<string> StatusMessage;
	public event Action<string, int> ProgressMessage; // pct < 0 表示无任务
	public event Action CatalogChanged;

	private readonly Label titleLabel;
	private readonly Label subLabel;
	private readonly Label sourceLabel;
	private readonly ListView listView;
	private readonly Label detailLabel;
	private readonly Button btnInstall;
	private readonly Button btnInstallAll;
	private readonly Button btnDelete;
	private readonly Button btnOpenDir;
	private readonly Button btnRefresh;
	private readonly Label statusLabel;
	private readonly MiniBar progressBar;

	private List<PatchItem> items = new List<PatchItem>();
	private readonly Dictionary<string, bool> shaStateCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
	private bool busy;

	private static readonly Color ColText = Color.FromArgb(230, 232, 236);
	private static readonly Color ColSub = Color.FromArgb(196, 206, 218);
	private static readonly Color ColGreen = Color.FromArgb(145, 224, 165);
	private static readonly Color ColAmber = Color.FromArgb(255, 196, 84);
	private static readonly Color ColMuted = Color.FromArgb(160, 172, 188);

	public PatchCenterControl()
	{
		BackColor = UiTheme.Bg;
		DoubleBuffered = true;
		Font = UiTheme.MakeFont(9f);
		items = PatchCatalog.GetCachedOrBuiltin();

		titleLabel = new Label { Text = "自研补丁中心", Font = UiTheme.MakeFont(12f, FontStyle.Bold), ForeColor = UiTheme.Text, AutoSize = false, BackColor = UiTheme.Bg };
		Controls.Add(titleLabel);

		subLabel = new Label
		{
			Text = "只展示本站自研补丁（与官网发布清单同步）；patch-zhCN-6.MPQ 自动校验更新，其余手动安装",
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = ColMuted,
			AutoSize = false,
			TextAlign = ContentAlignment.MiddleLeft,
			BackColor = UiTheme.Bg
		};
		Controls.Add(subLabel);

		sourceLabel = new Label { Text = "官网自研清单", Font = UiTheme.MakeFont(8f), ForeColor = UiTheme.Muted, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, BackColor = UiTheme.Bg, Visible = false };
		Controls.Add(sourceLabel);

		listView = new ListView
		{
			View = View.Details,
			FullRowSelect = true,
			GridLines = false,
			MultiSelect = false,
			BackColor = UiTheme.Surface,
			ForeColor = ColText,
			BorderStyle = BorderStyle.FixedSingle,
			Font = UiTheme.MakeFont(9f)
		};
		UiTheme.ApplyOwnerDrawDarkList(listView);
		listView.Columns.Add("补丁名称", 230);
		listView.Columns.Add("分类", 96);
		listView.Columns.Add("版本", 86);
		listView.Columns.Add("状态", 108);
		listView.Columns.Add("大小", 86);
		listView.Columns.Add("简要说明", 260);
		listView.SelectedIndexChanged += delegate { UpdateDetail(); };
		listView.DoubleClick += delegate { if (!busy && listView.SelectedItems.Count > 0) InstallSelected(); };
		Controls.Add(listView);

		detailLabel = new Label
		{
			BackColor = UiTheme.Surface,
			ForeColor = Color.FromArgb(226, 198, 132),
			Font = UiTheme.MakeFont(8.5f),
			Padding = new Padding(8, 5, 8, 5),
			Text = "点击上方任意自研补丁，可查看完整说明并一键下载安装到 Data\\zhCN\\。"
		};
		Controls.Add(detailLabel);

		btnInstall = MakeBtn("安装 / 更新选中补丁", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), true);
		btnInstall.Click += delegate { InstallSelected(); };
		Controls.Add(btnInstall);

		btnInstallAll = MakeBtn("一键安装全部", Color.FromArgb(38, 82, 62), Color.White, true);
		btnInstallAll.Click += delegate { InstallAll(); };
		Controls.Add(btnInstallAll);

		btnDelete = MakeBtn("删除选中补丁", Color.FromArgb(72, 42, 42), Color.White, false);
		btnDelete.Click += delegate { DeleteSelected(); };
		Controls.Add(btnDelete);

		btnOpenDir = MakeBtn("打开补丁目录", Color.FromArgb(34, 44, 58), Color.White, false);
		btnOpenDir.Click += delegate
		{
			try
			{
				Directory.CreateDirectory(PatchInstaller.PatchDir);
				Process.Start("explorer.exe", PatchInstaller.PatchDir);
			}
			catch (Exception ex) { EmitStatus("打开目录失败：" + ex.Message); }
		};
		Controls.Add(btnOpenDir);

		btnRefresh = MakeBtn("刷新清单", Color.FromArgb(34, 44, 58), Color.White, false);
		btnRefresh.Click += delegate { RefreshFromServer(true); };
		Controls.Add(btnRefresh);

		statusLabel = new Label { Font = UiTheme.MakeFont(8.5f), ForeColor = ColMuted, AutoSize = false, Text = "正在同步自研补丁清单…", BackColor = UiTheme.Bg };
		Controls.Add(statusLabel);

		progressBar = new MiniBar { Visible = false };
		Controls.Add(progressBar);

		Resize += delegate { LayoutUi(); };
		RefreshList();
	}

	private static Button MakeBtn(string text, Color bg, Color fg, bool bold)
	{
		Button b = new Button
		{
			Text = text,
			FlatStyle = FlatStyle.Flat,
			BackColor = bg,
			ForeColor = fg,
			Font = UiTheme.MakeFont(9f, bold ? FontStyle.Bold : FontStyle.Regular),
			Cursor = Cursors.Hand,
			FlatAppearance = { BorderSize = 0 }
		};
		return b;
	}

	private void LayoutUi()
	{
		if (Width < 300 || Height < 220) return;
		int W = Width;
		int H = Height;
		LayoutSet(btnRefresh, W - 92, 2, 92, 28);
		int tw = TextRenderer.MeasureText(titleLabel.Text, titleLabel.Font).Width + 4;
		LayoutSet(titleLabel, 0, 3, tw, 26);
		int subX = tw + 16;
		int subRight = btnRefresh.Left - 12;
		if (subRight - subX > 160)
		{
			LayoutSet(subLabel, subX, 7, subRight - subX, 22);
			subLabel.Visible = true;
		}
		else subLabel.Visible = false;

		int btnY = H - 78;
		LayoutSet(btnOpenDir, W - 146, btnY, 146, 34);
		int gap = 10;
		int availLeft = btnOpenDir.Left - 12;
		int w0 = 192, w1 = 158, w2 = 124;
		int sumW = w0 + w1 + w2 + gap * 2;
		if (sumW > availLeft)
		{
			double scale = Math.Max(0.6, (double)Math.Max(240, availLeft - gap * 2) / (w0 + w1 + w2));
			w0 = (int)(w0 * scale);
			w1 = (int)(w1 * scale);
			w2 = (int)(w2 * scale);
		}
		LayoutSet(btnInstall, 0, btnY, w0, 34);
		LayoutSet(btnInstallAll, w0 + gap, btnY, w1, 34);
		LayoutSet(btnDelete, w0 + w1 + gap * 2, btnY, w2, 34);

		int detailTop = btnY - 58;
		LayoutSet(detailLabel, 0, detailTop, W, 50);
		LayoutSet(listView, 0, 38, W, Math.Max(80, detailTop - 8 - 38));
		StretchColumns();
		LayoutSet(statusLabel, 0, H - 24, W, 20);
		LayoutSet(progressBar, 0, H - 38, W, 6);
	}

	private static void LayoutSet(Control c, int x, int y, int w, int h)
	{
		if (c == null) return;
		c.Location = new Point(Math.Max(0, x), Math.Max(0, y));
		c.Size = new Size(Math.Max(10, w), Math.Max(6, h));
	}

	private void StretchColumns()
	{
		if (listView.Columns.Count != 6) return;
		int[] init = new int[] { 230, 96, 86, 108, 86, 260 };
		int avail = Math.Max(120, listView.ClientSize.Width - 2);
		if (avail < 300) return;
		int sum = 0;
		foreach (int v in init) sum += v;
		int used = 0;
		for (int i = 0; i < 5; i++)
		{
			int w = (int)((long)init[i] * avail / sum);
			if (w < 48) w = 48;
			listView.Columns[i].Width = w;
			used += w;
		}
		listView.Columns[5].Width = Math.Max(80, avail - used);
	}

	private enum RowState { NotInstalled, Installed, UpdateAvailable, HdIncompatible }

	private RowState GetRowState(PatchItem p)
	{
		if (PatchInstaller.IsIncompatibleWithHdClient(p)) return RowState.HdIncompatible;
		string target = PatchInstaller.GetTargetPath(p);
		if (!File.Exists(target)) return RowState.NotInstalled;
		try
		{
			long len = new FileInfo(target).Length;
			if (p.SizeBytes > 0 && len != p.SizeBytes) return RowState.UpdateAvailable;
		}
		catch { return RowState.NotInstalled; }
		bool shaOk;
		lock (shaStateCache)
		{
			if (shaStateCache.TryGetValue(p.Id, out shaOk) && !shaOk) return RowState.UpdateAvailable;
		}
		return RowState.Installed;
	}

	private static string SizeText(PatchItem p)
	{
		return p.SizeBytes > 0 ? PatchInstaller.FormatMb(p.SizeBytes) : "-";
	}

	public void RefreshList()
	{
		if (IsDisposed) return;
		string selectedId = listView.SelectedItems.Count > 0 && listView.SelectedItems[0].Tag is PatchItem ? ((PatchItem)listView.SelectedItems[0].Tag).Id : (items.Count > 0 ? items[0].Id : null);
		listView.BeginUpdate();
		listView.Items.Clear();
		int installedCount = 0;
		foreach (PatchItem p in items)
		{
			RowState st = GetRowState(p);
			string stateStr;
			Color stateColor = ColSub;
			Color rowColor = ColText;
			if (st == RowState.Installed) { stateStr = "已安装"; stateColor = ColGreen; installedCount++; }
			else if (st == RowState.UpdateAvailable) { stateStr = "有更新"; stateColor = ColAmber; }
			else if (st == RowState.HdIncompatible) { stateStr = "高清端不兼容"; stateColor = ColAmber; }
			else { stateStr = "未安装"; stateColor = ColSub; }

			ListViewItem item = new ListViewItem(p.Name);
			item.Tag = p;
			item.UseItemStyleForSubItems = false;
			item.SubItems.Add(string.IsNullOrEmpty(p.Tag) ? "本站自研" : p.Tag);
			item.SubItems.Add(string.IsNullOrEmpty(p.Version) ? "-" : p.Version);
			item.SubItems.Add(stateStr);
			item.SubItems.Add(SizeText(p));
			item.SubItems.Add(string.IsNullOrEmpty(p.Description) ? p.FileName : p.Description);
			for (int k = 0; k < item.SubItems.Count; k++)
			{
				item.SubItems[k].ForeColor = (k == 0) ? rowColor : ((k == 3) ? stateColor : ColSub);
			}
			if (st == RowState.UpdateAvailable) item.Font = new Font(listView.Font, FontStyle.Bold);
			listView.Items.Add(item);
			if (selectedId != null && p.Id == selectedId) item.Selected = true;
		}
		listView.EndUpdate();
			if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { if (IsHandleCreated && !IsDisposed) StretchColumns(); });
		if (listView.SelectedItems.Count == 0 && listView.Items.Count > 0) listView.Items[0].Selected = true;

		bool hd = PatchInstaller.IsHdOrReforgedClient(Program.RootDir);
		if (!busy)
		{
			statusLabel.ForeColor = ColMuted;
			statusLabel.Text = "当前客户端：" + Program.RootDir + " · 共 " + items.Count + " 个自研补丁，已安装 " + installedCount + " 个" + (hd ? "（当前为高清客户端）" : "") + "。";
		}
		UpdateDetail();
	}

	private void UpdateDetail()
	{
		if (listView.SelectedItems.Count == 0 || !(listView.SelectedItems[0].Tag is PatchItem))
		{
			detailLabel.Text = "列表仅展示官网发布的自研补丁（与官网 patches-manifest.json 同步）；第三方插件包或高清包 MPQ 不在此列出。点任意一项查看详情。";
			return;
		}
		PatchItem p = (PatchItem)listView.SelectedItems[0].Tag;
		RowState st = GetRowState(p);
		string stateInfo = st == RowState.Installed ? "已安装" : (st == RowState.UpdateAvailable ? "有更新（本地版本与官网最新不一致，点「安装 / 更新选中补丁」即可更新）" : (st == RowState.HdIncompatible ? "高清端不兼容（为避免游戏 #132 崩溃已阻止安装）" : "未安装"));
		string desc = st == RowState.HdIncompatible ? "兼容性提示：当前为 Project Reforged 高清客户端，安装此文件会导致游戏报 ERROR #132 崩溃，已为你保护性拦截；普通 3.3.5a 客户端可正常使用。" : p.Description;
		detailLabel.Text = string.Format("【{0}】 {1} · 版本 {2} · 状态：{3} · 安装位置：Data\\zhCN\\{4}\r\n{5}", p.Name, p.FileName, p.Version, stateInfo, p.FileName, desc);
	}

	public void RefreshCardStates()
	{
		if (IsDisposed) return;
		RefreshList();
	}

	public void InitialBackgroundLoad()
	{
		RefreshFromServer(false);
	}

	public void RefreshFromServer(bool manual)
	{
		if (busy) return;
		busy = true;
		SetButtonsEnabled(false);
		if (manual) ShowProgress("正在从官网获取最新自研补丁清单…", -1);
		ThreadPool.QueueUserWorkItem(delegate
		{
			bool remote;
			string err;
			List<PatchItem> fetched = PatchCatalog.FetchLatest(out remote, out err);
			// 后台顺带校验已安装文件 SHA256（带缓存）
			Dictionary<string, bool> shaMap = new Dictionary<string, bool>();
			foreach (PatchItem p in fetched)
			{
				string target = PatchInstaller.GetTargetPath(p);
				if (File.Exists(target))
				{
					try { shaMap[p.Id] = PatchInstaller.VerifyInstalledSha(p); } catch { }
				}
			}
			busy = false;
			UiInvoke(delegate
			{
				items = fetched;
				lock (shaStateCache)
				{
					shaStateCache.Clear();
					foreach (KeyValuePair<string, bool> kv in shaMap) shaStateCache[kv.Key] = kv.Value;
				}
				RefreshList();
				HideProgress();
				SetButtonsEnabled(true);
				EmitStatus(remote ? "自研补丁清单已同步（共 " + items.Count + " 款），与官网发布一致。" : "在线清单暂不可用，当前使用本地缓存列表（不影响手动安装）。");
				if (manual && !remote) ShowStatusOnly("未能连接官网在线清单，已显示本地缓存列表。", true);
				EmitCatalogChanged();
			});
		});
	}

	private void ShowStatusOnly(string text, bool warn)
	{
		statusLabel.Text = text;
		statusLabel.ForeColor = warn ? ColAmber : ColMuted;
	}

	private void InstallSelected()
	{
		if (busy) return;
		if (listView.SelectedItems.Count == 0 || !(listView.SelectedItems[0].Tag is PatchItem))
		{
			ShowStatusOnly("请先在列表中选中一个自研补丁再安装。", true);
			return;
		}
		PatchItem p = (PatchItem)listView.SelectedItems[0].Tag;
		if (PatchInstaller.IsIncompatibleWithHdClient(p))
		{
			ShowHdBlockedNotice(new List<PatchItem> { p });
			return;
		}
		RunInstallBatch(new List<PatchItem> { p });
	}

	private void InstallAll()
	{
		if (busy || items.Count == 0) return;
		List<PatchItem> targets = new List<PatchItem>();
		List<PatchItem> skippedHd = new List<PatchItem>();
		foreach (PatchItem p in items)
		{
			RowState st = GetRowState(p);
			if (st == RowState.HdIncompatible) { skippedHd.Add(p); continue; }
			if (st == RowState.NotInstalled || st == RowState.UpdateAvailable) targets.Add(p);
		}
		if (targets.Count == 0)
		{
			if (skippedHd.Count > 0)
			{
				ShowHdBlockedNotice(skippedHd);
				return;
			}
			ShowStatusOnly("所有自研补丁均已安装且为最新版本，无需重复下载。", false);
			statusLabel.ForeColor = ColGreen;
			return;
		}
		RunInstallBatch(targets);
	}

	private void ShowHdBlockedNotice(List<PatchItem> list)
	{
		string names = string.Join("、", list.ConvertAll(delegate(PatchItem x) { return "「" + x.Name + "」"; }).ToArray());
		string msg = names + " 与 Project Reforged 高清客户端内置的高清补丁存在冲突。\r\n\r\n"
			+ "实测装入当前高清客户端后，启动游戏会报 ERROR #132 崩溃（移出该文件后恢复正常）。因此启动器已在高清客户端启用保护，不会写入该文件。\r\n\r\n"
			+ "如需使用此自研补丁：在首页「客户端目录」切换到普通 3.3.5a 客户端，即可一键安装使用。";
		ShowStatusOnly("当前为高清客户端，与补丁文件存在冲突（会致游戏报错 #132），已保护性阻止安装；切换到普通 3.3.5a 客户端可正常安装。", true);
		MessageBox.Show(this, msg, "高清客户端暂不兼容此补丁", MessageBoxButtons.OK, MessageBoxIcon.Information);
	}

	private void RunInstallBatch(List<PatchItem> targets)
	{
		if (targets == null || targets.Count == 0 || busy) return;
		if (Program.IsWowRunning())
		{
			MessageBox.Show(this, "游戏 Wow.exe 正在运行。请先退出游戏，再安装或更新补丁。", "补丁中心", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		busy = true;
		SetButtonsEnabled(false);
		ThreadPool.QueueUserWorkItem(delegate
		{
			int ok = 0;
			List<string> failed = new List<string>();
			for (int i = 0; i < targets.Count; i++)
			{
				PatchItem p = targets[i];
				int idx = i;
				string err;
				bool done = PatchInstaller.EnsureInstalled(p, delegate(string stage, int pct)
				{
					UiInvoke(delegate { ShowProgress("[" + (idx + 1) + "/" + targets.Count + "] " + p.Name + "：" + stage, pct); });
				}, out err);
				if (done) ok++;
				else failed.Add(p.Name + "（" + err + "）");
			}
			busy = false;
			UiInvoke(delegate
			{
				lock (shaStateCache) { shaStateCache.Clear(); }
				RefreshList();
				HideProgress();
				SetButtonsEnabled(true);
				if (failed.Count == 0)
				{
					ShowStatusOnly("已完成 " + ok + " 个自研补丁的安装/校验，并已清理缓存，进入游戏即可生效。", false);
					statusLabel.ForeColor = ColGreen;
					EmitStatus("自研补丁已安装/更新完成（" + ok + " 个），已自动清缓存。");
				}
				else
				{
					string msg = "有 " + failed.Count + " 个补丁未能安装完成：" + string.Join("；", failed.ToArray());
					ShowStatusOnly("部分安装未完成：" + failed[0].Split('（')[0] + "（详见弹窗说明）", true);
					EmitStatus("补丁安装未完成，请查看提示。", true);
					MessageBox.Show(this, string.Join("\r\n\r\n", failed.ToArray()), "补丁安装结果", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				}
				EmitCatalogChanged();
			});
		});
	}

	private void DeleteSelected()
	{
		if (busy) return;
		if (listView.SelectedItems.Count == 0 || !(listView.SelectedItems[0].Tag is PatchItem))
		{
			ShowStatusOnly("请先在列表中选中要删除的自研补丁。", true);
			return;
		}
		PatchItem p = (PatchItem)listView.SelectedItems[0].Tag;
		string target = PatchInstaller.GetTargetPath(p);
		bool existsLocal = File.Exists(target);
		if (!existsLocal)
		{
			// 本地未安装但残留有历史备份或 .part 时也允许清理
			if (!File.Exists(PatchInstaller.GetBackupPath(p)) && !File.Exists(target + ".part"))
			{
				ShowStatusOnly("「" + p.Name + "」当前未安装，无需删除。", false);
				return;
			}
		}
		if (MessageBox.Show(this, "确定删除补丁「" + p.Name + "」（" + p.FileName + "）吗？\r\n\r\n将直接从本地 Data\\zhCN 删除该补丁文件（不做备份保留），删除后需要时可随时点「安装 / 更新选中补丁」重新下载。", "删除自研补丁", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
		{
			return;
		}
		string err;
		if (PatchInstaller.DeleteFiles(p, out err))
		{
			lock (shaStateCache) { shaStateCache.Remove(p.Id); }
			RefreshList();
			ShowStatusOnly("已删除自研补丁文件：" + p.FileName + "（已清理缓存）。", false);
			statusLabel.ForeColor = ColGreen;
			EmitStatus("已删除自研补丁：" + p.FileName);
			EmitCatalogChanged();
		}
		else
		{
			ShowStatusOnly("删除未完成：" + err, true);
			MessageBox.Show(this, "删除失败：\r\n" + err, "补丁中心", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
	}

	private void SetButtonsEnabled(bool enabled)
	{
		btnInstall.Enabled = enabled;
		btnInstallAll.Enabled = enabled;
		btnDelete.Enabled = enabled;
		btnRefresh.Enabled = enabled;
	}

	private void ShowProgress(string text, int pct)
	{
		if (progressBar != null) { progressBar.Visible = true; progressBar.Value = pct; }
		if (statusLabel != null) { statusLabel.Text = text; statusLabel.ForeColor = ColText; }
		EmitProgress(text, pct);
	}

	private void HideProgress()
	{
		if (progressBar != null) progressBar.Visible = false;
		EmitProgress("", -1);
	}

	private void UiInvoke(MethodInvoker action)
	{
		try
		{
			if (IsDisposed || !IsHandleCreated) return;
			if (InvokeRequired) BeginInvoke(action); else action();
		}
		catch { }
	}

	private void EmitStatus(string text)
	{
		Action<string> h = StatusMessage;
		if (h != null) try { h(text); } catch { }
	}

	private void EmitStatus(string text, bool muted)
	{
		EmitStatus(text);
	}

	private void EmitProgress(string text, int pct)
	{
		Action<string, int> h = ProgressMessage;
		if (h != null) try { h(text, pct); } catch { }
	}

	private void EmitCatalogChanged()
	{
		Action h = CatalogChanged;
		if (h != null) try { h(); } catch { }
	}
}
