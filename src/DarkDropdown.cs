using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 纯自绘深色下拉框：闭合态与展开列表都使用官网深石墨+琥珀金配色，避免 Win10/11 原生 ComboBox 收起区白底问题
internal class DarkDropdown : Control
{
	private int selectedIndex = -1;
	private readonly DropdownItemCollection items;
	private Form popup;
	private ListBox popupList;
	private bool closingPopup;

	public int ItemHeight { get; set; } = 26;
	public int MaxDropDownItems { get; set; } = 12;

	public event EventHandler SelectedIndexChanged;
	public event EventHandler DropDownClosed;

	public bool DroppedDown
	{
		get { return popup != null && !popup.IsDisposed; }
	}

	public DropdownItemCollection Items
	{
		get { return items; }
	}

	public override string Text
	{
		get
		{
			if (selectedIndex >= 0 && selectedIndex < items.Count) return items[selectedIndex];
			return base.Text;
		}
		set { base.Text = value; Invalidate(); }
	}

	public int SelectedIndex
	{
		get { return selectedIndex; }
		set
		{
			int maxIdx = items.Count - 1;
			int nv = value;
			if (nv > maxIdx) nv = maxIdx;
			if (nv < -1) nv = -1;
			if (selectedIndex == nv) return;
			selectedIndex = nv;
			SyncNativeText();
			if (popupList != null && !popupList.IsDisposed && popupList.Items.Count == items.Count)
			{
				try { popupList.SelectedIndex = selectedIndex; } catch { }
			}
			Invalidate();
			EventHandler h = SelectedIndexChanged;
			if (h != null) h(this, EventArgs.Empty);
		}
	}

	public object SelectedItem
	{
		get { return selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : null; }
	}

	public DarkDropdown()
	{
		DoubleBuffered = true;
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
		BackColor = UiTheme.Inset;
		ForeColor = UiTheme.Text;
		Font = UiTheme.MakeFont(8.5f);
		ItemHeight = 26;
		MaxDropDownItems = 12;
		Size = new Size(300, 24);
		TabStop = true;
		items = new DropdownItemCollection(this);
	}

	public void BeginUpdate() { }
	public void EndUpdate() { Invalidate(); }

	private void SyncNativeText()
	{
		base.Text = selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : "";
	}

	internal void OnItemsChanged()
	{
		if (selectedIndex >= items.Count) selectedIndex = items.Count - 1;
		SyncNativeText();
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		if (Width < 2 || Height < 2) return;

		Rectangle full = new Rectangle(0, 0, Width, Height);
		using (SolidBrush br = new SolidBrush(BackColor)) g.FillRectangle(br, full);

		// 右侧箭头区
		Rectangle arrowBox = new Rectangle(Math.Max(0, Width - 24), 0, 24, Height);
		using (SolidBrush ab = new SolidBrush(UiTheme.Surface2)) g.FillRectangle(ab, arrowBox);
		int cx = arrowBox.Left + 12;
		int cy = Height / 2;
		using (SolidBrush arrowBrush = new SolidBrush(hovered || DroppedDown ? UiTheme.Accent : UiTheme.Muted))
		{
			g.FillPolygon(arrowBrush, new Point[] { new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3) });
		}

		// 选中项文字（深色底浅字）
		string txt = Text;
		if (!string.IsNullOrEmpty(txt))
		{
			TextRenderer.DrawText(g, txt, Font, new Rectangle(8, 0, Math.Max(10, Width - 24 - 12), Height), Enabled ? ForeColor : UiTheme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
		}

		// 细边框
		Color borderColor = (DroppedDown || (Focused && Enabled)) ? UiTheme.Accent : UiTheme.Line;
		using (Pen pen = new Pen(borderColor, 1f))
		{
			g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
		}
	}

