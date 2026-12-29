using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

// 内嵌原 4 个业务子窗体（插件管理 / 画质增强 / 云端同步 / 字体设置）：
// 不修改它们的事件处理与业务代码，只在外层统一换官网皮肤 + 按容器宽高自适应重排布局。
internal static class EmbeddedPageStyler
{
	private sealed class FontGroupRefs
	{
		public Label CatLabel;
		public ComboBox Box;
		public Label DescLabel;
		public Label RecTipLabel;
		public LinkLabel OtherLink;
		public LinkLabel DefaultLink;
	}

	private sealed class FontCache
	{
		public List<FontGroupRefs> Groups = new List<FontGroupRefs>();
		public Panel PreviewPanel;
		public List<Label> PreviewLabels = new List<Label>();
		public Button CloseButton;
		public Label SubLabel;
		public Label TitleLabel;
		public LinkLabel RecommendLink;
		public LinkLabel DownloadLink;
	}

	private static readonly Dictionary<Form, FontCache> FontCaches = new Dictionary<Form, FontCache>();
	private static readonly Dictionary<ListView, int[]> InitColWidths = new Dictionary<ListView, int[]>();
	private static readonly Dictionary<Control, bool> PrimaryButtons = new Dictionary<Control, bool>();

	public static void Attach(Form child, Panel host, string kind)
	{
		// 必须在 Show 与首次布局前捕获初始列宽/原坐标（字体页 3 行按原 Top 排序一次）
		CaptureFontRefs(child, kind);

		child.TopLevel = false;
		child.FormBorderStyle = FormBorderStyle.None;
		child.MaximizeBox = false;
		child.MinimizeBox = false;
		child.ControlBox = false;
		child.ShowInTaskbar = false;
		child.Dock = DockStyle.Fill;
		child.AutoScaleMode = AutoScaleMode.None;
		child.BackColor = UiTheme.Bg;
		child.ForeColor = UiTheme.Text;
		child.CancelButton = null;

		// 记录主按钮（原版金色按钮）以便改成官网琥珀金主按钮
		foreach (Button b in GetAllButtons(child))
		{
			Color bg = b.BackColor;
			PrimaryButtons[b] = (bg.R >= 180 && bg.G >= 125 && bg.B <= 125);
		}

		SkinTree(child);

		// ListView 深色原生表头 + 列宽按比例自适应铺满
		foreach (ListView lv in GetAllListViews(child))
		{
			UiTheme.ApplyOwnerDrawDarkList(lv);
			lv.SizeChanged += delegate
			{
				try
				{
					if (!lv.IsDisposed && lv.IsHandleCreated)
						lv.BeginInvoke((MethodInvoker)delegate { if (!lv.IsDisposed) StretchColumns(lv); });
				}
				catch { }
			};
			StretchColumns(lv);
		}
		foreach (ProgressBar pb in GetAllProgressBars(child))
		{
			UiTheme.ApplyAmberProgressBar(pb);
		}

		if (kind == "font")
		{
			FontCache fc;
			if (FontCaches.TryGetValue(child, out fc))
			{
				if (fc.CloseButton != null) fc.CloseButton.Visible = false;
			}
			child.AcceptButton = null;
		}

		host.Controls.Add(child);
		child.SizeChanged += delegate
		{
			LayoutChild(child, kind);
		};
		child.Show();
		LayoutChild(child, kind);
	}

	public static void Relayout(Form child, string kind)
	{
		if (child != null) LayoutChild(child, kind);
	}

