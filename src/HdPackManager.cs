using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal static class HdPackManager
{
	public class HdModule
	{
		public string Key;

		public string Name;

		public string FileName;

		public string Version;

		public string Category;

		public string Description;

		public string Url;

		public string Sha256;

		public long SizeBytes;

		public string[] Requires;

		public string[] BundleWith;

		public string OptionalNote;
	}

	public class HdManifest
	{
		public string ManifestVersion;

		public string BaseUrl;

		public string SourceName;

		public string UpdatedAt;

		public List<HdModule> Modules = new List<HdModule>();
	}

	public enum ModuleState
	{
		NotDownloaded,
		Disabled,
		Enabled
	}

	public const string DefaultManifestUrl = "https://wow.0910.men/launcher/hd-manifest.json";

	public const string MirrorBaseUrl = "https://wow-hd.0910.men/";

	public const string OfficialR2BaseUrl = "https://wow-hd.0910.men/Wrath%20of%20the%20Lich%20King/patches/";

	public const string LuxvelumZipUrl = "https://wow-hd.0910.men/addons/Luxvelum-Win32.zip";

	public const string DxvkZipUrl = "https://wow-hd.0910.men/addons/DXVK-WoW-x86.zip";

	public static ModuleState GetAddonDllState(string dllFileName)
	{
		string dir = GetGameDir();
		if (File.Exists(Path.Combine(dir, dllFileName)))
		{
			return ModuleState.Enabled;
		}
		if (File.Exists(Path.Combine(dir, dllFileName + ".disabled")))
		{
			return ModuleState.Disabled;
		}
		return ModuleState.NotDownloaded;
	}

	public static void ToggleAddonDll(string dllFileName, bool enable)
	{
		string dir = GetGameDir();
		string en = Path.Combine(dir, dllFileName);
		string dis = en + ".disabled";
		if (enable)
		{
			if (File.Exists(dis))
			{
				if (File.Exists(en))
				{
					File.Delete(en);
				}
				File.Move(dis, en);
			}
		}
		else if (File.Exists(en))
		{
			if (File.Exists(dis))
			{
				File.Delete(dis);
			}
			File.Move(en, dis);
		}
	}

	public static void ExtractZipToGameDir(string zipPath, bool preserveExistingIni)
	{
		string gameDir = GetGameDir();
		using (System.IO.Compression.ZipArchive archive = System.IO.Compression.ZipFile.OpenRead(zipPath))
		{
			foreach (System.IO.Compression.ZipArchiveEntry entry in archive.Entries)
			{
				if (string.IsNullOrEmpty(entry.Name))
				{
					continue;
				}
				string raw = entry.FullName.Replace('\\', '/');
				if (raw.IndexOf(':') >= 0) continue;
				string rel = raw.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
				string fullBase = Path.GetFullPath(gameDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
				string dest = Path.GetFullPath(Path.Combine(fullBase, rel));
				if (!dest.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase)) continue;
				string destDir = Path.GetDirectoryName(dest);
				if (!string.IsNullOrEmpty(destDir))
				{
					Directory.CreateDirectory(destDir);
				}
				if (preserveExistingIni && rel.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && File.Exists(dest))
				{
					continue;
				}
				System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, dest, true);
			}
		}
	}

	public static string GetSourceMode()
	{
		string saved = Program.ReadIni("hd_source_mode", "mirror");
		if (saved == "r2")
		{
			return "r2";
		}
		return "mirror";
	}

	public static void SaveSourceMode(string mode)
	{
		Program.WriteIni("hd_source_mode", mode == "r2" ? "r2" : "mirror");
	}

	public const string DefaultCacheFolderName = "_hd_cache";

	private const int IMAGE_FILE_LARGE_ADDRESS_AWARE = 0x0020;

	public static readonly HdModule[] FallbackModules = new HdModule[8]
	{
		new HdModule
		{
			Key = "patch-a",
			Name = "Patch-A 角色与 NPC (HD)",
			FileName = "patch-A.mpq",
			Version = "1.5.8",
			Category = "核心",
			Description = "核心玩家角色与 NPC 高清模型，是生物与综合增强模块的基础。",
			Requires = new string[0],
			BundleWith = new string[0]
		},
		new HdModule
		{
			Key = "patch-c",
			Name = "Patch-C 生物模型",
			FileName = "patch-C.mpq",
			Version = "1.7.2",
			Category = "核心",
			Description = "高清怪物与生物模型（依赖 Patch-A）。",
			Requires = new string[1] { "patch-a" },
			BundleWith = new string[0]
		},
		new HdModule
		{
			Key = "patch-b",
			Name = "Patch-B 建筑模型",
			FileName = "patch-B.mpq",
			Version = "1.7.0",
			Category = "环境套装",
			Description = "建筑与城市结构高清化（必须与 D + E 一起启用）。",
			Requires = new string[0],
			BundleWith = new string[2] { "patch-d", "patch-e" }
		},
		new HdModule
		{
			Key = "patch-d",
			Name = "Patch-D 世界装饰物",
			FileName = "patch-D.mpq",
			Version = "1.7.2",
			Category = "环境套装",
			Description = "树木、道具与世界装饰物高清化（必须与 B + E 一起启用）。",
			Requires = new string[0],
			BundleWith = new string[2] { "patch-b", "patch-e" }
		},
		new HdModule
		{
			Key = "patch-e",
			Name = "Patch-E 环境与远景雾效",
			FileName = "patch-E.mpq",
			Version = "1.7.2",
			Category = "环境套装",
			Description = "地表贴图高清化 + 雾气推远（必须与 B + D 一起启用）。",
			Requires = new string[0],
			BundleWith = new string[2] { "patch-b", "patch-d" }
		},
		new HdModule
		{
			Key = "patch-g",
			Name = "Patch-G 装备与武器",
			FileName = "patch-G.mpq",
			Version = "1.6.2",
			Category = "核心",
			Description = "武器与装备模型/贴图高清化。",
			Requires = new string[0],
			BundleWith = new string[0]
		},
		new HdModule
		{
			Key = "patch-m",
			Name = "Patch-M 地图与加载界面",
			FileName = "patch-M.mpq",
			Version = "1.5.0",
			Category = "可选",
			Description = "高清世界地图与加载画面。",
			Requires = new string[0],
			BundleWith = new string[0]
		},
		new HdModule
		{
			Key = "patch-z",
			Name = "Patch-Z 综合增强包 (I+P+U+N)",
			FileName = "patch-Z.mpq",
			Version = "1.7.2",
			Category = "核心",
			Description = "已合并界面增强(I)、法术粒子(P)、直立兽人(U)、更暗夜晚(N)，规避 WoW 3.3.5a MPQ 数量上限崩溃问题（依赖 A + C）。",
			Sha256 = "290515ec61f1652531951bd8e8198a83dfc7fe943bcd1e715fadd2fc83993a19",
			SizeBytes = 543136142,
			Requires = new string[2] { "patch-a", "patch-c" },
			BundleWith = new string[0]
		}
	};

	public static string GetGameDir()
	{
		return Program.RootDir.TrimEnd(new char[] { '\\' });
	}

	public static string GetDataDir()
	{
		return Path.Combine(GetGameDir(), "Data");
	}

	public static string GetCacheDir()
	{
		return Path.Combine(GetDataDir(), DefaultCacheFolderName);
	}

	public static string GetWowExePath()
	{
		return Path.Combine(GetGameDir(), "Wow.exe");
	}

	public static string GetWowBackupPath()
	{
		return Path.Combine(GetGameDir(), "Wow.exe.laa.bak");
	}

	public static string GetManifestUrl()
	{
		string saved = Program.ReadIni("hd_manifest_url", "");
		if (string.IsNullOrWhiteSpace(saved))
		{
			return DefaultManifestUrl;
		}
		return saved.Trim();
	}

	public static void SaveManifestUrl(string url)
	{
		Program.WriteIni("hd_manifest_url", (url ?? "").Trim());
	}

	public static string GetEnabledPath(HdModule mod)
	{
		return Path.Combine(GetDataDir(), mod.FileName);
	}

	public static string GetDisabledPath(HdModule mod)
	{
		return Path.Combine(GetDataDir(), mod.FileName + ".disabled");
	}

	public static string GetCachePath(HdModule mod)
	{
		return Path.Combine(GetCacheDir(), mod.FileName);
	}

	public static ModuleState GetModuleState(HdModule mod)
	{
		if (mod == null || string.IsNullOrEmpty(mod.FileName))
		{
			return ModuleState.NotDownloaded;
		}
		if (File.Exists(GetEnabledPath(mod)))
		{
			return ModuleState.Enabled;
		}
		if (File.Exists(GetDisabledPath(mod)) || File.Exists(GetCachePath(mod)))
		{
			return ModuleState.Disabled;
		}
		return ModuleState.NotDownloaded;
	}

	public static string GetSummaryText()
	{
		int enabled = 0;
		int total = FallbackModules.Length;
		foreach (HdModule m in FallbackModules)
		{
			if (GetModuleState(m) == ModuleState.Enabled)
			{
				enabled++;
			}
		}
		bool laa = IsLargeAddressAware(GetWowExePath());
		if (enabled == 0)
		{
			return laa ? "原版画质 · 已启用 4GB" : "原版画质（未启用高清包）";
		}
		return string.Format("已启用 {0}/{1} 模块{2}", enabled, total, laa ? " · 4GB" : " · 未打4GB");
	}

	public static string GetDownloadUrl(HdManifest manifest, HdModule mod)
	{
		if (mod == null)
		{
			return "";
		}
		if (GetSourceMode() == "r2")
		{
			return OfficialR2BaseUrl + mod.FileName;
		}
		if (!string.IsNullOrWhiteSpace(mod.Url))
		{
			return mod.Url.Trim();
		}
		if (manifest != null && !string.IsNullOrWhiteSpace(manifest.BaseUrl))
		{
			string b = manifest.BaseUrl.Trim();
			if (!b.EndsWith("/"))
			{
				b += "/";
			}
			return b + mod.FileName;
		}
		return MirrorBaseUrl + mod.FileName;
	}

	public static void EnableModule(HdModule mod)
	{
		string enabled = GetEnabledPath(mod);
		if (File.Exists(enabled))
		{
			return;
		}
		Directory.CreateDirectory(GetDataDir());
		string disabled = GetDisabledPath(mod);
		string cached = GetCachePath(mod);
		if (File.Exists(disabled))
		{
			File.Move(disabled, enabled);
		}
		else if (File.Exists(cached))
		{
			File.Move(cached, enabled);
		}
		else
		{
			throw new FileNotFoundException("未找到已下载的模块文件：" + mod.FileName);
		}
	}

	public static void DisableModule(HdModule mod)
	{
		string enabled = GetEnabledPath(mod);
		if (!File.Exists(enabled))
		{
			return;
		}
		string disabled = GetDisabledPath(mod);
		if (File.Exists(disabled))
		{
			File.Delete(disabled);
		}
		File.Move(enabled, disabled);
	}

	public static void DeleteModuleFiles(HdModule mod)
	{
		string[] paths = new string[3]
		{
			GetEnabledPath(mod),
			GetDisabledPath(mod),
			GetCachePath(mod)
		};
		foreach (string p in paths)
		{
			if (File.Exists(p))
			{
				File.Delete(p);
			}
		}
	}

	public static HdManifest FetchManifest(string url, out string error)
	{
		error = null;
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
			req.Timeout = 8000;
			req.ReadWriteTimeout = 8000;
			req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
			{
				string json = sr.ReadToEnd();
				HdManifest parsed = ParseManifestJson(json);
				if (parsed.Modules.Count == 0)
				{
					error = "清单中未包含任何模块。";
					return CreateFallbackManifest();
				}
				return parsed;
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return CreateFallbackManifest();
		}
	}

	public static HdManifest CreateFallbackManifest()
	{
		HdManifest m = new HdManifest
		{
			ManifestVersion = "fallback",
			SourceName = "Project Reforged WotLK v1.7.2（离线清单）",
			UpdatedAt = "2026-12-16"
		};
		m.Modules.AddRange(FallbackModules);
		return m;
	}

	private static HdManifest ParseManifestJson(string json)
	{
		HdManifest manifest = new HdManifest();
		manifest.ManifestVersion = MatchJsonString(json, "version");
		manifest.BaseUrl = MatchJsonString(json, "base_url");
		manifest.SourceName = MatchJsonString(json, "name");
		manifest.UpdatedAt = MatchJsonString(json, "updated_at");

		string arrBody = ExtractJsonArray(json, "modules");
		if (string.IsNullOrEmpty(arrBody))
		{
			return manifest;
		}
		foreach (Match objMatch in Regex.Matches(arrBody, "\\{([^}]*)\\}", RegexOptions.Singleline))
		{
			string obj = objMatch.Groups[1].Value;
			string key = MatchJsonString(obj, "key");
			string file = MatchJsonString(obj, "file");
			if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(file))
			{
				continue;
			}
			HdModule mod = new HdModule
			{
				Key = key,
				Name = MatchJsonString(obj, "name"),
				FileName = file,
				Version = MatchJsonString(obj, "version"),
				Category = MatchJsonString(obj, "category"),
				Description = MatchJsonString(obj, "description"),
				Url = MatchJsonString(obj, "url"),
				Sha256 = MatchJsonString(obj, "sha256"),
				SizeBytes = MatchJsonLong(obj, "size_bytes"),
				Requires = MatchJsonStringArray(obj, "requires"),
				BundleWith = MatchJsonStringArray(obj, "bundle_with")
			};
			if (string.IsNullOrEmpty(mod.Name))
			{
				mod.Name = mod.FileName;
			}
			manifest.Modules.Add(mod);
		}
		return manifest;
	}

	private static string ExtractJsonArray(string json, string field)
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
				if (esc)
				{
					esc = false;
				}
				else if (c == '\\')
				{
					esc = true;
				}
				else if (c == '"')
				{
					inStr = false;
				}
				continue;
			}
			if (c == '"')
			{
				inStr = true;
			}
			else if (c == '[')
			{
				depth++;
			}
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

	private static string MatchJsonString(string text, string field)
	{
		Match m = Regex.Match(text, "\"" + Regex.Escape(field) + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
		if (!m.Success)
		{
			return "";
		}
		return Regex.Unescape(m.Groups[1].Value);
	}

	private static long MatchJsonLong(string text, string field)
	{
		Match m = Regex.Match(text, "\"" + Regex.Escape(field) + "\"\\s*:\\s*(\\d+)");
		long val;
		if (m.Success && long.TryParse(m.Groups[1].Value, out val))
		{
			return val;
		}
		return 0L;
	}

	private static string[] MatchJsonStringArray(string text, string field)
	{
		Match m = Regex.Match(text, "\"" + Regex.Escape(field) + "\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
		if (!m.Success)
		{
			return new string[0];
		}
		List<string> list = new List<string>();
		foreach (Match item in Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\""))
		{
			list.Add(item.Groups[1].Value);
		}
		return list.ToArray();
	}

	public static string ComputeSha256(string filePath)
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
			return sb.ToString();
		}
	}

	public static bool IsLargeAddressAware(string exePath)
	{
		try
		{
			if (!File.Exists(exePath))
			{
				return false;
			}
			using (FileStream fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			using (BinaryReader br = new BinaryReader(fs))
			{
				if (fs.Length < 0x100)
				{
					return false;
				}
				fs.Position = 0x3C;
				int peOffset = br.ReadInt32();
				if (peOffset <= 0 || peOffset + 24 >= fs.Length)
				{
					return false;
				}
				fs.Position = peOffset;
				if (br.ReadUInt32() != 0x00004550) // "PE\0\0"
				{
					return false;
				}
				fs.Position = peOffset + 4 + 18; // IMAGE_FILE_HEADER.Characteristics
				ushort characteristics = br.ReadUInt16();
				return (characteristics & IMAGE_FILE_LARGE_ADDRESS_AWARE) != 0;
			}
		}
		catch
		{
			return false;
		}
	}

	public static bool SetLargeAddressAware(string exePath, bool enable, out string message)
	{
		try
		{
			if (!File.Exists(exePath))
			{
				message = "未找到 Wow.exe：" + exePath;
				return false;
			}
			string bak = GetWowBackupPath();
			if (enable && !File.Exists(bak))
			{
				File.Copy(exePath, bak, true);
			}
			using (FileStream fs = new FileStream(exePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
			using (BinaryReader br = new BinaryReader(fs))
			using (BinaryWriter bw = new BinaryWriter(fs))
			{
				fs.Position = 0x3C;
				int peOffset = br.ReadInt32();
				fs.Position = peOffset;
				if (br.ReadUInt32() != 0x00004550)
				{
					message = "Wow.exe PE 头校验失败。";
					return false;
				}
				long charPos = peOffset + 4 + 18;
				fs.Position = charPos;
				ushort characteristics = br.ReadUInt16();
				ushort updated = enable
					? (ushort)(characteristics | IMAGE_FILE_LARGE_ADDRESS_AWARE)
					: (ushort)(characteristics & ~IMAGE_FILE_LARGE_ADDRESS_AWARE);
				fs.Position = charPos;
				bw.Write(updated);
			}
			message = enable
				? "已为 Wow.exe 开启 4GB 内存（LAA）标志，并已备份为 Wow.exe.laa.bak。"
				: "已关闭 Wow.exe 的 4GB 内存（LAA）标志。";
			return true;
		}
		catch (Exception ex)
		{
			message = "修改 Wow.exe 失败（请确认游戏已关闭）：" + ex.Message;
			return false;
		}
	}

	public static string FormatBytes(long bytes)
	{
		if (bytes <= 0)
		{
			return "未知大小";
		}
		double mb = bytes / 1024.0 / 1024.0;
		if (mb >= 1024.0)
		{
			return (mb / 1024.0).ToString("0.00") + " GB";
		}
		return mb.ToString("0.0") + " MB";
	}
}
