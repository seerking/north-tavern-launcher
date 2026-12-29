using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// 官网视觉主题（与 wow.0910.men 一致）：深石墨 #0d1116、卡片 #141b24、琥珀金 #f0a830。
// 集中管理颜色、字体、深色标题栏、原生 ListView/ProgressBar 深色主题以及自绘按钮/卡片/进度条。
internal static class UiTheme
{
	public static readonly Color Bg = Color.FromArgb(13, 17, 22);          // #0d1116
	public static readonly Color BgAlt = Color.FromArgb(10, 14, 19);       // #0a0e13
	public static readonly Color Surface = Color.FromArgb(20, 27, 36);     // #141b24
	public static readonly Color Surface2 = Color.FromArgb(28, 37, 49);    // #1c2531
	public static readonly Color Inset = Color.FromArgb(15, 21, 29);       // #0f151d
	public static readonly Color Line = Color.FromArgb(39, 50, 64);        // #273240
	public static readonly Color LineAccent = Color.FromArgb(120, 86, 28);

	public static readonly Color Accent = Color.FromArgb(240, 168, 48);    // #f0a830
	public static readonly Color AccentHover = Color.FromArgb(247, 187, 82);
	public static readonly Color AccentPressed = Color.FromArgb(214, 145, 34);
	public static readonly Color OnAccent = Color.FromArgb(24, 18, 8);

	public static readonly Color Text = Color.FromArgb(233, 238, 244);
	public static readonly Color Muted = Color.FromArgb(148, 163, 179);
	public static readonly Color Dim = Color.FromArgb(108, 121, 137);

	public static readonly Color Green = Color.FromArgb(74, 222, 128);
	public static readonly Color GreenBg = Color.FromArgb(24, 50, 40);
	public static readonly Color Red = Color.FromArgb(239, 107, 107);
	public static readonly Color RedBg = Color.FromArgb(48, 28, 30);

	public static Font MakeFont(float size, FontStyle style = FontStyle.Regular)
	{
		return new Font("Microsoft YaHei UI", size, style);
	}

	// 将颜色调亮（factor > 1）或调暗（factor < 1），用于 hover 反馈
	public static Color Shift(Color c, double factor)
	{
		int r = Math.Max(0, Math.Min(255, (int)Math.Round(c.R * factor)));
		int g = Math.Max(0, Math.Min(255, (int)Math.Round(c.G * factor)));
		int b = Math.Max(0, Math.Min(255, (int)Math.Round(c.B * factor)));
		return Color.FromArgb(c.A, r, g, b);
	}