	private static void CaptureFontRefs(Control root, string kind)
	{
		if (kind != "font" || FontCaches.ContainsKey(root as Form)) return;
		Form form = root as Form;
		FontCache fc = new FontCache();

		List<ComboBox> boxes = new List<ComboBox>();
		foreach (Control c in form.Controls) if (c is ComboBox) boxes.Add((ComboBox)c);
		boxes.Sort(delegate(ComboBox a, ComboBox b) { return a.Top.CompareTo(b.Top); });

		List<LinkLabel> otherLinks = new List<LinkLabel>();
		List<LinkLabel> defaultLinks = new List<LinkLabel>();
		foreach (Control c in form.Controls)
		{
			LinkLabel ll = c as LinkLabel;
			if (ll == null) continue;
			if (ll.Text == "其它字体…") otherLinks.Add(ll);
			else if (ll.Text == "恢复默认") defaultLinks.Add(ll);
			else if (ll.Text == "一键推荐配置") fc.RecommendLink = ll;
			else if (ll.Text == "下载推荐字体") fc.DownloadLink = ll;
		}
		fc.DownloadLink = null;
		FieldInfo dlField = form.GetType().GetField("downloadLink", BindingFlags.NonPublic | BindingFlags.Instance);
		if (dlField != null) fc.DownloadLink = dlField.GetValue(form) as LinkLabel;
		otherLinks.Sort(delegate(LinkLabel a, LinkLabel b) { return a.Top.CompareTo(b.Top); });
		defaultLinks.Sort(delegate(LinkLabel a, LinkLabel b) { return a.Top.CompareTo(b.Top); });

		for (int num = 0; num < boxes.Count && num < Program.FontCategories.Length; num++)
		{
			Program.FontCategory cat = Program.FontCategories[num];
			FontGroupRefs g = new FontGroupRefs { Box = boxes[num] };
			foreach (Control c in form.Controls)
			{
				Label l = c as Label;
				if (l == null) continue;
				if (l.Text == cat.Name && l.Left < boxes[num].Left) g.CatLabel = l;
				else if (l.Text == cat.Desc) g.DescLabel = l;
				else if (l.Text == cat.RecTip) g.RecTipLabel = l;
				else if (l.Text.StartsWith("按用途分别选择")) fc.SubLabel = l;
			}
			if (num < otherLinks.Count) g.OtherLink = otherLinks[num];
			if (num < defaultLinks.Count) g.DefaultLink = defaultLinks[num];
			fc.Groups.Add(g);
		}

		foreach (Control c in form.Controls)
		{
			Panel p = c as Panel;
			if (p != null && p.Controls.Count == 3)
			{
				fc.PreviewPanel = p;
				List<Label> pls = new List<Label>();
				foreach (Control pc in p.Controls) if (pc is Label) pls.Add((Label)pc);
				pls.Sort(delegate(Label a, Label b) { return a.Top.CompareTo(b.Top); });
				fc.PreviewLabels = pls;
			}
			Button b = c as Button;
			if (b != null && b.Text == "关闭") fc.CloseButton = b;
			Label lb = c as Label;
			if (lb != null && lb.Text.StartsWith("游戏内字体设置")) fc.TitleLabel = lb;
		}
		FontCaches[form] = fc;
	}

	private static Control FieldCtl(Form form, string fieldName)
	{
		try
		{
			FieldInfo fi = form.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
			return fi == null ? null : (fi.GetValue(form) as Control);
		}
		catch
		{
			return null;
		}
	}

	private static Label FindLabel(Form form, string text)
	{
		foreach (Control c in form.Controls)
		{
			Label l = c as Label;
			if (l != null && !string.IsNullOrEmpty(l.Text) && l.Text.StartsWith(text, StringComparison.Ordinal)) return l;
		}
		return null;
	}

	private static void Place(Control c, int x, int y, int w, int h)
	{
		if (c == null) return;
		if (w < 10) w = 10;
		if (h < 6) h = 6;
		c.Location = new Point(Math.Max(0, x), Math.Max(0, y));
		c.Size = new Size(w, h);
	}

	private static void LayoutChild(Form form, string kind)
	{
		if (form == null || form.IsDisposed) return;
		int W = form.ClientSize.Width;
		int H = form.ClientSize.Height;
		if (W < 240 || H < 200) return;

		form.SuspendLayout();
		try
		{
			switch (kind)
			{
				case "addons": LayoutAddons(form, W, H); break;
				case "hd": LayoutHd(form, W, H); break;
				case "sync": LayoutSync(form, W, H); break;
				case "font": LayoutFont(form, W, H); break;
			}
		}
		finally
		{
			form.ResumeLayout(true);
		}
	}

