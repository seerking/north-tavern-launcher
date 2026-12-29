using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal static class AddonManager
{
	public class AddonItem
	{
		public string Key;

		public string Name;

		public string Version;

		public string Category;

		public string Description;

		// Simple usage text loaded from website content (/addon-usage.json).
		public string Usage;

		public string Url;

		public long SizeBytes;

		public string[] Folders;

		// Monotonic revision from manifest; bump on every addon update.
		public int Rev;

		public string Sha256;
	}

	public enum AddonState
	{
		NotInstalled,
		UpToDate,
		UpdateAvailable,
		UnknownVersion
	}

	public class AddonManifest
	{
		public string Name;

		public string Version;

		public string UpdatedAt;

		public List<AddonItem> Addons = new List<AddonItem>();
	}

	public const string DefaultManifestUrl = "https://wow.0910.men/launcher/addons-manifest.json";

	// Website-maintained simple usage per addon key; same source as addons.html.
	public const string UsageUrl = "https://wow.0910.men/addon-usage.json";

	public static readonly AddonItem[] FallbackAddons = new AddonItem[3]
	{
		new AddonItem
		{
			Key = "muster",
			Name = "Muster（机器人控制 · 中文版）",
			Version = "v0.2.0",
			Category = "机器人控制",
			Description = "专为 WoW 3.3.5a + mod-playerbots 打造的机器人管理面板，游戏内输入 /muster 开启。",
			Usage = "游戏内输入 /muster 打开面板，先选组 5 人/10 人等人数把 BOT 组进来，再用菜单发跟随、待命、维护等指令；/dc 开关副本领航窗。",
			Url = "https://wow-dl.0910.men/downloads/Muster-v0.2.0-zhCN.zip",
			SizeBytes = 38571,
			Folders = new string[1] { "Muster" },
			Rev = 1,
			Sha256 = ""
		},
		new AddonItem
		{
			Key = "sarychui",
			Name = "SarychUI（中文精修版）",
			Version = "zhCN",
			Category = "界面整合",
			Description = "现代极简风格 3.3.5a 界面整合插件，已修复设置弹窗硬编码俄语并精修高频菜单。",
			Usage = "装好重进游戏自动换成新界面；按 Esc → 界面设置调整，脚下血蓝条在「扩展 → 个人资源展示」里调。不要和 ElvUI 同时启用。",
			Url = "https://wow-dl.0910.men/downloads/SarychUI-zhCN.zip",
			SizeBytes = 17769891,
			Folders = new string[1] { "SarychUI" },
			Rev = 1,
			Sha256 = ""
		},
		new AddonItem
		{
			Key = "questie-335",
			Name = "Questie-335（任务追踪）",
			Version = "3.3.5a",
			Category = "任务导航",
			Description = "现代化任务追踪与导航插件，在大地图与小地图上直接标注可接任务感叹号与刷新点。",
			Usage = "装好自动生效：大地图和小地图会标出可接任务、任务怪和掉落点，跟着标记和任务追踪走即可。",
			Url = "https://wow-dl.0910.men/downloads/Questie-335.zip",
			SizeBytes = 33298525,
			Folders = new string[1] { "Questie-335" },
			Rev = 1,
			Sha256 = ""
		}
	};

	public static string GetGameDir()
	{
		return Program.RootDir.TrimEnd(new char[] { '\\' });
	}

	public static string GetAddOnsDir()
	{
		return Path.Combine(Path.Combine(GetGameDir(), "Interface"), "AddOns");
	}

	// 本地实装插件备份目录：放在 Interface 下但不叫 AddOns，游戏不会加载其中的插件；移出/恢复均为目录移动，绝不删除文件
	public static string GetAddonBackupDir()
	{
		return Path.Combine(Path.Combine(GetGameDir(), "Interface"), "_AddonBackup");
	}

	public class LocalAddonEntry
	{
		public string FolderName;
		public string FullPath;
		public string TocTitle = "";
		public string TocVersion = "";
		public string TocAuthor = "";
		public string TocNotes = "";
		public long SizeBytes;
		public bool IsBackup;
		public bool InManifest;
		public string ManifestName = "";
	}

        public static string FormatSizeFriendly(long bytes) {
            if (bytes >= 1048576L) return HdPackManager.FormatBytes(bytes);
            return Math.Max(1, (bytes + 1023) / 1024).ToString() + " KB";
        }

	public static List<LocalAddonEntry> ScanLocalAddons(AddonManifest manifest)
	{
		List<LocalAddonEntry> list = new List<LocalAddonEntry>();
		string addOnsDir = GetAddOnsDir();
		string bakDir = GetAddonBackupDir();
		CollectLocalAddonDir(addOnsDir, false, manifest, list);
		CollectLocalAddonDir(bakDir, true, manifest, list);
		// 启用中在前、备份停用在后；各组内按目录名排序
		list.Sort(delegate(LocalAddonEntry a, LocalAddonEntry b)
		{
			if (a.IsBackup != b.IsBackup) return a.IsBackup ? 1 : -1;
			return string.Compare(a.FolderName, b.FolderName, StringComparison.OrdinalIgnoreCase);
		});
		return list;
	}

	private static void CollectLocalAddonDir(string dirPath, bool isBackup, AddonManifest manifest, List<LocalAddonEntry> output)
	{
		if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return;
		string[] dirs;
		try { dirs = Directory.GetDirectories(dirPath); }
		catch { return; }
		Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
		foreach (string d in dirs)
		{
			LocalAddonEntry e = new LocalAddonEntry
			{
				FolderName = Path.GetFileName(d),
				FullPath = d,
				IsBackup = isBackup
			};
			try
			{
				string[] tocs = Directory.GetFiles(d, "*.toc", SearchOption.TopDirectoryOnly);
				Array.Sort(tocs, StringComparer.OrdinalIgnoreCase);
				string tocPick = tocs.Length > 0 ? tocs[0] : null;
				// 优先选与文件夹同名的 toc，其次带 Title 的第一个
				foreach (string t in tocs)
				{
					if (string.Equals(Path.GetFileNameWithoutExtension(t), e.FolderName, StringComparison.OrdinalIgnoreCase)) { tocPick = t; break; }
				}
				if (tocPick != null) ReadTocInfo(tocPick, e);
				long sum = 0;
				string[] files = Directory.GetFiles(d, "*", SearchOption.AllDirectories);
				for (int i = 0; i < files.Length; i++) { try { sum += new FileInfo(files[i]).Length; } catch { } }
				e.SizeBytes = sum;
			}
			catch { }

			if (manifest != null && manifest.Addons != null)
			{
				foreach (AddonItem a in manifest.Addons)
				{
					if (a.Folders == null) continue;
					foreach (string f in a.Folders)
					{
						if (string.Equals(f, e.FolderName, StringComparison.OrdinalIgnoreCase))
						{
							e.InManifest = true;
							e.ManifestName = a.Name;
							break;
						}
					}
					if (e.InManifest) break;
				}
			}
			output.Add(e);
		}
	}

	private static void ReadTocInfo(string tocPath, LocalAddonEntry e)
	{
		try
		{
			byte[] raw = File.ReadAllBytes(tocPath);
			string text;
			try
			{
				text = new UTF8Encoding(false, true).GetString(raw);
			}
			catch
			{
				text = Encoding.GetEncoding(936).GetString(raw);
			}
			string titleZh = null;
			string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			foreach (string rawLine in lines)
			{
				string line = rawLine.Trim();
				if (!line.StartsWith("##", StringComparison.Ordinal)) continue;
				int colon = line.IndexOf(':');
				if (colon < 0) continue;
				string k = line.Substring(2, colon - 2).Trim();
				string v = CleanTocValue(line.Substring(colon + 1).Trim());
				if (string.Equals(k, "Title-zhCN", StringComparison.OrdinalIgnoreCase)) titleZh = v;
				else if (string.Equals(k, "Title", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(e.TocTitle)) e.TocTitle = v;
				else if (string.Equals(k, "Version", StringComparison.OrdinalIgnoreCase)) e.TocVersion = v;
				else if (string.Equals(k, "Author", StringComparison.OrdinalIgnoreCase)) e.TocAuthor = v;
				else if ((string.Equals(k, "Notes-zhCN", StringComparison.OrdinalIgnoreCase) || string.Equals(k, "Notes", StringComparison.OrdinalIgnoreCase)) && string.IsNullOrEmpty(e.TocNotes)) e.TocNotes = v;
			}
			if (!string.IsNullOrEmpty(titleZh)) e.TocTitle = titleZh;
			if (string.IsNullOrEmpty(e.TocTitle)) e.TocTitle = "（无标题）";
		}
		catch { }
	}

	private static string CleanTocValue(string v)
	{
		if (string.IsNullOrEmpty(v)) return "";
		v = Regex.Replace(v, "\\|c[0-9a-fA-F]{8}", "");
		return v.Replace("|r", "").Trim();
	}

	public static bool MoveLocalAddonToBackup(string folderName, out string error)
	{
		error = null;
		if (!IsSafeFolderName(folderName)) { error = "插件文件夹名称无效。"; return false; }
		if (Program.IsWowRunning()) { error = "Wow.exe 正在运行，请先完全退出游戏后再停用插件（否则游戏内缓存仍加载旧文件）。"; return false; }
		try
		{
			string src = Path.Combine(GetAddOnsDir(), folderName);
			if (!Directory.Exists(src)) { error = "在 Interface\\AddOns 中未找到该插件目录：" + folderName; return false; }
			string bakRoot = GetAddonBackupDir();
			Directory.CreateDirectory(bakRoot);
			string dst = Path.Combine(bakRoot, folderName);
			if (Directory.Exists(dst)) dst = Path.Combine(bakRoot, folderName + "-bak-" + DateTime.Now.ToString("HHmmss"));
			Directory.Move(src, dst);
			return true;
		}
		catch (Exception ex) { error = ex.Message; return false; }
	}

	public static bool RestoreLocalAddonFromBackup(string folderName, out string error)
	{
		error = null;
		if (!IsSafeFolderName(folderName)) { error = "插件文件夹名称无效。"; return false; }
		if (Program.IsWowRunning()) { error = "Wow.exe 正在运行，请先退出游戏后再恢复插件。"; return false; }
		try
		{
			string src = Path.Combine(GetAddonBackupDir(), folderName);
			if (!Directory.Exists(src)) { error = "备份目录中未找到该插件：" + folderName; return false; }
			string addOnsDir = GetAddOnsDir();
			Directory.CreateDirectory(addOnsDir);
			string dst = Path.Combine(addOnsDir, folderName);
			if (Directory.Exists(dst)) { error = "Interface\\AddOns 中已存在同名插件文件夹「" + folderName + "」，为避免覆盖未恢复。如需替换请先停用现有同名插件。"; return false; }
			Directory.Move(src, dst);
			return true;
		}
		catch (Exception ex) { error = ex.Message; return false; }
	}

	private static bool IsSafeFolderName(string name)
	{
		return !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(new char[] { '\\', '/', ':', '*' }) < 0 && !name.Contains("..") && name != "." && name != "..";
	}

	public static bool IsInstalled(AddonItem item)
	{
		if (item == null || item.Folders == null || item.Folders.Length == 0)
		{
			return false;
		}
		string addOns = GetAddOnsDir();
		foreach (string folder in item.Folders)
		{
			if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(Path.Combine(addOns, folder.Trim())))
			{
				return true;
			}
		}
		return false;
	}

	private static string RevIniKey(AddonItem item)
	{
		string key = (item == null ? "" : (item.Key ?? "")).Trim().ToLowerInvariant();
		return "addon_" + Regex.Replace(key, "[^a-z0-9_\\-]", "_") + "_rev";
	}

	// Locally recorded revision, or -1 when there is no record
	// (installed before update tracking existed, or installed manually).
	public static int GetLocalRev(AddonItem item)
	{
		int rev;
		string raw = Program.ReadIni(RevIniKey(item), "");
		return int.TryParse(raw, out rev) ? rev : -1;
	}

	public static void RecordInstalled(AddonItem item)
	{
		if (item == null || item.Rev <= 0)
		{
			return;
		}
		Program.WriteIni(RevIniKey(item), item.Rev.ToString());
		Program.WriteIni(RevIniKey(item) + "_version", item.Version ?? "");
	}

	public static void ClearRecord(AddonItem item)
	{
		if (item == null)
		{
			return;
		}
		Program.WriteIni(RevIniKey(item), "");
		Program.WriteIni(RevIniKey(item) + "_version", "");
	}

	public static AddonState GetState(AddonItem item)
	{
		if (!IsInstalled(item))
		{
			return AddonState.NotInstalled;
		}
		int local = GetLocalRev(item);
		if (local < 0)
		{
			return AddonState.UnknownVersion;
		}
		if (item.Rev > 0 && local < item.Rev)
		{
			return AddonState.UpdateAvailable;
		}
		return AddonState.UpToDate;
	}

	public static int CountUpdates(AddonManifest manifest, out int unknownCount)
	{
		unknownCount = 0;
		int updates = 0;
		if (manifest == null)
		{
			return 0;
		}
		foreach (AddonItem item in manifest.Addons)
		{
			AddonState state = GetState(item);
			if (state == AddonState.UpdateAvailable)
			{
				updates++;
			}
			else if (state == AddonState.UnknownVersion)
			{
				unknownCount++;
			}
		}
		return updates;
	}

	// Empty expected hash (offline fallback list) skips verification.
	public static bool VerifySha256(string filePath, string expected)
	{
		if (string.IsNullOrWhiteSpace(expected))
		{
			return true;
		}
		try
		{
			using (FileStream fs = File.OpenRead(filePath))
			using (SHA256 sha = SHA256.Create())
			{
				byte[] hash = sha.ComputeHash(fs);
				StringBuilder sb = new StringBuilder(hash.Length * 2);
				foreach (byte b in hash)
				{
					sb.Append(b.ToString("x2"));
				}
				return string.Equals(sb.ToString(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
			}
		}
		catch
		{
			return false;
		}
	}

	private static readonly object ManifestCacheLock = new object();
	private static AddonManifest lastFetchedManifest;

	public static AddonManifest GetCachedManifest()
	{
		lock (ManifestCacheLock) { return lastFetchedManifest; }
	}

	private static void RememberManifest(AddonManifest m)
	{
		if (m == null || m.Addons == null || m.Addons.Count == 0) return;
		lock (ManifestCacheLock) { lastFetchedManifest = m; }
	}

	public static string GetSummaryText()
	{
		AddonManifest m = GetCachedManifest();
		if (m == null || m.Addons == null || m.Addons.Count == 0)
		{
			return "正在同步官网插件清单…";
		}
		int count = 0;
		foreach (AddonItem item in m.Addons)
		{
			if (IsInstalled(item)) count++;
		}
		return count == 0 ? string.Format("未安装推荐插件（共 {0} 款）", m.Addons.Count) : string.Format("已安装 {0}/{1} 个推荐插件", count, m.Addons.Count);
	}

		public static AddonManifest FetchManifest(out string error)
	{
		error = null;
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(DefaultManifestUrl);
			req.Timeout = 8000;
			req.ReadWriteTimeout = 8000;
			req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
			{
				string json = sr.ReadToEnd();
				AddonManifest parsed = ParseManifest(json);
				if (parsed.Addons.Count > 0)
				{
					RememberManifest(parsed);
					return parsed;
				}
				error = "插件清单为空";
				return CreateFallback();
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return CreateFallback();
		}
	}

	// Best-effort: load simple usage texts maintained on the website.
	// Failure keeps manifest/fallback usage; never blocks addon install.
	private static void ApplyWebsiteUsage(AddonManifest manifest)
	{
		if (manifest == null || manifest.Addons == null || manifest.Addons.Count == 0) return;
		try
		{
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(UsageUrl);
			req.Timeout = 5000;
			req.ReadWriteTimeout = 5000;
			req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
			string json;
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
			{
				json = sr.ReadToEnd();
			}
			foreach (AddonItem item in manifest.Addons)
			{
				if (string.IsNullOrEmpty(item.Key)) continue;
				string text = MatchString(json, item.Key);
				if (!string.IsNullOrWhiteSpace(text)) item.Usage = text;
			}
		}
		catch { }
	}

	private static AddonManifest CreateFallback()
	{
		AddonManifest m = new AddonManifest
		{
			Name = "北境酒馆精选插件（离线列表）",
			Version = "1.0.0",
			UpdatedAt = "2026-12-25"
		};
		m.Addons.AddRange(FallbackAddons);
		return m;
	}

	private static AddonManifest ParseManifest(string json)
	{
		AddonManifest m = new AddonManifest
		{
			Name = MatchString(json, "name"),
			Version = MatchString(json, "version"),
			UpdatedAt = MatchString(json, "updated_at")
		};
		string arrBody = ExtractArray(json, "addons");
		if (string.IsNullOrEmpty(arrBody))
		{
			return m;
		}
		foreach (Match objMatch in Regex.Matches(arrBody, "\\{([^}]*)\\}", RegexOptions.Singleline))
		{
			string obj = objMatch.Groups[1].Value;
			string key = MatchString(obj, "key");
			string url = MatchString(obj, "url");
			if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(url))
			{
				continue;
			}
			string foldersRaw = MatchString(obj, "folders");
			string[] folders = string.IsNullOrWhiteSpace(foldersRaw)
				? new string[0]
				: foldersRaw.Split(new char[1] { ',' }, StringSplitOptions.RemoveEmptyEntries);
			m.Addons.Add(new AddonItem
			{
				Key = key,
				Name = MatchString(obj, "name"),
				Version = MatchString(obj, "version"),
				Category = MatchString(obj, "category"),
				Description = MatchString(obj, "description"),
				Usage = MatchString(obj, "usage"),
				Url = url,
				SizeBytes = MatchLong(obj, "size_bytes"),
				Folders = folders,
				Rev = (int)MatchLong(obj, "rev"),
				Sha256 = MatchString(obj, "sha256")
			});
		}
		return m;
	}

	// Install/update an addon zip. When the manifest item is given, the old
	// plugin folders declared in item.Folders are removed before the new
	// version is moved in, so files dropped by the new version do not linger.
	// Only manifest-declared folders are ever deleted. The zip is first
	// extracted to a staging directory and verified; the old folders are
	// renamed to a backup inside staging and only deleted after the new
	// version is in place, so a failure mid-update restores the old plugin.
	public static void ExtractAddonZip(string zipPath, AddonItem item = null)
	{
		string addOnsDir = GetAddOnsDir();
		Directory.CreateDirectory(addOnsDir);
		string fullBase = Path.GetFullPath(addOnsDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

		// Resolve and validate the manifest-declared folders up front.
		// Any invalid entry aborts before anything is touched.
		List<string> declaredNames = new List<string>();
		List<string> declaredPaths = new List<string>();
		if (item != null && item.Folders != null)
		{
			foreach (string folder in item.Folders)
			{
				string clean;
				string path;
				if (!TryResolveAddonFolder(fullBase, folder, out clean, out path))
				{
					throw new InvalidOperationException("插件清单 folders 不合法（「" + folder + "」），已取消更新，未删除任何文件。");
				}
				if (!declaredNames.Exists(n => string.Equals(n, clean, StringComparison.OrdinalIgnoreCase)))
				{
					declaredNames.Add(clean);
					declaredPaths.Add(path);
				}
			}
		}

		bool anyExisting = declaredPaths.Exists(p => Directory.Exists(p));
		if (anyExisting && Program.FindGameProcess() != null)
		{
			throw new IOException("游戏正在运行，旧插件文件可能被占用。请先退出游戏，再更新插件。未删除任何文件。");
		}

		string staging = Path.Combine(addOnsDir, ".north-tavern-extract-" + Guid.NewGuid().ToString("N"));
		string extractDir = Path.Combine(staging, "new");
		string backupDir = Path.Combine(staging, "old");
		Directory.CreateDirectory(extractDir);
		try
		{
			int extracted = 0;
			using (ZipArchive archive = ZipFile.OpenRead(zipPath))
			{
				foreach (ZipArchiveEntry entry in archive.Entries)
				{
					string raw = entry.FullName.Replace('\\', '/');
					if (raw.EndsWith("/") || string.IsNullOrEmpty(entry.Name))
					{
						continue;
					}
					// Strip leading "Interface/AddOns/" if zip includes it
					int idx = raw.IndexOf("Interface/AddOns/", StringComparison.OrdinalIgnoreCase);
					if (idx >= 0)
					{
						raw = raw.Substring(idx + "Interface/AddOns/".Length);
					}
					if (raw.IndexOf(':') >= 0) continue;
					string rel = raw.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
					if (string.IsNullOrEmpty(rel)) continue;
					string stagingBase = Path.GetFullPath(extractDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
					string dest = Path.GetFullPath(Path.Combine(stagingBase, rel));
					if (!dest.StartsWith(stagingBase, StringComparison.OrdinalIgnoreCase)) continue;
					string destDir = Path.GetDirectoryName(dest);
					if (!string.IsNullOrEmpty(destDir))
					{
						Directory.CreateDirectory(destDir);
					}
					ZipFileExtensions.ExtractToFile(entry, dest, true);
					extracted++;
				}
			}
			if (extracted == 0)
			{
				throw new InvalidOperationException("下载包内没有可解压的文件，已取消更新，未删除现有插件。");
			}
			// The new package must actually contain every declared folder,
			// otherwise deleting the old one would lose the plugin.
			foreach (string name in declaredNames)
			{
				if (!Directory.Exists(Path.Combine(extractDir, name)))
				{
					throw new InvalidOperationException("下载包内未找到清单声明的插件文件夹「" + name + "」，已取消更新，未删除现有插件。");
				}
			}

			// Move old declared folders aside (rename = delete from AddOns,
			// but restorable until the new version is fully in place).
			Directory.CreateDirectory(backupDir);
			List<string> backedUp = new List<string>();
			try
			{
				for (int i = 0; i < declaredNames.Count; i++)
				{
					if (Directory.Exists(declaredPaths[i]))
					{
						Directory.Move(declaredPaths[i], Path.Combine(backupDir, declaredNames[i]));
						backedUp.Add(declaredNames[i]);
					}
				}
				// Move the new version in. Declared folders land on a clean
				// slate; anything else in the zip merges over existing files
				// (never deletes folders the manifest did not declare).
				foreach (string dir in Directory.GetDirectories(extractDir))
				{
					string name = Path.GetFileName(dir);
					string dest = Path.Combine(addOnsDir, name);
					if (!Directory.Exists(dest))
					{
						Directory.Move(dir, dest);
					}
					else
					{
						MergeDirectory(dir, dest);
					}
				}
				foreach (string file in Directory.GetFiles(extractDir))
				{
					File.Copy(file, Path.Combine(addOnsDir, Path.GetFileName(file)), true);
				}
			}
			catch (Exception ex)
			{
				// Roll back: drop any partially installed declared folder
				// and put the old ones back.
				foreach (string name in backedUp)
				{
					try
					{
						string dest = Path.Combine(addOnsDir, name);
						if (Directory.Exists(dest))
						{
							DeleteDirectoryRobust(dest);
						}
						Directory.Move(Path.Combine(backupDir, name), dest);
					}
					catch
					{
					}
				}
				if (ex is IOException || ex is UnauthorizedAccessException)
				{
					throw new IOException("更新插件失败，文件可能被游戏占用，已恢复旧版本。请先退出游戏后重试。（" + ex.Message + "）", ex);
				}
				throw;
			}
		}
		finally
		{
			// Removes staging, including the backed-up old folders.
			try
			{
				if (Directory.Exists(staging))
				{
					DeleteDirectoryRobust(staging);
				}
			}
			catch
			{
				// Leftover staging has no .toc at top level; the game
				// ignores it. The update itself already succeeded/failed
				// on its own merits above.
			}
		}
	}

	// A manifest folder must be a plain single-level name inside AddOns:
	// no drive, no separators, no "..", never AddOns itself.
	private static bool TryResolveAddonFolder(string fullBase, string folder, out string clean, out string path)
	{
		clean = null;
		path = null;
		if (string.IsNullOrWhiteSpace(folder))
		{
			return false;
		}
		clean = folder.Trim();
		if (clean == "." || clean == ".." || clean.IndexOf(':') >= 0
			|| clean.Contains("..") || clean.Contains("/") || clean.Contains("\\")
			|| !string.Equals(Path.GetFileName(clean), clean, StringComparison.Ordinal))
		{
			return false;
		}
		path = Path.GetFullPath(Path.Combine(fullBase, clean));
		return path.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(path.TrimEnd(Path.DirectorySeparatorChar), fullBase.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
	}

	private static void MergeDirectory(string source, string dest)
	{
		Directory.CreateDirectory(dest);
		foreach (string file in Directory.GetFiles(source))
		{
			File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), true);
		}
		foreach (string dir in Directory.GetDirectories(source))
		{
			MergeDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
		}
	}

	// Directory.Delete chokes on read-only files; clear attributes first.
	private static void DeleteDirectoryRobust(string path)
	{
		foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
		{
			try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
		}
		Directory.Delete(path, true);
	}


	// Inline install: download (with resume) + sha256 + extract + record.
	// progress(stage, percent 0-100 or -1 for marquee). No UI dialogs.
	public static bool InstallInline(AddonItem a, Action<string, int> progress, out string error)
	{
		error = null;
		string tmpZip = Path.Combine(Path.GetTempPath(), "wow_addon_" + a.Key + ".zip");
		string partPath = tmpZip + ".part";
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
			long existing = File.Exists(partPath) ? new FileInfo(partPath).Length : 0L;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(a.Url);
			req.Timeout = 20000; req.ReadWriteTimeout = 60000;
			req.UserAgent = "NorthTavernLauncher/" + Program.AppVersion;
			if (existing > 0) req.AddRange(existing);
			HttpWebResponse resp;
			try { resp = (HttpWebResponse)req.GetResponse(); }
			catch (WebException wex)
			{
				HttpWebResponse hr = wex.Response as HttpWebResponse;
				if (hr == null || hr.StatusCode != HttpStatusCode.RequestedRangeNotSatisfiable) throw;
				hr.Close();
				if (a.SizeBytes > 0 && existing >= a.SizeBytes) { goto verify; }
				if (File.Exists(partPath)) File.Delete(partPath);
				existing = 0L;
				req = (HttpWebRequest)WebRequest.Create(a.Url);
				req.Timeout = 20000; req.ReadWriteTimeout = 60000;
				req.UserAgent = "NorthTavernLauncher/" + Program.AppVersion;
				resp = (HttpWebResponse)req.GetResponse();
			}
			using (resp)
			{
				bool resumed = resp.StatusCode == HttpStatusCode.PartialContent && existing > 0;
				if (!resumed) existing = 0L;
				long total = resp.ContentLength > 0 ? existing + resp.ContentLength : a.SizeBytes;
				long received = existing;
				using (Stream src = resp.GetResponseStream())
				using (FileStream dst = new FileStream(partPath, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
				{
					byte[] buf = new byte[65536]; int read; DateTime last = DateTime.MinValue;
					while ((read = src.Read(buf, 0, buf.Length)) > 0)
					{
						dst.Write(buf, 0, read); received += read;
						if (progress != null && (DateTime.UtcNow - last).TotalMilliseconds >= 150)
						{
							last = DateTime.UtcNow;
							progress("下载 " + a.Name, total > 0 ? (int)Math.Min(100L, received * 100L / total) : -1);
						}
					}
				}
			}
		verify:
			if (progress != null) progress("校验 " + a.Name, -1);
			if (!VerifySha256(partPath, a.Sha256))
			{
				try { File.Delete(partPath); } catch { }
				error = "下载文件校验失败（sha256 不匹配），请重试。";
				return false;
			}
			if (File.Exists(tmpZip)) File.Delete(tmpZip);
			File.Move(partPath, tmpZip);
			if (progress != null) progress("安装 " + a.Name, -1);
			ExtractAddonZip(tmpZip, a);
			RecordInstalled(a);
			if (progress != null) progress("完成 " + a.Name, 100);
			return true;
		}
		catch (Exception ex) { error = ex.Message; return false; }
		finally { try { File.Delete(tmpZip); } catch { } }
	}

	public static void UninstallAddon(AddonItem item)
	{
		if (item == null || item.Folders == null)
		{
			return;
		}
		string addOnsDir = GetAddOnsDir();
		string fullBase = Path.GetFullPath(addOnsDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		foreach (string folder in item.Folders)
		{
			string clean;
			string path;
			if (!TryResolveAddonFolder(fullBase, folder, out clean, out path))
			{
				continue;
			}
			if (Directory.Exists(path))
			{
				try
				{
					DeleteDirectoryRobust(path);
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					throw new IOException("删除插件文件夹「" + clean + "」失败，文件可能被游戏占用。请先退出游戏后重试。（" + ex.Message + "）", ex);
				}
			}
		}
		ClearRecord(item);
	}

	private static string ExtractArray(string json, string field)
	{
		Match m = Regex.Match(json, "\"" + Regex.Escape(field) + "\"\\s*:\\s*\\[");
		if (!m.Success)
		{
			return "";
		}
		int start = m.Index + m.Length;
		int depth = 1;
		bool inStr = false;
		bool esc = false;
		for (int i = start; i < json.Length; i++)
		{
			char c = json[i];
			if (inStr)
			{
				if (esc) esc = false;
				else if (c == '\\') esc = true;
				else if (c == '"') inStr = false;
				continue;
			}
			if (c == '"') inStr = true;
			else if (c == '[') depth++;
			else if (c == ']')
			{
				depth--;
				if (depth == 0)
				{
					return json.Substring(start, i - start);
				}
			}
		}
		return "";
	}

	private static string MatchString(string text, string field)
	{
		Match m = Regex.Match(text, "\"" + Regex.Escape(field) + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
		return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
	}

	private static long MatchLong(string text, string field)
	{
		Match m = Regex.Match(text, "\"" + Regex.Escape(field) + "\"\\s*:\\s*(\\d+)");
		long v;
		return (m.Success && long.TryParse(m.Groups[1].Value, out v)) ? v : 0L;
	}
}
