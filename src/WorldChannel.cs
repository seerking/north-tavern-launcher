using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// 启动游戏前把 world 世界频道写入各角色 chat-cache.txt，让玩家进游戏自动在世界频道。
// 3.3.5a 格式（VERSION 3 / ADDEDVERSION 11 实测样本）：
//   顶部 CHANNELS 段（已加入频道）：每行「频道名 1 频道号」，如 world 1 6；
//   WINDOW 1 段内的 CHANNELS 段（该窗口显示的频道）：每行纯频道名，如 world。
// 只追加 world，不改玩家其他聊天设置；已存在不重复写；任何失败静默跳过，不阻断启动。
internal static class WorldChannel
{
	private const string ChannelName = "world";
	// 区域频道（综合/交易/本地防务/寻求组队）占 1-4 号，自定义频道从 5 号起；客户端上限 10 个频道。
	private const int FirstCustomIndex = 5;
	private const int MaxChannelIndex = 10;

	public static void EnsureWorldChannel(string rootDir)
	{
		try
		{
			string accountDir = Path.Combine(rootDir, "WTF", "Account");
			if (!Directory.Exists(accountDir))
			{
				return;
			}
			// 账号名未知：遍历所有账号/服务器/角色目录下的 chat-cache.txt 逐个处理。
			foreach (string file in Directory.GetFiles(accountDir, "chat-cache.txt", SearchOption.AllDirectories))
			{
				try
				{
					EnsureInFile(file);
				}
				catch
				{
					// 单个文件失败不影响其他角色，也不阻断启动。
				}
			}
		}
		catch
		{
		}
	}

	private static void EnsureInFile(string path)
	{
		byte[] raw = File.ReadAllBytes(path);
		bool hasBom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
		string text = new UTF8Encoding(false, true).GetString(raw, hasBom ? 3 : 0, raw.Length - (hasBom ? 3 : 0));
		string newline = text.Contains("\r\n") ? "\r\n" : "\n";
		List<string> lines = new List<string>(text.Replace("\r\n", "\n").Split('\n'));

		int topEnd = -1;        // 顶部 CHANNELS 段的 END 行号
		int window1End = -1;    // WINDOW 1 内 CHANNELS 段的 END 行号
		bool topHasWorld = false;
		bool window1HasWorld = false;
		int maxIndex = FirstCustomIndex - 1;

		int currentWindow = 0;
		bool seenWindow = false;
		string section = null; // "top" / "window1" / "other" / null
		for (int i = 0; i < lines.Count; i++)
		{
			string t = lines[i].Trim();
			if (section != null)
			{
				if (string.Equals(t, "END", StringComparison.OrdinalIgnoreCase))
				{
					if (section == "top" && topEnd < 0) topEnd = i;
					if (section == "window1" && window1End < 0) window1End = i;
					section = null;
					continue;
				}
				if (t.Length == 0) continue;
				string first = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0];
				if (section == "top")
				{
					if (string.Equals(first, ChannelName, StringComparison.OrdinalIgnoreCase)) topHasWorld = true;
					string[] parts = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
					int idx;
					if (parts.Length >= 3 && int.TryParse(parts[2], out idx) && idx > maxIndex) maxIndex = idx;
				}
				else if (section == "window1")
				{
					if (string.Equals(first, ChannelName, StringComparison.OrdinalIgnoreCase)) window1HasWorld = true;
				}
				continue;
			}
			if (t.StartsWith("WINDOW ", StringComparison.OrdinalIgnoreCase))
			{
				seenWindow = true;
				int.TryParse(t.Substring(7).Trim(), out currentWindow);
			}
			else if (string.Equals(t, "CHANNELS", StringComparison.OrdinalIgnoreCase))
			{
				if (!seenWindow) section = "top";
				else if (currentWindow == 1) section = "window1";
				else section = "other";
			}
		}

		// 没有顶部 CHANNELS 段说明文件结构异常/非标准，不臆造结构，直接跳过。
		if (topEnd < 0) return;

		bool changed = false;
		// 先插靠后的 WINDOW 1 段，避免行号偏移影响顶部插入点。
		if (window1End >= 0 && !window1HasWorld)
		{
			lines.Insert(window1End, ChannelName);
			changed = true;
		}
		if (!topHasWorld)
		{
			int index = maxIndex + 1;
			if (index > MaxChannelIndex) return; // 已满 10 个频道，不硬塞；窗口段改动也不落盘
			lines.Insert(topEnd, ChannelName + " 1 " + index);
			changed = true;
		}
		if (!changed) return;

		string output = string.Join(newline, lines.ToArray());
		File.WriteAllText(path, output, new UTF8Encoding(hasBom));
	}
}