	private static void LayoutAddons(Form form, int W, int H)
	{
		Label title = FindLabel(form, "推荐插件管理");
		Label sub = FindLabel(form, "安装后直接进入游戏");
		Button refreshBtn = FindButton(form, "刷新列表");
		ListView lv = (ListView)FieldCtl(form, "listView");
		Label detail = (Label)FieldCtl(form, "detailLabel");
		Button installBtn = FindButton(form, "下载 / 更新选中插件");
		Button uninstallBtn = FieldCtl(form, "btnUninstall") as Button;
		Button openDirBtn = FindButton(form, "打开 AddOns 目录");
		Button updateAllBtn = FieldCtl(form, "btnUpdateAll") as Button;
		Button modeBtn = FieldCtl(form, "modeSwitchBtn") as Button;
		Button lb1 = FieldCtl(form, "localBtn1") as Button;
		Button lb2 = FieldCtl(form, "localBtn2") as Button;
		Label status = (Label)FieldCtl(form, "statusLabel");
		ProgressBar pb = (ProgressBar)FieldCtl(form, "progressBar");

		if (title != null)
		{
			title.Font = UiTheme.MakeFont(12f, FontStyle.Bold);
			title.ForeColor = UiTheme.Text;
			title.AutoSize = false;
		}
		Place(refreshBtn, W - 92, 2, 92, 28);
		bool hasModeBtn = modeBtn != null && modeBtn.Parent != null && modeBtn.Visible;
		if (hasModeBtn) Place(modeBtn, refreshBtn.Left - 8 - 176, 2, 176, 28);
		int tw = title != null ? TextRenderer.MeasureText(title.Text, title.Font).Width : 220;
		Place(title, 0, 3, tw + 4, 26);
		int subX = tw + 18;
		int subRight = (hasModeBtn ? modeBtn.Left : refreshBtn.Left) - 10;
		if (sub != null)
		{
			sub.AutoSize = false;
			sub.Font = UiTheme.MakeFont(8.5f);
			sub.ForeColor = UiTheme.Muted;
			sub.TextAlign = ContentAlignment.MiddleLeft;
			Place(sub, subX, 7, Math.Max(80, subRight - subX), 22);
			sub.Visible = subRight - subX > 200;
		}

		Place(status, 0, H - 24, W, 20);
		status.AutoSize = false;
		status.AutoEllipsis = true;
		if (pb != null)
		{
			pb.Size = new Size(W, 6);
			pb.Location = new Point(0, H - 38);
		}

		int btnY = H - 78;
		Place(openDirBtn, W - 146, btnY, 146, 34);
		int gap = 10;
		int availLeft = (openDirBtn != null ? openDirBtn.Left : W) - 12;
		int w0 = 190, w1 = 182, w2 = 126;
		if (w0 + w1 + w2 + gap * 2 > availLeft)
		{
			double sc = Math.Max(0.6, (double)Math.Max(240, availLeft - gap * 2) / (w0 + w1 + w2));
			w0 = (int)(w0 * sc); w1 = (int)(w1 * sc); w2 = (int)(w2 * sc);
		}
		Place(installBtn, 0, btnY, w0, 34);
		Place(updateAllBtn, w0 + gap, btnY, w1, 34);
		Place(uninstallBtn, w0 + w1 + gap * 2, btnY, w2, 34);

		int detailTop = btnY - 82;
		Place(detail, 0, detailTop, W, 74);
		detail.Padding = new Padding(8, 5, 8, 5);

		Place(lv, 0, 38, W, Math.Max(80, detailTop - 8 - 38));
	}

