using System;
using System.IO;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;

// 客户端补丁 patch-zhCN-6.MPQ：移动施法优化（已合并进 patch-6，同名替换不增加 MPQ 数量）。
// v2.8.11 起仅此补丁例外自动校验更新（张鼎 2026-12-28 明确要求，覆盖 v2.8.2 纯手动红线对本补丁的适用）；
// 其余自研补丁仍纯手动。登录器启动后后台校验，点「启动游戏」前再确保一次。更新后清 Cache。
internal static class ClientPatchManager
{
	public const string PatchFileName = "patch-zhCN-6.MPQ";

	public const string PatchId = "movcast-autoface";

	public const string PatchVersion = "2026.12.28.3";

	// 旧独立补丁 patch-zhCN-7.MPQ（内容已合并进 patch-6）：确认是本站旧版时移入 _patch_backup，避免多占一个 MPQ 名额/与高清包冲突。
	public const string LegacyPatch7FileName = "patch-zhCN-7.MPQ";

	public const string LegacyPatch7Sha256 = "d13525b53522133f2dbb49909d0632f02db9690deef7f2b0ddff17547f5a2597";

	public const string PatchUrl = "https://wow-dl.0910.men/downloads/patch-zhCN-6.MPQ";

	public const long PatchSizeBytes = 6823968L;

	public const string PatchSha256 = "d704ce64491bd35bf382fcb8b303349cd79553fb5ce26260bc5b73b557d53423";

	public static string PatchDir => Path.Combine(Program.RootDir, "Data", "zhCN");

	public static string PatchPath => Path.Combine(PatchDir, PatchFileName);

	public enum PatchState
	{
		Installed,   // 已下载且校验通过
		Missing,     // 未下载
		Corrupt,     // 文件在但大小/校验不对，需重新下载
		Partial      // 有未下完的 .part 残片，可续传
	}

	public static PatchState GetState()
	{
		try
		{
			if (IsInstalled())
			{
				return PatchState.Installed;
			}
			if (File.Exists(PatchPath))
			{
				return PatchState.Corrupt;
			}
			if (File.Exists(PatchPath + ".part"))
			{
				return PatchState.Partial;
			}
			return PatchState.Missing;
		}
		catch
		{
			return PatchState.Missing;
		}
	}

