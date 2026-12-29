using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// 云端同步：WTF + Fonts 根目录字体 + 自定义插件打包上传 R2 私有桶，
// 清单插件只记 key/rev，恢复时按清单重新下载。账号为 wow.0910.men 游戏账号，
// 密码不落盘；token 可选 DPAPI（CurrentUser）加密记住登录，服务端 30 天有效。
// 打包与恢复均按扩展名白名单过滤（与服务端校验一致），可执行/脚本文件一律跳过并报告。
// 断点续传：>10MB 走 R2 分片上传（8MiB/片），会话状态落盘 sync-upload-state.json，
// 中断后同哈希包只补缺片；下载带 Range 续传。打包为确定性（条目时间=文件修改时间），
// 配置未变时重打包哈希一致，续传比对才成立。
internal static class SyncManager
{
	public const string ApiBase = "https://wow.0910.men/api/v1/sync";

	public class SyncVersion
	{
		public string Key;
		public long Ts;
		public string Device;
		public string DeviceId;
		public string DeviceName;
		public string Resolution;
		public long Size;
		public string Sha256;
	}

	// ---------- 分设备备份：稳定 deviceId + 可改设备名 + 分辨率 ----------
	// deviceId 存 launcher.ini 首次生成后不变，服务端按账号+deviceId 分槽保留；
	// 设备名默认计算机名、用户可改（如「家里台式」），改名只影响新上传，旧版保留旧名。
	public static string GetDeviceId()
	{
		string id = Program.ReadIni("sync_device_id", "");
		if (!System.Text.RegularExpressions.Regex.IsMatch(id ?? "", "^[A-Za-z0-9_-]{8,64}$"))
		{
			id = Guid.NewGuid().ToString("N");
			Program.WriteIni("sync_device_id", id);
		}
		return id;
	}

	public static bool ValidateDeviceName(string name, out string error)
	{
		error = null;
		name = (name ?? "").Trim();
		if (name.Length == 0) { error = "设备名不能为空。"; return false; }
		if (name.Length > 32) { error = "设备名最多 32 个字。"; return false; }
		foreach (char c in name)
		{
			if (c < 0x20 || c == 0x7f || c == '<' || c == '>' || c == '"'
				|| c == '\'' || c == '`' || c == '=')
			{
				error = "设备名不能含特殊符号。";
				return false;
			}
		}
		return true;
	}

	public static string GetDeviceName()
	{
		string name = Program.ReadIni("sync_device_name", "");
		string error;
		if (!ValidateDeviceName(name, out error))
		{
			name = Environment.MachineName;
			if (!ValidateDeviceName(name, out error)) name = "本机电脑";
		}
		return name.Trim();
	}

	public static bool SaveDeviceName(string name, out string error)
	{
		if (!ValidateDeviceName(name, out error)) return false;
		Program.WriteIni("sync_device_name", name.Trim());
		return true;
	}

	// 游戏实际分辨率：优先 Config.wtf 的 gxResolution，取不到用主显示器。
	public static string GetResolution()
	{
		try
		{
			string cfg = Path.Combine(Program.RootDir, "WTF", "Config.wtf");
			if (File.Exists(cfg))
			{
				string text = File.ReadAllText(cfg);
				Match m = Regex.Match(text, @"gxResolution""?\s+""?(\d{3,5})x(\d{3,5})",
					RegexOptions.IgnoreCase);
				if (m.Success) return m.Groups[1].Value + "x" + m.Groups[2].Value;
			}
		}
		catch { }
		try
		{
			System.Drawing.Rectangle b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
			if (b.Width > 0 && b.Height > 0) return b.Width + "x" + b.Height;
		}
		catch { }
		return "";
	}

	private static string DeviceJsonFields()
	{
		return ",\"device\":\"" + JsonEscape(GetDeviceName())
			+ "\",\"device_id\":\"" + JsonEscape(GetDeviceId())
			+ "\",\"device_name\":\"" + JsonEscape(GetDeviceName())
			+ "\",\"resolution\":\"" + JsonEscape(GetResolution()) + "\"";
	}

	public class PackageInfo
	{
		public List<string> WtfFiles = new List<string>();
		public List<string> FontFiles = new List<string>();
		public List<string> CustomAddonFolders = new List<string>();
		public List<AddonManager.AddonItem> KnownAddons = new List<AddonManager.AddonItem>();
		public List<string> SkippedFiles = new List<string>();
		public long TotalBytes;
		public int FileCount;
	}

	// ---- 文件类型白名单（与服务端 api/app.py 校验保持一致） ----
	private static readonly HashSet<string> WtfExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{ ".wtf", ".lua", ".txt", ".md", ".old", ".bak" };
	private static readonly HashSet<string> FontExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{ ".ttf", ".otf" };
	private static readonly HashSet<string> AddonExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{ ".lua", ".toc", ".xml", ".txt", ".md", ".textile", ".blp", ".tga", ".dds",
		  ".png", ".jpg", ".jpeg", ".gif", ".mp3", ".wav", ".ogg", ".ttf", ".otf",
		  ".html", ".css", ".json", ".csv" };