	private static void LayoutHd(Form form, int W, int H)
	{
		Label title = FindLabel(form, "Project Reforged WotLK");
		Label srcLbl = FieldCtl(form, "laaLabel") as Label; // laaLabel 下面单独处理
		srcLbl = FindLabel(form, "下载源");
		ComboBox sourceBox = (ComboBox)FieldCtl(form, "sourceBox");
		Button refreshBtn = FindButton(form, "刷新");
		Label presetLbl = FindLabel(form, "一键预设：");
		Button recPresetBtn = FindButton(form, "推荐高清 (A+C+G+B+D+E)");
		Button litePresetBtn = FindButton(form, "轻量高清 (A+C+G)");
		Button restoreBtn = FindButton(form, "一键还原原版");
		Label presetTip = FindLabel(form, "支持断点续传");
		ListView lv = (ListView)FieldCtl(form, "listView");
		Label detail = (Label)FieldCtl(form, "detailLabel");
		Button downloadBtn = FindButton(form, "下载 / 启用选中（自动补依赖）");
		Button toggleBtn = FindButton(form, "启用 / 禁用");
		Button deleteBtn = FindButton(form, "删除文件");
		Button toggleLaaBtn = (Button)FieldCtl(form, "toggleLaaBtn");
		Button luxvelumBtn = (Button)FieldCtl(form, "luxvelumBtn");
		Button dxvkBtn = (Button)FieldCtl(form, "dxvkBtn");
		Label laaLabel = (Label)FieldCtl(form, "laaLabel");
		Label status = (Label)FieldCtl(form, "statusLabel");

		if (title != null)
		{
			title.Font = UiTheme.MakeFont(12f, FontStyle.Bold);
			title.ForeColor = UiTheme.Text;
			title.AutoSize = false;
		}
		Place(title, 0, 3, 360, 26);
		Place(refreshBtn, W - 72, 2, 72, 28);
		Place(sourceBox, refreshBtn.Left - 8 - 204, 4, 204, 24);
		Place(srcLbl, sourceBox.Left - 56, 8, 48, 20);
		if (srcLbl != null) srcLbl.TextAlign = ContentAlignment.MiddleLeft;

		Place(presetLbl, 0, 43, 72, 22);
		Place(recPresetBtn, 68, 35, 198, 30);
		Place(litePresetBtn, 272, 35, 154, 30);
		Place(restoreBtn, 432, 35, 114, 30);
		Place(presetTip, 554, 42, Math.Max(50, W - 554), 20);
		if (presetTip != null) presetTip.Visible = W > 650;

		Place(status, 0, H - 22, W, 20);
		status.AutoSize = false;
		status.AutoEllipsis = true;

		int y2 = H - 56;
		Place(luxvelumBtn, 0, y2, 176, 30);
		Place(dxvkBtn, 184, y2, 172, 30);
		Place(laaLabel, 366, y2 + 4, Math.Max(60, W - 366), 22);
		laaLabel.AutoSize = false;
		laaLabel.AutoEllipsis = true;

		int y1 = y2 - 36;
		Place(downloadBtn, 0, y1, 206, 30);
		Place(toggleBtn, 214, y1, 96, 30);
		Place(deleteBtn, 318, y1, 84, 30);
		Place(toggleLaaBtn, W - 146, y1, 146, 30);

		int detailTop = y1 - 54;
		Place(detail, 0, detailTop, W, 48);
		detail.Padding = new Padding(8, 4, 8, 4);

		Place(lv, 0, 72, W, Math.Max(80, detailTop - 8 - 72));
	}