	public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
	{
		GraphicsPath path = new GraphicsPath();
		// 防止布局瞬间 Width/Height 为 0 或 1 时算出非正圆弧直径导致 GDI+ AddArc 抛「参数无效」
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			path.AddRectangle(new Rectangle(0, 0, 1, 1));
			path.CloseFigure();
			return path;
		}
		if (radius <= 1 || bounds.Width < 4 || bounds.Height < 4)
		{
			path.AddRectangle(bounds);
			path.CloseFigure();
			return path;
		}
		int d = radius * 2;
		if (d > bounds.Width) d = bounds.Width;
		if (d > bounds.Height) d = bounds.Height;
		if (d < 2)
		{
			path.AddRectangle(bounds);
			path.CloseFigure();
			return path;
		}
		path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
		path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
		path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
		path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
		path.CloseFigure();
		return path;
	}

	[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
	private static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

	public static void EnableDarkTitleBar(Form form)
	{
		try
		{
			if (form == null || !form.IsHandleCreated) return;
			int val = 1;
			if (DwmSetWindowAttribute(form.Handle, 20, ref val, 4) != 0)
			{
				DwmSetWindowAttribute(form.Handle, 19, ref val, 4);
			}
		}
		catch
		{
		}
	}

	public static void ApplyDarkListView(ListView lv)
	{
		try
		{
			if (lv.Handle != IntPtr.Zero)
			{
				SetWindowTheme(lv.Handle, "DarkMode_Explorer", null);
			}
			if (lv.HeaderStyle != ColumnHeaderStyle.None)
			{
				// 触发原生表头应用主题
				lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
				lv.HeaderStyle = ColumnHeaderStyle.Clickable;
			}
		}
		catch
		{
		}
	}

	[DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);
	[DllImport("user32.dll")] private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);
	[DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
	private struct PAINTSTRUCT
	{
		public IntPtr hdc;
		public System.Drawing.Rectangle rcPaint;
		public int fErase;
		public int fRestore;
		public int fIncUpdate;
		[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
		public byte[] rgbReserved;
	}

	private class DarkProgressNative : NativeWindow
	{
		private readonly ProgressBar bar;
		private const int WM_PAINT = 0x000F;
		private const int WM_ERASEBKGND = 0x0014;
		private const int PBM_GETPOS = 0x0408;

		public DarkProgressNative(ProgressBar b) { bar = b; }

		protected override void WndProc(ref Message m)
		{
			if (m.Msg == WM_ERASEBKGND) { m.Result = new IntPtr(1); return; }
			if (m.Msg == WM_PAINT)
			{
				IntPtr hdc;
				if (m.HWnd != IntPtr.Zero && m.LParam != IntPtr.Zero)
				{
					// m.LParam 为系统传入 hdc（双缓冲 WM_PRINT 等场景）
					hdc = m.LParam;
					Draw(hdc);
					return;
				}
				PAINTSTRUCT ps;
				hdc = BeginPaint(m.HWnd, out ps);
				Draw(hdc);
				EndPaint(m.HWnd, ref ps);
				m.Result = IntPtr.Zero;
				return;
			}
			base.WndProc(ref m);
		}

		private void Draw(IntPtr hdc)
		{
			try
			{
				using (Graphics g = Graphics.FromHdc(hdc))
				{
					Rectangle r = new Rectangle(Point.Empty, bar.ClientSize);
					if (r.Width <= 0 || r.Height <= 0) return;
					using (SolidBrush bg = new SolidBrush(UiTheme.Inset)) g.FillRectangle(bg, r);
					int max = bar.Maximum - bar.Minimum;
					int pos = (int)SendMessage(bar.Handle, PBM_GETPOS, IntPtr.Zero, IntPtr.Zero);
					int val = pos - bar.Minimum;
					if (max > 0 && val > 0)
					{
						int fw = Math.Max(2, (int)Math.Round((double)val / max * r.Width));
						using (SolidBrush fg = new SolidBrush(UiTheme.Accent)) g.FillRectangle(fg, 0, 0, Math.Min(r.Width, fw), r.Height);
					}
					using (Pen pen = new Pen(UiTheme.Line)) g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
				}
			}
			catch { }
		}
	}

	public static void ApplyAmberProgressBar(ProgressBar pb)
	{
		if (pb == null) return;
		Action hook = delegate
		{
			try
			{
				if (pb.IsDisposed || pb.Handle == IntPtr.Zero) return;
				SetWindowTheme(pb.Handle, "", "");
				pb.BackColor = UiTheme.Inset;
				pb.ForeColor = UiTheme.Accent;
				pb.Style = ProgressBarStyle.Continuous;
				DarkProgressNative nw = new DarkProgressNative(pb);
				nw.AssignHandle(pb.Handle);
				// 防止回收器释放后丢钩子：挂在进度条 Tag 旁的无引用包装不合适，存到 StaticWeak 列表即可
				LiveHooks.Add(nw);
				pb.Disposed += delegate { try { nw.ReleaseHandle(); } catch { } };
				pb.Invalidate();
			}
			catch { }
		};
		pb.HandleCreated += delegate { hook(); };
		pb.VisibleChanged += delegate { pb.Invalidate(); };
		hook();
	}

	private static readonly List<object> LiveHooks = new List<object>();

	private static readonly List<ComboBox> cbThemeHooked = new List<ComboBox>();

	public static void ApplyFlatComboBox(ComboBox cb)
	{
		if (cb == null) return;
		try
		{
			cb.BackColor = UiTheme.Inset;
			cb.ForeColor = UiTheme.Text;
			cb.FlatStyle = FlatStyle.Flat;
			// 深色窗口主题使收起态文字框底色与下拉列表一致（否则 Win10/11 主题会把收起区域画成白底黑字）
			if (cb.IsHandleCreated)
			{
				try { SetWindowTheme(cb.Handle, "DarkMode_Explorer", null); } catch { }
			}
			if (!cbThemeHooked.Contains(cb))
			{
				cbThemeHooked.Add(cb);
				cb.HandleCreated += delegate { try { SetWindowTheme(cb.Handle, "DarkMode_Explorer", null); } catch { } };
			}
			if (cb.DrawMode != DrawMode.OwnerDrawFixed)
			{
				cb.DrawMode = DrawMode.OwnerDrawFixed;
				cb.DrawItem += delegate(object sender, DrawItemEventArgs e)
				{
					if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
					bool selected = (e.State & DrawItemState.Selected) != 0;
					bool dropdownListOpen = (e.State & DrawItemState.ComboBoxEdit) == 0;
					Color bg = selected && dropdownListOpen ? Color.FromArgb(64, 47, 21) : UiTheme.Inset;
					using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
					string text = e.Index >= 0 && e.Index < cb.Items.Count ? cb.GetItemText(cb.Items[e.Index]) : cb.Text;
					Color fg = cb.Enabled ? UiTheme.Text : UiTheme.Dim;
					TextRenderer.DrawText(e.Graphics, text, cb.Font, new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, Math.Max(10, e.Bounds.Width - 8), e.Bounds.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
				};
			}
			cb.Invalidate();
		}
		catch { }
	}

	// 自绘深色 ListView（表头 + 行），彻底消除 Windows 默认白表头/白行底，深浅色主题一致
	[DllImport("user32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)] private static extern IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
	[DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateSolidBrush(int crColor);
	[DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string lclassName, string windowTitle);
	private static IntPtr s_darkListBrush = IntPtr.Zero;
	private static IntPtr s_darkHeaderBrush = IntPtr.Zero;
	public static void ApplyDarkBackgroundBrushToList(ListView lv)
	{
		try
		{
			if (lv == null || lv.Handle == IntPtr.Zero) return;
			if (s_darkListBrush == IntPtr.Zero) s_darkListBrush = CreateSolidBrush(System.Drawing.ColorTranslator.ToWin32(Color.FromArgb(22, 30, 42)));
			if (s_darkHeaderBrush == IntPtr.Zero) s_darkHeaderBrush = CreateSolidBrush(System.Drawing.ColorTranslator.ToWin32(Color.FromArgb(28, 37, 49)));
			SetClassLongPtr(lv.Handle, -10, s_darkListBrush);
			SendMessage(lv.Handle, 0x1000, new IntPtr(System.Drawing.ColorTranslator.ToWin32(Color.FromArgb(22, 30, 42))), IntPtr.Zero); // LVM_SETBKCOLOR
			IntPtr hdr = FindWindowEx(lv.Handle, IntPtr.Zero, "SysHeader32", null);
			if (hdr != IntPtr.Zero) { SetClassLongPtr(hdr, -10, s_darkHeaderBrush); try { SetWindowTheme(hdr, "DarkMode_Explorer", null); } catch { } RedrawWindow(hdr, IntPtr.Zero, IntPtr.Zero, 0x185); }
			lv.Invalidate(true);
		}
		catch { }
	}
	private static List<HeaderDarkPainter> _hdrKeep;
	public static int ColorToRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }
	public static void ApplyOwnerDrawDarkList(ListView lv)
	{
		if (lv == null) return;
		try
		{
			lv.OwnerDraw = true;
			ApplyDarkBackgroundBrushToList(lv);
			lv.HandleCreated += delegate { ApplyDarkBackgroundBrushToList(lv); };
			// 滚动条仍走原生 DarkMode_Explorer 深色滚动条，表头和行由下方自绘负责
			EventHandler darkTheme = delegate { try { if (lv.IsHandleCreated && lv.Handle != IntPtr.Zero) SetWindowTheme(lv.Handle, "DarkMode_Explorer", null); } catch { } };
			lv.HandleCreated += darkTheme;
			darkTheme(null, EventArgs.Empty);
			// 表头非列区域（右侧空隙）用深色背景保护，消除右上白块
			Action attachHdr = delegate
			{
				try
				{
					if (!lv.IsHandleCreated) return;
					IntPtr hdr = FindWindowEx(lv.Handle, IntPtr.Zero, "SysHeader32", null);
					if (hdr != IntPtr.Zero)
					{
						lv.BeginInvoke((MethodInvoker)delegate
						{
							try
							{
								if (_hdrKeep == null) _hdrKeep = new List<HeaderDarkPainter>();
								var keep = _hdrKeep;
								bool exists = false;
								foreach (var hp in keep) if (hp.Handle == hdr) exists = true;
								if (!exists) { keep.Add(new HeaderDarkPainter(hdr)); hdr = IntPtr.Zero; }
							}
							catch { }
						});
					}
				}
				catch { }
			};
			lv.HandleCreated += delegate { if (lv.IsHandleCreated) lv.BeginInvoke(attachHdr); };
			lv.ItemSelectionChanged += delegate { attachHdr(); };
			lv.BeginInvoke(attachHdr);
			// 用透明 1px ImageList 统一行高为 24px（不绘制任何图标）
			System.Windows.Forms.ImageList il = new System.Windows.Forms.ImageList();
			il.ImageSize = new Size(1, 24);
			lv.SmallImageList = il;

			lv.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
			{
				Rectangle r = e.Bounds;
				using (SolidBrush br = new SolidBrush(Color.FromArgb(28, 37, 49))) e.Graphics.FillRectangle(br, r);
				using (Pen pen = new Pen(UiTheme.Line)) e.Graphics.DrawLine(pen, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
				Rectangle tr = new Rectangle(r.Left + 8, r.Top, Math.Max(10, r.Width - 10), r.Height);
				TextRenderer.DrawText(e.Graphics, e.Header != null ? e.Header.Text : "", UiTheme.MakeFont(8.5f), tr, UiTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
			};

			lv.DrawItem += delegate(object sender, DrawListViewItemEventArgs e)
			{
				if (lv.View != View.Details)
				{
					e.DrawDefault = true;
					return;
				}
				e.DrawDefault = false;
			};

			lv.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e)
			{
				bool sel = e.Item != null && e.Item.Selected;
				Color bg = sel ? Color.FromArgb(62, 46, 20) : (e.ItemIndex % 2 == 0 ? UiTheme.Surface : Color.FromArgb(23, 31, 41));
				using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
				if (sel)
				{
					using (SolidBrush bar = new SolidBrush(UiTheme.Accent)) e.Graphics.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top, 2, e.Bounds.Height);
				}
				string txt = e.SubItem != null ? e.SubItem.Text : "";
				Rectangle tr = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, Math.Max(10, e.Bounds.Width - 12), e.Bounds.Height);
				Color fg;
				if (sel) fg = Color.FromArgb(255, 214, 140);
				else if (e.Item != null && !e.Item.UseItemStyleForSubItems && e.SubItem.ForeColor != Color.Empty) fg = e.SubItem.ForeColor;
				else fg = e.ColumnIndex == 0 ? UiTheme.Text : Color.FromArgb(196, 206, 218);
				Font fnt = (e.Item != null && e.Item.Font != null && e.Item.Font.Bold) ? e.Item.Font : lv.Font;
				TextRenderer.DrawText(e.Graphics, txt, fnt, tr, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
			};
		}
		catch { }
	}
}

// 自绘扁平按钮：正确使用传入的背景色、区分主/次/危险样式、提供正常 hover 与禁用态
// （修复旧 GlassButton.OnPaint 忽略 BackColor 且不画禁用态的问题）。
internal class PortalButton : Button
{
	public enum BtnKind
	{
		Secondary,
		Primary,
		Danger,
		Ghost
	}

	private bool hovered;
	private bool pressed;

	public BtnKind Kind { get; set; }

	public PortalButton()
	{
		Kind = BtnKind.Secondary;
		FlatStyle = FlatStyle.Flat;
		FlatAppearance.BorderSize = 0;
		BackColor = UiTheme.Surface2;
		ForeColor = UiTheme.Text;
		Font = UiTheme.MakeFont(9f);
		Cursor = Cursors.Hand;
		UseVisualStyleBackColor = false;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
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
		pressed = false;
		Invalidate();
	}

	protected override void OnMouseDown(MouseEventArgs mevent)
	{
		base.OnMouseDown(mevent);
		if (mevent.Button == MouseButtons.Left)
		{
			pressed = true;
			Invalidate();
		}
	}

	protected override void OnMouseUp(MouseEventArgs mevent)
	{
		base.OnMouseUp(mevent);
		pressed = false;
		Invalidate();
	}

	protected override void OnEnabledChanged(EventArgs e)
	{
		base.OnEnabledChanged(e);
		Cursor = Enabled ? Cursors.Hand : Cursors.Default;
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		if (Width < 2 || Height < 2) { base.OnPaint(e); return; }
		Color fill;
		Color border;
		Color fg;
		switch (Kind)
		{
			case BtnKind.Primary:
				fill = UiTheme.Accent;
				border = UiTheme.Accent;
				fg = UiTheme.OnAccent;
				break;
			case BtnKind.Danger:
				fill = UiTheme.RedBg;
				border = Color.FromArgb(96, 46, 48);
				fg = Color.FromArgb(250, 170, 170);
				break;
			case BtnKind.Ghost:
				fill = Color.FromArgb(0, 0, 0, 0);
				border = UiTheme.Line;
				fg = UiTheme.Muted;
				break;
			default:
				fill = UiTheme.Surface2;
				border = UiTheme.Line;
				fg = UiTheme.Text;
				break;
		}

		// 外部显式指定了非主题 Surface2 背景色时尊重其设置（便于单独强调）
		if (Kind == BtnKind.Secondary && BackColor != UiTheme.Surface2 && BackColor != Color.Empty)
		{
			fill = BackColor;
			border = UiTheme.Line;
		}

		if (hovered && Enabled)
		{
			if (Kind == BtnKind.Primary) fill = UiTheme.AccentHover;
			else if (Kind == BtnKind.Ghost) fill = UiTheme.Surface2;
			else fill = UiTheme.Shift(fill, 1.25);
		}
		if (pressed && Enabled)
		{
			if (Kind == BtnKind.Primary) fill = UiTheme.AccentPressed;
			else fill = UiTheme.Shift(fill, 0.88);
		}
		if (!Enabled)
		{
			fill = Color.FromArgb(21, 28, 37);
			border = Color.FromArgb(33, 42, 53);
			fg = Color.FromArgb(86, 98, 112);
		}

		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
		Rectangle bgRect = new Rectangle(0, 0, Width, Height);
		Color clearC = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : UiTheme.Surface; g.Clear(clearC);

		using (GraphicsPath path = UiTheme.RoundedRect(rect, 4))
		{
			if (fill.A > 0)
			{
				using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, path);
			}
			using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, path);
		}

		TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
		TextRenderer.DrawText(g, Text, Font, rect, fg, flags);
	}
}

// 实色卡片面板：深石墨卡片底 + 细边框，可切换金色选中边框
internal class CardPanel : Panel
{
	private bool accentBorder;

	public bool AccentBorder
	{
		get { return accentBorder; }
		set { accentBorder = value; Invalidate(); }
	}

		public CardPanel()
		{
			DoubleBuffered = true;
			BackColor = UiTheme.Surface;
			SetStyle(ControlStyles.ResizeRedraw, true);
		}
		protected override void OnPaint(PaintEventArgs e)
		{
			if (Width < 2 || Height < 2) { base.OnPaint(e); return; }
			Graphics g = e.Graphics;
			// 先用实色铺满整个控件矩形（含圆角外四角），彻底清除尺寸变化/位置移动留下的旧边框残影
			Color bgFill = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : UiTheme.Bg;
			using (SolidBrush clearBrush = new SolidBrush(bgFill)) g.FillRectangle(clearBrush, 0, 0, Width, Height);
			g.SmoothingMode = SmoothingMode.AntiAlias;
		Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
		using (GraphicsPath path = UiTheme.RoundedRect(rect, 5))
		{
			using (SolidBrush br = new SolidBrush(BackColor)) g.FillPath(br, path);
			using (Pen pen = new Pen(AccentBorder ? UiTheme.Accent : UiTheme.Line, AccentBorder ? 1.4f : 1f)) g.DrawPath(pen, path);
		}
	}
}

// 自绘琥珀金细进度条（不受 Windows 绿色主题条影响；Value=-1 时为滚动忙碌态）
internal class MiniBar : Control
{
	private int value;
	private readonly Timer marqueeTimer;
	private int marqueePos;

	public int Value
	{
		get { return value; }
		set
		{
			if (value < 0)
			{
				this.value = -1;
				marqueeTimer.Start();
			}
			else
			{
				marqueeTimer.Stop();
				this.value = Math.Max(0, Math.Min(100, value));
			}
			Invalidate();
		}
	}

	public MiniBar()
	{
		DoubleBuffered = true;
		Height = 6;
		BackColor = UiTheme.BgAlt;
		value = 0;
		marqueeTimer = new Timer { Interval = 30 };
		marqueeTimer.Tick += delegate
		{
			marqueePos = (marqueePos + 6) % Math.Max(1, Width);
			Invalidate();
		};
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing) marqueeTimer.Dispose();
		base.Dispose(disposing);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (Width < 2 || Height < 2) return;
		Graphics g = e.Graphics;
		Rectangle track = new Rectangle(0, 0, Width, Height);
		using (SolidBrush bg = new SolidBrush(Color.FromArgb(25, 33, 44))) g.FillRectangle(bg, track);
		using (SolidBrush fg = new SolidBrush(UiTheme.Accent))
		{
			if (value < 0)
			{
				int w = Math.Max(24, Width / 4);
				int x = marqueePos % Math.Max(1, Width + w);
				if (x > Width) x = Width - (x - Width);
				int dx = Math.Max(0, x);
				int dw = Math.Max(0, Math.Min(w, Width - dx));
				if (dw > 0) g.FillRectangle(fg, dx, 0, dw, Height);
			}
			else if (value > 0)
			{
				int fw = Math.Max(0, Math.Min(Width, Width * value / 100));
				if (fw > 0) g.FillRectangle(fg, 0, 0, fw, Height);
			}
		}
	}
}

// 内嵌宿主容器：用于承载原 4 个子窗体，提供干净背景
internal class PageHostPanel : Panel
{
	public PageHostPanel()
	{
		DoubleBuffered = true;
		BackColor = UiTheme.Bg;
	}
}

// 深色模态信息框：替代突兀的白色系统 MessageBox 用于日常详情/确认（严重错误仍可用系统框）
internal static class DarkDialog
{
	public static void Show(IWin32Window owner, string title, string message)
	{
		using (Form f = new Form())
		{
			f.Text = title;
			f.BackColor = UiTheme.Bg;
			f.ForeColor = UiTheme.Text;
			f.Font = UiTheme.MakeFont(9.5f);
			f.FormBorderStyle = FormBorderStyle.FixedDialog;
			f.StartPosition = FormStartPosition.CenterParent;
			f.MaximizeBox = false;
			f.MinimizeBox = false;
			f.ClientSize = new Size(540, 360);
			f.HandleCreated += delegate { UiTheme.EnableDarkTitleBar(f); };

			Panel body = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, Padding = new Padding(20, 16, 20, 14) };
			f.Controls.Add(body);

			Label lbl = new Label
			{
				Dock = DockStyle.Fill,
				Text = message,
				ForeColor = UiTheme.Text,
				Font = UiTheme.MakeFont(9.5f),
				BackColor = Color.Transparent
			};
			body.Controls.Add(lbl);

			PortalButton ok = new PortalButton { Text = "知道了", Kind = PortalButton.BtnKind.Primary, Width = 110, Height = 34, Dock = DockStyle.Bottom };
			Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 50, BackColor = UiTheme.Bg };
			bottom.Controls.Add(ok);
			ok.Location = new Point(bottom.Width - 130, 6);
			ok.Anchor = AnchorStyles.Top | AnchorStyles.Right;
			ok.Click += delegate { f.Close(); };
			f.Controls.Add(bottom);
			bottom.BringToFront();
			f.AcceptButton = ok;
			f.CancelButton = ok;
			f.ShowDialog(owner);
		}
	}
}