	// entryName 用 / 分隔。只允许 sync-manifest.json、WTF/、Fonts/ 根目录、Interface/AddOns/<插件>/。
	public static bool IsAllowedEntry(string entryName)
	{
		if (string.IsNullOrEmpty(entryName)) return false;
		string raw = entryName.Replace('\\', '/');
		if (raw.StartsWith("/") || raw.IndexOf(':') >= 0) return false;
		if (raw == "sync-manifest.json") return true;
		string[] parts = raw.Split('/');
		foreach (string part in parts)
		{
			if (part.Length == 0 || part == "." || part == "..") return false;
		}
		string ext = Path.GetExtension(parts[parts.Length - 1]);
		if (string.IsNullOrEmpty(ext)) return false;
		if (string.Equals(parts[0], "WTF", StringComparison.OrdinalIgnoreCase) && parts.Length >= 2)
			return WtfExts.Contains(ext);
		if (string.Equals(parts[0], "Fonts", StringComparison.OrdinalIgnoreCase) && parts.Length == 2)
			return FontExts.Contains(ext);
		if (parts.Length >= 4
			&& string.Equals(parts[0], "Interface", StringComparison.OrdinalIgnoreCase)
			&& string.Equals(parts[1], "AddOns", StringComparison.OrdinalIgnoreCase))
			return AddonExts.Contains(ext);
		return false;
	}

	public static string SkippedSummary(List<string> skipped)
	{
		if (skipped == null || skipped.Count == 0) return "";
		Dictionary<string, int> byExt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (string f in skipped)
		{
			string ext = Path.GetExtension(f);
			if (string.IsNullOrEmpty(ext)) ext = "无扩展名";
			int n;
			byExt.TryGetValue(ext, out n);
			byExt[ext] = n + 1;
		}
		List<string> parts = new List<string>();
		foreach (KeyValuePair<string, int> kv in byExt)
			parts.Add(kv.Key + "×" + kv.Value);
		return string.Format("已跳过 {0} 个不允许同步的文件（{1}）", skipped.Count, string.Join("、", parts.ToArray()));
	}

	public delegate void ProgressHandler(int percent, string text);

	// ---------- HTTP / JSON 基础 ----------
	private static string JsonEscape(string s)
	{
		if (s == null) return "";
		StringBuilder sb = new StringBuilder();
		foreach (char c in s)
		{
			if (c == '"') sb.Append("\\\"");
			else if (c == '\\') sb.Append("\\\\");
			else if (c < 0x20) sb.Append(string.Format("\\u{0:x4}", (int)c));
			else sb.Append(c);
		}
		return sb.ToString();
	}