	private static void LayoutSync(Form form, int W, int H)
	{
		Label title = FindLabel(form, "云端同步");
		Label sub = FindLabel(form, "用 wow.0910.men");
		Label userLbl = FindLabel(form, "账号");
		Label passLbl = FindLabel(form, "密码");
		Label deviceLbl = FindLabel(form, "本机设备名");
		Label uploadTitle = FindLabel(form, "上传本机配置");
		Label restoreTitle = FindLabel(form, "恢复云端配置");
		Label uploadNote = FindLabel(form, "每台设备各自保留");
		Label restoreNote = FindLabel(form, "恢复前自动备份");

		Control userBox = FieldCtl(form, "userBox");
		Control passBox = FieldCtl(form, "passBox");
		Control loginBtn = FieldCtl(form, "loginBtn");
		Control loginStatus = FieldCtl(form, "loginStatus");
		Control rememberCheck = FieldCtl(form, "rememberCheck");
		Control logoutBtn = FieldCtl(form, "logoutBtn");
		Control deviceBox = FieldCtl(form, "deviceNameBox");
		Control deviceInfo = FieldCtl(form, "deviceInfoLabel");
		Control summary = FieldCtl(form, "summaryLabel");
		Control uploadBtn = FieldCtl(form, "uploadBtn");
		Control cancelBtn = FieldCtl(form, "cancelUploadBtn");
		Control versionList = FieldCtl(form, "versionList");
		Control refreshBtn = FieldCtl(form, "refreshBtn");
		Control graphicsCheck = FieldCtl(form, "graphicsCheck");
		Control restoreBtn = FieldCtl(form, "restoreBtn");
		Control pb = FieldCtl(form, "progressBar");
		Label status = (Label)FieldCtl(form, "statusLabel");

		if (title != null)
		{
			title.Font = UiTheme.MakeFont(12f, FontStyle.Bold);
			title.ForeColor = UiTheme.Text;
			title.AutoSize = false;
		}
		Place(title, 0, 2, 96, 26);
		Place(sub, 104, 6, Math.Max(100, W - 104), 22);
		if (sub != null)
		{
			sub.AutoSize = false;
			sub.AutoEllipsis = true;
			sub.Font = UiTheme.MakeFont(8f);
		}

		Place(userLbl, 0, 38, 34, 20);
		Place(userBox, 34, 34, 146, 26);
		Place(passLbl, 188, 38, 34, 20);
		Place(passBox, 222, 34, 146, 26);
		Place(loginBtn, 376, 33, 80, 28);
		Place(loginStatus, 464, 38, Math.Max(80, W - 464), 20);

		Place(rememberCheck, 34, 67, 236, 22);
		rememberCheck.AutoSize = false;
		Place(logoutBtn, 276, 65, 84, 26);
		Place(deviceLbl, 374, 69, 76, 20);
		deviceLbl.AutoSize = false;
		Place(deviceBox, 450, 66, 146, 26);
		Place(deviceInfo, 606, 69, Math.Max(40, W - 606), 22);
		if (deviceInfo is Label)
		{
			((Label)deviceInfo).AutoSize = false;
			((Label)deviceInfo).AutoEllipsis = true;
		}

		int colW = (W - 18) / 2;
		int x1 = colW + 18;

		Place(uploadTitle, 0, 100, colW, 20);
		Place(restoreTitle, x1, 100, Math.Max(60, colW - 122), 20);
		Place(refreshBtn, x1 + colW - 114, 96, 114, 26);

		int btnRowY = H - 120;
		Place(summary, 0, 124, colW, Math.Max(56, btnRowY - 8 - 124));
		Place(uploadBtn, 0, btnRowY, 158, 32);
		Place(cancelBtn, 166, btnRowY, 88, 32);
		Place(uploadNote, 0, H - 80, colW, 32);
		if (uploadNote != null)
		{
			uploadNote.AutoSize = false;
			uploadNote.AutoEllipsis = true;
			uploadNote.Text = "每设备保留最近 3 个版本，单包上限 200 MB，支持断点续传。";
			uploadNote.Font = UiTheme.MakeFont(8f);
		}

		Place(versionList, x1, 124, colW, Math.Max(48, btnRowY - 38 - 124));
		Place(graphicsCheck, x1, btnRowY - 30, colW, 24);
		if (graphicsCheck is CheckBox)
		{
			((CheckBox)graphicsCheck).AutoSize = false;
			((CheckBox)graphicsCheck).Font = UiTheme.MakeFont(8.5f);
			graphicsCheck.BackColor = Color.Transparent;
		}
		Place(restoreBtn, x1, btnRowY, 156, 32);
		Place(restoreNote, x1, H - 80, colW, 32);
		if (restoreNote != null)
		{
			restoreNote.AutoSize = false;
			restoreNote.AutoEllipsis = true;
			restoreNote.Text = "恢复前自动备份本机 WTF；缺失插件自动按清单补齐。";
			restoreNote.Font = UiTheme.MakeFont(8f);
		}

		Place(pb, 0, H - 44, W, 6);
		if (pb is ProgressBar) ReplaceSyncProgressWithMiniBar((ProgressBar)pb);
		Place(status, 0, H - 32, W, 26);
		if (status != null)
		{
			status.AutoSize = false;
			status.Font = UiTheme.MakeFont(8.5f);
		}
	}

