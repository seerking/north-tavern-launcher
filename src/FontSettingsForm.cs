using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

internal class FontSettingsForm : Form
{
	private class FontRow
	{
		public Program.FontCategory Cat;

		public ComboBox Box;

		public List<string> Keys;

		public Label Preview;
	}

	private List<FontRow> rows;

	private List<PrivateFontCollection> previewPfcs;

	private LinkLabel downloadLink;

	public FontSettingsForm()
	{
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_009c: Expected Obj, but got Unknown
		//IL_009c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a3: Expected Obj, but got Unknown
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Expected Obj, but got Unknown
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_010c: Expected Obj, but got Unknown
		//IL_0125: Unknown result type (might be due to invalid IL or missing references)
		//IL_012f: Expected Obj, but got Unknown
		//IL_0262: Unknown result type (might be due to invalid IL or missing references)
		//IL_0268: Expected Obj, but got Unknown
		//IL_037d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0384: Expected Obj, but got Unknown
		//IL_03d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_03dc: Expected Obj, but got Unknown
		//IL_0448: Unknown result type (might be due to invalid IL or missing references)
		//IL_044f: Expected Obj, but got Unknown
		//IL_0482: Unknown result type (might be due to invalid IL or missing references)
		//IL_048c: Expected Obj, but got Unknown
		//IL_04b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_04bf: Expected Obj, but got Unknown
		//IL_04f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fc: Expected Obj, but got Unknown
		//IL_0528: Unknown result type (might be due to invalid IL or missing references)
		//IL_052f: Expected Obj, but got Unknown
		//IL_0700: Unknown result type (might be due to invalid IL or missing references)
		//IL_070a: Expected Obj, but got Unknown
		((Control)this).Text = "字体设置 - 北境酒馆登录器";
		((Form)this).ClientSize = new Size(560, 484);
		((Form)this).StartPosition = (FormStartPosition)4;
		((Form)this).FormBorderStyle = (FormBorderStyle)3;
		((Form)this).MaximizeBox = false;
		((Form)this).MinimizeBox = false;
		((Form)this).ShowInTaskbar = false;
		((Control)this).BackColor = Color.FromArgb(15, 21, 30);
		((Control)this).ForeColor = Color.FromArgb(230, 232, 236);
		((Control)this).Font = new Font("Microsoft YaHei UI", 9.5f, (FontStyle)0);
		Label val = new Label();
		((Control)val).Text = "游戏内字体设置";
		((Control)val).Font = new Font("Microsoft YaHei UI", 15f, (FontStyle)1);
		((Control)val).ForeColor = Color.FromArgb(214, 168, 79);
		((Control)val).AutoSize = true;
		((Control)val).Location = new Point(24, 16);
		Label val2 = val;
		((Control)this).Controls.Add((Control)(object)val2);
		Label val3 = new Label();
		((Control)val3).Text = "按用途分别选择；★ 为有爱字体家族推荐（TrueType 轮廓，安全不崩溃），应用后重启游戏生效。";
		((Control)val3).Font = new Font("Microsoft YaHei UI", 8.5f, (FontStyle)0);
		((Control)val3).ForeColor = Color.FromArgb(160, 172, 188);
		((Control)val3).AutoSize = true;
		((Control)val3).Location = new Point(24, 56);
		Label val4 = val3;
		((Control)this).Controls.Add((Control)(object)val4);
		LinkLabel val5 = MakeLink("一键推荐配置", new Point(238, 22));
		EventHandler eventHandler = (object param0, EventArgs param1) =>
		{
			ApplyRecommendedPreset();
		};
		((Control)val5).Click += eventHandler;
		((Control)this).Controls.Add((Control)(object)val5);
		downloadLink = MakeLink("下载推荐字体", new Point(520, 22));
		((Control)downloadLink).AutoSize = false;
		((Control)downloadLink).Size = new Size(200, 22);
		((Control)downloadLink).Location = new Point(338, 21);
		((Label)downloadLink).TextAlign = (ContentAlignment)64;
		downloadLink.DisabledLinkColor = Color.FromArgb(136, 198, 156);
		((Control)downloadLink).Click += (object param0, EventArgs param1) =>
		{
			EnsureRecommendedFonts();
		};
		((Control)this).Controls.Add((Control)(object)downloadLink);
		Panel val6 = new Panel();
		((Control)val6).Location = new Point(24, 312);
		((Control)val6).Size = new Size(512, 102);
		((Control)val6).BackColor = Color.FromArgb(21, 29, 41);
		((Control)this).Controls.Add((Control)(object)val6);
		string[] array = new string[3] { "聊天预览：你好，北境酒馆登录器！[综合] [公会] 来个治疗", "战斗预览：-1258 暴击！ +486 治疗 仇恨 99%", "界面预览：任务日志 · 霜之哀伤 · 拍卖行 99 金 88 银" };
		Color[] array2 = new Color[3]
		{
			Color.FromArgb(220, 225, 235),
			Color.FromArgb(255, 172, 90),
			Color.FromArgb(214, 196, 150)
		};
		rows = new List<FontRow>();
		previewPfcs = new List<PrivateFontCollection>();
		for (int num = 0; num < Program.FontCategories.Length; num++)
		{
			Program.FontCategory fontCategory = Program.FontCategories[num];
			int num2 = 92 + num * 74;
			Label val7 = new Label();
			((Control)val7).Text = fontCategory.Name;
			((Control)val7).ForeColor = Color.FromArgb(120, 205, 235);
			((Control)val7).AutoSize = true;
			((Control)val7).Location = new Point(24, num2 + 4);
			Label val8 = val7;
			((Control)this).Controls.Add((Control)(object)val8);
			ComboBox val9 = new ComboBox();
			val9.DropDownStyle = (ComboBoxStyle)2;
			val9.FlatStyle = (FlatStyle)0;
			((Control)val9).BackColor = Color.FromArgb(26, 36, 50);
			((Control)val9).ForeColor = Color.FromArgb(230, 232, 236);
			((Control)val9).Location = new Point(112, num2);
			((Control)val9).Size = new Size(244, 26);
			val9.DropDownWidth = 310;
			Label val10 = new Label();
			((Control)val10).Text = fontCategory.Desc;
			((Control)val10).ForeColor = Color.FromArgb(120, 130, 145);
			((Control)val10).Font = new Font("Microsoft YaHei UI", 8.5f, (FontStyle)0);
			((Control)val10).AutoSize = true;
			((Control)val10).Location = new Point(112, num2 + 28);
			Label val11 = val10;
			((Control)this).Controls.Add((Control)(object)val11);
			Label val12 = new Label();
			((Control)val12).Text = fontCategory.RecTip;
			((Control)val12).ForeColor = Color.FromArgb(196, 164, 104);
			((Control)val12).Font = new Font("Microsoft YaHei UI", 8.5f, (FontStyle)0);
			((Control)val12).AutoSize = true;
			((Control)val12).Location = new Point(112, num2 + 45);
			Label val13 = val12;
			((Control)this).Controls.Add((Control)(object)val13);
			Label val14 = new Label();
			((Control)val14).AutoSize = false;
			((Control)val14).Size = new Size(490, 26);
			((Control)val14).Location = new Point(12, 8 + num * 30);
			val14.TextAlign = (ContentAlignment)16;
			((Control)val14).BackColor = Color.Transparent;
			((Control)val14).ForeColor = array2[num];
			((Control)val14).Text = array[num];
			((Control)val6).Controls.Add((Control)(object)val14);
			FontRow row = new FontRow();
			row.Cat = fontCategory;
			row.Box = val9;
			row.Keys = new List<string>();
			row.Preview = val14;
			rows.Add(row);
			FillRow(row);
			((Control)this).Controls.Add((Control)(object)val9);
			LinkLabel val15 = MakeLink("其它字体…", new Point(364, num2 + 4));
			((Control)val15).Click += (object param0, EventArgs param1) =>
			{
				PickCustomFontForRow(row);
			};
			((Control)this).Controls.Add((Control)(object)val15);
			LinkLabel val16 = MakeLink("恢复默认", new Point(444, num2 + 4));
			((Control)val16).Click += (object param0, EventArgs param1) =>
			{
				int num3 = row.Keys.IndexOf("default");
				if (num3 >= 0)
				{
					((ListControl)row.Box).SelectedIndex = num3;
				}
			};
			((Control)this).Controls.Add((Control)(object)val16);
			val9.SelectedIndexChanged += (object param0, EventArgs param1) =>
			{
				RefreshPreview();
			};
		}
		Button val17 = MakeDialogButton("应用", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), 24, 430, 150, 42);
		((Control)val17).Font = new Font("Microsoft YaHei UI", 10.5f, (FontStyle)1);
		((Control)val17).Click += (object param0, EventArgs param1) =>
		{
			ApplyAll();
		};
		((Control)this).Controls.Add((Control)(object)val17);
		Button val18 = MakeDialogButton("全部恢复默认", Color.FromArgb(34, 44, 58), Color.White, 186, 430, 150, 42);
		((Control)val18).Click += (object param0, EventArgs param1) =>
		{
			ResetAll();
		};
		((Control)this).Controls.Add((Control)(object)val18);
		Button val19 = MakeDialogButton("关闭", Color.FromArgb(34, 44, 58), Color.White, 348, 430, 188, 42);
		((Control)val19).Click += (object param0, EventArgs param1) =>
		{
			((Form)this).Close();
		};
		((Control)this).Controls.Add((Control)(object)val19);
		((Form)this).AcceptButton = (IButtonControl)(object)val17;
		((Form)this).CancelButton = (IButtonControl)(object)val19;
		RefreshPreview();
		RefreshDownloadLink();
	}

	private LinkLabel MakeLink(string text, Point location)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected Obj, but got Unknown
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Expected Obj, but got Unknown
		LinkLabel val = new LinkLabel();
		((Control)val).Text = text;
		((Control)val).AutoSize = true;
		((Control)val).Font = new Font("Microsoft YaHei UI", 9f, (FontStyle)0);
		val.LinkColor = Color.FromArgb(120, 205, 235);
		val.ActiveLinkColor = Color.FromArgb(214, 168, 79);
		val.VisitedLinkColor = Color.FromArgb(120, 205, 235);
		val.LinkBehavior = (LinkBehavior)2;
		((Control)val).BackColor = Color.Transparent;
		((Control)val).Location = location;
		return val;
	}

	private Button MakeDialogButton(string text, Color back, Color fore, int x, int y, int w, int h)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected Obj, but got Unknown
		Button val = new Button();
		((Control)val).Text = text;
		((Control)val).BackColor = back;
		((Control)val).ForeColor = fore;
		((ButtonBase)val).FlatStyle = (FlatStyle)0;
		((ButtonBase)val).FlatAppearance.BorderSize = 0;
		((Control)val).Location = new Point(x, y);
		((Control)val).Size = new Size(w, h);
		((Control)val).Cursor = Cursors.Hand;
		return val;
	}

	private void FillRow(FontRow row)
	{
		string text = null;
		if (((ListControl)row.Box).SelectedIndex >= 0 && ((ListControl)row.Box).SelectedIndex < row.Keys.Count)
		{
			text = row.Keys[((ListControl)row.Box).SelectedIndex];
		}
		if (text == null)
		{
			text = Program.GetSavedCategoryFont(row.Cat);
		}
		row.Box.BeginUpdate();
		row.Box.Items.Clear();
		row.Keys.Clear();
		foreach (Program.RecommendedFont categoryRecommendedFont in Program.GetCategoryRecommendedFonts(row.Cat))
		{
			if (File.Exists(Program.GetRecommendedFontPath(categoryRecommendedFont)))
			{
				row.Box.Items.Add((object)("★ " + categoryRecommendedFont.Name));
				row.Keys.Add(categoryRecommendedFont.Key);
			}
		}
		row.Box.Items.Add((object)"默认（有爱字体）");
		row.Keys.Add("default");
		Program.GameFontOption[] gameFontPresets = Program.GameFontPresets;
		foreach (Program.GameFontOption gameFontOption in gameFontPresets)
		{
			if (File.Exists(Path.Combine(Program.SystemFontsDir, gameFontOption.FileName)))
			{
				row.Box.Items.Add((object)gameFontOption.Name);
				row.Keys.Add(gameFontOption.Key);
			}
		}
		int num = -1;
		for (int j = 0; j < row.Keys.Count; j++)
		{
			if (string.Equals(row.Keys[j], text, StringComparison.OrdinalIgnoreCase))
			{
				num = j;
				break;
			}
		}
		if (num < 0 && !string.IsNullOrEmpty(text))
		{
			string text2 = Program.GetFontDisplayName(text);
			Program.RecommendedFont recommendedFont = Program.FindRecommendedFont(text);
			if (recommendedFont != null && !File.Exists(Program.GetRecommendedFontPath(recommendedFont)))
			{
				text2 = recommendedFont.Name + "（未下载）";
			}
			row.Box.Items.Add((object)text2);
			row.Keys.Add(text);
			num = row.Keys.Count - 1;
		}
		if (num < 0)
		{
			num = 0;
		}
		((ListControl)row.Box).SelectedIndex = num;
		row.Box.EndUpdate();
	}

	private void RefreshDownloadLink()
	{
		List<Program.RecommendedFont> missingRecommendedFonts = Program.GetMissingRecommendedFonts();
		if (missingRecommendedFonts.Count == 0)
		{
			((Control)downloadLink).Enabled = false;
			((Control)downloadLink).Text = "推荐字体已就绪 ✓";
			return;
		}
		long num = 0L;
		foreach (Program.RecommendedFont item in missingRecommendedFonts)
		{
			num += item.SizeBytes;
		}
		((Control)downloadLink).Enabled = true;
		((Control)downloadLink).Text = "下载推荐字体（" + (int)Math.Ceiling((double)num / 1048576.0) + " MB）";
	}

	private bool EnsureRecommendedFonts()
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cf: Invalid comparison between Unknown and I4
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_017d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0167: Unknown result type (might be due to invalid IL or missing references)
		if (Program.FindGameProcess() != null)
		{
			MessageBox.Show((IWin32Window)(object)this, "检测到游戏正在运行。\r\n请先退出游戏，再下载推荐字体。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)48);
			return false;
		}
		List<Program.RecommendedFont> missingRecommendedFonts = Program.GetMissingRecommendedFonts();
		if (missingRecommendedFonts.Count == 0)
		{
			RefreshDownloadLink();
			return true;
		}
		long num = 0L;
		foreach (Program.RecommendedFont item in missingRecommendedFonts)
		{
			num += item.SizeBytes;
		}
		string text = "推荐字体尚未下载完整（缺少 " + missingRecommendedFonts.Count + " 个，约 " + (int)Math.Ceiling((double)num / 1048576.0) + " MB）。\r\n\r\n是否现在从官网下载到客户端 Fonts\\_recommended 目录？";
		if ((int)MessageBox.Show((IWin32Window)(object)this, text, "下载推荐字体", (MessageBoxButtons)4, (MessageBoxIcon)32) != 6)
		{
			return false;
		}
		FontDownloadForm fontDownloadForm = new FontDownloadForm(missingRecommendedFonts);
		bool allOk;
		string failureMessage;
		try
		{
			((Form)fontDownloadForm).ShowDialog((IWin32Window)(object)this);
			allOk = fontDownloadForm.AllOk;
			failureMessage = fontDownloadForm.FailureMessage;
		}
		finally
		{
			((IDisposable)fontDownloadForm)?.Dispose();
		}
		foreach (FontRow row in rows)
		{
			FillRow(row);
		}
		RefreshPreview();
		RefreshDownloadLink();
		if (!allOk)
		{
			MessageBox.Show((IWin32Window)(object)this, "下载推荐字体失败：\r\n" + failureMessage + "\r\n\r\n其余已下载的字体可正常使用，请检查网络后重试。", "下载推荐字体", (MessageBoxButtons)0, (MessageBoxIcon)48);
			return false;
		}
		MessageBox.Show((IWin32Window)(object)this, "推荐字体已就绪，下拉框里 ★ 开头的就是。", "下载推荐字体", (MessageBoxButtons)0, (MessageBoxIcon)64);
		return true;
	}

	private void ApplyRecommendedPreset()
	{
		if (Program.GetMissingRecommendedFonts().Count > 0 && !EnsureRecommendedFonts())
		{
			return;
		}
		string[] array = new string[3] { "nowar_sans_500", "nowar_sans_700", "nowar_sans_500" };
		for (int i = 0; i < rows.Count && i < array.Length; i++)
		{
			int num = rows[i].Keys.IndexOf(array[i]);
			if (num >= 0)
			{
				((ListControl)rows[i].Box).SelectedIndex = num;
			}
		}
		RefreshPreview();
	}

	private void PickCustomFontForRow(FontRow row)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected Obj, but got Unknown
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Invalid comparison between Unknown and I4
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		OpenFileDialog val = new OpenFileDialog();
		try
		{
			((FileDialog)val).Title = "选择" + row.Cat.Name + "（.ttf 字体文件）";
			((FileDialog)val).Filter = "字体文件 (*.ttf)|*.ttf";
			((FileDialog)val).CheckFileExists = true;
			if ((int)((CommonDialog)val).ShowDialog((IWin32Window)(object)this) != 1)
			{
				return;
			}
			string fileName = ((FileDialog)val).FileName;
			if (!Program.ValidateTtf(fileName, out var error))
			{
				MessageBox.Show((IWin32Window)(object)this, "无法使用该字体：\r\n" + error, "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)48);
				return;
			}
			string item = "custom:" + fileName;
			string text = "自定义（" + Path.GetFileName(fileName) + "）";
			int num = row.Keys.IndexOf(item);
			if (num < 0)
			{
				row.Box.Items.Add((object)text);
				row.Keys.Add(item);
				num = row.Keys.Count - 1;
			}
			else
			{
				row.Box.Items[num] = text;
			}
			((ListControl)row.Box).SelectedIndex = num;
			RefreshPreview();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private Font CreatePreviewFont(string key, float size, FontStyle style)
	{
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Expected Obj, but got Unknown
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Expected Obj, but got Unknown
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Expected Obj, but got Unknown
		if (!Program.IsDefaultFontKey(key))
		{
			string text = Program.ResolveFontSourcePath(key);
			if (!string.IsNullOrEmpty(text) && File.Exists(text))
			{
				try
				{
					PrivateFontCollection val = new PrivateFontCollection();
					val.AddFontFile(text);
					if (((FontCollection)val).Families.Length > 0)
					{
						previewPfcs.Add(val);
						return new Font(((FontCollection)val).Families[0], size, style);
					}
					((FontCollection)val).Dispose();
				}
				catch
				{
				}
			}
		}
		return new Font("Microsoft YaHei UI", size, style);
	}

	private void RefreshPreview()
	{
		if (rows == null || rows.Count == 0)
		{
			return;
		}
		List<PrivateFontCollection> list = previewPfcs;
		previewPfcs = new List<PrivateFontCollection>();
		List<Font> list2 = new List<Font>();
		foreach (FontRow row in rows)
		{
			int selectedIndex = ((ListControl)row.Box).SelectedIndex;
			string key = ((selectedIndex >= 0 && selectedIndex < row.Keys.Count) ? row.Keys[selectedIndex] : "default");
			list2.Add(CreatePreviewFont(key, 10f, (FontStyle)0));
		}
		for (int i = 0; i < rows.Count; i++)
		{
			((Control)rows[i].Preview).Font = list2[i];
		}
		foreach (PrivateFontCollection item in list)
		{
			try
			{
				((FontCollection)item).Dispose();
			}
			catch
			{
			}
		}
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		foreach (PrivateFontCollection previewPfc in previewPfcs)
		{
			try
			{
				((FontCollection)previewPfc).Dispose();
			}
			catch
			{
			}
		}
		previewPfcs.Clear();
		base.OnFormClosed(e);
	}

	private void ApplyAll()
	{
		//IL_01dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fe: Unknown result type (might be due to invalid IL or missing references)
		if (Program.FindGameProcess() != null)
		{
			MessageBox.Show((IWin32Window)(object)this, "检测到游戏正在运行。\r\n请先退出游戏，再应用字体设置（应用后重新进入游戏生效）。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)48);
			return;
		}
		foreach (FontRow row in rows)
		{
			string text = row.Keys[((ListControl)row.Box).SelectedIndex];
			if (!Program.IsDefaultFontKey(text))
			{
				string text2 = Program.ResolveFontSourcePath(text);
				if (string.IsNullOrEmpty(text2) || !File.Exists(text2))
				{
					MessageBox.Show((IWin32Window)(object)this, "「" + row.Cat.Name + "」选中的字体文件不存在：\r\n" + ((text2 == null) ? text : text2) + "\r\n请重新选择。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)48);
					return;
				}
				if (!Program.ValidateTtf(text2, out var error))
				{
					MessageBox.Show((IWin32Window)(object)this, "「" + row.Cat.Name + "」字体不可用：\r\n" + error, "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)48);
					return;
				}
			}
		}
		try
		{
			((Control)this).Cursor = Cursors.WaitCursor;
			foreach (FontRow row2 in rows)
			{
				string text3 = row2.Keys[((ListControl)row2.Box).SelectedIndex];
				if (Program.IsDefaultFontKey(text3))
				{
					Program.RestoreCategoryFont(row2.Cat);
				}
				else
				{
					Program.ApplyCategoryFont(row2.Cat, Program.ResolveFontSourcePath(text3));
				}
				Program.WriteIni(row2.Cat.IniKey, text3);
			}
		}
		catch (Exception ex)
		{
			((Control)this).Cursor = Cursors.Default;
			MessageBox.Show((IWin32Window)(object)this, "应用字体设置失败：" + ex.Message + "\r\n如游戏正在运行请先退出游戏，或检查 Fonts 目录权限。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)16);
			return;
		}
		((Control)this).Cursor = Cursors.Default;
		MessageBox.Show((IWin32Window)(object)this, "字体设置已应用。\r\n请重新进入游戏后查看效果。\r\n\r\n提示：ElvUI 等插件自带的字体需在插件自身设置中修改。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)64);
		((Form)this).DialogResult = (DialogResult)1;
		((Form)this).Close();
	}

	private void ResetAll()
	{
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Invalid comparison between Unknown and I4
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		if (Program.FindGameProcess() != null)
		{
			MessageBox.Show((IWin32Window)(object)this, "检测到游戏正在运行。\r\n请先退出游戏，再恢复默认字体。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)48);
			return;
		}
		DialogResult val = MessageBox.Show((IWin32Window)(object)this, "确定把聊天、战斗、界面字体全部恢复为客户端默认（有爱字体）吗？", "字体设置", (MessageBoxButtons)4, (MessageBoxIcon)32);
		if ((int)val != 6)
		{
			return;
		}
		try
		{
			((Control)this).Cursor = Cursors.WaitCursor;
			Program.RestoreDefaultGameFont();
			Program.FontCategory[] fontCategories = Program.FontCategories;
			foreach (Program.FontCategory fontCategory in fontCategories)
			{
				Program.WriteIni(fontCategory.IniKey, "default");
			}
		}
		catch (Exception ex)
		{
			((Control)this).Cursor = Cursors.Default;
			MessageBox.Show((IWin32Window)(object)this, "恢复默认字体失败：" + ex.Message + "\r\n如游戏正在运行请先退出游戏，或检查 Fonts 目录权限。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)16);
			return;
		}
		((Control)this).Cursor = Cursors.Default;
		MessageBox.Show((IWin32Window)(object)this, "已全部恢复为默认字体（有爱字体），重新进入游戏后生效。", "字体设置", (MessageBoxButtons)0, (MessageBoxIcon)64);
		((Form)this).DialogResult = (DialogResult)1;
		((Form)this).Close();
	}
}