	private static string MatchString(string text, string field)
	{
		Match m = Regex.Match(text ?? "", "\"" + Regex.Escape(field) + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
		return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
	}

	private static long MatchLong(string text, string field)
	{
		Match m = Regex.Match(text ?? "", "\"" + Regex.Escape(field) + "\"\\s*:\\s*(\\d+)");
		long v;
		return (m.Success && long.TryParse(m.Groups[1].Value, out v)) ? v : 0L;
	}

	private static bool MatchOk(string text)
	{
		return Regex.IsMatch(text ?? "", "\"ok\"\\s*:\\s*true");
	}

	private static string ApiError(string text, string fallback)
	{
		string msg = MatchString(text, "message");
		return string.IsNullOrEmpty(msg) ? fallback : msg;
	}

	public static bool LastErrorWasUnauthorized;
	public static int LastApiStatusCode;

	// 返回响应文本；失败返回 null 并填 error。
	private static string ApiCall(string method, string path, string jsonBody, string token, out string error)
	{
		error = null;
		LastErrorWasUnauthorized = false;
		LastApiStatusCode = 0;
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiBase + path);
			req.Method = method;
			req.Timeout = 30000;
			req.ReadWriteTimeout = 30000;
			req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
			if (!string.IsNullOrEmpty(token))
			{
				req.Headers["Authorization"] = "Bearer " + token;
			}
			if (jsonBody != null)
			{
				byte[] data = Encoding.UTF8.GetBytes(jsonBody);
				req.ContentType = "application/json";
				req.ContentLength = data.Length;
				using (Stream s = req.GetRequestStream())
				{
					s.Write(data, 0, data.Length);
				}
			}
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
			{
				string text = sr.ReadToEnd();
				if (!MatchOk(text))
				{
					error = ApiError(text, "服务器返回异常");
					return null;
				}
				return text;
			}
		}
		catch (WebException wex)
		{
			try
			{
				if (wex.Response != null)
				{
					LastApiStatusCode = (int)((HttpWebResponse)wex.Response).StatusCode;
					if (LastApiStatusCode == 401)
						LastErrorWasUnauthorized = true;
					using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
					{
						error = ApiError(sr.ReadToEnd(), "请求失败");
						return null;
					}
				}
			}
			catch
			{
			}
			error = "网络请求失败：" + wex.Message;
			return null;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	public static bool Login(string username, string password, out string token, out string account, out long expiresIn, out string error)
	{
		token = null;
		account = null;
		expiresIn = 0;
		string body = "{\"username\":\"" + JsonEscape(username) + "\",\"password\":\"" + JsonEscape(password) + "\"}";
		string text = ApiCall("POST", "/login", body, null, out error);
		if (text == null) return false;
		token = MatchString(text, "token");
		account = MatchString(text, "username");
		expiresIn = MatchLong(text, "expires_in");
		if (string.IsNullOrEmpty(token))
		{
			error = "登录响应异常";
			return false;
		}
		return true;
	}

	// ---------- 记住登录（DPAPI CurrentUser 加密，密码不落盘） ----------
	private static string SavedLoginPath
	{
		get { return Path.Combine(Program.RootDir, "sync-login.dat"); }
	}

	public static void SaveLogin(string account, string token, long expiresInSeconds)
	{
		try
		{
			long exp = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds
				+ (expiresInSeconds > 0 ? expiresInSeconds : 30L * 86400);
			string plain = account + "\n" + exp + "\n" + token;
			byte[] data = ProtectedData.Protect(
				Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
			File.WriteAllBytes(SavedLoginPath, data);
		}
		catch
		{
			// DPAPI 不可用时优雅降级：仅内存登录，不崩溃
		}
	}

	public static bool LoadSavedLogin(out string account, out string token)
	{
		account = null;
		token = null;
		try
		{
			if (!File.Exists(SavedLoginPath)) return false;
			byte[] data = ProtectedData.Unprotect(
				File.ReadAllBytes(SavedLoginPath), null, DataProtectionScope.CurrentUser);
			string[] lines = Encoding.UTF8.GetString(data).Split('\n');
			if (lines.Length != 3) { ClearSavedLogin(); return false; }
			long exp;
			long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
			if (!long.TryParse(lines[1], out exp) || exp <= now || string.IsNullOrEmpty(lines[2]))
			{
				ClearSavedLogin();
				return false;
			}
			account = lines[0];
			token = lines[2];
			return true;
		}
		catch
		{
			ClearSavedLogin();
			return false;
		}
	}

	public static void ClearSavedLogin()
	{
		try { File.Delete(SavedLoginPath); } catch { }
	}

	public static List<SyncVersion> ListVersions(string token, out string error)
	{
		List<SyncVersion> list = new List<SyncVersion>();
		string text = ApiCall("GET", "/list", null, token, out error);
		if (text == null) return list;
		int idx = text.IndexOf("\"versions\"", StringComparison.Ordinal);
		string body = idx >= 0 ? text.Substring(idx) : text;
		foreach (Match m in Regex.Matches(body, "\\{([^}]*)\\}", RegexOptions.Singleline))
		{
			string obj = m.Groups[1].Value;
			string key = MatchString(obj, "key");
			if (string.IsNullOrEmpty(key)) continue;
			list.Add(new SyncVersion
			{
				Key = key,
				Ts = MatchLong(obj, "ts"),
				Device = MatchString(obj, "device"),
				DeviceId = MatchString(obj, "device_id"),
				DeviceName = MatchString(obj, "device_name"),
				Resolution = MatchString(obj, "resolution"),
				Size = MatchLong(obj, "size"),
				Sha256 = MatchString(obj, "sha256")
			});
		}
		return list;
	}

	// ---------- 本机收集 ----------
	public static PackageInfo Collect(AddonManager.AddonManifest manifest)
	{
		PackageInfo info = new PackageInfo();
		string root = Program.RootDir;

		string wtfDir = Path.Combine(root, "WTF");
		if (Directory.Exists(wtfDir))
		{
			foreach (string f in Directory.GetFiles(wtfDir, "*", SearchOption.AllDirectories))
			{
				string rel = f.Substring(root.Length).Replace('\\', '/');
				if (!IsAllowedEntry(rel)) { info.SkippedFiles.Add(rel); continue; }
				info.WtfFiles.Add(f);
				info.TotalBytes += new FileInfo(f).Length;
			}
		}

		// Fonts 根目录已应用字体（不含 _recommended / _orig_backup 子目录）
		string fontsDir = Program.GameFontsDir;
		if (Directory.Exists(fontsDir))
		{
			foreach (string f in Directory.GetFiles(fontsDir, "*", SearchOption.TopDirectoryOnly))
			{
				string rel = "Fonts/" + Path.GetFileName(f);
				if (!IsAllowedEntry(rel)) { info.SkippedFiles.Add(rel); continue; }
				info.FontFiles.Add(f);
				info.TotalBytes += new FileInfo(f).Length;
			}
		}

		HashSet<string> knownFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (manifest != null)
		{
			foreach (AddonManager.AddonItem a in manifest.Addons)
			{
				if (a.Folders == null) continue;
				foreach (string folder in a.Folders)
				{
					if (!string.IsNullOrWhiteSpace(folder)) knownFolders.Add(folder.Trim());
				}
				if (AddonManager.IsInstalled(a)) info.KnownAddons.Add(a);
			}
		}

		string addOnsDir = AddonManager.GetAddOnsDir();
		if (Directory.Exists(addOnsDir))
		{
			foreach (string dir in Directory.GetDirectories(addOnsDir))
			{
				string name = Path.GetFileName(dir);
				if (knownFolders.Contains(name)) continue;
				int allowedHere = 0;
				foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
				{
					string rel = f.Substring(root.Length).Replace('\\', '/');
					if (!IsAllowedEntry(rel)) { info.SkippedFiles.Add(rel); continue; }
					allowedHere++;
					info.TotalBytes += new FileInfo(f).Length;
					info.FileCount++;
				}
				if (allowedHere > 0) info.CustomAddonFolders.Add(name);
			}
		}
		info.FileCount += info.WtfFiles.Count + info.FontFiles.Count;
		return info;
	}

	public static string Describe(PackageInfo info)
	{
		string skipped = SkippedSummary(info.SkippedFiles);
		return string.Format(
			"WTF 配置 {0} 个文件 · 字体 {1} 个 · 清单插件 {2} 个（恢复时按清单重下）· 自定义插件 {3} 个（{4}）· 原始大小约 {5}",
			info.WtfFiles.Count,
			info.FontFiles.Count,
			info.KnownAddons.Count,
			info.CustomAddonFolders.Count,
			info.CustomAddonFolders.Count == 0 ? "无" : string.Join("、", info.CustomAddonFolders.ToArray()),
			FormatBytes(info.TotalBytes))
			+ (skipped.Length == 0 ? "" : "。" + skipped);
	}

	public static string FormatBytes(long bytes)
	{
		if (bytes < 1024) return bytes + " B";
		if (bytes < 1024 * 1024) return string.Format("{0:0.0} KB", bytes / 1024.0);
		return string.Format("{0:0.0} MB", bytes / 1024.0 / 1024.0);
	}

	private static DateTimeOffset EntryTime(string filePath)
	{
		DateTime t = File.GetLastWriteTimeUtc(filePath);
		if (t < new DateTime(1980, 1, 2)) t = new DateTime(1980, 1, 2);
		return new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc));
	}