	private static void LayoutFont(Form form, int W, int H)
	{
		FontCache fc;
		if (!FontCaches.TryGetValue(form, out fc)) return;

		Place(fc.TitleLabel, 0, 2, 210, 26);
		if (fc.TitleLabel != null) fc.TitleLabel.Font = UiTheme.MakeFont(12f, FontStyle.Bold);
		if (fc.DownloadLink != null)
		{
			fc.DownloadLink.AutoSize = false;
			Place(fc.DownloadLink, W - 156, 5, 156, 24);
			fc.DownloadLink.TextAlign = ContentAlignment.MiddleRight;
		}
		if (fc.RecommendLink != null)
		{
			fc.RecommendLink.AutoSize = false;
			int right = fc.DownloadLink != null ? fc.DownloadLink.Left : W;
			Place(fc.RecommendLink, right - 106, 5, 98, 24);
			fc.RecommendLink.TextAlign = ContentAlignment.MiddleRight;
		}
		if (fc.SubLabel != null)
		{
			fc.SubLabel.AutoSize = false;
			fc.SubLabel.AutoEllipsis = true;
			fc.SubLabel.Font = UiTheme.MakeFont(8f);
			Place(fc.SubLabel, 0, 30, W, 20);
		}

		int cardY = 56;
		int previewY = H - 44 - 90;
		if (previewY < cardY + 180) previewY = cardY + 180;
		int cardH = Math.Max(170, previewY - 8 - cardY);
		int gap = 12;
		int colW = (W - 2 * gap) / 3;

		for (int i = 0; i < fc.Groups.Count; i++)
		{
			FontGroupRefs g = fc.Groups[i];
			int x = i * (colW + gap);
			if (g.CatLabel != null)
			{
				g.CatLabel.AutoSize = false;
				g.CatLabel.Font = UiTheme.MakeFont(9.5f, FontStyle.Bold);
				g.CatLabel.ForeColor = UiTheme.Accent;
				Place(g.CatLabel, x + 2, cardY + 8, colW - 4, 20);
			}
			Place(g.Box, x + 2, cardY + 32, colW - 4, 26);
			g.Box.DropDownWidth = Math.Max(220, colW - 4);
			if (g.DescLabel != null)
			{
				g.DescLabel.AutoSize = false;
				Place(g.DescLabel, x + 2, cardY + 64, colW - 4, 36);
			}
			if (g.RecTipLabel != null)
			{
				g.RecTipLabel.AutoSize = false;
				Place(g.RecTipLabel, x + 2, cardY + 102, colW - 4, 36);
			}
			if (g.OtherLink != null)
			{
				g.OtherLink.AutoSize = false;
				Place(g.OtherLink, x + 2, cardY + 144, 92, 24);
				g.OtherLink.TextAlign = ContentAlignment.MiddleLeft;
			}
			if (g.DefaultLink != null)
			{
				g.DefaultLink.AutoSize = false;
				Place(g.DefaultLink, x + colW - 88, cardY + 144, 86, 24);
				g.DefaultLink.TextAlign = ContentAlignment.MiddleRight;
			}
		}

		if (fc.PreviewPanel != null)
		{
			Place(fc.PreviewPanel, 0, previewY, W, 90);
			fc.PreviewPanel.BackColor = UiTheme.Inset;
			// 预览 Label 的 Font 由窗体自身 RefreshPreview 设置，不能覆盖，保持真实字体预览效果
			for (int i = 0; i < fc.PreviewLabels.Count; i++)
			{
				Label pl = fc.PreviewLabels[i];
				Place(pl, 12, 7 + i * 27, Math.Max(60, fc.PreviewPanel.Width - 24), 24);
				pl.TextAlign = ContentAlignment.MiddleLeft;
			}
		}

		Button applyBtn = FindButton(form, "应用");
		Button resetBtn = FindButton(form, "全部恢复默认");
		Place(applyBtn, 0, H - 38, 140, 32);
		Place(resetBtn, 148, H - 38, 150, 32);
		if (fc.CloseButton != null) fc.CloseButton.Visible = false;
	}

	private static Button FindButton(Form form, string text)
	{
		foreach (Control c in form.Controls)
		{
			Button b = c as Button;
			if (b != null && b.Text == text) return b;
		}
		return null;
	}