	private bool hovered;
	protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
	protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		Focus();
		if (e.Button == MouseButtons.Left) ToggleDropDown();
	}

	protected override void OnMouseWheel(MouseEventArgs e)
	{
		base.OnMouseWheel(e);
		if (DroppedDown) return;
		if (e.Delta > 0 && selectedIndex > 0) SelectedIndex = selectedIndex - 1;
		else if (e.Delta < 0 && selectedIndex < items.Count - 1) SelectedIndex = selectedIndex + 1;
	}

	protected override bool ProcessDialogKey(Keys keyData)
	{
		Keys k = keyData & Keys.KeyCode;
		if (k == Keys.Down && !DroppedDown)
		{
			if (selectedIndex < items.Count - 1) SelectedIndex = selectedIndex + 1;
			return true;
		}
		if (k == Keys.Up && !DroppedDown)
		{
			if (selectedIndex > 0) SelectedIndex = selectedIndex - 1;
			return true;
		}
		if ((k == Keys.Enter || k == Keys.Space) && !DroppedDown)
		{
			ShowDropDown();
			return true;
		}
		if (k == Keys.Escape && DroppedDown)
		{
			CloseDropDown(true);
			return true;
		}
		return base.ProcessDialogKey(keyData);
	}

	public void ToggleDropDown()
	{
		if (DroppedDown) CloseDropDown(true);
		else ShowDropDown();
	}

	public void ShowDropDown()
	{
		if (DroppedDown || items.Count == 0 || !IsHandleCreated) return;
		closingPopup = false;

		Form p = new Form
		{
			FormBorderStyle = FormBorderStyle.None,
			StartPosition = FormStartPosition.Manual,
			ShowInTaskbar = false,
			TopMost = true,
			KeyPreview = true,
			BackColor = UiTheme.Accent,
			Text = "DarkDropdownPopup",
			Name = "DarkDropdownPopup",
			Padding = new Padding(1)
		};
		ListBox lb = new ListBox
		{
			BorderStyle = BorderStyle.None,
			BackColor = UiTheme.Inset,
			ForeColor = UiTheme.Text,
			Font = Font,
			DrawMode = DrawMode.OwnerDrawFixed,
			ItemHeight = Math.Max(20, ItemHeight),
			IntegralHeight = false,
			Dock = DockStyle.Fill
		};
		lb.Items.Clear();
		foreach (string s in items) lb.Items.Add(s);
		lb.DrawItem += delegate(object sender, DrawItemEventArgs de)
		{
			if (de.Bounds.Width <= 0 || de.Bounds.Height <= 0) return;
			bool sel = (de.State & DrawItemState.Selected) != 0;
			Color bg = sel ? Color.FromArgb(60, 44, 20) : UiTheme.Inset;
			using (SolidBrush b = new SolidBrush(bg)) de.Graphics.FillRectangle(b, de.Bounds);
			if (sel && de.Index >= 0 && de.Index == selectedIndex)
			{
				using (SolidBrush ab = new SolidBrush(UiTheme.Accent)) de.Graphics.FillRectangle(ab, de.Bounds.Left, de.Bounds.Top, 3, de.Bounds.Height);
			}
			string text = de.Index >= 0 && de.Index < lb.Items.Count ? (lb.Items[de.Index] as string) : "";
			TextRenderer.DrawText(de.Graphics, text ?? "", lb.Font, new Rectangle(de.Bounds.Left + 8, de.Bounds.Top, Math.Max(10, de.Bounds.Width - 12), de.Bounds.Height), de.Index == selectedIndex ? UiTheme.Accent : UiTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
		};
		lb.Click += delegate
		{
			int idx = lb.SelectedIndex;
			if (idx >= 0 && idx < items.Count) SelectedIndex = idx;
			CloseDropDown(true);
		};
		lb.KeyDown += delegate(object sender, KeyEventArgs ke)
		{
			if (ke.KeyCode == Keys.Enter)
			{
				int idx = lb.SelectedIndex;
				if (idx >= 0 && idx < items.Count) SelectedIndex = idx;
				CloseDropDown(true);
				ke.Handled = true;
			}
			else if (ke.KeyCode == Keys.Escape)
			{
				CloseDropDown(true);
				ke.Handled = true;
			}
		};
		p.Controls.Add(lb);

		int rows = Math.Min(items.Count, Math.Max(1, MaxDropDownItems));
		int h = rows * lb.ItemHeight + 2;
		int w = Math.Max(80, Width);
		Point below = PointToScreen(new Point(0, Height));
		Screen scr = Screen.FromControl(this);
		int y = below.Y;
		if (y + h > scr.WorkingArea.Bottom && below.Y - Height - h >= scr.WorkingArea.Top)
		{
			y = below.Y - Height - h;
		}
		p.Bounds = new Rectangle(below.X, y, w, h);

		p.Deactivate += delegate { CloseDropDown(false); };
		p.Shown += delegate
		{
			try
			{
				if (selectedIndex >= 0 && selectedIndex < lb.Items.Count) lb.SelectedIndex = selectedIndex;
				lb.Focus();
			}
			catch { }
		};

		popup = p;
		popupList = lb;
		p.Show(this);
		Invalidate();
	}

	public void CloseDropDown(bool returnFocus)
	{
		if (closingPopup) return;
		closingPopup = true;
		Form p = popup;
		popup = null;
		popupList = null;
		try
		{
			if (p != null && !p.IsDisposed)
			{
				p.Hide();
				p.Dispose();
			}
		}
		catch { }
		closingPopup = false;
		Invalidate();
		if (returnFocus && IsHandleCreated && !IsDisposed)
		{
			try { Focus(); } catch { }
		}
		EventHandler h = DropDownClosed;
		if (h != null) h(this, EventArgs.Empty);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			try { CloseDropDown(false); } catch { }
		}
		base.Dispose(disposing);
	}

	internal class DropdownItemCollection : Collection<string>
	{
		private readonly DarkDropdown owner;
		public DropdownItemCollection(DarkDropdown owner) { this.owner = owner; }
		protected override void InsertItem(int index, string item) { base.InsertItem(index, item); owner.OnItemsChanged(); }
		protected override void SetItem(int index, string item) { base.SetItem(index, item); owner.OnItemsChanged(); }
		protected override void RemoveItem(int index) { base.RemoveItem(index); owner.OnItemsChanged(); }
		protected override void ClearItems() { base.ClearItems(); owner.OnItemsChanged(); }
	}
}