	private static void AddFile(ZipArchive archive, string filePath, string entryName)
	{
		ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
		entry.LastWriteTime = EntryTime(filePath);
		using (Stream es = entry.Open())
		using (FileStream fs = File.OpenRead(filePath))
		{
			fs.CopyTo(es);
		}
	}

	public static void BuildPackage(string zipPath, PackageInfo info, string account)
	{
		string root = Program.RootDir;
		if (File.Exists(zipPath)) File.Delete(zipPath);
		// 确定性打包：排序固定、条目时间取文件修改时间、manifest 时间取最新文件时间，
		// 配置未变时重打包得到相同哈希，断点续传才能识别同一包。
		info.WtfFiles.Sort(StringComparer.OrdinalIgnoreCase);
		info.FontFiles.Sort(StringComparer.OrdinalIgnoreCase);
		info.CustomAddonFolders.Sort(StringComparer.OrdinalIgnoreCase);
		long newest = 0;
		foreach (string f in info.WtfFiles)
		{
			long t = (long)(File.GetLastWriteTimeUtc(f) - new DateTime(1970, 1, 1)).TotalSeconds;
			if (t > newest) newest = t;
		}
		foreach (string f in info.FontFiles)
		{
			long t = (long)(File.GetLastWriteTimeUtc(f) - new DateTime(1970, 1, 1)).TotalSeconds;
			if (t > newest) newest = t;
		}
		using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
		{
			foreach (string f in info.WtfFiles)
			{
				string rel = f.Substring(root.Length).Replace('\\', '/');
				if (IsAllowedEntry(rel)) AddFile(archive, f, rel);
			}
			foreach (string f in info.FontFiles)
			{
				string rel = "Fonts/" + Path.GetFileName(f);
				if (IsAllowedEntry(rel)) AddFile(archive, f, rel);
			}
			string addOnsDir = AddonManager.GetAddOnsDir();
			foreach (string folder in info.CustomAddonFolders)
			{
				string dir = Path.Combine(addOnsDir, folder);
				string[] addonFiles = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
				Array.Sort(addonFiles, StringComparer.OrdinalIgnoreCase);
				foreach (string f in addonFiles)
				{
					string rel = f.Substring(root.Length).Replace('\\', '/');
					if (IsAllowedEntry(rel)) AddFile(archive, f, rel);
				}
			}

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"account\":\"").Append(JsonEscape(account)).Append("\",");
			sb.Append("\"device\":\"").Append(JsonEscape(GetDeviceName())).Append("\",");
			sb.Append("\"device_id\":\"").Append(JsonEscape(GetDeviceId())).Append("\",");
			sb.Append("\"device_name\":\"").Append(JsonEscape(GetDeviceName())).Append("\",");
			sb.Append("\"resolution\":\"").Append(JsonEscape(GetResolution())).Append("\",");
			sb.Append("\"created_at\":").Append(newest).Append(",");
			sb.Append("\"launcher_version\":\"").Append(Program.AppVersion).Append("\",");
			sb.Append("\"known_addons\":[");
			for (int i = 0; i < info.KnownAddons.Count; i++)
			{
				AddonManager.AddonItem a = info.KnownAddons[i];
				int localRev = AddonManager.GetLocalRev(a);
				if (i > 0) sb.Append(",");
				sb.Append("{\"key\":\"").Append(JsonEscape(a.Key)).Append("\",\"rev\":")
					.Append(localRev >= 0 ? localRev : a.Rev).Append("}");
			}
			sb.Append("],\"custom_addons\":[");
			for (int i = 0; i < info.CustomAddonFolders.Count; i++)
			{
				if (i > 0) sb.Append(",");
				sb.Append("\"").Append(JsonEscape(info.CustomAddonFolders[i])).Append("\"");
			}
			sb.Append("],\"fonts\":[");
			for (int i = 0; i < info.FontFiles.Count; i++)
			{
				if (i > 0) sb.Append(",");
				sb.Append("\"").Append(JsonEscape(Path.GetFileName(info.FontFiles[i]))).Append("\"");
			}
			sb.Append("]}");
			ZipArchiveEntry manifestEntry = archive.CreateEntry("sync-manifest.json", CompressionLevel.Optimal);
			manifestEntry.LastWriteTime = newest > 0
				? new DateTimeOffset(new DateTime(1970, 1, 1).AddSeconds(newest))
				: new DateTimeOffset(new DateTime(1980, 1, 2));
			using (Stream es = manifestEntry.Open())
			{
				byte[] data = Encoding.UTF8.GetBytes(sb.ToString());
				es.Write(data, 0, data.Length);
			}
		}
	}

	public static string Sha256OfFile(string path)
	{
		using (FileStream fs = File.OpenRead(path))
		using (SHA256 sha = SHA256.Create())
		{
			byte[] hash = sha.ComputeHash(fs);
			StringBuilder sb = new StringBuilder(hash.Length * 2);
			foreach (byte b in hash) sb.Append(b.ToString("x2"));
			return sb.ToString();
		}
	}

	// ---------- 上传 / 下载（断点续传） ----------
	public const long MultipartThreshold = 10L * 1024 * 1024;
	public const long PartSize = 8L * 1024 * 1024;

	public static string PendingUploadZipPath
	{
		get { return Path.Combine(Program.RootDir, "sync-upload-pending.zip"); }
	}

	private static string UploadStatePath
	{
		get { return Path.Combine(Program.RootDir, "sync-upload-state.json"); }
	}

	public static string RestoreTempPath(SyncVersion version)
	{
		string tag = version != null && version.Sha256 != null && version.Sha256.Length >= 12
			? version.Sha256.Substring(0, 12) : "unknown";
		return Path.Combine(Path.GetTempPath(), "wow_sync_restore_" + tag + ".zip");
	}

	private class UploadState
	{
		public string Account;
		public string Key;
		public string UploadId;
		public long Size;
		public string Sha256;
		public long PartSize;
		public Dictionary<int, string> Parts = new Dictionary<int, string>();
	}

	private static void SaveUploadState(UploadState st)
	{
		try
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("{\"account\":\"").Append(JsonEscape(st.Account)).Append("\",");
			sb.Append("\"key\":\"").Append(JsonEscape(st.Key)).Append("\",");
			sb.Append("\"upload_id\":\"").Append(JsonEscape(st.UploadId)).Append("\",");
			sb.Append("\"size\":").Append(st.Size).Append(",");
			sb.Append("\"sha256\":\"").Append(JsonEscape(st.Sha256)).Append("\",");
			sb.Append("\"part_size\":").Append(st.PartSize).Append(",");
			sb.Append("\"parts\":{");
			List<int> numbers = new List<int>(st.Parts.Keys);
			numbers.Sort();
			for (int i = 0; i < numbers.Count; i++)
			{
				if (i > 0) sb.Append(",");
				sb.Append("\"").Append(numbers[i]).Append("\":\"")
					.Append(JsonEscape(st.Parts[numbers[i]])).Append("\"");
			}
			sb.Append("}}");
			File.WriteAllText(UploadStatePath, sb.ToString(), Encoding.UTF8);
		}
		catch
		{
		}
	}

	private static UploadState LoadUploadState()
	{
		try
		{
			if (!File.Exists(UploadStatePath)) return null;
			string text = File.ReadAllText(UploadStatePath, Encoding.UTF8);
			UploadState st = new UploadState
			{
				Account = MatchString(text, "account"),
				Key = MatchString(text, "key"),
				UploadId = MatchString(text, "upload_id"),
				Size = MatchLong(text, "size"),
				Sha256 = MatchString(text, "sha256"),
				PartSize = MatchLong(text, "part_size")
			};
			int idx = text.IndexOf("\"parts\"", StringComparison.Ordinal);
			if (idx >= 0)
			{
				foreach (Match m in Regex.Matches(text.Substring(idx),
					"\"(\\d+)\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\""))
				{
					int number;
					if (int.TryParse(m.Groups[1].Value, out number))
						st.Parts[number] = Regex.Unescape(m.Groups[2].Value);
				}
			}
			if (string.IsNullOrEmpty(st.Key) || string.IsNullOrEmpty(st.UploadId)
				|| st.Size <= 0 || st.PartSize <= 0 || string.IsNullOrEmpty(st.Sha256))
				return null;
			return st;
		}
		catch
		{
			return null;
		}
	}

	private static void ClearUploadState()
	{
		try { File.Delete(UploadStatePath); } catch { }
	}

	public static bool HasPendingUpload()
	{
		return LoadUploadState() != null;
	}

	// 放弃未完成的分片上传：通知服务端 abort，清本地状态与临时包。
	public static void AbandonPendingUpload(string token)
	{
		UploadState st = LoadUploadState();
		if (st != null && !string.IsNullOrEmpty(token))
		{
			string err;
			string body = "{\"key\":\"" + JsonEscape(st.Key) + "\",\"upload_id\":\""
				+ JsonEscape(st.UploadId) + "\"}";
			ApiCall("POST", "/multipart/abort", body, token, out err);
		}
		ClearUploadState();
		try { File.Delete(PendingUploadZipPath); } catch { }
	}

	private static volatile bool cancelRequested;
	private static HttpWebRequest activeRequest;

	public static void RequestCancelUpload()
	{
		cancelRequested = true;
		try
		{
			HttpWebRequest req = activeRequest;
			if (req != null) req.Abort();
		}
		catch
		{
		}
	}

	public static bool LastUploadCancelled;

	private static void SleepBackoff(int attempt)
	{
		int[] delays = { 2000, 5000, 10000 };
		int ms = delays[Math.Min(attempt, delays.Length - 1)];
		for (int waited = 0; waited < ms && !cancelRequested; waited += 200)
			System.Threading.Thread.Sleep(200);
	}

	public static bool Upload(string token, string account, string zipPath, ProgressHandler progress, out string error)
	{
		error = null;
		LastUploadCancelled = false;
		cancelRequested = false;
		long size = new FileInfo(zipPath).Length;
		string sha = Sha256OfFile(zipPath);
		if (size <= MultipartThreshold)
		{
			// 小包保留单 PUT；有旧分片会话（配置已变小）先放弃
			if (LoadUploadState() != null) AbandonPendingUpload(token);
			return UploadSingle(token, zipPath, size, sha, progress, out error);
		}
		return UploadMultipart(token, account, zipPath, size, sha, progress, out error);
	}

	private static bool UploadSingle(string token, string zipPath, long size, string sha,
		ProgressHandler progress, out string error)
	{
		error = null;
		for (int attempt = 0; attempt < 3; attempt++)
		{
			if (cancelRequested)
			{
				LastUploadCancelled = true;
				error = "已取消上传";
				return false;
			}
			string body = "{\"size\":" + size + ",\"sha256\":\"" + sha + "\""
				+ DeviceJsonFields() + "}";
			string text = ApiCall("POST", "/upload-url", body, token, out error);
			if (text == null)
			{
				if (LastErrorWasUnauthorized || LastApiStatusCode >= 400) return false;
				SleepBackoff(attempt);
				continue;
			}
			string key = MatchString(text, "key");
			string url = MatchString(text, "upload_url");
			if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(url))
			{
				error = "服务器未返回上传地址";
				return false;
			}
			try
			{
				PutFileRange(url, zipPath, 0, size, "application/zip", delegate(long sent)
				{
					if (progress != null && size > 0)
						progress((int)(sent * 100 / size),
							string.Format("上传中 {0} / {1}", FormatBytes(sent), FormatBytes(size)));
				});
			}
			catch (Exception ex)
			{
				if (cancelRequested)
				{
					LastUploadCancelled = true;
					error = "已取消上传";
					return false;
				}
				error = "上传失败：" + ex.Message;
				if (attempt < 2) { SleepBackoff(attempt); continue; }
				return false;
			}
			string completeBody = "{\"key\":\"" + JsonEscape(key) + "\"}";
			text = ApiCall("POST", "/complete", completeBody, token, out error);
			return text != null;
		}
		return false;
	}

	// PUT 文件的一段，返回响应 ETag（无则空串）。
	private static string PutFileRange(string url, string path, long offset, long length,
		string contentType, Action<long> onSent)
	{
		ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
		req.Method = "PUT";
		req.Timeout = 600000;
		req.ReadWriteTimeout = 600000;
		req.AllowWriteStreamBuffering = false;
		if (!string.IsNullOrEmpty(contentType)) req.ContentType = contentType;
		req.ContentLength = length;
		activeRequest = req;
		try
		{
			using (Stream rs = req.GetRequestStream())
			using (FileStream fs = File.OpenRead(path))
			{
				fs.Seek(offset, SeekOrigin.Begin);
				byte[] buf = new byte[65536];
				long sent = 0;
				while (sent < length)
				{
					if (cancelRequested) throw new OperationCanceledException("已取消");
					int want = (int)Math.Min(buf.Length, length - sent);
					int n = fs.Read(buf, 0, want);
					if (n <= 0) throw new IOException("读取临时包失败");
					rs.Write(buf, 0, n);
					sent += n;
					if (onSent != null) onSent(sent);
				}
			}
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			{
				if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300)
					throw new WebException("HTTP " + (int)resp.StatusCode);
				return resp.Headers["ETag"] ?? "";
			}
		}
		finally
		{
			activeRequest = null;
		}
	}

	private static bool UploadMultipart(string token, string account, string zipPath, long size,
		string sha, ProgressHandler progress, out string error)
	{
		error = null;
		UploadState st = LoadUploadState();
		bool resumed = false;
		if (st != null && (!string.Equals(st.Account, account, StringComparison.OrdinalIgnoreCase)
			|| st.Size != size || !string.Equals(st.Sha256, sha, StringComparison.OrdinalIgnoreCase)))
		{
			// 配置已变或换了账号：放弃旧会话重新开始（同账号通知服务端 abort）
			if (string.Equals(st.Account, account, StringComparison.OrdinalIgnoreCase))
				AbandonPendingUpload(token);
			else
				ClearUploadState();
			st = null;
		}
		if (st == null)
		{
			string body = "{\"size\":" + size + ",\"sha256\":\"" + sha + "\""
				+ DeviceJsonFields() + "}";
			string text = ApiCall("POST", "/multipart/initiate", body, token, out error);
			if (text == null) return false;
			st = new UploadState
			{
				Account = account,
				Key = MatchString(text, "key"),
				UploadId = MatchString(text, "upload_id"),
				Size = size,
				Sha256 = sha,
				PartSize = MatchLong(text, "part_size")
			};
			if (string.IsNullOrEmpty(st.Key) || string.IsNullOrEmpty(st.UploadId) || st.PartSize <= 0)
			{
				error = "服务器未返回分片上传会话";
				return false;
			}
			SaveUploadState(st);
		}
		else
		{
			resumed = st.Parts.Count > 0;
		}

		int partCount = (int)((size + st.PartSize - 1) / st.PartSize);
		long doneBytes = 0;
		foreach (KeyValuePair<int, string> kv in st.Parts)
		{
			if (kv.Key >= 1 && kv.Key <= partCount)
				doneBytes += Math.Min(st.PartSize, size - (kv.Key - 1) * st.PartSize);
		}
		if (progress != null)
			progress((int)(doneBytes * 100 / size), resumed
				? string.Format("断点续传：已完成 {0}/{1} 分片，继续上传…", st.Parts.Count, partCount)
				: "开始分片上传…");

		for (int part = 1; part <= partCount; part++)
		{
			if (st.Parts.ContainsKey(part)) continue;
			long offset = (part - 1) * st.PartSize;
			long partLen = Math.Min(st.PartSize, size - offset);
			bool partOk = false;
			for (int attempt = 0; attempt < 3 && !partOk; attempt++)
			{
				if (cancelRequested)
				{
					LastUploadCancelled = true;
					error = "已取消上传，已传分片保留，可断点续传";
					return false;
				}
				string urlBody = "{\"key\":\"" + JsonEscape(st.Key) + "\",\"upload_id\":\""
					+ JsonEscape(st.UploadId) + "\",\"part_number\":" + part + "}";
				string text = ApiCall("POST", "/multipart/part-url", urlBody, token, out error);
				if (text == null)
				{
					if (LastApiStatusCode == 404)
					{
						// 会话已过期清理：清状态，下次点击重新开始
						ClearUploadState();
						error = "上传会话已过期，请重新点击上传";
						return false;
					}
					if (LastErrorWasUnauthorized || LastApiStatusCode >= 400) return false;
					SleepBackoff(attempt);
					continue;
				}
				string url = MatchString(text, "upload_url");
				if (string.IsNullOrEmpty(url))
				{
					error = "服务器未返回分片上传地址";
					return false;
				}
				long baseBytes = doneBytes;
				int partNo = part;
				try
				{
					string etag = PutFileRange(url, zipPath, offset, partLen, null, delegate(long sent)
					{
						if (progress != null)
							progress((int)((baseBytes + sent) * 100 / size),
								string.Format("{0}上传中 {1} / {2}（分片 {3}/{4}）",
									resumed ? "断点续传 " : "",
									FormatBytes(baseBytes + sent), FormatBytes(size), partNo, partCount));
					});
					if (string.IsNullOrEmpty(etag))
						throw new WebException("分片上传未返回 ETag");
					st.Parts[part] = etag.Trim().Trim('"');
					SaveUploadState(st);
					doneBytes += partLen;
					partOk = true;
				}
				catch (Exception ex)
				{
					if (cancelRequested)
					{
						LastUploadCancelled = true;
						error = "已取消上传，已传分片保留，可断点续传";
						return false;
					}
					error = "分片 " + part + " 上传失败：" + ex.Message;
					if (attempt < 2) SleepBackoff(attempt);
				}
			}
			if (!partOk)
			{
				error = (error ?? "上传失败") + "。已传分片保留，下次点击上传可断点续传";
				return false;
			}
		}

		StringBuilder sb = new StringBuilder();
		sb.Append("{\"key\":\"").Append(JsonEscape(st.Key)).Append("\",\"upload_id\":\"")
			.Append(JsonEscape(st.UploadId)).Append("\",\"parts\":[");
		for (int part = 1; part <= partCount; part++)
		{
			if (part > 1) sb.Append(",");
			sb.Append("{\"part_number\":").Append(part).Append(",\"etag\":\"")
				.Append(JsonEscape(st.Parts[part])).Append("\"}");
		}
		sb.Append("]}");
		string completeText = ApiCall("POST", "/multipart/complete", sb.ToString(), token, out error);
		if (completeText == null)
		{
			if (LastApiStatusCode == 400)
			{
				// 内容校验不通过，服务端已删对象：清本地状态与临时包
				ClearUploadState();
				try { File.Delete(zipPath); } catch { }
			}
			return false;
		}
		ClearUploadState();
		return true;
	}

	public static bool Download(string token, SyncVersion version, string destPath, ProgressHandler progress, out string error)
	{
		error = null;
		for (int attempt = 0; attempt < 4; attempt++)
		{
			long offset = File.Exists(destPath) ? new FileInfo(destPath).Length : 0;
			if (version.Size > 0 && offset > version.Size)
			{
				try { File.Delete(destPath); } catch { }
				offset = 0;
			}
			if (version.Size > 0 && offset == version.Size)
				break;
			string body = "{\"key\":\"" + JsonEscape(version.Key) + "\"}";
			string text = ApiCall("POST", "/download-url", body, token, out error);
			if (text == null)
			{
				if (LastErrorWasUnauthorized || LastApiStatusCode >= 400) return false;
				SleepBackoff(attempt);
				continue;
			}
			string url = MatchString(text, "download_url");
			if (string.IsNullOrEmpty(url))
			{
				error = "服务器未返回下载地址";
				return false;
			}
			bool resumed = offset > 0;
			try
			{
				ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
				HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
				req.Timeout = 600000;
				req.ReadWriteTimeout = 600000;
				req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
				if (offset > 0) req.AddRange(offset);
				using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
				{
					bool append = offset > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
					long got = append ? offset : 0;
					using (Stream rs = resp.GetResponseStream())
					using (FileStream fs = new FileStream(destPath,
						append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
					{
						byte[] buf = new byte[65536];
						int n;
						while ((n = rs.Read(buf, 0, buf.Length)) > 0)
						{
							fs.Write(buf, 0, n);
							got += n;
							if (progress != null && version.Size > 0)
							{
								progress((int)Math.Min(100, got * 100 / version.Size),
									string.Format("{0}下载中 {1} / {2}",
										resumed ? "断点续传 " : "",
										FormatBytes(got), FormatBytes(version.Size)));
							}
						}
					}
				}
				long finalSize = File.Exists(destPath) ? new FileInfo(destPath).Length : 0;
				if (version.Size > 0 && finalSize < version.Size)
					throw new IOException("下载中断（" + FormatBytes(finalSize) + " / "
						+ FormatBytes(version.Size) + "）");
				break;
			}
			catch (WebException wex)
			{
				int code = wex.Response != null
					? (int)((HttpWebResponse)wex.Response).StatusCode : 0;
				if (code == 416 && version.Size > 0
					&& File.Exists(destPath) && new FileInfo(destPath).Length == version.Size)
					break;
				if (code == 416)
				{
					// 本地残片与云端对不上，从头下
					try { File.Delete(destPath); } catch { }
				}
				error = "下载失败：" + wex.Message;
				if (attempt < 3) { SleepBackoff(attempt); continue; }
				error += "。已下载部分保留，下次恢复可断点续传";
				return false;
			}
			catch (Exception ex)
			{
				error = "下载失败：" + ex.Message;
				if (attempt < 3) { SleepBackoff(attempt); continue; }
				error += "。已下载部分保留，下次恢复可断点续传";
				return false;
			}
		}
		if (!File.Exists(destPath))
		{
			error = "下载失败：未得到文件";
			return false;
		}
		if (!string.IsNullOrEmpty(version.Sha256)
			&& !string.Equals(Sha256OfFile(destPath), version.Sha256, StringComparison.OrdinalIgnoreCase))
		{
			error = "下载文件校验失败（sha256 不匹配），已中止恢复";
			try { File.Delete(destPath); } catch { }
			return false;
		}
		return true;
	}

	// ---------- 恢复 ----------
	public class RestoreReport
	{
		public int WtfFiles;
		public int FontFiles;
		public int CustomAddonFiles;
		public List<string> SkippedFiles = new List<string>();
		public bool SkippedConfig;
		public List<string> KnownAddonKeys = new List<string>();
		public List<string> Lines = new List<string>();
	}

	public static RestoreReport RestorePackage(string zipPath, bool syncGraphics, out string error)
	{
		error = null;
		RestoreReport report = new RestoreReport();
		string root = Path.GetFullPath(Program.RootDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		try
		{
			using (ZipArchive archive = ZipFile.OpenRead(zipPath))
			{
				if (archive.Entries.Count > 20000)
				{
					error = "同步包文件数过多，已中止恢复";
					return report;
				}
				long totalUncompressed = 0;
				foreach (ZipArchiveEntry e in archive.Entries) totalUncompressed += e.Length;
				if (totalUncompressed > 1024L * 1024 * 1024)
				{
					error = "同步包解压后过大，疑似 zip 炸弹，已中止恢复";
					return report;
				}
				foreach (ZipArchiveEntry entry in archive.Entries)
				{
					string raw = entry.FullName.Replace('\\', '/');
					if (raw.EndsWith("/") || string.IsNullOrEmpty(entry.Name)) continue;
					if (raw == "sync-manifest.json")
					{
						using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8))
						{
							string json = sr.ReadToEnd();
							int idx = json.IndexOf("\"known_addons\"", StringComparison.Ordinal);
							string body = idx >= 0 ? json.Substring(idx) : "";
							int end = body.IndexOf(']');
							if (end > 0) body = body.Substring(0, end);
							foreach (Match m in Regex.Matches(body, "\"key\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\""))
							{
								report.KnownAddonKeys.Add(Regex.Unescape(m.Groups[1].Value));
							}
						}
						continue;
					}
					bool isWtf = raw.StartsWith("WTF/", StringComparison.OrdinalIgnoreCase);
					bool isFont = raw.StartsWith("Fonts/", StringComparison.OrdinalIgnoreCase)
						&& raw.IndexOf('/', 6) < 0;
					bool isAddon = raw.StartsWith("Interface/AddOns/", StringComparison.OrdinalIgnoreCase);
					if (!isWtf && !isFont && !isAddon) { report.SkippedFiles.Add(raw); continue; }
					if (!IsAllowedEntry(raw)) { report.SkippedFiles.Add(raw); continue; }
					if (isWtf && string.Equals(raw, "WTF/Config.wtf", StringComparison.OrdinalIgnoreCase) && !syncGraphics)
					{
						report.SkippedConfig = true;
						continue;
					}
					string rel = raw.Replace('/', Path.DirectorySeparatorChar);
					string dest = Path.GetFullPath(Path.Combine(root, rel));
					if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
					string destDir = Path.GetDirectoryName(dest);
					if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
					ZipFileExtensions.ExtractToFile(entry, dest, true);
					if (isWtf) report.WtfFiles++;
					else if (isFont) report.FontFiles++;
					else report.CustomAddonFiles++;
				}
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return report;
		}
		report.Lines.Add(string.Format("WTF 配置恢复 {0} 个文件{1}", report.WtfFiles,
			report.SkippedConfig ? "（未覆盖本机 Config.wtf 画质设置）" : ""));
		report.Lines.Add(string.Format("字体恢复 {0} 个文件", report.FontFiles));
		report.Lines.Add(string.Format("自定义插件恢复 {0} 个文件", report.CustomAddonFiles));
		string skipped = SkippedSummary(report.SkippedFiles);
		if (skipped.Length > 0) report.Lines.Add(skipped + "（未解压）");
		return report;
	}
}