	private static void StretchColumns(ListView lv)
	{
		try
		{
			int[] init;
			if (!InitColWidths.TryGetValue(lv, out init) || lv.Columns.Count != init.Length)
			{
				int count = lv.Columns.Count;
				init = new int[count];
				for (int i = 0; i < count; i++) init[i] = lv.Columns[i].Width;
				InitColWidths[lv] = init;
			}
			int avail = Math.Max(120, lv.ClientSize.Width - 2);
			if (avail < 240) return;
			int sum = 0;
			foreach (int w in init) sum += w;
			if (sum <= 0) return;
			int used = 0;
			lv.BeginUpdate();
			try
			{
				int n = lv.Columns.Count;
				for (int i = 0; i < n - 1; i++)
				{
					int remainingCols = n - 1 - i;
					int cap = avail - used - remainingCols * 36;
					int w = (int)((long)init[i] * avail / sum);
					lv.Columns[i].Width = Math.Max(30, Math.Min(w, cap));
					used += lv.Columns[i].Width;
				}
				if (n > 0)
				{
					lv.Columns[n - 1].Width = Math.Max(36, avail - used);
				}
			}
			finally
			{
				lv.EndUpdate();
			}
		}
		catch
		{
		}
	}

	private static readonly List<ProgressBar> MirroredBars = new List<ProgressBar>();

	// SyncSettingsForm 只改 progressBar.Value、从不改 Visible；隐藏原生条并用自绘 MiniBar 同位置镜像，彻底去掉原生白边框
	private static void ReplaceSyncProgressWithMiniBar(ProgressBar pb)
	{
		try
		{
			if (MirroredBars.Contains(pb)) return;
			MirroredBars.Add(pb);
			Control parent = pb.Parent;
			if (parent == null) return;
			MiniBar mini = new MiniBar { Height = 6, BackColor = UiTheme.Bg, Anchor = AnchorStyles.Top | AnchorStyles.Left };
			parent.Controls.Add(mini);
			mini.BringToFront();
			pb.Visible = false;

			System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 200 };
			timer.Tick += delegate
			{
				try
				{
					if (pb.IsDisposed || mini.IsDisposed || parent.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
					Rectangle target = new Rectangle(pb.Location, new Size(pb.Width, 6));
					if (mini.Bounds != target) mini.SetBounds(target.X, target.Y, target.Width, target.Height);
					if (mini.Value != pb.Value) mini.Value = pb.Value;
					if (!mini.Visible) mini.Visible = true;
				}
				catch { }
			};
			timer.Start();
			pb.Disposed += delegate { try { timer.Stop(); timer.Dispose(); if (!mini.IsDisposed) mini.Dispose(); } catch { } };
		}
		catch { }
	}

	private static void SkinTree(Control c)
	{
		SkinOne(c);
		foreach (Control child in c.Controls)
		{
			SkinTree(child);
		}
	}

	private static void SkinOne(Control c)
	{
		Button b = c as Button;
		if (b != null)
		{
			b.FlatStyle = FlatStyle.Flat;
			b.FlatAppearance.BorderSize = 1;
			bool primary;
			PrimaryButtons.TryGetValue(b, out primary);
			if (primary)
			{
				b.BackColor = UiTheme.Accent;
				b.ForeColor = UiTheme.OnAccent;
				b.FlatAppearance.BorderColor = UiTheme.Accent;
				b.FlatAppearance.MouseOverBackColor = UiTheme.AccentHover;
				b.FlatAppearance.MouseDownBackColor = UiTheme.AccentPressed;
			}
			else
			{
				b.BackColor = UiTheme.Surface2;
				b.ForeColor = UiTheme.Text;
				b.FlatAppearance.BorderColor = UiTheme.Line;
				b.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 50, 65);
				b.FlatAppearance.MouseDownBackColor = Color.FromArgb(19, 26, 35);
			}
			if (b.Font.Size > 9.8f) b.Font = UiTheme.MakeFont(9.5f, FontStyle.Bold);
			b.Padding = new Padding(0);
			return;
		}

		ListView lv = c as ListView;
		if (lv != null)
		{
			lv.BackColor = UiTheme.Surface;
			lv.ForeColor = UiTheme.Text;
			lv.BorderStyle = BorderStyle.FixedSingle;
			lv.Font = UiTheme.MakeFont(9f);
			lv.GridLines = false;
			return;
		}