// 线程安全的 launcher.ini 写入助手：避免启动器多个后台任务同时读写 launcher.ini 互相覆盖
internal static class SafeIni
{
	private static readonly object Gate = new object();

	public static void Set(string key, string value)
	{
		lock (Gate)
		{
			try
			{
				Program.WriteIni(key, value);
			}
			catch
			{
			}
		}
	}

}

internal sealed class HeaderDarkPainter : NativeWindow
{
	[DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
	[DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
	[DllImport("user32.dll")] private static extern bool FillRect(IntPtr hdc, ref HRECT r, IntPtr brush);
	[DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(int crColor);
	[DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
	[DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out HRECT r);
	[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);
	[StructLayout(LayoutKind.Sequential)] private struct HRECT { public int L, T, R, B; }

	public HeaderDarkPainter(IntPtr hdr)
	{
		try { SetWindowTheme(hdr, "", null); } catch { }
		AssignHandle(hdr);
	}
	protected override void WndProc(ref Message m)
	{
		const int WM_ERASEBKGND = 0x14;
		if (m.Msg == WM_ERASEBKGND)
		{
			IntPtr hdc = GetDC(m.HWnd);
			if (hdc != IntPtr.Zero)
			{
				HRECT r; GetClientRect(m.HWnd, out r);
				IntPtr br = CreateSolidBrush(UiTheme.ColorToRef(Color.FromArgb(28, 37, 49)));
				FillRect(hdc, ref r, br);
				DeleteObject(br);
				ReleaseDC(m.HWnd, hdc);
				m.Result = new IntPtr(1);
				return;
			}
		}
		base.WndProc(ref m);
	}
}