	// 已正确安装：文件存在、大小对、SHA256 对。
	public static bool IsInstalled()
	{
		try
		{
			FileInfo fi = new FileInfo(PatchPath);
			if (!fi.Exists || fi.Length != PatchSizeBytes)
			{
				return false;
			}
			return string.Equals(ComputeSha256(PatchPath), PatchSha256, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	// 确保补丁装好。已装直接返回 true；未装则下载→校验→落位→清 Cache。
	// 游戏运行中不安装（MPQ 被占用且清 Cache 无效），返回 false 并说明。
	// progress 可空，回调阶段文字（在调用线程执行，UI 侧自行切线程）。
	public static bool EnsureInstalled(out string message, Action<string> progress = null, bool force = false)
	{
		message = null;
		try
		{
			if (!force && IsInstalled())
			{
				message = "客户端补丁已安装。";
				return true;
			}
			if (Program.IsWowRunning())
			{
				message = "游戏运行中，客户端补丁将在退出游戏后下次启动登录器时自动安装。";
				return false;
			}
			if (!Directory.Exists(PatchDir))
			{
				Directory.CreateDirectory(PatchDir);
			}
			string partPath = PatchPath + ".part";
			if (force)
			{
				try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
			}
			if (progress != null)
			{
				progress("正在下载客户端补丁（移动施法/自动面向，约 4.3MB）…");
			}
			// 断点续传：.part 已有部分则带 Range 续下，服务端不支持则从头。
			DownloadWithResume(PatchUrl, partPath);
			if (progress != null)
			{
				progress("正在校验客户端补丁…");
			}
			FileInfo fi = new FileInfo(partPath);
			if (!fi.Exists || fi.Length != PatchSizeBytes
				|| !string.Equals(ComputeSha256(partPath), PatchSha256, StringComparison.OrdinalIgnoreCase))
			{
				try { File.Delete(partPath); } catch { }
				message = "客户端补丁校验失败，已删除损坏文件，下次启动会重新下载。";
				return false;
			}
			if (File.Exists(PatchPath))
			{
				File.SetAttributes(PatchPath, FileAttributes.Normal);
				File.Delete(PatchPath);
			}
			File.Move(partPath, PatchPath);
			Program.ClearCache();
			message = "客户端补丁已自动安装（移动施法/自动面向），缓存已清理。";
			return true;
		}
		catch (Exception ex)
		{
			message = "客户端补丁自动安装失败：" + ex.Message + "（不影响进游戏，移动施法暂不生效，下次启动会重试）";
			return false;
		}
	}


	private static readonly object Patch6Gate = new object();

	// EnsurePatch6Latest：从官网 patches-manifest.json 取 id=movcast-autoface 条目校验本地 patch-zhCN-6.MPQ。
	// 一致直接跳过；缺失/不一致则下载 .tmp（带进度）→ SHA256 校验 → 旧文件备份 _patch_backup\patch-zhCN-6.MPQ.bak
	// → 同名替换（不增加 MPQ 数量）→ 清 Cache。失败返回 false 且 message 为具体原因，UI 弹窗允许跳过仍启动。
	public static bool EnsurePatch6Latest(out string message, Action<string, int> progress = null)
	{
		lock (Patch6Gate)
		{
			message = null;
			string tmpPath = PatchPath + ".tmp";
			try
			{
				if (progress != null) progress("正在校验补丁 patch-zhCN-6.MPQ…", -1);
				bool fromRemote; string fetchErr;
				List<PatchItem> list = PatchCatalog.FetchLatest(out fromRemote, out fetchErr);
				PatchItem item = null;
				if (fromRemote && list != null)
				{
					foreach (PatchItem it in list) if (it.Id == PatchId) { item = it; break; }
				}
				if (item == null)
				{
					// 清单拉不到：本地已与内置最新版一致则放行，否则报网络失败由玩家选择跳过
					if (IsInstalled()) { message = "补丁 patch-zhCN-6.MPQ 已是最新版。"; return true; }
					message = "无法获取补丁清单（" + (fetchErr ?? "清单中无 movcast-autoface 条目") + "），patch-zhCN-6.MPQ 未能校验更新。";
					return false;
				}
				if (!string.Equals(item.FileName, PatchFileName, StringComparison.OrdinalIgnoreCase)
					|| item.SizeBytes <= 0 || string.IsNullOrEmpty(item.Sha256) || item.Sha256.Length != 64
					|| string.IsNullOrEmpty(item.Url) || !item.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				{
					message = "补丁清单中 patch-zhCN-6.MPQ 条目异常（文件名/大小/哈希/地址不合法），已跳过自动更新。";
					return false;
				}
				if (File.Exists(PatchPath) && new FileInfo(PatchPath).Length == item.SizeBytes
					&& string.Equals(ComputeSha256(PatchPath), item.Sha256, StringComparison.OrdinalIgnoreCase))
				{
					RecordPatch6(item);
					RetireLegacyPatch7();
					message = "补丁 patch-zhCN-6.MPQ 已是最新版（" + item.Version + "）。";
					return true;
				}
				if (Program.IsWowRunning())
				{
					message = "请先关闭游戏再更新补丁 patch-zhCN-6.MPQ";
					return false;
				}
				Directory.CreateDirectory(PatchDir);
				if (progress != null) progress("检测到新版补丁 patch-zhCN-6.MPQ，正在自动更新…", 0);
				try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
				DownloadToTmp(item.Url, tmpPath, item.SizeBytes, progress);
				if (progress != null) progress("正在校验补丁 patch-zhCN-6.MPQ…", 100);
				FileInfo tf = new FileInfo(tmpPath);
				if (!tf.Exists || tf.Length != item.SizeBytes)
				{
					try { File.Delete(tmpPath); } catch { }
					message = "补丁 patch-zhCN-6.MPQ 下载大小校验失败（期望 " + item.SizeBytes + " 字节，实际 " + (tf.Exists ? tf.Length : 0) + " 字节），已删除临时文件。";
					return false;
				}
				if (!string.Equals(ComputeSha256(tmpPath), item.Sha256, StringComparison.OrdinalIgnoreCase))
				{
					try { File.Delete(tmpPath); } catch { }
					message = "补丁 patch-zhCN-6.MPQ SHA256 校验不通过，已删除临时文件，未覆盖现有补丁。";
					return false;
				}
				if (Program.IsWowRunning())
				{
					try { File.Delete(tmpPath); } catch { }
					message = "请先关闭游戏再更新补丁 patch-zhCN-6.MPQ";
					return false;
				}
				if (File.Exists(PatchPath))
				{
					string bakDir = Path.Combine(Program.RootDir, "_patch_backup");
					Directory.CreateDirectory(bakDir);
					string bak = Path.Combine(bakDir, PatchFileName + ".bak");
					File.Copy(PatchPath, bak, true);
					File.SetAttributes(PatchPath, FileAttributes.Normal);
					File.Delete(PatchPath);
				}
				File.Move(tmpPath, PatchPath);
				RecordPatch6(item);
				RetireLegacyPatch7();
				Program.ClearCache();
				message = "补丁 patch-zhCN-6.MPQ 已自动更新到 " + item.Version + "，旧版已备份到 _patch_backup，缓存已清理。";
				return true;
			}
			catch (Exception ex)
			{
				try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
				message = "补丁 patch-zhCN-6.MPQ 自动更新失败：" + ex.Message;
				return false;
			}
		}
	}

	private static void RecordPatch6(PatchItem item)
	{
		try { Program.WriteIni("patch_ver_" + PatchId, item.Version ?? ""); Program.WriteIni("patch_sha_" + PatchId, item.Sha256 ?? ""); } catch { }
	}

	// 旧 patch-zhCN-7.MPQ 内容已合并进 patch-6：确认是本站旧版（哈希一致）且游戏未运行时移入 _patch_backup，
	// 减少一个 MPQ 文件、消除与高清包的 #132 冲突源；用户自放的同名文件不擅自移动。
	private static void RetireLegacyPatch7()
	{
		try
		{
			if (Program.IsWowRunning()) return;
			string legacy = Path.Combine(PatchDir, LegacyPatch7FileName);
			if (!File.Exists(legacy)) return;
			if (!string.Equals(ComputeSha256(legacy), LegacyPatch7Sha256, StringComparison.OrdinalIgnoreCase)) return;
			string bakDir = Path.Combine(Program.RootDir, "_patch_backup");
			Directory.CreateDirectory(bakDir);
			string bak = Path.Combine(bakDir, LegacyPatch7FileName + ".bak");
			if (File.Exists(bak)) File.Delete(bak);
			File.SetAttributes(legacy, FileAttributes.Normal);
			File.Move(legacy, bak);
			Program.ClearCache();
		}
		catch { }
	}

	private static void DownloadToTmp(string url, string tmpPath, long totalBytes, Action<string, int> progress)
	{
		ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
		req.UserAgent = "NorthTavernLauncher/" + Program.AppVersion;
		req.Timeout = 20000;
		req.ReadWriteTimeout = 60000;
		using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
		using (Stream src = resp.GetResponseStream())
		using (FileStream dst = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
		{
			byte[] buf = new byte[65536];
			long received = 0;
			long lastReport = Environment.TickCount;
			int n;
			while ((n = src.Read(buf, 0, buf.Length)) > 0)
			{
				dst.Write(buf, 0, n);
				received += n;
				if (progress != null && Environment.TickCount - lastReport >= 150)
				{
					lastReport = Environment.TickCount;
					int pct = totalBytes > 0 ? (int)Math.Min(99L, received * 100L / totalBytes) : -1;
					progress("检测到新版补丁 patch-zhCN-6.MPQ，正在自动更新… " + pct + "%", pct);
				}
			}
		}
	}

	private static void DownloadWithResume(string url, string partPath)
	{
		long existing = 0;
		try
		{
			FileInfo fi = new FileInfo(partPath);
			if (fi.Exists)
			{
				existing = fi.Length;
				if (existing >= PatchSizeBytes)
				{
					// 已下满或超长，交给上层校验；超长直接删重下
					if (existing > PatchSizeBytes)
					{
						File.Delete(partPath);
						existing = 0;
					}
					else
					{
						return;
					}
				}
			}
		}
		catch
		{
			existing = 0;
		}
		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
		req.UserAgent = "NorthTavernLauncher/" + Program.AppVersion;
		req.Timeout = 60000;
		req.ReadWriteTimeout = 60000;
		if (existing > 0)
		{
			req.AddRange(existing);
		}
		using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
		{
			bool append = existing > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
			using (Stream src = resp.GetResponseStream())
			using (FileStream dst = new FileStream(partPath, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
			{
				byte[] buf = new byte[81920];
				int n;
				while ((n = src.Read(buf, 0, buf.Length)) > 0)
				{
					dst.Write(buf, 0, n);
				}
			}
		}
	}

	private static string ComputeSha256(string filePath)
	{
		using (SHA256 sha = SHA256.Create())
		using (FileStream fs = File.OpenRead(filePath))
		{
			byte[] hash = sha.ComputeHash(fs);
			char[] chars = new char[hash.Length * 2];
			const string hex = "0123456789abcdef";
			for (int i = 0; i < hash.Length; i++)
			{
				chars[i * 2] = hex[hash[i] >> 4];
				chars[i * 2 + 1] = hex[hash[i] & 0xF];
			}
			return new string(chars);
		}
	}
}