		TextBox tb = c as TextBox;
		if (tb != null)
		{
			tb.BackColor = UiTheme.Inset;
			tb.ForeColor = UiTheme.Text;
			tb.BorderStyle = BorderStyle.FixedSingle;
			return;
		}

		ComboBox cb = c as ComboBox;
		if (cb != null)
		{
			cb.FlatStyle = FlatStyle.Flat;
			cb.BackColor = UiTheme.Inset;
			cb.ForeColor = UiTheme.Text;
			UiTheme.ApplyFlatComboBox(cb);
			return;
		}

		CheckBox chk = c as CheckBox;
		if (chk != null)
		{
			chk.ForeColor = UiTheme.Text;
			chk.BackColor = Color.Transparent;
			chk.FlatStyle = FlatStyle.Flat;
			chk.FlatAppearance.BorderColor = UiTheme.Muted;
			return;
		}

		LinkLabel ll = c as LinkLabel;
		if (ll != null)
		{
			ll.LinkColor = UiTheme.Accent;
			ll.ActiveLinkColor = UiTheme.AccentHover;
			ll.VisitedLinkColor = UiTheme.Accent;
			ll.DisabledLinkColor = UiTheme.Muted;
			ll.LinkBehavior = LinkBehavior.HoverUnderline;
			ll.BackColor = Color.Transparent;
			return;
		}

		ProgressBar pb = c as ProgressBar;
		if (pb != null)
		{
			UiTheme.ApplyAmberProgressBar(pb);
			return;
		}

		Label lbl = c as Label;
		if (lbl != null)
		{
			// 字体设置页预览面板内的示例标签保留原配色与原字体（由 RefreshPreview 实时渲染）
			if (c.Parent is Panel) return;
			Color fg = lbl.ForeColor;
			bool isMuted = Math.Abs(fg.R - fg.G) < 20 && fg.R >= 130 && fg.R <= 185;
			bool isDim = Math.Abs(fg.R - fg.G) < 25 && fg.R >= 100 && fg.R < 135;
			bool isGold = fg.R >= 180 && fg.G >= 125 && fg.B <= 125;
			bool isIce = fg.B >= 190 && fg.G >= 170;
			Color bg = lbl.BackColor;
			if (bg != Color.Transparent && bg.A == 255 && bg.R >= 20 && bg.R <= 24 && bg.G >= 28 && bg.G <= 31)
			{
				lbl.BackColor = UiTheme.Inset;
			}
			else if (bg != Color.Transparent && lbl.Parent != null)
			{
				lbl.BackColor = lbl.Parent.BackColor;
			}
			else
			{
				lbl.BackColor = Color.Transparent;
			}

			if (isMuted) lbl.ForeColor = UiTheme.Muted;
			else if (isDim) lbl.ForeColor = UiTheme.Dim;
			else if (isGold || isIce) lbl.ForeColor = UiTheme.Accent;
			else lbl.ForeColor = UiTheme.Text;

			if (lbl.Font.Size > 12.5f) lbl.Font = UiTheme.MakeFont(12f, FontStyle.Bold);
			return;
		}

		Panel p = c as Panel;
		if (p != null)
		{
			p.BackColor = UiTheme.Inset;
		}
	}

	private static List<Button> GetAllButtons(Control root)
	{
		List<Button> list = new List<Button>();
		foreach (Control c in root.Controls)
		{
			if (c is Button) list.Add((Button)c);
			list.AddRange(GetAllButtons(c));
		}
		return list;
	}

	private static List<ListView> GetAllListViews(Control root)
	{
		List<ListView> list = new List<ListView>();
		foreach (Control c in root.Controls)
		{
			if (c is ListView) list.Add((ListView)c);
			list.AddRange(GetAllListViews(c));
		}
		return list;
	}

	private static List<ProgressBar> GetAllProgressBars(Control root)
	{
		List<ProgressBar> list = new List<ProgressBar>();
		foreach (Control c in root.Controls)
		{
			if (c is ProgressBar) list.Add((ProgressBar)c);
			list.AddRange(GetAllProgressBars(c));
		}
		return list;
	}
}
