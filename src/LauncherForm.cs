using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// ============================================================================
// 北境酒馆登录器 启动器 v2.8.0 —— 与 wow.0910.men 新门户同风格的紧凑顶栏主界面
// - 7 个一级页签：启动游戏 / 插件管理 / 画质增强 / 补丁中心 / 字体设置 / 云端同步 / 工具箱
// - 点左上角「北境酒馆」logo 或文字：返回首页（启动游戏）
// - Sizable 自由拖放窗口大小 + 最小尺寸保护 + 记忆上次窗口尺寸（launcher.ini ui_win_w/ui_win_h）
// - 支持 Windows DPI 缩放 + 沉浸式深色标题栏
// - 补丁中心（独立页面 + 清单驱动）与自动清缓存开关（每次打开启动器自动清缓存）
// - 保留旧版稳定逻辑：启动前补丁/LAA/realmlist 检查、世界频道、启动器内自更新 bat 替换、字体启动自愈
// ============================================================================
internal class LauncherForm : Form
{
	private readonly string[] TabNames = new string[7]
	{
		"启动游戏", "插件管理", "画质增强", "补丁中心", "字体设置", "云端同步", "工具箱"
	};

	// 页签索引（v2.8.0 起固定）：
	// 0 启动游戏 | 1 插件管理 | 2 画质增强 | 3 补丁中心 | 4 字体设置 | 5 云端同步 | 6 工具箱

	private readonly Panel headerPanel = new Panel();
	private readonly Panel statusPanel = new Panel();
	private readonly Panel contentPanel = new Panel();
	private readonly Label statusLabel = new Label();
	private readonly MiniBar statusBarProgress = new MiniBar();
	private readonly System.Windows.Forms.Timer statusProgressTimer = new System.Windows.Forms.Timer { Interval = 3500 };

	private readonly PictureBox logoBox = new PictureBox();
	private readonly Label brandLabel = new Label();
	private readonly Label brandVerTag = new Label();
	private readonly NavTabButton[] navTabs = new NavTabButton[7];
	private readonly Label lineChip = new Label();
	private readonly PortalButton updateBtn = new PortalButton();

	private readonly Control[] pages = new Control[7];
	private readonly PageHostPanel[] embedHosts = new PageHostPanel[7];

	private AddonSettingsForm addonPageForm;
	private HdPackSettingsForm hdPageForm;
	private FontSettingsForm fontPageForm;
	private SyncSettingsForm syncPageForm;
	private PatchCenterControl patchCenter;

	private int currentTab;
	private string selectedLineKey;

	// 多客户端自动发现与切换（v2.8.0 新增）
	private DarkDropdown clientCombo;
	private LinkLabel browseClientLink;
	private Label actionTipLabel;
	private Label toolsDirInfoLabel;
	private readonly List<string> clientDirList = new List<string>();
	private bool syncingClientCombo;
	private readonly ToolTip clientToolTip = new ToolTip();
	private readonly object maintenanceGate = new object();
	private readonly HashSet<string> maintenanceDoneRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	private bool clientDiscoveryRunning;
	private string resolvedHostCache = "";

	// 首页控件引用
	private Label connLabel;
	private Label hdSummaryVal;
	private Label fontSummaryVal;
	private Label patchSummaryVal;
	private Label addonSummaryVal;
	private readonly Dictionary<string, CardPanel> lineCards = new Dictionary<string, CardPanel>();
	private readonly Dictionary<string, Label> lineTitleLabels = new Dictionary<string, Label>();
	private CheckBox autoClearOpenCheck;

	private Program.UpdateInfo updateInfo;
	private volatile bool addonChecking;
	private volatile bool probeRunning;

