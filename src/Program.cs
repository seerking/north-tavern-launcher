using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Cache;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class Program
{
	public class LineInfo
	{
		public string Key;

		public string Label;

		public string Host;
	}

	public class RecommendedFont
	{
		public string Key;

		public string Name;

		public string FileName;

		public long SizeBytes;

		public string Note;
	}

	public class GameFontOption
	{
		public string Key;

		public string Name;

		public string FileName;
	}

	public class FontCategory
	{
		public string Key;

		public string Name;

		public string IniKey;

		public string[] Slots;

		public string Desc;

		public string RecTip;
	}

	public class UpdateInfo
	{
		public bool ok;

		public bool hasNew;

		public string latest;

		public string url;

		public string error;
	}

		public const string AppVersion = "2.8.13";

	public const string AppDisplayName = "北境酒馆登录器";

	public const string Website = "https://wow.0910.men";

	public const string DefaultUpdateUrl = "https://wow.0910.men/launcher/version.txt";

	public const string DefaultDownloadUrl = "https://wow.0910.men/launcher/北境酒馆登录器.exe";

	public const int AuthPort = 3724;

	public const string AutoKey = "auto";

	public const string AutoLabel = "自动选择（韩服）";

	public const string FontPackBaseUrl = "https://wow-dl.0910.men/launcher/fonts/";

	public const string DefaultGameFontKey = "default";

	public const int BackupKeep = 5;

	public static readonly LineInfo[] Lines = new LineInfo[3]
	{
		new LineInfo
		{
			Key = "public",
			Label = "韩国 SLB（默认推荐）",
			Host = "your-server.example.com"
		},
		new LineInfo
		{
			Key = "kr_tailscale",
			Label = "内网 Tailscale（100）",
			Host = "your-server.example.com"
		},
		new LineInfo
		{
			Key = "lan",
			Label = "局域网（192）",
			Host = "your-server.example.com"
		}
	};

	public static readonly RecommendedFont[] RecommendedFonts = new RecommendedFont[4]
	{
		new RecommendedFont
		{
			Key = "nowar_sans_500",
			Name = "有爱黑体 500",
			FileName = "WarSansTT-Neut-500.ttf",
			SizeBytes = 8440448L,
			Note = "TrueType 轮廓 · 官方 War Sans（有爱黑体 TT 精简版），聊天与界面首选"
		},
		new RecommendedFont
		{
			Key = "nowar_sans_700",
			Name = "有爱黑体 700",
			FileName = "WarSansTT-Neut-700.ttf",
			SizeBytes = 8458688L,
			Note = "TrueType 轮廓 · 粗体，暴击数字醒目，战斗字体首选"
		},
		new RecommendedFont
		{
			Key = "nowar_cnc_500",
			Name = "有爱锐方 500",
			FileName = "NowarCnC-CN-500.ttf",
			SizeBytes = 21403752L,
			Note = "500 中等 · TrueType 轮廓，边缘锐利，低分辨率/小字号表现好"
		},
		new RecommendedFont
		{
			Key = "nowar_round_500",
			Name = "有爱圆体 500",
			FileName = "NowarRounded-Neut-500.ttf",
			SizeBytes = 19208040L,
			Note = "500 中等 · TrueType 轮廓，圆润柔和，长时间看任务/聊天不累"
		}
	};

	private static readonly string[] ChatRecommendedKeys = new string[3] { "nowar_sans_500", "nowar_round_500", "nowar_cnc_500" };

	private static readonly string[] CombatRecommendedKeys = new string[3] { "nowar_sans_700", "nowar_cnc_500", "nowar_round_500" };

	private static readonly string[] UiRecommendedKeys = new string[3] { "nowar_sans_500", "nowar_cnc_500", "nowar_round_500" };

	public static readonly GameFontOption[] GameFontPresets = new GameFontOption[13]
	{
		new GameFontOption
		{
			Key = "simhei",
			Name = "黑体",
			FileName = "simhei.ttf"
		},
		new GameFontOption
		{
			Key = "simkai",
			Name = "楷体",
			FileName = "simkai.ttf"
		},
		new GameFontOption
		{
			Key = "simfang",
			Name = "仿宋",
			FileName = "simfang.ttf"
		},
		new GameFontOption
		{
			Key = "simyou",
			Name = "幼圆",
			FileName = "simyou.ttf"
		},
		new GameFontOption
		{
			Key = "deng",
			Name = "等线",
			FileName = "Deng.ttf"
		},
		new GameFontOption
		{
			Key = "stxihei",
			Name = "华文细黑",
			FileName = "STXIHEI.TTF"
		},
		new GameFontOption
		{
			Key = "stkaiti",
			Name = "华文楷体",
			FileName = "STKAITI.TTF"
		},
		new GameFontOption
		{
			Key = "stzhongs",
			Name = "华文中宋",
			FileName = "STZHONGS.TTF"
		},
		new GameFontOption
		{
			Key = "stxingkai",
			Name = "华文行楷",
			FileName = "STXINGKA.TTF"
		},
		new GameFontOption
		{
			Key = "stliti",
			Name = "华文隶书",
			FileName = "STLITI.TTF"
		},
		new GameFontOption
		{
			Key = "fzshuti",
			Name = "方正舒体",
			FileName = "FZSTK.TTF"
		},
		new GameFontOption
		{
			Key = "fzyaoti",
			Name = "方正姚体",
			FileName = "FZYTK.TTF"
		},
		new GameFontOption
		{
			Key = "stsong",
			Name = "华文宋体",
			FileName = "STSONG.TTF"
		}
	};

	public static readonly FontCategory[] FontCategories = new FontCategory[3]
	{
		new FontCategory
		{
			Key = "chat",
			Name = "聊天字体",
			IniKey = "font_chat",
			Slots = new string[1] { "ARHei.TTF" },
			Desc = "影响：聊天框文字、物品与技能说明",
			RecTip = "推荐：有爱黑体 500（中等首选）· 有爱圆体 500 · 有爱锐方 500"
		},
		new FontCategory
		{
			Key = "combat",
			Name = "战斗字体",
			IniKey = "font_combat",
			Slots = new string[3] { "ARKai_C.TTF", "SKURRI.TTF", "ZYKai_C.ttf" },
			Desc = "影响：战斗伤害飘字、血条/资源条战斗数字",
			RecTip = "推荐：有爱黑体 700（粗体首选）· 有爱锐方 500 · 有爱圆体 500"
		},
		new FontCategory
		{
			Key = "ui",
			Name = "界面字体",
			IniKey = "font_ui",
			Slots = new string[6] { "ARKai_T.TTF", "FRIZQT__.TTF", "ARIALN.TTF", "MORPHEUS.TTF", "ZYHei.ttf", "ZYKai_T.ttf" },
			Desc = "影响：主界面、任务与邮件、NPC/物品/技能名、拍卖价格",
			RecTip = "推荐：有爱黑体 500（首选）· 有爱锐方 500 · 有爱圆体 500"
		}
	};

	public static string RecommendedFontsDir => Path.Combine(GameFontsDir, "_recommended");

	public static string SystemFontsDir
	{
		get
		{
			string text = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			if (string.IsNullOrEmpty(text))
			{
				text = "C:\\Windows";
			}
			return Path.Combine(text, "Fonts");
		}
	}

	public static string GameFontsDir => Path.Combine(RootDir, "Fonts");

	public static string GameFontBackupDir => Path.Combine(GameFontsDir, "_orig_backup");

	private static string rootDirOverride;

	// v2.8.0：支持自动寻找 Wow.exe 与多客户端切换。默认仍是启动器所在目录；定位或切换客户端后覆盖为所选游戏目录。
	public static string RootDir
	{
		get { return rootDirOverride ?? (AppDomain.CurrentDomain.BaseDirectory.TrimEnd(new char[1] { '\\' }) + "\\"); }
		set { rootDirOverride = string.IsNullOrWhiteSpace(value) ? null : (GameRootManager.NormalizeDir(value).TrimEnd(new char[] { '\\' }) + "\\"); }
	}

	private static string IniPath => Path.Combine(RootDir, "launcher.ini");

	public static string[] GetAllGameFontSlots()
	{
		List<string> list = new List<string>();
		FontCategory[] fontCategories = FontCategories;
		foreach (FontCategory fontCategory in fontCategories)
		{
			string[] slots = fontCategory.Slots;
			foreach (string item in slots)
			{
				if (!list.Contains(item))
				{
					list.Add(item);
				}
			}
		}
		return list.ToArray();
	}

	public static FontCategory FindFontCategory(string key)
	{
		FontCategory[] fontCategories = FontCategories;
		foreach (FontCategory fontCategory in fontCategories)
		{
			if (string.Equals(fontCategory.Key, key, StringComparison.OrdinalIgnoreCase))
			{
				return fontCategory;
			}
		}
		return null;
	}

	public static bool IsDefaultFontKey(string key)
	{
		if (!string.IsNullOrEmpty(key))
		{
			return string.Equals(key, "default", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string GetSavedCategoryFont(FontCategory cat)
	{
		string text = ReadIni(cat.IniKey, "");
		if (text.Length > 0)
		{
			return text;
		}
		string text2 = ReadIni("gamefont", "");
		if (text2.Length > 0)
		{
			return text2;
		}
		return "default";
	}

	public static string GetFontDisplayName(string key)
	{
		if (IsDefaultFontKey(key))
		{
			return "默认（有爱字体）";
		}
		if (key.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
		{
			return "自定义（" + Path.GetFileName(key.Substring(7)) + "）";
		}
		RecommendedFont recommendedFont = FindRecommendedFont(key);
		if (recommendedFont != null)
		{
			return recommendedFont.Name;
		}
		GameFontOption gameFontOption = FindGameFontOption(key);
		if (gameFontOption != null)
		{
			return gameFontOption.Name;
		}
		return key;
	}

	public static string ResolveFontSourcePath(string key)
	{
		if (IsDefaultFontKey(key))
		{
			return null;
		}
		if (key.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
		{
			return key.Substring(7);
		}
		RecommendedFont recommendedFont = FindRecommendedFont(key);
		if (recommendedFont != null)
		{
			return GetRecommendedFontPath(recommendedFont);
		}
		GameFontOption gameFontOption = FindGameFontOption(key);
		if (gameFontOption == null)
		{
			return null;
		}
		return Path.Combine(SystemFontsDir, gameFontOption.FileName);
	}

	public static RecommendedFont FindRecommendedFont(string key)
	{
		RecommendedFont[] recommendedFonts = RecommendedFonts;
		foreach (RecommendedFont recommendedFont in recommendedFonts)
		{
			if (string.Equals(recommendedFont.Key, key, StringComparison.OrdinalIgnoreCase))
			{
				return recommendedFont;
			}
		}
		return null;
	}

	public static string GetRecommendedFontPath(RecommendedFont rf)
	{
		return Path.Combine(RecommendedFontsDir, rf.FileName);
	}

	public static List<RecommendedFont> GetCategoryRecommendedFonts(FontCategory cat)
	{
		string[] array = UiRecommendedKeys;
		if (cat != null && cat.Key == "chat")
		{
			array = ChatRecommendedKeys;
		}
		else if (cat != null && cat.Key == "combat")
		{
			array = CombatRecommendedKeys;
		}
		List<RecommendedFont> list = new List<RecommendedFont>();
		string[] array2 = array;
		foreach (string key in array2)
		{
			RecommendedFont recommendedFont = FindRecommendedFont(key);
			if (recommendedFont != null)
			{
				list.Add(recommendedFont);
			}
		}
		return list;
	}

	public static List<RecommendedFont> GetMissingRecommendedFonts()
	{
		List<RecommendedFont> list = new List<RecommendedFont>();
		RecommendedFont[] recommendedFonts = RecommendedFonts;
		foreach (RecommendedFont recommendedFont in recommendedFonts)
		{
			if (!File.Exists(GetRecommendedFontPath(recommendedFont)))
			{
				list.Add(recommendedFont);
			}
		}
		return list;
	}

	public static bool DownloadRecommendedFont(RecommendedFont rf, out string error)
	{
		error = null;
		string text = GetRecommendedFontPath(rf) + ".part";
		try
		{
			string recommendedFontsDir = RecommendedFontsDir;
			if (!Directory.Exists(recommendedFontsDir))
			{
				Directory.CreateDirectory(recommendedFontsDir);
			}
			string recommendedFontPath = GetRecommendedFontPath(rf);
			if (File.Exists(text))
			{
				File.Delete(text);
			}
			using (WebClient webClient = new WebClient())
			{
				webClient.Headers.Add("User-Agent", "NorthTavernLauncher/" + AppVersion);
				webClient.DownloadFile("https://wow-dl.0910.men/launcher/fonts/" + rf.FileName, text);
			}
			if (!ValidateTtf(text, out var error2))
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
				error = error2;
				return false;
			}
			if (File.Exists(recommendedFontPath))
			{
				File.Delete(recommendedFontPath);
			}
			File.Move(text, recommendedFontPath);
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
			return false;
		}
	}

	public static string DescribeFontSetup()
	{
		string savedCategoryFont = GetSavedCategoryFont(FontCategories[0]);
		string savedCategoryFont2 = GetSavedCategoryFont(FontCategories[1]);
		string savedCategoryFont3 = GetSavedCategoryFont(FontCategories[2]);
		if (IsDefaultFontKey(savedCategoryFont) && IsDefaultFontKey(savedCategoryFont2) && IsDefaultFontKey(savedCategoryFont3))
		{
			return "默认（有爱字体）";
		}
		if (string.Equals(savedCategoryFont, savedCategoryFont2, StringComparison.OrdinalIgnoreCase) && string.Equals(savedCategoryFont2, savedCategoryFont3, StringComparison.OrdinalIgnoreCase))
		{
			string text = "统一：" + GetFontDisplayName(savedCategoryFont);
			if (text.Length > 13)
			{
				text = text.Substring(0, 12) + "…";
			}
			return text;
		}
		return "已分别设置（聊天/战斗/界面）";
	}

	public static GameFontOption FindGameFontOption(string key)
	{
		GameFontOption[] gameFontPresets = GameFontPresets;
		foreach (GameFontOption gameFontOption in gameFontPresets)
		{
			if (string.Equals(gameFontOption.Key, key, StringComparison.OrdinalIgnoreCase))
			{
				return gameFontOption;
			}
		}
		return null;
	}

	private static void EnsureGameFontBackup()
	{
		string gameFontsDir = GameFontsDir;
		if (!Directory.Exists(gameFontsDir))
		{
			Directory.CreateDirectory(gameFontsDir);
		}
		string gameFontBackupDir = GameFontBackupDir;
		string path = Path.Combine(gameFontBackupDir, "manifest.txt");
		if (File.Exists(path))
		{
			return;
		}
		Directory.CreateDirectory(gameFontBackupDir);
		List<string> list = new List<string>();
		string[] allGameFontSlots = GetAllGameFontSlots();
		foreach (string text in allGameFontSlots)
		{
			string text2 = Path.Combine(gameFontsDir, text);
			if (File.Exists(text2))
			{
				File.Copy(text2, Path.Combine(gameFontBackupDir, text), overwrite: true);
				list.Add(text);
			}
		}
		File.WriteAllLines(path, list.ToArray(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	public static void ApplyCategoryFont(FontCategory cat, string sourceFontPath)
	{
		EnsureGameFontBackup();
		string[] slots = cat.Slots;
		foreach (string path in slots)
		{
			File.Copy(sourceFontPath, Path.Combine(GameFontsDir, path), overwrite: true);
		}
	}

	private static HashSet<string> ReadOriginalFontManifest()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string path = Path.Combine(GameFontBackupDir, "manifest.txt");
		if (File.Exists(path))
		{
			string[] array = File.ReadAllLines(path);
			foreach (string text in array)
			{
				if (text.Trim().Length > 0)
				{
					hashSet.Add(text.Trim());
				}
			}
		}
		return hashSet;
	}

	public static void RestoreCategoryFont(FontCategory cat)
	{
		string path = Path.Combine(GameFontBackupDir, "manifest.txt");
		if (!File.Exists(path))
		{
			return;
		}
		HashSet<string> hashSet = ReadOriginalFontManifest();
		string gameFontBackupDir = GameFontBackupDir;
		string gameFontsDir = GameFontsDir;
		string[] slots = cat.Slots;
		foreach (string text in slots)
		{
			string text2 = Path.Combine(gameFontsDir, text);
			if (hashSet.Contains(text))
			{
				string text3 = Path.Combine(gameFontBackupDir, text);
				if (File.Exists(text3))
				{
					File.Copy(text3, text2, overwrite: true);
				}
			}
			else if (File.Exists(text2))
			{
				File.Delete(text2);
			}
		}
	}

	public static void RestoreDefaultGameFont()
	{
		FontCategory[] fontCategories = FontCategories;
		foreach (FontCategory cat in fontCategories)
		{
			RestoreCategoryFont(cat);
		}
	}

	public static bool HasGameFontBackup()
	{
		return File.Exists(Path.Combine(GameFontBackupDir, "manifest.txt"));
	}

	public static bool IsOpenTypeCffFile(string path)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (fileStream.Length < 4)
			{
				return false;
			}
			byte[] array = new byte[4];
			if (fileStream.Read(array, 0, 4) != 4)
			{
				return false;
			}
			return array[0] == 79 && array[1] == 84 && array[2] == 84 && array[3] == 79;
		}
		catch
		{
			return false;
		}
	}

	public static List<string> RepairUnsafeAppliedFonts()
	{
		List<string> list = new List<string>();
		if (!HasGameFontBackup())
		{
			return list;
		}
		FontCategory[] fontCategories = FontCategories;
		foreach (FontCategory fontCategory in fontCategories)
		{
			bool flag = false;
			string[] slots = fontCategory.Slots;
			foreach (string path in slots)
			{
				string path2 = Path.Combine(GameFontsDir, path);
				if (File.Exists(path2) && IsOpenTypeCffFile(path2))
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				try
				{
					RestoreCategoryFont(fontCategory);
					WriteIni(fontCategory.IniKey, "default");
					list.Add(fontCategory.Name);
				}
				catch
				{
				}
			}
		}
		return list;
	}

	public static bool ValidateTtf(string path, out string error)
	{
		error = null;
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (fileStream.Length < 12)
			{
				error = "文件太小，不是有效的 TTF 字体。";
				return false;
			}
			byte[] array = new byte[4];
			fileStream.Read(array, 0, 4);
			if (array[0] == 116 && array[1] == 116 && array[2] == 99 && array[3] == 102)
			{
				error = "这是字体集合（.ttc），请选择单体 .ttf 字体文件。";
				return false;
			}
			bool flag = (array[0] == 0 && array[1] == 1 && array[2] == 0 && array[3] == 0) || (array[0] == 116 && array[1] == 114 && array[2] == 117 && array[3] == 101);
			if (array[0] == 79 && array[1] == 84 && array[2] == 84 && array[3] == 79)
			{
				error = "这是 OpenType/CFF 轮廓（OTTO）字体，3.3.5a 客户端加载这类字体可能直接崩溃（有爱黑体、有爱独逸官方原版包就是这种格式，已实测会崩）。\r\n请改用 TrueType 轮廓的字体：启动器推荐的「有爱黑体（TT 版）」「有爱锐方」「有爱圆体」，或系统自带的黑体/楷体/仿宋等。";
				return false;
			}
			if (!flag)
			{
				error = "不是有效的 TrueType 字体文件。";
				return false;
			}
			try
			{
				if (!TtfCoversChinese(fileStream))
				{
					error = "该字体不包含常用中文字形（检测不到“北”或“中”），进入游戏后会显示成方块。";
					return false;
				}
			}
			catch
			{
				error = "字体 cmap 表结构损坏，无法安全加载。";
				return false;
			}
		}
		catch (Exception ex)
		{
			error = "无法读取字体文件：" + ex.Message;
			return false;
		}
		return true;
	}

	private static int ReadU16(Stream s)
	{
		int num = s.ReadByte();
		int num2 = s.ReadByte();
		if (num < 0 || num2 < 0)
		{
			return -1;
		}
		return (num << 8) | num2;
	}

	private static long ReadU32(Stream s)
	{
		long num = ReadU16(s);
		long num2 = ReadU16(s);
		if (num < 0 || num2 < 0)
		{
			return -1L;
		}
		return (num << 16) | num2;
	}

	private static bool TtfCoversChinese(FileStream fs)
	{
		fs.Position = 4L;
		int num = ReadU16(fs);
		long num2 = -1L;
		for (int i = 0; i < num; i++)
		{
			fs.Position = 12 + i * 16;
			byte[] array = new byte[4];
			if (fs.Read(array, 0, 4) != 4)
			{
				break;
			}
			ReadU32(fs);
			long num3 = ReadU32(fs);
			ReadU32(fs);
			if (array[0] == 99 && array[1] == 109 && array[2] == 97 && array[3] == 112)
			{
				num2 = num3;
				break;
			}
		}
		if (num2 < 0)
		{
			return true;
		}
		fs.Position = num2 + 2;
		int num4 = ReadU16(fs);
		List<long> list = new List<long>();
		List<long> list2 = new List<long>();
		for (int j = 0; j < num4; j++)
		{
			fs.Position = num2 + 4 + j * 8;
			ReadU16(fs);
			ReadU16(fs);
			long num5 = ReadU32(fs);
			if (num5 >= 0)
			{
				long item = (fs.Position = num2 + num5);
				switch (ReadU16(fs))
				{
				case 12:
					list.Add(item);
					break;
				case 4:
					list2.Add(item);
					break;
				}
			}
		}
		int[] array2 = new int[2] { 21271, 20013 };
		int[] array3 = array2;
		foreach (int cp in array3)
		{
			bool flag = false;
			foreach (long item2 in list)
			{
				if (Cmap12Has(fs, item2, cp))
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				foreach (long item3 in list2)
				{
					if (Cmap4Has(fs, item3, cp))
					{
						flag = true;
						break;
					}
				}
			}
			if (!flag)
			{
				return false;
			}
		}
		return true;
	}

	private static bool Cmap12Has(FileStream fs, long off, int cp)
	{
		fs.Position = off;
		if (ReadU16(fs) != 12)
		{
			return false;
		}
		ReadU16(fs);
		ReadU32(fs);
		ReadU32(fs);
		long num = ReadU32(fs);
		if (num <= 0)
		{
			return false;
		}
		long num2 = 0L;
		long num3 = num - 1;
		while (num2 <= num3)
		{
			long num4 = (num2 + num3) / 2;
			fs.Position = off + 16 + num4 * 12;
			long num5 = ReadU32(fs);
			long num6 = ReadU32(fs);
			ReadU32(fs);
			if (cp < num5)
			{
				num3 = num4 - 1;
				continue;
			}
			if (cp > num6)
			{
				num2 = num4 + 1;
				continue;
			}
			return true;
		}
		return false;
	}

	private static bool Cmap4Has(FileStream fs, long off, int cp)
	{
		fs.Position = off;
		if (ReadU16(fs) != 4)
		{
			return false;
		}
		ReadU16(fs);
		ReadU16(fs);
		int num = ReadU16(fs);
		int num2 = num / 2;
		long num3 = off + 14;
		long num4 = num3 + num + 2;
		long num5 = num4 + num;
		long num6 = num5 + num;
		for (int i = 0; i < num2; i++)
		{
			fs.Position = num3 + i * 2;
			int num7 = ReadU16(fs);
			if (cp <= num7)
			{
				fs.Position = num4 + i * 2;
				int num8 = ReadU16(fs);
				if (cp < num8)
				{
					return false;
				}
				fs.Position = num5 + i * 2;
				int num9 = ReadU16(fs);
				fs.Position = num6 + i * 2;
				int num10 = ReadU16(fs);
				if (num10 == 0)
				{
					return ((cp + num9) & 0xFFFF) != 0;
				}
				long position = num6 + i * 2 + num10 + 2L * (long)(cp - num8);
				fs.Position = position;
				int num11 = ReadU16(fs);
				if (num11 <= 0)
				{
					return false;
				}
				return ((num11 + num9) & 0xFFFF) != 0;
			}
		}
		return false;
	}

	public static string GetDesktopShortcutPath()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
		if (string.IsNullOrEmpty(folderPath))
		{
			folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
		}
		return Path.Combine(folderPath, "北境酒馆登录器.lnk");
	}

	public static string CreateDesktopShortcut()
	{
		string desktopShortcutPath = GetDesktopShortcutPath();
		string directoryName = Path.GetDirectoryName(desktopShortcutPath);
		if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
		if (typeFromProgID == null)
		{
			throw new Exception("系统缺少 WScript.Shell 组件");
		}
		object target = Activator.CreateInstance(typeFromProgID);
		object obj = typeFromProgID.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, target, new object[1] { desktopShortcutPath });
		Type type = obj.GetType();
		type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, obj, new object[1] { Application.ExecutablePath });
		type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, obj, new object[1] { RootDir });
		type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, obj, new object[1] { Application.ExecutablePath + ",0" });
		type.InvokeMember("Description", BindingFlags.SetProperty, null, obj, new object[1] { "北境酒馆登录器 · WoW 3.3.5a 启动器" });
		type.InvokeMember("Save", BindingFlags.InvokeMethod, null, obj, null);
		return desktopShortcutPath;
	}

	[STAThread]
	private static void Main(string[] args)
	{
		try
		{
			ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		}
		catch
		{
		}
		// 启动前先做一次毫秒级游戏目录定位（exe 同级有效 Wow.exe 则原样保留；否则读本地记忆路径或快扫），GUI 与 --fix 共用
		EnsureStartupGameRoot();
		bool flag = false;
		if (args != null && args.Length > 0 && args[0] == "--fix")
		{
			flag = true;
		}
		if (flag)
		{
			LineInfo lineInfo = ResolveLine(GetSavedLine(), out var _);
			if (lineInfo == null)
			{
				lineInfo = FindLine(GetSavedLine());
			}
			if (lineInfo == null)
			{
				lineInfo = Lines[0];
			}
			FixConfig(lineInfo.Host);
			ClearCache();
		}
		else
		{
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			// 捕获 UI 线程意外异常：写入日志而不是反复弹 Windows 原生「参数无效/继续/退出」崩溃框
			Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
			Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs args) { LogUiException(args.Exception); };
			Application.Run((Form)(object)new LauncherForm());
		}
	}

	private static void EnsureStartupGameRoot()
	{
		try
		{
			string initReason;
			if (!GameRootManager.IsValidWowClient(RootDir, out initReason))
			{
				string saved = GameRootManager.ReadLocalIni("game_root", "");
				if (!string.IsNullOrEmpty(saved) && GameRootManager.IsValidWowClient(saved, out initReason))
				{
					RootDir = saved;
				}
				else
				{
					List<string> quickFound = GameRootManager.ScanClients(false, 650);
					if (quickFound.Count > 0)
					{
						RootDir = quickFound[0];
						GameRootManager.RememberRoot(quickFound[0]);
					}
				}
			}
		}
		catch { }
	}

	public static void LogUiException(Exception ex)
	{
		try
		{
			if (ex == null) return;
			string logPath = GameRootManager.ErrorLogPath;
			if (File.Exists(logPath) && new FileInfo(logPath).Length > 1048576)
			{
				File.WriteAllText(logPath, "");
			}
			File.AppendAllText(logPath, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "]\r\n" + ex + "\r\n\r\n", Encoding.UTF8);
		}
		catch { }
	}

	public static string ReadIni(string key, string def)
	{
		try
		{
			if (!File.Exists(IniPath))
			{
				return def;
			}
			string[] array = File.ReadAllLines(IniPath, Encoding.UTF8);
			string[] array2 = array;
			foreach (string text in array2)
			{
				int num = text.IndexOf('=');
				if (num > 0 && string.Equals(text.Substring(0, num).Trim(), key, StringComparison.OrdinalIgnoreCase))
				{
					return text.Substring(num + 1).Trim();
				}
			}
		}
		catch
		{
		}
		return def;
	}

	public static void WriteIni(string key, string value)
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder();
			bool flag = false;
			if (File.Exists(IniPath))
			{
				string[] array = File.ReadAllLines(IniPath, Encoding.UTF8);
				string[] array2 = array;
				foreach (string text in array2)
				{
					int num = text.IndexOf('=');
					if (num > 0 && string.Equals(text.Substring(0, num).Trim(), key, StringComparison.OrdinalIgnoreCase))
					{
						stringBuilder.AppendLine(key + "=" + value);
						flag = true;
					}
					else if (text.Length > 0)
					{
						stringBuilder.AppendLine(text);
					}
				}
			}
			if (!flag)
			{
				stringBuilder.AppendLine(key + "=" + value);
			}
			File.WriteAllText(IniPath, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch
		{
		}
	}

	public static string GetSavedLine()
	{
		string text = ReadIni("line", "auto");
		if (FindLine(text) == null)
		{
			return "auto";
		}
		return text;
	}

	public static void SaveLine(string key)
	{
		WriteIni("line", key);
	}

	public static LineInfo FindLine(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return null;
		}
		LineInfo[] lines = Lines;
		foreach (LineInfo lineInfo in lines)
		{
			if (lineInfo.Key == key)
			{
				return lineInfo;
			}
		}
		return null;
	}

	public static bool Probe(string host, int timeoutMs)
	{
		TcpClient tcpClient = new TcpClient();
		try
		{
			IAsyncResult asyncResult = tcpClient.BeginConnect(host, 3724, null, null);
			if (!asyncResult.AsyncWaitHandle.WaitOne(timeoutMs, exitContext: false))
			{
				return false;
			}
			tcpClient.EndConnect(asyncResult);
			return tcpClient.Connected;
		}
		catch
		{
			return false;
		}
		finally
		{
			try
			{
				tcpClient.Close();
			}
			catch
			{
			}
		}
	}

	public static LineInfo ResolveLine(string mode, out bool fellBack)
	{
		fellBack = false;
		// 自动选择直接定义为韩服公网，不探测、不回落内网，避免在家内网先通导致 realmlist 连偏
		if (mode == "auto" || string.IsNullOrEmpty(mode))
		{
			return FindLine("public") ?? Lines[0];
		}
		LineInfo lineInfo = FindLine(mode);
		if (lineInfo != null && Probe(lineInfo.Host, 800))
		{
			return lineInfo;
		}
		fellBack = true;
		return FindLine("public") ?? Lines[0];
	}

	public static void FixConfig(string host)
	{
		WriteIni("last_host", host);
		string path = Path.Combine(RootDir, "Data");
		FixRealmlist(Path.Combine(path, "zhCN", "realmlist.wtf"), host);
		FixRealmlist(Path.Combine(path, "enUS", "realmlist.wtf"), host);
		UpdateConfigWtf(host);
	}

	private static void FixRealmlist(string path, string host)
	{
		string directoryName = Path.GetDirectoryName(path);
		if (directoryName == null || !Directory.Exists(directoryName))
		{
			return;
		}
		try
		{
			if (File.Exists(path))
			{
				string text = path + ".bak";
				if (!File.Exists(text))
				{
					File.Copy(path, text, overwrite: false);
				}
			}
			File.WriteAllText(path, "set realmlist " + host + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch
		{
		}
	}

	private static void UpdateConfigWtf(string host)
	{
		string path = Path.Combine(RootDir, "WTF\\Config.wtf");
		if (!File.Exists(path))
		{
			return;
		}
		try
		{
			string[] array = File.ReadAllLines(path, Encoding.UTF8);
			bool flag = false;
			bool flag2 = false;
			StringBuilder stringBuilder = new StringBuilder();
			string[] array2 = array;
			foreach (string text in array2)
			{
				string text2 = text.TrimStart(new char[0]);
				if (text2.StartsWith("SET realmList ", StringComparison.OrdinalIgnoreCase))
				{
					stringBuilder.AppendLine("SET realmList \"" + host + "\"");
					flag = true;
				}
				else if (text2.StartsWith("SET patchlist ", StringComparison.OrdinalIgnoreCase))
				{
					stringBuilder.AppendLine("SET patchlist \"" + host + "\"");
					flag2 = true;
				}
				else
				{
					stringBuilder.AppendLine(text);
				}
			}
			if (!flag)
			{
				stringBuilder.AppendLine("SET realmList \"" + host + "\"");
			}
			if (!flag2)
			{
				stringBuilder.AppendLine("SET patchlist \"" + host + "\"");
			}
			File.WriteAllText(path, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch
		{
		}
	}

	public class CacheClearResult
	{
		public string CacheDir;

		public bool CacheDirFound;

		public bool GameRunning;

		public int DeletedFiles;

		public int FailedFiles;

		public int RemainingFiles;

		public string Error;
	}

	public static bool IsWowRunning()
	{
		Process process = FindGameProcess();
		if (process == null)
		{
			return false;
		}
		process.Dispose();
		return true;
	}

	// 清理 Cache 并如实返回结果：游戏运行中不执行，未找到目录、删除失败都不报成功。
	public static CacheClearResult ClearCache()
	{
		CacheClearResult result = new CacheClearResult
		{
			CacheDir = Path.Combine(RootDir, "Cache")
		};
		if (IsWowRunning())
		{
			result.GameRunning = true;
			return result;
		}
		if (!Directory.Exists(result.CacheDir))
		{
			return result;
		}
		result.CacheDirFound = true;
		try
		{
			foreach (string file in Directory.GetFiles(result.CacheDir, "*", SearchOption.AllDirectories))
			{
				try
				{
					File.SetAttributes(file, FileAttributes.Normal);
					File.Delete(file);
					if (File.Exists(file))
					{
						result.FailedFiles++;
					}
					else
					{
						result.DeletedFiles++;
					}
				}
				catch
				{
					result.FailedFiles++;
				}
			}
			string[] directories = Directory.GetDirectories(result.CacheDir, "*", SearchOption.AllDirectories);
			Array.Sort(directories, (string a, string b) => b.Length.CompareTo(a.Length));
			foreach (string directory in directories)
			{
				try
				{
					Directory.Delete(directory, recursive: false);
				}
				catch
				{
				}
			}
			result.RemainingFiles = Directory.GetFiles(result.CacheDir, "*", SearchOption.AllDirectories).Length;
		}
		catch (Exception ex)
		{
			result.Error = ex.Message;
		}
		return result;
	}

	public static string BackupWtf()
	{
		string text = Path.Combine(RootDir, "WTF");
		if (!Directory.Exists(text))
		{
			return null;
		}
		string text2 = DateTime.Now.ToString("yyyyMMdd_HHmmss");
		string text3 = Path.Combine(RootDir, "WTF_Backup_" + text2 + ".zip");
		int num = 1;
		while (File.Exists(text3))
		{
			num++;
			text3 = Path.Combine(RootDir, "WTF_Backup_" + text2 + "_" + num + ".zip");
		}
		ZipFile.CreateFromDirectory(text, text3, CompressionLevel.Optimal, includeBaseDirectory: false);
		try
		{
			string[] files = Directory.GetFiles(RootDir, "WTF_Backup_*.zip");
			Array.Sort(files, StringComparer.Ordinal);
			int num2 = files.Length - 5;
			for (int i = 0; i < num2; i++)
			{
				try
				{
					File.Delete(files[i]);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return text3;
	}

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

	// 优先查找所选游戏目录下的 Wow.exe 进程（多客户端并存时只激活当前选中的那个客户端窗口）
	public static Process FindGameProcessInRoot(string rootDir)
	{
		try
		{
			if (string.IsNullOrEmpty(rootDir)) return null;
			string wantDir = rootDir.TrimEnd(new char[] { '\\' });
			Process[] all = Process.GetProcessesByName("Wow");
			foreach (Process p in all)
			{
				try
				{
					if (p.HasExited) continue;
					string dir = null;
					try { dir = Path.GetDirectoryName(p.MainModule.FileName); } catch { }
					if (!string.IsNullOrEmpty(dir) && string.Equals(dir.TrimEnd(new char[] { '\\' }), wantDir, StringComparison.OrdinalIgnoreCase))
					{
						return p;
					}
				}
				catch { }
			}
		}
		catch { }
		return null;
	}

	public static Process FindGameProcess()
	{
		try
		{
			Process inCurrent = FindGameProcessInRoot(RootDir);
			if (inCurrent != null) return inCurrent;

			Process[] processesByName = Process.GetProcessesByName("Wow");
			Process[] array = processesByName;
			foreach (Process process in array)
			{
				try
				{
					if (!process.HasExited)
					{
						return process;
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static void ActivateProcess(Process p)
	{
		try
		{
			p.Refresh();
			if (p.MainWindowHandle != IntPtr.Zero)
			{
				ShowWindow(p.MainWindowHandle, 9);
				SetForegroundWindow(p.MainWindowHandle);
			}
		}
		catch
		{
		}
	}

	public static string GetUpdateUrl()
	{
		return DefaultUpdateUrl;
	}

	public static UpdateInfo CheckUpdate()
	{
		UpdateInfo updateInfo = new UpdateInfo();
		updateInfo.ok = false;
		updateInfo.hasNew = false;
		updateInfo.latest = AppVersion;
		updateInfo.url = "https://wow.0910.men/launcher/北境酒馆登录器.exe";
		try
		{
			string updateUrl = GetUpdateUrl();
			HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(updateUrl);
			httpWebRequest.Timeout = 10000;
			httpWebRequest.ReadWriteTimeout = 10000;
			httpWebRequest.UserAgent = "NorthTavernLauncher/" + AppVersion;
			httpWebRequest.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			string text;
			using (WebResponse webResponse = httpWebRequest.GetResponse())
			{
				using StreamReader streamReader = new StreamReader(webResponse.GetResponseStream(), Encoding.UTF8);
				text = streamReader.ReadToEnd();
			}
			string[] array = text.Replace("\r", "").Split(new char[1] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length == 0)
			{
				updateInfo.error = "版本文件为空";
				return updateInfo;
			}
			string text2 = array[0].Trim().TrimStart(new char[2] { 'v', 'V' });
			if (text2.Length == 0)
			{
				updateInfo.error = "版本号格式不正确";
				return updateInfo;
			}
			updateInfo.latest = text2;
			if (array.Length > 1 && array[1].Trim().Length > 0)
			{
				Uri parsedUri;
				if (Uri.TryCreate(array[1].Trim(), UriKind.Absolute, out parsedUri) && parsedUri.Scheme == Uri.UriSchemeHttps && (string.Equals(parsedUri.Host, "wow.0910.men", StringComparison.OrdinalIgnoreCase) || string.Equals(parsedUri.Host, "wow-dl.0910.men", StringComparison.OrdinalIgnoreCase)))
				{
					updateInfo.url = array[1].Trim();
				}
			}
			updateInfo.ok = true;
			try
			{
				Version version = new Version(AppVersion);
				Version version2 = new Version(text2);
				updateInfo.hasNew = version2 > version;
			}
			catch
			{
				updateInfo.hasNew = string.Compare(text2, AppVersion, StringComparison.OrdinalIgnoreCase) > 0;
			}
			return updateInfo;
		}
		catch (Exception ex)
		{
			updateInfo.error = ex.Message;
			return updateInfo;
		}
	}
}