	public LauncherForm()
	{
		Text = "北境酒馆登录器 · 魔兽世界 3.3.5a (12340)";
		FormBorderStyle = FormBorderStyle.Sizable;
		MaximizeBox = true;
		MinimizeBox = true;
		StartPosition = FormStartPosition.CenterScreen;
		MinimumSize = new Size(920, 680);
		AutoScaleMode = AutoScaleMode.Dpi;
		BackColor = UiTheme.Bg;
		ForeColor = UiTheme.Text;
		Font = UiTheme.MakeFont(9f);
		DoubleBuffered = true;

		// 默认窗口尺寸 1080×720（保证加高横幅后下方卡片完整舒展），恢复上次拖放后的尺寸并限制在工作区内
		Rectangle work = Screen.PrimaryScreen.WorkingArea;
		int w = ParseInt(GameRootManager.ReadLocalIni("ui_win_w", Program.ReadIni("ui_win_w", "1080")), 1080);
		int h = ParseInt(GameRootManager.ReadLocalIni("ui_win_h", Program.ReadIni("ui_win_h", "720")), 720);
		w = Math.Max(MinimumSize.Width, Math.Min(work.Width - 16, w));
		h = Math.Max(MinimumSize.Height, Math.Min(work.Height - 16, h));
		Size = new Size(w, h);

		try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

				HandleCreated += delegate { UiTheme.EnableDarkTitleBar(this); };
				ResizeEnd += delegate { try { if (contentPanel != null) contentPanel.Invalidate(true); } catch { } };
		FormClosing += OnFormClosingSafe;

		selectedLineKey = Program.GetSavedLine();
		if (selectedLineKey != "auto" && selectedLineKey != "public" && selectedLineKey != "kr_tailscale" && selectedLineKey != "lan")
		{
			selectedLineKey = "auto";
		}

		TableLayoutPanel rootTable = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 3,
			BackColor = UiTheme.Bg,
			Padding = new Padding(0),
			Margin = new Padding(0)
		};
		rootTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		rootTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));
		rootTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		rootTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));

		BuildHeader();
		BuildStatusBar();

		contentPanel.Dock = DockStyle.Fill;
		contentPanel.BackColor = UiTheme.Bg;
		contentPanel.Padding = new Padding(12, 10, 12, 10);

		rootTable.Controls.Add(headerPanel, 0, 0);
		rootTable.Controls.Add(contentPanel, 0, 1);
		rootTable.Controls.Add(statusPanel, 0, 2);
		Controls.Add(rootTable);

		contentPanel.SuspendLayout();
		try
		{
			BuildHomePage();
			BuildToolsPage();
		}
		finally
		{
			contentPanel.ResumeLayout(true);
		}

		for (int i = 0; i < pages.Length; i++)
		{
			if (pages[i] != null) pages[i].Visible = (i == 0);
		}

		SwitchTab(0);

		statusProgressTimer.Tick += delegate
		{
			statusProgressTimer.Stop();
			statusBarProgress.Visible = false;
		};

		Shown += OnMainShown;
	}

	private static int ParseInt(string s, int def)
	{
		int v;
		return int.TryParse(s, out v) ? v : def;
	}

	private void BuildHeader()
	{
		headerPanel.Dock = DockStyle.Fill;
		headerPanel.BackColor = UiTheme.Bg;
		headerPanel.Margin = new Padding(0);
		headerPanel.Paint += delegate(object sender, PaintEventArgs e)
		{
			using (Pen pen = new Pen(UiTheme.Line))
			{
				e.Graphics.DrawLine(pen, 0, headerPanel.Height - 1, headerPanel.Width, headerPanel.Height - 1);
			}
		};

		try
		{
			using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("NorthTavernIcon.png"))
			{
				if (s != null) logoBox.Image = new Bitmap(Image.FromStream(s));
			}
		}
		catch { }

		logoBox.Location = new Point(14, 12);
		logoBox.Size = new Size(28, 28);
		logoBox.SizeMode = PictureBoxSizeMode.Zoom;
		logoBox.Cursor = Cursors.Hand;
		logoBox.BackColor = Color.Transparent;
		logoBox.Click += delegate { SwitchTab(0); };
		ToolTip tt = new ToolTip();
		tt.SetToolTip(logoBox, "点击返回首页（启动游戏）");
		headerPanel.Controls.Add(logoBox);

		brandLabel.Text = "北境酒馆";
		brandLabel.Font = UiTheme.MakeFont(13f, FontStyle.Bold);
		brandLabel.ForeColor = UiTheme.Text;
		brandLabel.Location = new Point(48, 13);
		brandLabel.AutoSize = true;
		brandLabel.Cursor = Cursors.Hand;
		brandLabel.BackColor = Color.Transparent;
		brandLabel.Click += delegate { SwitchTab(0); };
		brandLabel.MouseEnter += delegate { brandLabel.ForeColor = UiTheme.Accent; };
		brandLabel.MouseLeave += delegate { brandLabel.ForeColor = UiTheme.Text; };
		tt.SetToolTip(brandLabel, "点击返回首页（启动游戏）");
		headerPanel.Controls.Add(brandLabel);

		brandVerTag.Text = "12340";
		brandVerTag.Font = new Font("Consolas", 8f, FontStyle.Regular);
		brandVerTag.ForeColor = UiTheme.Dim;
		brandVerTag.BackColor = Color.Transparent;
		brandVerTag.AutoSize = true;
		brandVerTag.Cursor = Cursors.Default;
		brandVerTag.Click += delegate { SwitchTab(0); };
		headerPanel.Controls.Add(brandVerTag);

		for (int i = 0; i < TabNames.Length; i++)
		{
			NavTabButton nb = new NavTabButton { Text = TabNames[i], TabIndexValue = i };
			nb.Click += delegate(object sender, EventArgs e)
			{
				SwitchTab(((NavTabButton)sender).TabIndexValue);
			};
			headerPanel.Controls.Add(nb);
			navTabs[i] = nb;
		}

		lineChip.Text = "● 检测线路…";
		lineChip.Font = UiTheme.MakeFont(8.5f);
		lineChip.ForeColor = UiTheme.Muted;
		lineChip.BackColor = UiTheme.Surface;
		lineChip.TextAlign = ContentAlignment.MiddleCenter;
		lineChip.Size = new Size(92, 26);
		lineChip.Cursor = Cursors.Hand;
		lineChip.Click += delegate { RefreshLineProbe(true); };
		tt.SetToolTip(lineChip, "点击重新测试线路连通与延迟");
		headerPanel.Controls.Add(lineChip);

		updateBtn.Text = "v" + Program.AppVersion + " · 更新";
		updateBtn.Kind = PortalButton.BtnKind.Secondary;
		updateBtn.Size = new Size(124, 28);
		updateBtn.Font = UiTheme.MakeFont(8.5f);
		tt.SetToolTip(updateBtn, "检查启动器自身新版本（自动下载并替换）");
		updateBtn.Click += delegate { CheckUpdate(true); };
		headerPanel.Controls.Add(updateBtn);

		headerPanel.Resize += delegate { PositionHeader(); };
		PositionHeader();
	}

	private static readonly Font NavFontLg = UiTheme.MakeFont(9f);
	private static readonly Font NavFontMd = UiTheme.MakeFont(8.5f);
	private static readonly Font NavFontSm = UiTheme.MakeFont(8f);

	private void PositionHeader()
	{
		int W = headerPanel.Width;
		if (W < 500) return;

		updateBtn.Location = new Point(W - 12 - updateBtn.Width, 12);
		lineChip.Location = new Point(updateBtn.Left - 8 - lineChip.Width, 13);
		// 延迟胶囊始终置顶并预留右侧安全区，任何窗口宽度下都不被页签遮挡
		lineChip.BringToFront();

		int brandRight = brandLabel.Location.X + brandLabel.Width;
		brandVerTag.Location = new Point(brandRight + 7, 22);
		int leftStart = brandVerTag.Left + brandVerTag.Width + 14;

		// 页签与延迟胶囊之间强制保留至少 12px 净间距；窗口变窄时逐级收窄字号/内边距/间距
		int avail = Math.Max(100, (lineChip.Left - 12) - leftStart);
		Font[] fonts = { NavFontLg, NavFontMd, NavFontSm };
		int[] pads = { 11, 6, 3 };
		int[] gaps = { 4, 2, 1 };

		int chosen = fonts.Length - 1;
		int[] widths = new int[navTabs.Length];
		int total = 0;
		for (int level = 0; level < fonts.Length; level++)
		{
			int sum = 0;
			for (int i = 0; i < navTabs.Length; i++)
			{
				int bw = navTabs[i].BadgeCount > 0 ? 20 : 0;
				int tw = TextRenderer.MeasureText(navTabs[i].Text, fonts[level]).Width + pads[level] * 2 + bw;
				if (level == chosen || level < chosen)
				{
					// 仅记录，后面统一算
				}
				sum += tw;
			}
			sum += gaps[level] * (navTabs.Length - 1);
			if (sum <= avail || level == fonts.Length - 1)
			{
				chosen = level;
				int sw = 0;
				for (int i = 0; i < navTabs.Length; i++)
				{
					int bw = navTabs[i].BadgeCount > 0 ? 20 : 0;
					widths[i] = TextRenderer.MeasureText(navTabs[i].Text, fonts[chosen]).Width + pads[chosen] * 2 + bw;
					sw += widths[i];
				}
				// 最窄档仍超出可用宽度时，等比压缩页签宽度，严格不越过延迟胶囊安全线
				int maxW = avail - gaps[chosen] * (navTabs.Length - 1);
				if (sw > maxW && sw > 0)
				{
					int newSum = 0;
					for (int i = 0; i < navTabs.Length; i++)
					{
						widths[i] = Math.Max(18, (int)Math.Floor(widths[i] * (double)maxW / sw));
						newSum += widths[i];
					}
					// 若因最小宽度 18 钳制导致总和仍超，从尾部继续削减（保持 >=8px）
					int over = newSum - maxW;
					for (int i = navTabs.Length - 1; i >= 0 && over > 0; i--)
					{
						int cut = Math.Min(over, Math.Max(0, widths[i] - 8));
						widths[i] -= cut;
						over -= cut;
					}
				}
				total = sw;
				break;
			}
		}

		int x = leftStart;
		for (int i = 0; i < navTabs.Length; i++)
		{
			int w = widths[i];
			if (Math.Abs(navTabs[i].Font.Size - fonts[chosen].Size) > 0.1f)
			{
				navTabs[i].Font = fonts[chosen];
			}
			navTabs[i].SetBounds(x, 9, w, 34);
			x += w + gaps[chosen];
		}
		// 兜底保护：任何情况下若有页签越过延迟胶囊左安全线，立即收敛其宽度
		int limitRight = lineChip.Left - 12;
		for (int i = 0; i < navTabs.Length; i++)
		{
			if (navTabs[i].Right > limitRight)
			{
				int maxW2 = Math.Max(8, limitRight - navTabs[i].Left);
				navTabs[i].Width = maxW2;
			}
		}
	}

	private void BuildStatusBar()
	{
		statusPanel.Dock = DockStyle.Fill;
		statusPanel.BackColor = UiTheme.BgAlt;
		statusPanel.Margin = new Padding(0);
		statusPanel.Paint += delegate(object sender, PaintEventArgs e)
		{
			using (Pen pen = new Pen(UiTheme.Line))
			{
				e.Graphics.DrawLine(pen, 0, 0, statusPanel.Width, 0);
			}
		};

		Label dot = new Label
		{
			Text = "●",
			ForeColor = UiTheme.Green,
			Font = UiTheme.MakeFont(8f),
			Location = new Point(12, 8),
			AutoSize = true,
			BackColor = Color.Transparent
		};
		statusPanel.Controls.Add(dot);

		statusLabel.Text = "就绪 · 选好线路一键进游戏";
		statusLabel.Font = UiTheme.MakeFont(8.5f);
		statusLabel.ForeColor = UiTheme.Muted;
		statusLabel.Location = new Point(28, 6);
		statusLabel.Size = new Size(540, 20);
		statusLabel.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
		statusLabel.AutoEllipsis = true;
		statusLabel.BackColor = Color.Transparent;
		statusPanel.Controls.Add(statusLabel);

		statusBarProgress.Size = new Size(120, 6);
		statusBarProgress.Visible = false;
		statusPanel.Controls.Add(statusBarProgress);

		Label verRight = new Label
		{
			Text = "客户端 3.3.5a · 12340   |   启动器 v" + Program.AppVersion,
			Font = UiTheme.MakeFont(8f),
			ForeColor = UiTheme.Dim,
			Size = new Size(236, 20),
			TextAlign = ContentAlignment.MiddleRight,
			BackColor = Color.Transparent
		};
		verRight.Location = new Point(statusPanel.Width - verRight.Width - 12, 6);
		verRight.Anchor = AnchorStyles.Top | AnchorStyles.Right;
		statusPanel.Controls.Add(verRight);

		statusPanel.Layout += delegate
		{
			verRight.Location = new Point(statusPanel.Width - verRight.Width - 12, 6);
			statusBarProgress.Location = new Point(verRight.Left - statusBarProgress.Width - 12, 12);
			statusLabel.Width = Math.Max(160, statusBarProgress.Left - statusLabel.Left - 10);
		};
	}

	// ============================================================================
	// 首页：启动游戏
	// ============================================================================
	private void BuildHomePage()
	{
		Panel home = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, Margin = new Padding(0), AutoScroll = true };
		pages[0] = home;

		TableLayoutPanel table = new TableLayoutPanel
		{
			Dock = DockStyle.Top,
			MinimumSize = new Size(0, 520),
			ColumnCount = 1,
			RowCount = 4,
			BackColor = UiTheme.Bg,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		table.RowStyles.Add(new RowStyle(SizeType.Absolute, 144f));
		table.RowStyles.Add(new RowStyle(SizeType.Absolute, 168f));
		table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		table.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));

		// 1. DK 官图窄横幅
		HeroBannerPanel banner = new HeroBannerPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
		table.Controls.Add(banner, 0, 0);

		// 2. 线路选择 + 启动按钮卡片
		CardPanel lineCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
				TableLayoutPanel lineTable = new TableLayoutPanel
				{
					Dock = DockStyle.Fill,
					ColumnCount = 1,
					RowCount = 3,
					BackColor = UiTheme.Surface,
			Padding = new Padding(12, 8, 12, 6),
			Margin = new Padding(0)
		};
		lineTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		lineTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
		lineTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 54f));
		lineTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

				Panel lineHead = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = new Padding(0) };
				Label lineTitle = new Label
				{
					Text = "登录线路",
					Font = UiTheme.MakeFont(10f, FontStyle.Bold),
					ForeColor = UiTheme.Text,
					Location = new Point(0, 2),
					AutoSize = true,
					BackColor = UiTheme.Surface
		};
		lineHead.Controls.Add(lineTitle);
				connLabel = new Label
				{
						Text = "当前将连接：解析中…",
						Font = UiTheme.MakeFont(8.5f),
						ForeColor = UiTheme.Muted,
						Size = new Size(340, 22),
						Location = new Point(Math.Max(0, lineHead.Width - 340), 4),
						TextAlign = ContentAlignment.MiddleRight,
						Anchor = AnchorStyles.Top | AnchorStyles.Right,
						BackColor = UiTheme.Surface
		};
		lineHead.Controls.Add(connLabel);
		lineHead.Resize += delegate { connLabel.Location = new Point(Math.Max(150, lineHead.Width - connLabel.Width), 4); };
		lineTable.Controls.Add(lineHead, 0, 0);

		// 4 个线路选项卡（保留 Program.Lines 全部内部 key，兼容 launcher.ini）
		TableLayoutPanel optionsTable = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
						ColumnCount = 4,
						RowCount = 1,
						BackColor = UiTheme.Surface,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		for (int i = 0; i < 4; i++) optionsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
		optionsTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

		AddLineOption(optionsTable, "auto", "自动选择（韩服）", "推荐 · 直连韩服公网", 0);
		AddLineOption(optionsTable, "public", "韩服（公网）", "your-server.example.com", 1);
		AddLineOption(optionsTable, "kr_tailscale", "内网 Tailscale", "your-server.example.com", 2);
		AddLineOption(optionsTable, "lan", "局域网", "your-server.example.com", 3);
		lineTable.Controls.Add(optionsTable, 0, 1);

				Panel actionRow = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = new Padding(0, 12, 0, 0) };

		// 客户端选择行：自动找到多个 3.3.5a 客户端时下拉一键切换；找不到或想加别的客户端点「浏览…」
		Label clientLbl = new Label
		{
			Text = "客户端：",
			Font = UiTheme.MakeFont(8.5f, FontStyle.Bold),
			ForeColor = UiTheme.Text,
						Location = new Point(0, 6),
						AutoSize = true,
						BackColor = UiTheme.Surface
		};
		actionRow.Controls.Add(clientLbl);

		clientCombo = new DarkDropdown
		{
			Location = new Point(58, 2),
			Size = new Size(380, 24),
			ItemHeight = 24,
			Font = UiTheme.MakeFont(8.5f),
			MaxDropDownItems = 12,
			BackColor = UiTheme.Inset,
			ForeColor = UiTheme.Text,
			TabStop = true
		};
		clientCombo.SelectedIndexChanged += OnClientComboSelectedIndexChanged;
		clientCombo.DropDownClosed += delegate
		{
			int idx = clientCombo.SelectedIndex;
			clientToolTip.SetToolTip(clientCombo, idx >= 0 && idx < clientDirList.Count ? clientDirList[idx] : "");
		};
		actionRow.Controls.Add(clientCombo);

		browseClientLink = new LinkLabel
		{
			Text = "浏览…",
			Font = UiTheme.MakeFont(8.5f),
			LinkColor = UiTheme.Accent,
			ActiveLinkColor = UiTheme.AccentHover,
			VisitedLinkColor = UiTheme.Accent,
			AutoSize = false,
			Size = new Size(46, 24),
						Location = new Point(clientCombo.Right + 6, 2),
						TextAlign = ContentAlignment.MiddleLeft,
						BackColor = UiTheme.Surface,
			Cursor = Cursors.Hand
		};
		browseClientLink.Click += delegate { BrowseForClientFolder(); };
		actionRow.Controls.Add(browseClientLink);

		actionTipLabel = new Label
		{
						Text = "目录：" + Program.RootDir,
						Font = UiTheme.MakeFont(8f),
						ForeColor = UiTheme.Dim,
						Location = new Point(1, 33),
						Size = new Size(380, 16),
						TextAlign = ContentAlignment.MiddleLeft,
						AutoEllipsis = true,
						BackColor = UiTheme.Surface
		};
		actionRow.Controls.Add(actionTipLabel);

		PortalButton startBtn = new PortalButton
		{
			Text = "启动游戏",
			Kind = PortalButton.BtnKind.Primary,
			Size = new Size(164, 32),
			Font = UiTheme.MakeFont(10.5f, FontStyle.Bold),
			Anchor = AnchorStyles.Top | AnchorStyles.Right
		};
		startBtn.Click += OnStartClick;
		PortalButton copyBtn = new PortalButton
		{
			Text = "复制登录地址",
			Kind = PortalButton.BtnKind.Ghost,
			Size = new Size(104, 32),
			Font = UiTheme.MakeFont(8.5f),
			Anchor = AnchorStyles.Top | AnchorStyles.Right
		};
		copyBtn.Click += delegate
		{
			try
			{
				string host = string.IsNullOrEmpty(resolvedHostCache) ? Program.Lines[0].Host : resolvedHostCache;
				Clipboard.SetText("set realmlist " + host);
				SetStatus("已复制登录地址 set realmlist " + host + " 到剪贴板。", UiTheme.Text);
			}
			catch (Exception ex)
			{
				SetStatus("复制失败：" + ex.Message, UiTheme.Red);
			}
		};
		actionRow.Controls.Add(startBtn);
		actionRow.Controls.Add(copyBtn);
		actionRow.Layout += delegate
		{
			startBtn.Location = new Point(actionRow.Width - startBtn.Width, 2);
			copyBtn.Location = new Point(startBtn.Left - 8 - copyBtn.Width, 2);

			int availForCombo = Math.Max(120, copyBtn.Left - 12 - 58 - browseClientLink.Width - 8);
			int comboW = Math.Min(410, availForCombo);
			if (clientCombo.Width != comboW) clientCombo.Width = comboW;
			browseClientLink.Location = new Point(clientCombo.Right + 6, 2);

			int tipW = Math.Max(100, copyBtn.Left - 10 - 1);
			actionTipLabel.Location = new Point(1, 33);
			actionTipLabel.Size = new Size(tipW, 16);
		};
		lineTable.Controls.Add(actionRow, 0, 2);

		lineCard.Controls.Add(lineTable);
		table.Controls.Add(lineCard, 0, 1);

		// 3. 双列卡片：运行环境速览 + 快捷维护
		TableLayoutPanel twoCol = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			RowCount = 1,
			BackColor = UiTheme.Bg,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		twoCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

		CardPanel envCard = BuildEnvCard();
		envCard.Margin = new Padding(0, 0, 4, 0);
		twoCol.Controls.Add(envCard, 0, 0);

		CardPanel quickCard = BuildQuickCard();
		quickCard.Margin = new Padding(4, 0, 0, 0);
		twoCol.Controls.Add(quickCard, 1, 0);

		table.Controls.Add(twoCol, 0, 2);

		// 4. 底部自动清缓存勾选条
		Panel bottomBar = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, Margin = new Padding(0) };
		autoClearOpenCheck = new CheckBox
		{
			Text = "每次打开启动器自动清缓存（Cache 只是服务器数据缓存，安全可清）",
			Font = UiTheme.MakeFont(8f),
			ForeColor = UiTheme.Muted,
			AutoSize = true,
			Location = new Point(2, 4),
			Checked = GameRootManager.ReadLocalIni("auto_clear_cache_open", "1") == "1",
			BackColor = UiTheme.Bg
		};
		autoClearOpenCheck.CheckedChanged += delegate
		{
			GameRootManager.WriteLocalIni("auto_clear_cache_open", autoClearOpenCheck.Checked ? "1" : "0");
		};
		bottomBar.Controls.Add(autoClearOpenCheck);

		Label sizeHint = new Label
		{
			Text = "窗口可自由拖拽调整大小 · 自动记忆",
			Font = UiTheme.MakeFont(8f),
			ForeColor = UiTheme.Dim,
			Size = new Size(210, 20),
			Location = new Point(Math.Max(0, bottomBar.Width - 210), 5),
			TextAlign = ContentAlignment.MiddleRight,
			Anchor = AnchorStyles.Top | AnchorStyles.Right,
			BackColor = UiTheme.Bg
		};
		bottomBar.Controls.Add(sizeHint);
		bottomBar.Layout += delegate
		{
			sizeHint.Location = new Point(Math.Max(0, bottomBar.Width - sizeHint.Width), 5);
			sizeHint.Visible = bottomBar.Width > autoClearOpenCheck.Right + sizeHint.Width + 12;
		};
		table.Controls.Add(bottomBar, 0, 3);

		home.Controls.Add(table);
		// 高度兜底：可视高度充足时铺满，不足 520px 时保持 table 最小高度并由 home.AutoScroll 提供垂直滚动，下方卡片绝不被压扁隐藏
		Action syncHomeTableSize = delegate
		{
			int targetW = Math.Max(200, home.ClientSize.Width);
			int targetH = Math.Max(home.ClientSize.Height, 520);
			if (table.Width != targetW || table.Height != targetH)
			{
				table.SetBounds(0, 0, targetW, targetH);
			}
		};
		home.Layout += delegate { syncHomeTableSize(); };
		home.Resize += delegate { syncHomeTableSize(); };
		syncHomeTableSize();
		contentPanel.Controls.Add(home);
		RefreshHomeSummaries();
		ThreadPool.QueueUserWorkItem(delegate
		{
			try { string ferr; AddonManager.FetchManifest(out ferr); } catch { }
			try { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { RefreshHomeSummaries(); }); } catch { }
		});
	}

	private void AddLineOption(TableLayoutPanel parent, string key, string title, string sub, int col)
	{
		CardPanel box = new CardPanel
		{
			Dock = DockStyle.Fill,
			Margin = new Padding(col == 0 ? 0 : 4, 0, col == 3 ? 0 : 4, 0),
			BackColor = UiTheme.Inset,
			Cursor = Cursors.Hand
		};
		Label t = new Label
		{
			Text = title,
			Font = UiTheme.MakeFont(9f, FontStyle.Bold),
						Location = new Point(12, 5),
						AutoSize = true,
						BackColor = UiTheme.Inset,
			Cursor = Cursors.Hand
		};
		Label s = new Label
		{
			Text = sub,
			Font = UiTheme.MakeFont(8f),
						ForeColor = UiTheme.Dim,
						Location = new Point(12, 26),
						AutoSize = true,
						BackColor = UiTheme.Inset,
			Cursor = Cursors.Hand
		};
		box.Controls.Add(t);
		box.Controls.Add(s);

		EventHandler select = delegate { SelectLine(key); };
		box.Click += select;
		t.Click += select;
		s.Click += select;

		lineCards[key] = box;
		lineTitleLabels[key] = t;
		parent.Controls.Add(box, col, 0);
	}

	private void SelectLine(string key)
	{
		selectedLineKey = key;
		Program.SaveLine(key);
		RefreshLineCardsVisual();
		RefreshLineProbe(true);
	}

	private void RefreshLineCardsVisual()
	{
		foreach (KeyValuePair<string, CardPanel> kv in lineCards)
		{
			bool sel = kv.Key == selectedLineKey;
						kv.Value.AccentBorder = sel;
						kv.Value.BackColor = sel ? Color.FromArgb(34, 29, 21) : UiTheme.Inset;
						foreach (Control c in kv.Value.Controls)
						{
							if (c is Label) c.BackColor = kv.Value.BackColor;
						}
			Label t;
			if (lineTitleLabels.TryGetValue(kv.Key, out t))
			{
				string baseText = t.Text.StartsWith("● ") || t.Text.StartsWith("○ ") ? t.Text.Substring(2) : t.Text;
				t.Text = (sel ? "● " : "○ ") + baseText;
				t.ForeColor = sel ? UiTheme.Accent : UiTheme.Text;
			}
		}
	}

	private CardPanel BuildEnvCard()
	{
		CardPanel card = new CardPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
		TableLayoutPanel outer = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 2,
			BackColor = Color.Transparent,
			Padding = new Padding(12, 6, 12, 6),
			Margin = new Padding(0)
		};
		outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
		outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

		Panel head = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
		Label title = new Label
		{
			Text = "运行环境速览",
			Font = UiTheme.MakeFont(10f, FontStyle.Bold),
			ForeColor = UiTheme.Text,
			Dock = DockStyle.Left,
			Width = 160,
			TextAlign = ContentAlignment.MiddleLeft,
			BackColor = Color.Transparent
		};
		Label okTag = new Label
		{
			Text = "● 状态正常",
			Font = UiTheme.MakeFont(8f, FontStyle.Bold),
			ForeColor = UiTheme.Green,
			Dock = DockStyle.Right,
			Width = 86,
			TextAlign = ContentAlignment.MiddleRight,
			BackColor = Color.Transparent
		};
		head.Controls.Add(title);
		head.Controls.Add(okTag);
		outer.Controls.Add(head, 0, 0);

		TableLayoutPanel rows = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 3,
			RowCount = 4,
			BackColor = Color.Transparent,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64f));
		rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56f));
		for (int r = 0; r < 4; r++) rows.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));

		hdSummaryVal = MakeKvRow(rows, 0, "高清画质", SwitchTabCmd(2), "画质");
		fontSummaryVal = MakeKvRow(rows, 1, "游戏字体", SwitchTabCmd(4), "设置");
		patchSummaryVal = MakeKvRow(rows, 2, "自研补丁", SwitchTabCmd(3), "管理");
		addonSummaryVal = MakeKvRow(rows, 3, "插件管理", SwitchTabCmd(1), "详情");

		outer.Controls.Add(rows, 0, 1);
		card.Controls.Add(outer);
		return card;
	}

	private EventHandler SwitchTabCmd(int idx)
	{
		return delegate { SwitchTab(idx); };
	}

	private Label MakeKvRow(TableLayoutPanel table, int row, string name, EventHandler linkClick, string linkText)
	{
		Label l = new Label
		{
			Text = name,
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = UiTheme.Muted,
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.MiddleLeft,
			AutoSize = false,
			BackColor = Color.Transparent,
			Margin = new Padding(0)
		};
		Label v = new Label
		{
			Text = "—",
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = UiTheme.Text,
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.MiddleLeft,
			AutoSize = false,
			AutoEllipsis = true,
			BackColor = Color.Transparent,
			Margin = new Padding(0, 0, 6, 0)
		};
		LinkLabel lk = new LinkLabel
		{
			Text = linkText + " →",
			Font = UiTheme.MakeFont(8.5f),
			LinkColor = UiTheme.Accent,
			ActiveLinkColor = UiTheme.AccentHover,
			VisitedLinkColor = UiTheme.Accent,
			LinkBehavior = LinkBehavior.HoverUnderline,
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.MiddleRight,
			BackColor = Color.Transparent,
			Margin = new Padding(0)
		};
		lk.LinkClicked += delegate { if (linkClick != null) linkClick(lk, EventArgs.Empty); };

		table.Controls.Add(l, 0, row);
		table.Controls.Add(v, 1, row);
		table.Controls.Add(lk, 2, row);
		return v;
	}

	private CardPanel BuildQuickCard()
	{
		CardPanel card = new CardPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
		TableLayoutPanel outer = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 2,
			BackColor = Color.Transparent,
			Padding = new Padding(10, 6, 10, 6),
			Margin = new Padding(0)
		};
		outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
		outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

		Panel head = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
		Label title = new Label
		{
			Text = "快捷维护",
			Font = UiTheme.MakeFont(10f, FontStyle.Bold),
			ForeColor = UiTheme.Text,
			Dock = DockStyle.Left,
			Width = 120,
			TextAlign = ContentAlignment.MiddleLeft,
			BackColor = Color.Transparent
		};
		LinkLabel allTools = new LinkLabel
		{
			Text = "全部工具 →",
			Font = UiTheme.MakeFont(8.5f),
			LinkColor = UiTheme.Accent,
			ActiveLinkColor = UiTheme.AccentHover,
			VisitedLinkColor = UiTheme.Accent,
			LinkBehavior = LinkBehavior.HoverUnderline,
			Dock = DockStyle.Right,
			Width = 86,
			TextAlign = ContentAlignment.MiddleRight,
			BackColor = Color.Transparent
		};
		allTools.Click += delegate { SwitchTab(6); };
		head.Controls.Add(title);
		head.Controls.Add(allTools);
		outer.Controls.Add(head, 0, 0);

		TableLayoutPanel grid = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			RowCount = 2,
			BackColor = Color.Transparent,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
		grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

		AddTileButton(grid, "立即清理缓存", "删除服务器临时缓存", 0, 0, delegate { DoClearCache(true); });
		AddTileButton(grid, "备份 WTF 存档", "宏/插件配置自动留档", 1, 0, delegate { DoBackupWtf(); });
		AddTileButton(grid, "桌面快捷方式", "双击直达北境酒馆", 0, 1, delegate { DoCreateShortcut(); });
		AddTileButton(grid, "打开游戏目录", "查看 Data / Interface", 1, 1, delegate
		{
			try { Process.Start("explorer.exe", Program.RootDir); } catch (Exception ex) { SetStatus("打开目录失败：" + ex.Message, UiTheme.Red); }
		});

		outer.Controls.Add(grid, 0, 1);
		card.Controls.Add(outer);
		return card;
	}

	private void AddTileButton(TableLayoutPanel grid, string title, string sub, int col, int row, EventHandler onClick)
	{
		Button b = new Button
		{
			Text = title + "\r\n" + sub,
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = UiTheme.Text,
			BackColor = UiTheme.Inset,
			FlatStyle = FlatStyle.Flat,
			TextAlign = ContentAlignment.MiddleLeft,
			Dock = DockStyle.Fill,
			Cursor = Cursors.Hand,
			Margin = new Padding(4)
		};
		b.FlatAppearance.BorderColor = UiTheme.Line;
		b.FlatAppearance.BorderSize = 1;
		b.FlatAppearance.MouseOverBackColor = UiTheme.Surface2;
		b.FlatAppearance.MouseDownBackColor = Color.FromArgb(24, 32, 43);
		b.Click += onClick;
		grid.Controls.Add(b, col, row);
	}

	// ============================================================================
	// 工具箱页面
	// ============================================================================
	private void BuildToolsPage()
	{
		Panel tools = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg };
		pages[6] = tools;

		TableLayoutPanel tOuter = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 3,
			BackColor = UiTheme.Bg,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		tOuter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		tOuter.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
		tOuter.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		tOuter.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));

		Panel head = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
		Label title = new Label
		{
			Text = "工具箱",
			Font = UiTheme.MakeFont(12f, FontStyle.Bold),
			ForeColor = UiTheme.Text,
			Location = new Point(2, 6),
			AutoSize = true,
			BackColor = Color.Transparent
		};
		head.Controls.Add(title);
		Label sub = new Label
		{
			Text = "本地客户端维护工具 · 缓存可随时清理，不影响角色与装备",
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = UiTheme.Muted,
			Location = new Point(82, 11),
			AutoSize = true,
			BackColor = Color.Transparent
		};
		head.Controls.Add(sub);
		tOuter.Controls.Add(head, 0, 0);

		TableLayoutPanel grid = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 3,
			RowCount = 2,
			BackColor = Color.Transparent,
			Margin = new Padding(0),
			Padding = new Padding(0)
		};
		for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
		grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
		grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

		AddToolCard(grid, 0, 0, "清理 Cache 缓存", "清除物品/任务/NPC 本地缓存副本，解决显示旧数据或新 MPQ 不生效问题。", "立即清理", delegate { DoClearCache(true); });
		AddToolCard(grid, 1, 0, "修复登录线路配置", "按当前选中的线路重写 realmlist.wtf 并修复登录入口配置（启动游戏时也会自动执行）。", "立即修复", delegate
		{
			try
			{
				string host = ResolveHostWithFallback();
				Program.FixConfig(host);
				WorldChannel.EnsureWorldChannel(Program.RootDir);
				SetStatus("已修复 realmlist 与世界频道配置，当前登录地址：" + host, UiTheme.Green);
			}
			catch (Exception ex)
			{
				SetStatus("修复配置失败：" + ex.Message, UiTheme.Red);
			}
		});
		AddToolCard(grid, 2, 0, "备份 WTF 存档", "把本机 WTF（宏、插件设置、画面配置）打包为 zip，保留最近 5 份备份。", "立即备份", delegate { DoBackupWtf(); });
		AddToolCard(grid, 0, 1, "桌面快捷方式", "在桌面创建「北境酒馆登录器」快捷方式，之后直接从桌面启动。", "创建快捷方式", delegate { DoCreateShortcut(); });
		AddToolCard(grid, 1, 1, "打开游戏根目录", "查看 Data\\zhCN（补丁）、Interface\\AddOns（插件）、Fonts（字体）目录。", "打开目录", delegate
		{
			try { Process.Start("explorer.exe", Program.RootDir); } catch (Exception ex) { SetStatus("打开失败：" + ex.Message, UiTheme.Red); }
		});
		AddToolCard(grid, 2, 1, "打开本站官网", "前往 wow.0910.men 查看本服特色、插件发布、客户端下载与在线状态。", "打开官网", delegate { OpenUrl(Program.Website); });

		tOuter.Controls.Add(grid, 0, 1);

		toolsDirInfoLabel = new Label
		{
			Text = "游戏根目录（当前客户端目录）：" + Program.RootDir,
			Font = UiTheme.MakeFont(8f),
			ForeColor = UiTheme.Dim,
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.MiddleLeft,
			AutoEllipsis = true,
			BackColor = Color.Transparent
		};
		tOuter.Controls.Add(toolsDirInfoLabel, 0, 2);

		tools.Controls.Add(tOuter);
		contentPanel.Controls.Add(tools);
	}

	private void AddToolCard(TableLayoutPanel grid, int col, int row, string name, string desc, string btnText, EventHandler click)
	{
		CardPanel card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(6), BackColor = UiTheme.Surface };
		TableLayoutPanel inner = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 3,
			BackColor = Color.Transparent,
			Padding = new Padding(12, 10, 12, 10),
			Margin = new Padding(0)
		};
		inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
		inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));

		Label t = new Label
		{
			Text = name,
			Font = UiTheme.MakeFont(10f, FontStyle.Bold),
			ForeColor = UiTheme.Text,
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.MiddleLeft,
			BackColor = Color.Transparent
		};
		Label d = new Label
		{
			Text = desc,
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = UiTheme.Muted,
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.TopLeft,
			AutoSize = false,
			BackColor = Color.Transparent
		};
		Panel btnCell = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
		PortalButton b = new PortalButton
		{
			Text = btnText,
			Kind = PortalButton.BtnKind.Secondary,
			Size = new Size(116, 30),
			Location = new Point(0, 4),
			Anchor = AnchorStyles.Top | AnchorStyles.Left
		};
		b.Click += click;
		btnCell.Controls.Add(b);
		inner.Controls.Add(t, 0, 0);
		inner.Controls.Add(d, 0, 1);
		inner.Controls.Add(btnCell, 0, 2);
		card.Controls.Add(inner);
		grid.Controls.Add(card, col, row);
	}

	// ============================================================================
	// 页面切换与内嵌页生命周期
	// ============================================================================
	private void EnsureEmbeddedPage(int index)
	{
		if (index == 3)
		{
			if (pages[3] != null && patchCenter != null) return;
			patchCenter = new PatchCenterControl { Dock = DockStyle.Fill, Visible = false };
			patchCenter.StatusMessage += delegate(string s) { SetStatus(s, UiTheme.Muted); };
			patchCenter.ProgressMessage += OnPatchProgress;
			patchCenter.CatalogChanged += delegate { RefreshHomeSummaries(); RefreshPatchBadgeLocal(); };
			pages[index] = patchCenter;
			contentPanel.Controls.Add(patchCenter);
			return;
		}
		if (embedHosts[index] != null) return;
		PageHostPanel host = new PageHostPanel { Dock = DockStyle.Fill, Visible = false, Margin = new Padding(0) };
		contentPanel.Controls.Add(host);
		embedHosts[index] = host;
		pages[index] = host;

		if (index == 1)
		{
			addonPageForm = new AddonSettingsForm();
			EmbeddedPageStyler.Attach(addonPageForm, host, "addons");
		}
		else if (index == 2)
		{
			hdPageForm = new HdPackSettingsForm();
			EmbeddedPageStyler.Attach(hdPageForm, host, "hd");
		}
		else if (index == 4)
		{
			fontPageForm = new FontSettingsForm();
			EmbeddedPageStyler.Attach(fontPageForm, host, "font");
		}
		else if (index == 5)
		{
			syncPageForm = new SyncSettingsForm();
			EmbeddedPageStyler.Attach(syncPageForm, host, "sync");
		}
	}

	private void SwitchTab(int index)
	{
		if (index < 0 || index >= 7) return;
		currentTab = index;

		if (index == 1 || index == 2 || index == 4 || index == 5 || index == 3)
		{
			EnsureEmbeddedPage(index);
		}

		for (int i = 0; i < pages.Length; i++)
		{
			if (pages[i] == null) continue;
			bool vis = (i == index);
			pages[i].Visible = vis;
			if (vis) pages[i].BringToFront();
		}
		for (int i = 0; i < navTabs.Length; i++)
		{
			navTabs[i].Active = (i == index);
		}

		if (index == 0)
		{
			RefreshHomeSummaries();
			RefreshLineProbe(false);
		}
		else if (index == 1 && addonPageForm != null)
		{
			try { addonPageForm.RefreshPage(); } catch { }
		}
		else if (index == 3 && patchCenter != null)
		{
			patchCenter.RefreshCardStates();
			if (!patchInitialLoaded)
			{
				patchInitialLoaded = true;
				patchCenter.InitialBackgroundLoad();
			}
		}
	}

	private bool patchInitialLoaded;

	// 供自动化测试与外部调用的只读/导航辅助（公开内部状态以验证返回首页等交互）
	internal int CurrentTabIndex
	{
		get { return currentTab; }
	}

	private void RefreshHomeSummaries()
	{
		if (IsDisposed) return;
		try
		{
			if (hdSummaryVal != null) { string s = CleanSummary(HdPackManager.GetSummaryText()); if (hdSummaryVal.Text != s) hdSummaryVal.Text = s; }
			if (fontSummaryVal != null) { string s = CleanSummary(Program.DescribeFontSetup()); if (fontSummaryVal.Text != s) fontSummaryVal.Text = s; }
			if (addonSummaryVal != null) { string s = CleanSummary(AddonManager.GetSummaryText()); if (addonSummaryVal.Text != s) addonSummaryVal.Text = s; }

			if (patchSummaryVal != null)
			{
				List<PatchItem> all = PatchCatalog.GetCachedOrBuiltin();
				int installed = 0;
				foreach (PatchItem p in all) if (PatchInstaller.IsInstalled(p)) installed++;
				string ps = "已安装 " + installed + " / " + all.Count + " 款" + (installed < all.Count ? "（补丁中心手动安装）" : "");
				if (patchSummaryVal.Text != ps) patchSummaryVal.Text = ps;
				if (patchSummaryVal.ForeColor != (installed > 0 ? UiTheme.Green : UiTheme.Muted)) patchSummaryVal.ForeColor = installed > 0 ? UiTheme.Green : UiTheme.Muted;
			}
		}
		catch
		{
		}
	}

	private static string CleanSummary(string s)
	{
		if (string.IsNullOrEmpty(s)) return "未配置";
		return s.Replace("\r", " ").Replace("\n", " ").Trim();
	}

	// ============================================================================
	// 线路探测、启动游戏、清缓存与维护动作
	// ============================================================================
	private string ResolveHostWithFallback()
	{
		bool fellBack;
		Program.LineInfo info = Program.ResolveLine(selectedLineKey, out fellBack);
		if (info == null || string.IsNullOrEmpty(info.Host)) return Program.Lines[0].Host;
		return info.Host;
	}

	private void RefreshLineProbe(bool force)
	{
		if (probeRunning && !force) return;
		probeRunning = true;
		if (connLabel != null)
		{
			connLabel.Text = "当前将连接：正在测试线路…";
		}
		string mode = selectedLineKey;
		ThreadPool.QueueUserWorkItem(delegate
		{
			string text;
			string chipText;
			Color chipColor;
			try
			{
				if (mode == "auto")
				{
					int best = 0;
					string bestHost = Program.Lines[0].Host;
					Stopwatch sw = Stopwatch.StartNew();
					bool ok = Program.Probe(bestHost, 800);
					sw.Stop();
					if (ok) best = (int)Math.Max(1, sw.ElapsedMilliseconds);
					resolvedHostCache = bestHost;
					text = "当前将连接：自动选择（韩服 " + bestHost + (best > 0 ? " · " + best + "ms" : " · 待重测") + "）";
					chipText = best > 0 ? "● " + best + "ms" : "● 韩服线路";
					chipColor = best > 0 ? UiTheme.Green : UiTheme.Muted;
				}
				else
				{
					Program.LineInfo line = Program.FindLine(mode);
					if (line == null) line = Program.Lines[0];
					Stopwatch sw = Stopwatch.StartNew();
					bool ok = Program.Probe(line.Host, 900);
					sw.Stop();
					int ms = (int)Math.Max(1, sw.ElapsedMilliseconds);
					bool fellBack;
					Program.LineInfo resolved = Program.ResolveLine(mode, out fellBack);
					resolvedHostCache = resolved != null ? resolved.Host : line.Host;
					text = "当前将连接：" + resolvedHostCache + (ok ? "（延迟 " + ms + "ms）" : "（直连超时，启动时自动回退）");
					chipText = ok ? "● " + ms + "ms" : "● 自动回退";
					chipColor = ok ? UiTheme.Green : UiTheme.Accent;
				}
			}
			catch (Exception ex)
			{
				text = "当前将连接：" + Program.Lines[0].Host + "（探测异常：" + ex.Message + "）";
				chipText = "● 线路待测";
				chipColor = UiTheme.Muted;
			}

			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate
				{
					probeRunning = false;
					if (connLabel != null) connLabel.Text = text;
					lineChip.Text = chipText;
					lineChip.ForeColor = chipColor;
				});
			}
			catch { }
		});
	}

	private void OnStartClick(object sender, EventArgs e)
	{
		// 1. 若「当前选中的这个客户端」已经在运行，优先切到它的窗口（不影响其他客户端双开）
		Process runningSelected = Program.FindGameProcessInRoot(Program.RootDir);
		if (runningSelected != null && GameRootManager.IsValidWowClient(Program.RootDir, out _))
		{
			Program.ActivateProcess(runningSelected);
			SetStatus("当前客户端已在运行，已为你切换到该游戏窗口。", UiTheme.Green);
			return;
		}

		// 2. 启动器若被放在桌面等非游戏目录，自动定位/让用户指一次 Wow.exe 后再继续，绝不往错误目录写补丁
		if (!EnsureGameRootForLaunch()) return;

		// 3. v2.8.11：启动游戏前确保 patch-zhCN-6.MPQ 为最新版（后台线程下载带进度，不冻结界面）；
		// 失败弹窗说明原因，玩家可选择跳过仍启动。其余自研补丁仍纯手动。
		if (patch6LaunchChecking) return;
		patch6LaunchChecking = true;
		SetStatus("正在校验补丁 patch-zhCN-6.MPQ…", UiTheme.Accent);
		ThreadPool.QueueUserWorkItem(delegate
		{
			string msg; bool ok;
			try
			{
				ok = ClientPatchManager.EnsurePatch6Latest(out msg, delegate(string stage, int pct)
				{
					try { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { SetStatus(stage, UiTheme.Accent); }); } catch { }
				});
			}
			catch (Exception ex) { ok = false; msg = "补丁 patch-zhCN-6.MPQ 自动更新失败：" + ex.Message; }
			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate
				{
					patch6LaunchChecking = false;
					if (!ok)
					{
						DialogResult dr = MessageBox.Show(this, msg + "\r\n\r\n是否跳过补丁更新，仍启动游戏？", "补丁 patch-zhCN-6.MPQ 更新", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
						if (dr != DialogResult.Yes) { SetStatus(msg, UiTheme.Accent); return; }
					}
					else if (msg != null) SetStatus(msg, UiTheme.Green);
					ContinueStartGame();
				});
			}
			catch { patch6LaunchChecking = false; }
		});
	}

	private void ContinueStartGame()
	{

		// 启用高清包时确保 LAA 4GB 已开启（沿用旧版逻辑）
		int enabledHd = 0;
		foreach (HdPackManager.HdModule m in HdPackManager.FallbackModules)
		{
			if (HdPackManager.GetModuleState(m) == HdPackManager.ModuleState.Enabled) enabledHd++;
		}
		string exe = HdPackManager.GetWowExePath();
		if (enabledHd > 0 && File.Exists(exe) && !HdPackManager.IsLargeAddressAware(exe))
		{
			DialogResult dr = MessageBox.Show(this, "检测到你已启用 " + enabledHd + " 个高清包模块，但 Wow.exe 尚未开启 4GB (LAA) 内存补丁，容易在进图时崩溃。\r\n\r\n是否现在自动开启 4GB 补丁（会备份 Wow.exe.laa.bak）？", "启动前检查", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
			if (dr == DialogResult.Yes)
			{
				string msg;
				HdPackManager.SetLargeAddressAware(exe, true, out msg);
				RefreshHomeSummaries();
			}
		}

		try
		{
			SetStatus("正在写入 realmlist 并启动游戏…", UiTheme.Text);
			Program.FixConfig(ResolveHostWithFallback());
			WorldChannel.EnsureWorldChannel(Program.RootDir);
			Program.ClearCache();
			if (!File.Exists(exe))
			{
				if (!EnsureGameRootForLaunch()) return;
				exe = Path.Combine(Program.RootDir, "Wow.exe");
			}
			ProcessStartInfo psi = new ProcessStartInfo
			{
				FileName = exe,
				WorkingDirectory = Path.GetDirectoryName(exe)
			};
			Process.Start(psi);
			Close();
		}
		catch (Exception ex)
		{
			Program.ClearCache();
			MessageBox.Show(this, "启动失败：" + ex.Message + "\r\n已尝试清理 Cache 缓存。", "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
	}

	private void DoClearCache(bool manual)
	{
		ThreadPool.QueueUserWorkItem(delegate
		{
			Program.CacheClearResult r = Program.ClearCache();
			string msg;
			Color col;
			if (r.GameRunning)
			{
				msg = "游戏正在运行，未清理缓存（请先退出游戏）。";
				col = UiTheme.Accent;
			}
			else if (!r.CacheDirFound)
			{
				msg = "已检查缓存：当前没有 Cache 目录（无需清理）。";
				col = UiTheme.Muted;
			}
			else if (r.FailedFiles == 0 && r.RemainingFiles == 0 && r.Error == null)
			{
				msg = "缓存清理完成：已删除 " + r.DeletedFiles + " 个缓存文件（不影响角色、装备与插件配置）。";
				col = UiTheme.Green;
			}
			else
			{
				msg = "缓存未完全清空：删除 " + r.DeletedFiles + " 个，失败 " + r.FailedFiles + " 个，剩余 " + r.RemainingFiles + " 个。";
				col = UiTheme.Accent;
			}
			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate { SetStatus(msg, col); });
			}
			catch { }
		});
	}

	private void DoBackupWtf()
	{
		SetStatus("正在备份 WTF 存档…", UiTheme.Text);
		ThreadPool.QueueUserWorkItem(delegate
		{
			string resultMsg;
			Color col;
			try
			{
				string zip = Program.BackupWtf();
				if (string.IsNullOrEmpty(zip))
				{
					resultMsg = "未找到 WTF 目录（游戏运行过一次后再执行备份）。";
					col = UiTheme.Muted;
				}
				else
				{
					resultMsg = "已备份 WTF 存档：" + Path.GetFileName(zip) + "（保留最近 5 份）";
					col = UiTheme.Green;
				}
			}
			catch (Exception ex)
			{
				resultMsg = "备份失败：" + ex.Message;
				col = UiTheme.Red;
			}
			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate { SetStatus(resultMsg, col); });
			}
			catch { }
		});
	}

	private void DoCreateShortcut()
	{
		try
		{
			Program.CreateDesktopShortcut();
			SetStatus("已在桌面创建「北境酒馆登录器」快捷方式。", UiTheme.Green);
		}
		catch (Exception ex)
		{
			SetStatus("创建桌面快捷方式失败：" + ex.Message, UiTheme.Red);
		}
	}

	private void OpenUrl(string url)
	{
		try { Process.Start(url); }
		catch (Exception ex) { SetStatus("打开链接失败：" + ex.Message, UiTheme.Red); }
	}

	private void SetStatus(string text, Color color)
	{
		if (IsDisposed) return;
		statusLabel.Text = text;
		statusLabel.ForeColor = color;
	}

	private void OnPatchProgress(string text, int pct)
	{
		try
		{
			if (IsDisposed || !IsHandleCreated) return;
			BeginInvoke((MethodInvoker)delegate
			{
				statusProgressTimer.Stop();
				statusProgressTimer.Start();
				if (string.IsNullOrEmpty(text))
				{
					statusBarProgress.Visible = false;
					statusProgressTimer.Stop();
					return;
				}
				statusBarProgress.Visible = true;
				statusBarProgress.Value = pct;
			});
		}
		catch { }
	}

	// ============================================================================
	// 启动初始化（字体自愈、自动清缓存、自更新检查、插件更新提醒、默认补丁后台检查）
	// ============================================================================
	private void OnMainShown(object sender, EventArgs e)
	{
		RefreshClientListUi(null);
		UpdateGameDirLabels();

		string reason;
		if (GameRootManager.IsValidWowClient(Program.RootDir, out reason))
		{
			StartStartupMaintenanceForCurrentRoot();
		}
		else
		{
			SetStatus("正在后台搜索本机 3.3.5a 客户端目录（也可点「客户端」旁「浏览…」手动指定 Wow.exe）…", UiTheme.Accent);
		}

		DiscoverClientsAsync();

		RefreshLineCardsVisual();
		RefreshLineProbe(false);
		CheckUpdate(false);
		CheckAddonUpdates();
		CheckPatchUpdates();
		RefreshHomeSummaries();
	}

	// 串行执行启动后台维护（字体自愈 -> 开启动器自动清缓存 -> 默认补丁自动补齐）；每个游戏目录每次会话只自动跑一次
	private void StartStartupMaintenanceForCurrentRoot()
	{
		string rootKey = GameRootManager.NormalizeDir(Program.RootDir);
		if (string.IsNullOrEmpty(rootKey)) return;
		string checkReason;
		if (!GameRootManager.IsValidWowClient(rootKey, out checkReason)) return;

		lock (maintenanceGate)
		{
			if (maintenanceDoneRoots.Contains(rootKey)) return;
			maintenanceDoneRoots.Add(rootKey);
		}

		bool autoClear = GameRootManager.ReadLocalIni("auto_clear_cache_open", "1") == "1";

		ThreadPool.QueueUserWorkItem(delegate
		{
			List<string> repaired = new List<string>();
			try { repaired = Program.RepairUnsafeAppliedFonts(); } catch { }

			string cacheMsg = null;
			if (autoClear)
			{
				try
				{
					Program.CacheClearResult r = Program.ClearCache();
					if (r.GameRunning) cacheMsg = "游戏运行中，跳过开启动器自动清缓存。";
					else if (r.CacheDirFound && r.DeletedFiles >= 0) cacheMsg = "已自动清理 Cache 缓存（删除 " + r.DeletedFiles + " 个缓存文件）。";
				}
				catch { }
			}

			// v2.8.1：补丁改为手动安装，后台绝不下载安装；仅保护性移出旧版误装进高清客户端的冲突补丁
			bool healedHdPatch = false;
			try
			{
				healedHdPatch = PatchInstaller.HealHdConflictPatches(delegate(string stage)
				{
					PostStatusIfCurrent(rootKey, stage, UiTheme.Accent);
				});
			}
			catch { }

			// v2.8.11：patch-zhCN-6.MPQ 例外自动校验更新（张鼎明确要求）；其余补丁仍纯手动
			string patch6Msg = null;
			bool patch6Ok = true;
			try
			{
				patch6Ok = ClientPatchManager.EnsurePatch6Latest(out patch6Msg, delegate(string stage, int pct)
				{
					PostStatusIfCurrent(rootKey, stage, UiTheme.Accent);
				});
			}
			catch (Exception ex) { patch6Ok = false; patch6Msg = "补丁 patch-zhCN-6.MPQ 自动更新失败：" + ex.Message; }
			if (!patch6Ok && patch6Msg != null)
			{
				PostStatusIfCurrent(rootKey, patch6Msg + "（点「启动游戏」时会再校验，可选择跳过仍启动）", UiTheme.Accent);
			}

			string finalStatus;
			Color finalColor;
			if (!patch6Ok)
			{
				finalStatus = patch6Msg + "（点「启动游戏」时会再校验，可选择跳过仍启动）";
				finalColor = UiTheme.Accent;
			}
			else if (patch6Msg != null && patch6Msg.IndexOf("已自动更新") >= 0)
			{
				finalStatus = patch6Msg;
				finalColor = UiTheme.Green;
			}
			else if (healedHdPatch)
			{
				finalStatus = "高清客户端保护：已自动停用与高清包冲突的旧自研补丁（已备份到 _patch_backup），游戏可正常启动。";
				finalColor = UiTheme.Green;
			}
			else if (cacheMsg != null)
			{
				finalStatus = cacheMsg;
				finalColor = UiTheme.Muted;
			}
			else
			{
				finalStatus = "就绪 · 选好线路一键进游戏（patch-zhCN-6.MPQ 已自动校验，其余补丁在补丁中心手动安装）";
				finalColor = UiTheme.Muted;
			}
			PostStatusIfCurrent(rootKey, finalStatus, finalColor);

			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate
				{
					if (!GameRootManager.IsSameDir(Program.RootDir, rootKey)) return;
					RefreshHomeSummaries();
					if (repaired.Count > 0)
					{
						MessageBox.Show(this, "检测到之前应用的字体是 OpenType/CFF 轮廓，3.3.5a 加载会崩溃。\r\n已自动把「" + string.Join("、", repaired.ToArray()) + "」恢复为客户端默认字体。", "字体设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					}
				});
			}
			catch { }
		});
	}

	private void PostStatusIfCurrent(string rootKey, string text, Color color)
	{
		try
		{
			if (IsDisposed || !IsHandleCreated) return;
			BeginInvoke((MethodInvoker)delegate
			{
				if (IsDisposed || !GameRootManager.IsSameDir(Program.RootDir, rootKey)) return;
				SetStatus(text, color);
			});
		}
		catch { }
	}

	// 后台收集本机所有 3.3.5a 客户端填入下拉；若当前目录没有 Wow.exe 且后台找到，自动切换过去
	private void DiscoverClientsAsync()
	{
		if (clientDiscoveryRunning) return;
		clientDiscoveryRunning = true;

		ThreadPool.QueueUserWorkItem(delegate
		{
			bool rootValid = GameRootManager.IsValidWowClient(Program.RootDir, out _);
			List<string> found = new List<string>();
			try { found = GameRootManager.ScanClients(!rootValid, rootValid ? 1800 : 8500); } catch { }

			try { GameRootManager.MergeKnownRoots(found, true); } catch { }

			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate
				{
					clientDiscoveryRunning = false;
					if (IsDisposed) return;
					RefreshClientListUi(found);

					string reason;
					if (!GameRootManager.IsValidWowClient(Program.RootDir, out reason))
					{
						if (found.Count > 0)
						{
							SwitchActiveGameRoot(found[0], false);
						}
						else
						{
							UpdateGameDirLabels();
							SetStatus("暂未自动找到本机 3.3.5a 客户端，请点击「客户端」旁的「浏览…」选择 Wow.exe 所在文件夹。", UiTheme.Accent);
						}
					}
				});
			}
			catch { }
		});
	}

	private void OnClientComboSelectedIndexChanged(object sender, EventArgs e)
	{
		if (syncingClientCombo || clientCombo == null) return;
		int idx = clientCombo.SelectedIndex;
		if (idx < 0 || idx >= clientDirList.Count) return;

		string targetDir = clientDirList[idx];
		clientToolTip.SetToolTip(clientCombo, targetDir);
		if (GameRootManager.IsSameDir(Program.RootDir, targetDir)) return;
		SwitchActiveGameRoot(targetDir, true);
	}

	private void RefreshClientListUi(IEnumerable<string> extraFound)
	{
		if (clientCombo == null || clientCombo.IsDisposed) return;

		List<string> ordered = new List<string>();
		Action<string> addIfValid = delegate(string d)
		{
			if (string.IsNullOrWhiteSpace(d)) return;
			string reason;
			if (!GameRootManager.IsValidWowClient(d, out reason)) return;
			string norm = GameRootManager.NormalizeDir(d);
			foreach (string x in ordered)
			{
				if (GameRootManager.IsSameDir(x, norm)) return;
			}
			ordered.Add(norm);
		};

		addIfValid(Program.RootDir);
		foreach (string k in GameRootManager.GetKnownRoots()) addIfValid(k);
		if (extraFound != null) foreach (string f in extraFound) addIfValid(f);

		try { GameRootManager.MergeKnownRoots(ordered, true); } catch { }

		// 只显示客户端文件夹名，简洁直观；若存在同名文件夹再加父目录后缀区分
		Dictionary<string, int> nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (string dir in ordered)
		{
			string fn = SafeFolderName(dir);
			nameCounts[fn] = nameCounts.ContainsKey(fn) ? nameCounts[fn] + 1 : 1;
		}
		List<string> display = new List<string>();
		foreach (string dir in ordered)
		{
			string folderName = SafeFolderName(dir);
			if (nameCounts[folderName] > 1)
			{
				string parent = "";
				try { parent = new DirectoryInfo(dir.TrimEnd(new char[] { '\\' })).Parent.FullName; } catch { }
				string parentShort = parent.Length > 26 ? CompactPath(parent, 26) : parent;
				display.Add(folderName + "  （" + parentShort + "）");
			}
			else
			{
				display.Add(folderName);
			}
		}

		syncingClientCombo = true;
		try
		{
			// 只有当界面上的列表项真的变了才重建 Items，避免打断用户展开下拉框或闪动
			List<string> expectedItems = new List<string>();
			if (display.Count == 0) expectedItems.Add("（未找到 3.3.5a 客户端，点右侧「浏览…」选择 Wow.exe）");
			else expectedItems.AddRange(display);

			bool needRebuild = clientCombo.Items.Count != expectedItems.Count;
			if (!needRebuild)
			{
				for (int i = 0; i < expectedItems.Count; i++)
				{
					string cur = clientCombo.Items[i] as string;
					if (!string.Equals(cur, expectedItems[i], StringComparison.Ordinal)) { needRebuild = true; break; }
				}
			}

			if (needRebuild)
			{
				clientDirList.Clear();
				clientDirList.AddRange(ordered);
				clientCombo.BeginUpdate();
				clientCombo.Items.Clear();
				if (clientDirList.Count == 0)
				{
					clientCombo.Items.Add("（未找到 3.3.5a 客户端，点右侧「浏览…」选择 Wow.exe）");
				}
				else
				{
					foreach (string s in display) clientCombo.Items.Add(s);
				}
				clientCombo.EndUpdate();
			}

			int sel = -1;
			for (int i = 0; i < clientDirList.Count; i++)
			{
				if (GameRootManager.IsSameDir(clientDirList[i], Program.RootDir)) { sel = i; break; }
			}
			if (sel < 0 && clientCombo.Items.Count > 0) sel = 0;
			if (clientCombo.SelectedIndex != sel) clientCombo.SelectedIndex = sel;

			if (sel >= 0 && sel < clientDirList.Count)
			{
				clientToolTip.SetToolTip(clientCombo, clientDirList[sel]);
			}
			else
			{
				clientToolTip.SetToolTip(clientCombo, "当前目录未找到 3.3.5a Wow.exe，点右侧「浏览…」手动选择");
			}
		}
		finally
		{
			syncingClientCombo = false;
		}
		UpdateGameDirLabels();
	}

	private static string SafeFolderName(string dir)
	{
		string folderName = "";
		try { folderName = Path.GetFileName((dir ?? "").TrimEnd(new char[] { '\\' })); } catch { }
		if (string.IsNullOrEmpty(folderName)) folderName = dir ?? "";
		return folderName;
	}

	// 路径中间省略：保留盘符/开头与末尾目录名，长路径也能一眼看清是哪个客户端
	private static string CompactPath(string p, int maxLen)
	{
		if (string.IsNullOrEmpty(p) || p.Length <= maxLen || maxLen < 16) return p;
		string tail = "";
		try
		{
			DirectoryInfo di = new DirectoryInfo(p.TrimEnd(new char[] { '\\' }));
			tail = di.Name;
			if (di.Parent != null && tail.Length < 24) tail = di.Parent.Name + "\\" + tail;
		}
		catch { }
		if (string.IsNullOrEmpty(tail) || tail.Length > maxLen - 8) tail = p.Substring(Math.Max(0, p.Length - (maxLen / 2)));
		int headLen = Math.Max(6, maxLen - tail.Length - 2);
		string head = p.Substring(0, Math.Min(p.Length, headLen));
		return head + "…\\" + tail;
	}

	private void UpdateGameDirLabels()
	{
		string reason;
		bool valid = GameRootManager.IsValidWowClient(Program.RootDir, out reason);
		if (actionTipLabel != null && !actionTipLabel.IsDisposed)
		{
			string fullDir = Program.RootDir;
			actionTipLabel.Text = valid ? ("目录：" + CompactPath(fullDir, 88)) : "未定位到游戏目录：正在自动搜索，也可点右侧「浏览…」手动选择";
			actionTipLabel.ForeColor = valid ? UiTheme.Dim : UiTheme.Accent;
			try { clientToolTip.SetToolTip(actionTipLabel, fullDir); } catch { }
		}
		if (clientCombo != null && !clientCombo.IsDisposed)
		{
			clientCombo.Invalidate();
		}
		if (toolsDirInfoLabel != null && !toolsDirInfoLabel.IsDisposed)
		{
			toolsDirInfoLabel.Text = "游戏根目录（当前客户端目录）：" + Program.RootDir + (valid ? "" : "（未检测到 Wow.exe）");
		}
	}

	private void BrowseForClientFolder()
	{
		string chosenDir;
		if (!PromptForWowExeDialog(out chosenDir)) return;
		SwitchActiveGameRoot(chosenDir, true);
	}

	private bool PromptForWowExeDialog(out string dir)
	{
		dir = null;
		using (OpenFileDialog ofd = new OpenFileDialog())
		{
			ofd.Title = "请选择 3.3.5a 巫妖王之怒客户端目录里的 Wow.exe（启动器不用挪进游戏目录）";
			ofd.Filter = "魔兽世界 3.3.5a 客户端 (Wow.exe)|Wow.exe|可执行文件 (*.exe)|*.exe";
			ofd.CheckFileExists = true;
			ofd.Multiselect = false;
			string init = Directory.Exists(Program.RootDir) ? Program.RootDir : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			try { ofd.InitialDirectory = init; } catch { }
			ofd.FileName = "Wow.exe";
			if (ofd.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(ofd.FileName)) return false;

			string chosen = GameRootManager.NormalizeDir(ofd.FileName);
			string reason;
			if (!GameRootManager.IsValidWowClient(chosen, out reason))
			{
				MessageBox.Show(this, "这个 Wow.exe 不能用：\r\n" + reason, "选择游戏客户端", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				return false;
			}
			dir = chosen;
			return true;
		}
	}

	// 点「启动游戏」时确保指向合法客户端目录：当前无效则先快扫，再不行弹一次文件选择
	private bool EnsureGameRootForLaunch()
	{
		string reason;
		if (GameRootManager.IsValidWowClient(Program.RootDir, out reason)) return true;

		Cursor old = Cursor;
		try
		{
			Cursor = Cursors.WaitCursor;
			SetStatus("正在自动查找本机 3.3.5a 客户端…", UiTheme.Accent);
			statusLabel.Refresh();
			List<string> found = GameRootManager.ScanClients(false, 900);
			if (found.Count > 0)
			{
				SwitchActiveGameRoot(found[0], false);
				return true;
			}
		}
		finally
		{
			Cursor = old;
		}

		SetStatus("未能自动找到客户端，请手动指一下 Wow.exe 的位置。", UiTheme.Accent);
		string chosenDir;
		if (!PromptForWowExeDialog(out chosenDir))
		{
			SetStatus("未选择游戏目录，已取消启动。", UiTheme.Muted);
			return false;
		}
		SwitchActiveGameRoot(chosenDir, true);
		return GameRootManager.IsValidWowClient(Program.RootDir, out reason);
	}

	private bool SwitchActiveGameRoot(string dir, bool userInitiated)
	{
		string norm = GameRootManager.NormalizeDir(dir);
		string reason;
		if (!GameRootManager.IsValidWowClient(norm, out reason))
		{
			if (userInitiated)
			{
				MessageBox.Show(this, reason, "选择游戏客户端", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
			return false;
		}

		bool changed = !GameRootManager.IsSameDir(Program.RootDir, norm);
		if (changed)
		{
			Program.RootDir = norm;
			GameRootManager.RememberRoot(norm);

			// 各客户端独立保存自己的登录线路偏好，切过去时读取该客户端已记住的线路
			try
			{
				string line = Program.GetSavedLine();
				if (line != "auto" && line != "public" && line != "kr_tailscale" && line != "lan") line = "auto";
				selectedLineKey = line;
				RefreshLineCardsVisual();
				RefreshLineProbe(false);
			}
			catch { }

			// 释放上一个客户端的内嵌页，确保插件/画质/字体/云同步/补丁中心列表全部按新客户端重新加载
			ResetEmbeddedPagesForRootChange();
		}

		RefreshClientListUi(null);
		UpdateGameDirLabels();
		RefreshHomeSummaries();

		if (changed && currentTab != 0)
		{
			SwitchTab(currentTab);
		}

		SetStatus((userInitiated ? "已切换并记住游戏客户端：" : "已自动定位游戏客户端：") + norm + (changed ? "（首页摘要与各功能页已切换到此目录）" : ""), UiTheme.Green);

		if (changed) StartStartupMaintenanceForCurrentRoot();
		return true;
	}

	private void ResetEmbeddedPagesForRootChange()
	{
		int[] indices = new int[] { 1, 2, 3, 4, 5 };
		foreach (int i in indices)
		{
			Control ctl = pages[i];
			pages[i] = null;
			if (i == 3) patchCenter = null;
			if (i == 1) addonPageForm = null;
			if (i == 2) hdPageForm = null;
			if (i == 4) fontPageForm = null;
			if (i == 5) syncPageForm = null;

			if (embedHosts[i] != null)
			{
				embedHosts[i] = null;
			}
			if (ctl != null)
			{
				try { contentPanel.Controls.Remove(ctl); } catch { }
				try { ctl.Dispose(); } catch { }
			}
		}
		patchInitialLoaded = false;
	}

	private void PostStatus(string text, Color color)
	{
		try
		{
			if (IsDisposed || !IsHandleCreated) return;
			BeginInvoke((MethodInvoker)delegate { SetStatus(text, color); });
		}
		catch { }
	}

	private bool patchBadgeChecking;
	private bool patch6LaunchChecking;

	private void CheckPatchUpdates()
	{
		if (patchBadgeChecking) return;
		patchBadgeChecking = true;
		ThreadPool.QueueUserWorkItem(delegate
		{
			try
			{
				bool remote;
				string err;
				PatchCatalog.FetchLatest(out remote, out err);
			}
			catch { }
			patchBadgeChecking = false;
			try { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { ApplyPatchBadgeLocal(true); }); } catch { }
		});
	}

	private void RefreshPatchBadgeLocal()
	{
		ApplyPatchBadgeLocal(false);
	}

	private void ApplyPatchBadgeLocal(bool announce)
	{
		try
		{
			if (IsDisposed || navTabs == null || navTabs.Length < 4) return;
			List<PatchItem> all = PatchCatalog.GetCachedOrBuiltin();
			int updates = 0;
			foreach (PatchItem p in all)
			{
				string target = PatchInstaller.GetTargetPath(p);
				bool diff = !File.Exists(target);
				if (!diff)
				try
				{
					long len = new FileInfo(target).Length;
					if (p.SizeBytes > 0 && len != p.SizeBytes) diff = true;
					else if (!string.IsNullOrEmpty(p.Sha256) && !PatchInstaller.VerifyInstalledSha(p)) diff = true;
				}
				catch { }
				if (diff) updates++;
			}
			navTabs[3].BadgeCount = updates;
			PositionHeader();
			RefreshHomeSummaries();
			if (announce && updates > 0)
			{
				SetStatus("有 " + updates + " 个自研补丁可更新，点顶部「补丁中心」一键安装更新。", UiTheme.Accent);
			}
		}
		catch { }
	}

	private void CheckAddonUpdates()
	{
		if (addonChecking) return;
		addonChecking = true;
		ThreadPool.QueueUserWorkItem(delegate
		{
			int count = 0;
			try
			{
				string err;
				AddonManager.AddonManifest manifest = AddonManager.FetchManifest(out err);
				if (string.IsNullOrEmpty(err) && manifest != null)
				{
					foreach (AddonManager.AddonItem a in manifest.Addons)
					{
						AddonManager.AddonState st = AddonManager.GetState(a);
						if (st == AddonManager.AddonState.UpdateAvailable) count++;
					}
				}
			}
			catch { }
			int total = count;
			addonChecking = false;
			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate
				{
					navTabs[1].BadgeCount = total;
					RefreshHomeSummaries();
					PositionHeader();
					if (total > 0)
					{
						SetStatus("有 " + total + " 个已安装插件可更新，点顶部「插件管理」一键更新（不影响游戏启动）。", UiTheme.Accent);
					}
				});
			}
			catch { }
		});
	}

	// ============================================================================
	// 启动器自更新（沿用旧版已验证的下载 .new + bat 延时替换 + 重启流程）
	// ============================================================================
	private void CheckUpdate(bool manual)
	{
		if (manual) SetStatus("正在检查启动器新版本…", UiTheme.Text);
		updateBtn.Enabled = false;
		ThreadPool.QueueUserWorkItem(delegate
		{
			Program.UpdateInfo info = Program.CheckUpdate();
			try
			{
				if (IsDisposed || !IsHandleCreated) return;
				BeginInvoke((MethodInvoker)delegate
				{
					updateBtn.Enabled = true;
					ApplyUpdateResult(info, manual);
				});
			}
			catch { }
		});
	}

	private void ApplyUpdateResult(Program.UpdateInfo info, bool manual)
	{
		if (info != null && info.ok && info.hasNew)
		{
			updateInfo = info;
			updateBtn.Text = "发现新版本 v" + info.latest;
			updateBtn.Kind = PortalButton.BtnKind.Primary;
			updateBtn.Width = Math.Max(132, TextRenderer.MeasureText(updateBtn.Text, updateBtn.Font).Width + 26);
			PositionHeader();
			SetStatus("发现启动器新版本 v" + info.latest + "（当前 v" + Program.AppVersion + "），点右上角金色按钮自动更新。", UiTheme.Accent);
			if (manual)
			{
				DialogResult dr = MessageBox.Show(this, "发现新版本 v" + info.latest + "（当前 v" + Program.AppVersion + "）。\r\n是否立即在启动器内自动下载并更新？", "检查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
				if (dr == DialogResult.Yes) PerformSelfUpdate(info);
			}
		}
		else if (info != null && info.ok)
		{
			updateBtn.Text = "v" + Program.AppVersion + " · 已最新";
			updateBtn.Kind = PortalButton.BtnKind.Secondary;
			updateBtn.Width = 132;
			PositionHeader();
			if (manual)
			{
				SetStatus("当前已是最新版本 v" + Program.AppVersion + "。", UiTheme.Green);
			}
		}
		else
		{
			if (manual)
			{
				SetStatus("检查更新失败（不影响游戏启动）：" + (info != null ? info.error : ""), UiTheme.Accent);
			}
			else
			{
				updateBtn.Text = "v" + Program.AppVersion + " · 检查更新";
			}
		}
	}

	private void PerformSelfUpdate(Program.UpdateInfo info)
	{
		if (info == null || string.IsNullOrWhiteSpace(info.url)) return;
		string exePath = Application.ExecutablePath;
		string newPath = exePath + ".new";
		using (HdPackDownloadForm dlg = new HdPackDownloadForm("启动器更新 v" + info.latest, info.url, newPath, ""))
		{
			if (dlg.ShowDialog(this) != DialogResult.OK || !dlg.Succeeded)
			{
				if (!string.IsNullOrEmpty(dlg.ErrorMessage))
				{
					MessageBox.Show(this, "下载更新失败：\r\n" + dlg.ErrorMessage, "自动更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				}
				return;
			}
		}
		try
		{
			MessageBox.Show(this, "新版本 v" + info.latest + " 已下载完成，点击确定后将自动关闭并重启完成升级。", "升级成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
			string batPath = Path.Combine(Path.GetTempPath(), "northtavern_update_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bat");
			string batContent =
				"@echo off\r\n" +
				"chcp 65001 >nul\r\n" +
				"ping 127.0.0.1 -n 2 >nul\r\n" +
				":retry\r\n" +
				"move /y \"" + newPath + "\" \"" + exePath + "\" >nul 2>&1\r\n" +
				"if errorlevel 1 (\r\n" +
				"  ping 127.0.0.1 -n 2 >nul\r\n" +
				"  goto retry\r\n" +
				")\r\n" +
				"start \"\" \"" + exePath + "\"\r\n" +
				"del \"%~f0\" >nul 2>&1\r\n";
			File.WriteAllText(batPath, batContent, new UTF8Encoding(false));
			Process.Start(new ProcessStartInfo
			{
				FileName = "cmd.exe",
				Arguments = "/c \"" + batPath + "\"",
				WindowStyle = ProcessWindowStyle.Hidden,
				CreateNoWindow = true,
				UseShellExecute = false
			});
			Application.Exit();
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "启动自动替换脚本失败：" + ex.Message + "\r\n新版本已下载至：" + newPath, "自动更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
	}

	private void OnFormClosingSafe(object sender, FormClosingEventArgs e)
	{
		try
		{
			if (WindowState == FormWindowState.Normal)
			{
				Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				kv["ui_win_w"] = Width.ToString();
				kv["ui_win_h"] = Height.ToString();
				GameRootManager.WriteLocalIniMany(kv);
			}
		}
		catch { }
	}
}

// 顶栏页签按钮（官网风格：激活态浅底胶囊 + 底部琥珀金短线，支持可更新数量角标）
internal class NavTabButton : Control
{
	private bool hovered;
	private bool active;
	private int badgeCount;
	public int TabIndexValue;
	public int PreferredW = 70;

	public bool Active
	{
		get { return active; }
		set { active = value; Invalidate(); }
	}

	public int BadgeCount
	{
		get { return badgeCount; }
		set { badgeCount = value; Invalidate(); }
	}

	public NavTabButton()
	{
		DoubleBuffered = true;
		Font = UiTheme.MakeFont(9f);
		ForeColor = UiTheme.Muted;
		BackColor = UiTheme.Bg;
		Cursor = Cursors.Hand;
	}

	protected override void OnTextChanged(EventArgs e)
	{
		base.OnTextChanged(e);
		Invalidate();
	}

	protected override void OnMouseEnter(EventArgs e)
	{
		base.OnMouseEnter(e);
		hovered = true;
		Invalidate();
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		base.OnMouseLeave(e);
		hovered = false;
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (Width < 4 || Height < 6) return;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;

		Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
		using (SolidBrush bg = new SolidBrush(UiTheme.Bg)) g.FillRectangle(bg, rect);

		if (active || hovered)
		{
			Rectangle pill = new Rectangle(0, 2, Width - 1, Height - 6);
			using (GraphicsPath path = UiTheme.RoundedRect(pill, 4))
			using (SolidBrush br = new SolidBrush(active ? UiTheme.Surface2 : Color.FromArgb(24, 32, 42)))
			{
				g.FillPath(br, path);
			}
		}
		if (active)
		{
			using (SolidBrush bar = new SolidBrush(UiTheme.Accent))
			{
				g.FillRectangle(bar, 10, Height - 5, Math.Max(10, Width - 20), 2);
			}
		}

		Color fg = active ? UiTheme.Accent : (hovered ? UiTheme.Text : UiTheme.Muted);
		string text = Text ?? "";
		Size sz = TextRenderer.MeasureText(g, text, Font);
		int textW = sz.Width;
		int badgeW = badgeCount > 0 ? 20 : 0;
		int startX = (Width - textW - badgeW) / 2;

		TextRenderer.DrawText(g, text, Font, new Rectangle(startX, 0, textW + 4, Height - 3), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

		if (badgeCount > 0)
		{
			Rectangle bRect = new Rectangle(startX + textW + 2, (Height - 16) / 2 - 2, 18, 16);
			using (GraphicsPath bp = UiTheme.RoundedRect(bRect, 8))
			using (SolidBrush br = new SolidBrush(UiTheme.Accent)) g.FillPath(br, bp);
			string num = badgeCount > 99 ? "99" : badgeCount.ToString();
			TextRenderer.DrawText(g, num, UiTheme.MakeFont(7f, FontStyle.Bold), bRect, UiTheme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
		}
	}
}

// 首页窄横幅：复用官网暴雪 DK 官图（hero-banner.jpg 内嵌资源），左侧深石墨渐变叠加文字
internal class HeroBannerPanel : Panel
{
	private Image heroImg;
	private Bitmap cachedBg;

	public HeroBannerPanel()
	{
		DoubleBuffered = true;
		BackColor = UiTheme.Surface;
		Margin = new Padding(0);
		try
		{
			using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("hero-banner.jpg"))
			{
				if (s != null) heroImg = new Bitmap(Image.FromStream(s));
			}
		}
		catch { }

		Label tag = new Label
		{
			Text = "魔兽世界 3.3.5a · 12340",
			Font = UiTheme.MakeFont(8f, FontStyle.Bold),
			ForeColor = UiTheme.Accent,
			BackColor = Color.FromArgb(28, 22, 14),
			TextAlign = ContentAlignment.MiddleCenter,
			Size = new Size(148, 20),
			Location = new Point(14, Math.Max(10, (Height - 52) / 2))
		};
		SetStyle(ControlStyles.ResizeRedraw, true);
		Resize += delegate { InvalidateBgCache(); Invalidate(); };
		Disposed += delegate { InvalidateBgCache(); };
		Controls.Add(tag);

		Button siteBtn = MakeBannerButton("官网首页");
		Button regBtn = MakeBannerButton("注册账号");
		Controls.Add(siteBtn);
		Controls.Add(regBtn);
		siteBtn.Click += delegate { OpenWeb(Program.Website); };
		regBtn.Click += delegate { OpenWeb(Program.Website + "/start.html"); };
		tag.Click += delegate { OpenWeb(Program.Website); };
		tag.Cursor = Cursors.Hand;

		Layout += delegate
		{
			siteBtn.Anchor = AnchorStyles.Top | AnchorStyles.Left;
			regBtn.Anchor = AnchorStyles.Top | AnchorStyles.Left;
			tag.Location = new Point(14, Math.Max(10, (Height - 52) / 2));
				siteBtn.Location = new Point(Math.Max(250, Width - 214), (Height - 28) / 2);
			regBtn.Location = new Point(Math.Max(350, Width - 114), (Height - 28) / 2);
			siteBtn.Visible = Width > 420;
			regBtn.Visible = Width > 420;
		};
	}

	private static void OpenWeb(string url)
	{
		try { Process.Start(url); } catch { }
	}

	private Button MakeBannerButton(string text)
	{
		Button b = new Button
		{
			Text = text,
			Font = UiTheme.MakeFont(8.5f),
			ForeColor = UiTheme.Text,
			BackColor = Color.FromArgb(34, 43, 55),
			FlatStyle = FlatStyle.Flat,
			Size = new Size(92, 28),
			Cursor = Cursors.Hand
		};
		b.FlatAppearance.BorderColor = Color.FromArgb(85, 100, 118);
		b.FlatAppearance.BorderSize = 1;
		b.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 60, 76);
		return b;
	}

	// 图片与渐变放在 OnPaintBackground 里画：内部子 Label 的 BackColor=Transparent 才能透出同一张横幅背景而不是纯色块
	private void InvalidateBgCache()
	{
		try { if (cachedBg != null) { cachedBg.Dispose(); cachedBg = null; } } catch { }
	}

	protected override void OnPaintBackground(PaintEventArgs e)
	{
		if (Width < 4 || Height < 4)
		{
			base.OnPaintBackground(e);
			return;
		}
		Graphics g = e.Graphics;
		if (cachedBg != null && cachedBg.Width == Width && cachedBg.Height == Height)
		{
			try { g.DrawImageUnscaled(cachedBg, 0, 0); return; } catch { InvalidateBgCache(); }
		}
		Bitmap bmp = null;
		Graphics target = null;
		try { bmp = new Bitmap(Width, Height); target = Graphics.FromImage(bmp); } catch { InvalidateBgCache(); }
		Graphics drawG = target != null ? target : g;
		Rectangle dst = new Rectangle(0, 0, Width, Height);
		try
		{
			using (SolidBrush bgBrush = new SolidBrush(UiTheme.Surface)) drawG.FillRectangle(bgBrush, dst);

			if (heroImg != null && heroImg.Width > 0 && heroImg.Height > 0)
			{
				float imgRatio = (float)heroImg.Width / heroImg.Height;
				float boxRatio = (float)Width / Math.Max(1, Height);
				RectangleF src;
				if (imgRatio > boxRatio)
				{
					float cropW = heroImg.Height * boxRatio;
					float maxOff = heroImg.Width - cropW;
					src = new RectangleF(maxOff * 0.78f, 0, cropW, heroImg.Height);
				}
				else
				{
					float cropH = heroImg.Width / boxRatio;
					src = new RectangleF(0, (heroImg.Height - cropH) * 0.35f, heroImg.Width, cropH);
				}
				try { drawG.DrawImage(heroImg, dst, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel); } catch { }
			}

			try
			{
				using (LinearGradientBrush grad = new LinearGradientBrush(
					new Point(0, 0), new Point(Math.Max(1, Width), 0),
					Color.FromArgb(242, 13, 17, 22), Color.FromArgb(22, 13, 17, 22)))
				{
					grad.WrapMode = System.Drawing.Drawing2D.WrapMode.Clamp;
					ColorBlend blend = new ColorBlend(4);
					blend.Positions = new float[] { 0f, 0.28f, 0.58f, 1f };
					blend.Colors = new Color[]
					{
						Color.FromArgb(236, 13, 17, 22),
						Color.FromArgb(185, 13, 17, 22),
						Color.FromArgb(60, 13, 17, 22),
						Color.FromArgb(18, 13, 17, 22)
					};
					grad.InterpolationColors = blend;
					drawG.FillRectangle(grad, dst);
				}
			}
			catch { }
		}
		catch
		{
			if (target != null) { try { target.Dispose(); } catch { } target = null; }
			try { if (bmp != null) { bmp.Dispose(); } bmp = null; } catch { bmp = null; }
			try { base.OnPaintBackground(e); } catch { }
		}
		if (target != null) target.Dispose();
		if (bmp != null)
		{
			InvalidateBgCache();
			cachedBg = bmp;
			try { e.Graphics.DrawImageUnscaled(cachedBg, 0, 0); return; } catch { }
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (Width < 4 || Height < 4) return;
		try
		{
			using (Pen pen = new Pen(UiTheme.Line))
			{
								e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
							}
							// 标题文字直接绘制在横幅位图上，避免透明 Label 触发局部背景重绘导致原图/渐变断层与残影
							using (Font titleFont = UiTheme.MakeFont(12.5f, FontStyle.Bold))
							{
								TextRenderer.DrawText(e.Graphics, "北境酒馆 · 诺森德的雪还没化", titleFont,
									new Rectangle(14, Math.Max(10, (Height - 52) / 2) + 24, Math.Max(10, Width - 28), 28), Color.White,
									TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
							}
						}
						catch { }
					}
				}
