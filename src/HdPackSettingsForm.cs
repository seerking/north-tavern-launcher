using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal class HdPackSettingsForm : Form
{
	private HdPackManager.HdManifest manifest;

	private readonly ComboBox sourceBox;

	private readonly ListView listView;

	private readonly Label detailLabel;

	private readonly Label statusLabel;

	private readonly Label laaLabel;

	private readonly Button toggleLaaBtn;

	private readonly Button luxvelumBtn;

	private readonly Button dxvkBtn;

	public HdPackSettingsForm()
	{
		Text = "Project Reforged 高清画质管理";
		ClientSize = new Size(860, 628);
		StartPosition = FormStartPosition.CenterParent;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		BackColor = Color.FromArgb(15, 21, 30);
		ForeColor = Color.FromArgb(230, 232, 236);
		Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);

		Label title = new Label
		{
			Text = "Project Reforged WotLK · 高清画质中心",
			Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
			ForeColor = Color.FromArgb(214, 168, 79),
			AutoSize = true,
			Location = new Point(22, 16)
		};
		Controls.Add(title);

		Label srcLbl = new Label
		{
			Text = "下载源",
			ForeColor = Color.FromArgb(120, 205, 235),
			AutoSize = true,
			Location = new Point(512, 22)
		};
		Controls.Add(srcLbl);

		sourceBox = new ComboBox
		{
			Location = new Point(560, 18),
			Size = new Size(182, 24),
			DropDownStyle = ComboBoxStyle.DropDownList,
			FlatStyle = FlatStyle.Flat,
			BackColor = Color.FromArgb(26, 36, 50),
			ForeColor = Color.FromArgb(230, 232, 236)
		};
		sourceBox.Items.Add("本站镜像 (wow-hd)");
		sourceBox.Items.Add("官方 R2 (Cloudflare)");
		sourceBox.SelectedIndex = HdPackManager.GetSourceMode() == "r2" ? 1 : 0;
		sourceBox.SelectedIndexChanged += delegate
		{
			string mode = sourceBox.SelectedIndex == 1 ? "r2" : "mirror";
			HdPackManager.SaveSourceMode(mode);
			statusLabel.Text = mode == "r2"
				? "已切换下载源：官方 Cloudflare R2 直连。"
				: "已切换下载源：本站镜像（wow-hd.0910.men）。";
		};
		Controls.Add(sourceBox);

		Button refreshBtn = MakeButton("刷新", Color.FromArgb(34, 44, 58), Color.White, 752, 17, 86, 26);
		refreshBtn.Click += delegate
		{
			LoadManifest(showAlert: true);
		};
		Controls.Add(refreshBtn);

		// One-click presets bar
		Label presetLbl = new Label
		{
			Text = "一键预设：",
			ForeColor = Color.FromArgb(255, 196, 84),
			Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold),
			AutoSize = true,
			Location = new Point(24, 62)
		};
		Controls.Add(presetLbl);

		Button recPresetBtn = MakeButton("推荐高清 (A+C+G+B+D+E)", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), 102, 56, 210, 30);
		recPresetBtn.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
		recPresetBtn.Click += delegate
		{
			ApplyPreset(new string[6] { "patch-a", "patch-c", "patch-g", "patch-b", "patch-d", "patch-e" }, "推荐高清", enableLaa: true);
		};
		Controls.Add(recPresetBtn);

		Button litePresetBtn = MakeButton("轻量高清 (A+C+G)", Color.FromArgb(38, 62, 82), Color.White, 322, 56, 168, 30);
		litePresetBtn.Click += delegate
		{
			ApplyPreset(new string[3] { "patch-a", "patch-c", "patch-g" }, "轻量高清", enableLaa: true);
		};
		Controls.Add(litePresetBtn);

		Button restoreBtn = MakeButton("一键还原原版", Color.FromArgb(72, 42, 42), Color.White, 500, 56, 128, 30);
		restoreBtn.Click += OnRestoreAllClick;
		Controls.Add(restoreBtn);

		Label presetTip = new Label
		{
			Text = "支持断点续传 · 自动排队补齐依赖",
			ForeColor = Color.FromArgb(145, 160, 178),
			AutoSize = true,
			Location = new Point(640, 62)
		};
		Controls.Add(presetTip);

		listView = new ListView
		{
			Location = new Point(22, 98),
			Size = new Size(816, 282),
			View = View.Details,
			FullRowSelect = true,
			GridLines = false,
			MultiSelect = false,
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.FromArgb(230, 232, 236),
			BorderStyle = BorderStyle.FixedSingle
		};
		listView.Columns.Add("模块", 204);
		listView.Columns.Add("类别/依赖", 112);
		listView.Columns.Add("版本", 62);
		listView.Columns.Add("状态", 78);
		listView.Columns.Add("大小", 84);
		listView.Columns.Add("简要说明", 266);
		listView.SelectedIndexChanged += delegate
		{
			UpdateDetailPanel();
		};
		Controls.Add(listView);

		detailLabel = new Label
		{
			Location = new Point(22, 390),
			Size = new Size(816, 74),
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.FromArgb(220, 228, 238),
			Padding = new Padding(10, 8, 10, 8),
			Text = "点击上方任意模块可查看完整介绍与依赖关系，或直接使用顶部「一键预设」自动排队下载。"
		};
		Controls.Add(detailLabel);

		Button downloadBtn = MakeButton("下载 / 启用选中（自动补依赖）", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), 22, 476, 214, 34);
		downloadBtn.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
		downloadBtn.Click += OnDownloadOrEnableClick;
		Controls.Add(downloadBtn);

		Button toggleBtn = MakeButton("启用 / 禁用", Color.FromArgb(34, 44, 58), Color.White, 246, 476, 108, 34);
		toggleBtn.Click += OnToggleClick;
		Controls.Add(toggleBtn);

		Button deleteBtn = MakeButton("删除文件", Color.FromArgb(34, 44, 58), Color.White, 364, 476, 94, 34);
		deleteBtn.Click += OnDeleteClick;
		Controls.Add(deleteBtn);

		toggleLaaBtn = MakeButton("开启 4GB (LAA)", Color.FromArgb(32, 62, 82), Color.White, 696, 476, 142, 34);
		toggleLaaBtn.Click += OnToggleLaaClick;
		Controls.Add(toggleLaaBtn);

		luxvelumBtn = MakeButton("安装 Luxvelum (体积雾)", Color.FromArgb(42, 54, 72), Color.White, 22, 520, 200, 34);
		luxvelumBtn.Click += OnLuxvelumClick;
		Controls.Add(luxvelumBtn);

		dxvkBtn = MakeButton("安装 DXVK (AMD 显卡用)", Color.FromArgb(42, 54, 72), Color.White, 232, 520, 210, 34);
		dxvkBtn.Click += OnDxvkClick;
		Controls.Add(dxvkBtn);

		laaLabel = new Label
		{
			Location = new Point(456, 528),
			Size = new Size(382, 22),
			ForeColor = Color.FromArgb(120, 205, 235),
			Text = ""
		};
		Controls.Add(laaLabel);

		statusLabel = new Label
		{
			Location = new Point(24, 572),
			Size = new Size(812, 24),
			ForeColor = Color.FromArgb(160, 172, 188),
			Text = "正在加载高清包清单…"
		};
		Controls.Add(statusLabel);

		Shown += delegate
		{
			LoadManifest(showAlert: false);
			RefreshLaaStatus();
			RefreshAddonButtons();
		};
	}

	private void ApplyPreset(string[] keys, string presetName, bool enableLaa)
	{
		if (manifest == null)
		{
			return;
		}
		List<HdPackManager.HdModule> queueMods = new List<HdPackManager.HdModule>();
		foreach (string k in keys)
		{
			AddWithDependencies(FindModule(k), queueMods);
		}
		List<HdPackDownloadForm.DownloadTask> tasks = new List<HdPackDownloadForm.DownloadTask>();
		int enabledNow = 0;
		foreach (HdPackManager.HdModule m in queueMods)
		{
			HdPackManager.ModuleState st = HdPackManager.GetModuleState(m);
			if (st == HdPackManager.ModuleState.Disabled)
			{
				try
				{
					HdPackManager.EnableModule(m);
					enabledNow++;
				}
				catch
				{
				}
			}
			else if (st == HdPackManager.ModuleState.NotDownloaded)
			{
				string url = HdPackManager.GetDownloadUrl(manifest, m);
				if (!string.IsNullOrWhiteSpace(url))
				{
					tasks.Add(new HdPackDownloadForm.DownloadTask
					{
						Name = m.Name,
						Url = url,
						TargetPath = HdPackManager.GetEnabledPath(m),
						Sha256 = m.Sha256,
						ExpectedSize = m.SizeBytes
					});
				}
			}
		}

		if (enableLaa && !HdPackManager.IsLargeAddressAware(HdPackManager.GetWowExePath()))
		{
			string laaMsg;
			HdPackManager.SetLargeAddressAware(HdPackManager.GetWowExePath(), true, out laaMsg);
			RefreshLaaStatus();
		}

		if (tasks.Count == 0)
		{
			RefreshList();
			statusLabel.Text = string.Format("「{0}」已就绪（新启用 {1} 个模块，重启游戏生效）。", presetName, enabledNow);
			MessageBox.Show(this, string.Format("「{0}」预设模块已全部就绪！", presetName), "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}

		using (HdPackDownloadForm dlg = new HdPackDownloadForm(tasks))
		{
			if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Succeeded)
			{
				statusLabel.Text = string.Format("「{0}」下载完成（共 {1} 个模块，已直接放入 Data 并启用）。", presetName, dlg.CompletedCount);
				MessageBox.Show(this, string.Format("「{0}」已全部下载并启用！重启游戏即可生效。", presetName), "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Information);
			}
			else if (!string.IsNullOrEmpty(dlg.ErrorMessage))
			{
				statusLabel.Text = "队列下载已暂停：" + dlg.ErrorMessage;
			}
		}
		RefreshList();
	}

	private void AddWithDependencies(HdPackManager.HdModule mod, List<HdPackManager.HdModule> list)
	{
		if (mod == null || list.Contains(mod))
		{
			return;
		}
		if (mod.Requires != null)
		{
			foreach (string r in mod.Requires)
			{
				AddWithDependencies(FindModule(r), list);
			}
		}
		if (!list.Contains(mod))
		{
			list.Add(mod);
		}
		if (mod.BundleWith != null)
		{
			foreach (string b in mod.BundleWith)
			{
				AddWithDependencies(FindModule(b), list);
			}
		}
	}

	private void RefreshAddonButtons()
	{
		HdPackManager.ModuleState lx = HdPackManager.GetAddonDllState("Luxvelum.dll");
		luxvelumBtn.Text = lx == HdPackManager.ModuleState.Enabled
			? "禁用 Luxvelum (已启用)"
			: (lx == HdPackManager.ModuleState.Disabled ? "启用 Luxvelum (已禁用)" : "安装 Luxvelum (体积雾)");

		HdPackManager.ModuleState dx = HdPackManager.GetAddonDllState("d3d9.dll");
		dxvkBtn.Text = dx == HdPackManager.ModuleState.Enabled
			? "禁用 DXVK (AMD · 已启用)"
			: (dx == HdPackManager.ModuleState.Disabled ? "启用 DXVK (AMD · 已禁用)" : "安装 DXVK (AMD 显卡用)");
	}

	private void OnLuxvelumClick(object sender, EventArgs e)
	{
		InstallOrToggleAddon("Luxvelum v1.5.2 (体积雾)", "Luxvelum.dll", HdPackManager.LuxvelumZipUrl, preserveExistingIni: true);
	}

	private void OnDxvkClick(object sender, EventArgs e)
	{
		InstallOrToggleAddon("DXVK v3.2.1 x86 (AMD 显卡用)", "d3d9.dll", HdPackManager.DxvkZipUrl, preserveExistingIni: false);
	}

	private void InstallOrToggleAddon(string title, string dllName, string zipUrl, bool preserveExistingIni)
	{
		HdPackManager.ModuleState st = HdPackManager.GetAddonDllState(dllName);
		if (st == HdPackManager.ModuleState.Enabled)
		{
			try
			{
				HdPackManager.ToggleAddonDll(dllName, false);
				statusLabel.Text = "已禁用 " + title + "（重启游戏后生效）。";
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "禁用失败：" + ex.Message, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
			RefreshAddonButtons();
			return;
		}
		if (st == HdPackManager.ModuleState.Disabled)
		{
			try
			{
				HdPackManager.ToggleAddonDll(dllName, true);
				statusLabel.Text = "已启用 " + title + "（重启游戏后生效）。";
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "启用失败：" + ex.Message, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
			RefreshAddonButtons();
			return;
		}

		string tmpZip = Path.Combine(Path.GetTempPath(), "wow_addon_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
		using (HdPackDownloadForm dlg = new HdPackDownloadForm(title, zipUrl, tmpZip, ""))
		{
			if (dlg.ShowDialog(this) != DialogResult.OK || !dlg.Succeeded)
			{
				if (!string.IsNullOrEmpty(dlg.ErrorMessage))
				{
					statusLabel.Text = "下载失败：" + dlg.ErrorMessage;
					MessageBox.Show(this, "下载失败：\r\n" + dlg.ErrorMessage, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				}
				return;
			}
		}
		try
		{
			HdPackManager.ExtractZipToGameDir(tmpZip, preserveExistingIni);
			try
			{
				File.Delete(tmpZip);
			}
			catch
			{
			}
			statusLabel.Text = "已安装并启用 " + title + "（重启游戏后生效）。";
			MessageBox.Show(this, "已成功安装并启用：" + title + "\r\n文件已自动解压到游戏根目录，重启游戏即可生效。", "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Information);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "解压安装失败（请确认游戏已关闭）：\r\n" + ex.Message, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
		RefreshAddonButtons();
	}

	private Button MakeButton(string text, Color bg, Color fg, int x, int y, int w, int h)
	{
		Button b = new Button
		{
			Text = text,
			Location = new Point(x, y),
			Size = new Size(w, h),
			FlatStyle = FlatStyle.Flat,
			BackColor = bg,
			ForeColor = fg
		};
		b.FlatAppearance.BorderSize = 0;
		return b;
	}

	private void LoadManifest(bool showAlert)
	{
		string err;
		manifest = HdPackManager.FetchManifest(HdPackManager.GetManifestUrl(), out err);
		RefreshList();
		if (string.IsNullOrEmpty(err))
		{
			statusLabel.Text = "清单已同步：" + (string.IsNullOrEmpty(manifest.SourceName) ? manifest.ManifestVersion : manifest.SourceName);
		}
		else
		{
			statusLabel.Text = "远端清单暂不可用，已切换至离线模块列表。";
			if (showAlert)
			{
				MessageBox.Show(this, "拉取远端清单失败：\n" + err + "\n\n当前显示内置离线模块列表。", "高清包清单", MessageBoxButtons.OK, MessageBoxIcon.Information);
			}
		}
	}

	private void RefreshList()
	{
		listView.BeginUpdate();
		listView.Items.Clear();
		if (manifest != null)
		{
			foreach (HdPackManager.HdModule m in manifest.Modules)
			{
				HdPackManager.ModuleState st = HdPackManager.GetModuleState(m);
				string stText = st == HdPackManager.ModuleState.Enabled ? "已启用" : (st == HdPackManager.ModuleState.Disabled ? "已禁用" : "未下载");
				ListViewItem item = new ListViewItem(m.Name);
				item.Tag = m;
				item.SubItems.Add(FormatCategoryTag(m));
				item.SubItems.Add(m.Version ?? "");
				item.SubItems.Add(stText);
				item.SubItems.Add(HdPackManager.FormatBytes(m.SizeBytes));
				item.SubItems.Add(m.Description ?? "");
				if (st == HdPackManager.ModuleState.Enabled)
				{
					item.ForeColor = Color.FromArgb(145, 224, 165);
				}
				else if (st == HdPackManager.ModuleState.Disabled)
				{
					item.ForeColor = Color.FromArgb(214, 168, 79);
				}
				listView.Items.Add(item);
			}
		}
		listView.EndUpdate();
		UpdateDetailPanel();
	}

	private string FormatCategoryTag(HdPackManager.HdModule m)
	{
		if (string.Equals(m.Key, "patch-a", StringComparison.OrdinalIgnoreCase))
		{
			return "基础必选";
		}
		if (m.BundleWith != null && m.BundleWith.Length > 0)
		{
			return "套装 B+D+E";
		}
		if (m.Requires != null && m.Requires.Length > 0)
		{
			List<string> shortNames = new List<string>();
			foreach (string r in m.Requires)
			{
				shortNames.Add(r.Replace("patch-", "").ToUpperInvariant());
			}
			return "需依赖 " + string.Join("+", shortNames.ToArray());
		}
		return m.Category ?? "可选";
	}

	private void UpdateDetailPanel()
	{
		if (detailLabel == null)
		{
			return;
		}
		if (listView.SelectedItems.Count == 0)
		{
			detailLabel.Text = "点击上方任意模块可查看完整介绍与依赖关系，或直接使用顶部「一键预设」自动排队下载。\r\n• 推荐预设：Patch-A（基础必选）+ C（生物）+ G（装备）+ B/D/E（环境三件套），并自动开启 4GB (LAA)。";
			return;
		}
		HdPackManager.HdModule m = listView.SelectedItems[0].Tag as HdPackManager.HdModule;
		if (m == null)
		{
			return;
		}
		string depLine;
		if (string.Equals(m.Key, "patch-a", StringComparison.OrdinalIgnoreCase))
		{
			depLine = "【基础必选】Patch-C（生物）和 Patch-U（直立兽人）都依赖此模块。";
		}
		else if (m.BundleWith != null && m.BundleWith.Length > 0)
		{
			depLine = "【绑定套装】点击下载时会自动把 Patch-B、Patch-D、Patch-E 一起加入队列。";
		}
		else if (m.Requires != null && m.Requires.Length > 0)
		{
			List<string> reqNames = new List<string>();
			foreach (string r in m.Requires)
			{
				HdPackManager.HdModule rm = FindModule(r);
				reqNames.Add(rm != null ? rm.Name : r);
			}
			depLine = "【依赖要求】点击下载时会自动先补齐：" + string.Join("、", reqNames.ToArray()) + "。";
		}
		else
		{
			depLine = "【独立模块】无前置依赖，可按喜好单独下载启用。";
		}
		detailLabel.Text = string.Format("【{0}】 v{1} · {2} · 文件：{3}\r\n{4}\r\n{5}", m.Name, m.Version, HdPackManager.FormatBytes(m.SizeBytes), m.FileName, m.Description, depLine);
	}

	private void RefreshLaaStatus()
	{
		bool laa = HdPackManager.IsLargeAddressAware(HdPackManager.GetWowExePath());
		if (laa)
		{
			laaLabel.Text = "Wow.exe：已开启 4GB (LAA) 内存补丁";
			toggleLaaBtn.Text = "关闭 4GB (LAA)";
		}
		else
		{
			laaLabel.Text = "Wow.exe：未开启 4GB (LAA)（高清包推荐开启）";
			toggleLaaBtn.Text = "开启 4GB (LAA)";
		}
	}

	private HdPackManager.HdModule GetSelectedModule()
	{
		if (listView.SelectedItems.Count == 0)
		{
			MessageBox.Show(this, "请先在列表中选择一个模块。", "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return null;
		}
		return listView.SelectedItems[0].Tag as HdPackManager.HdModule;
	}

	private void OnDownloadOrEnableClick(object sender, EventArgs e)
	{
		HdPackManager.HdModule mod = GetSelectedModule();
		if (mod == null)
		{
			return;
		}
		List<HdPackManager.HdModule> queueMods = new List<HdPackManager.HdModule>();
		AddWithDependencies(mod, queueMods);

		List<HdPackDownloadForm.DownloadTask> tasks = new List<HdPackDownloadForm.DownloadTask>();
		int enabledNow = 0;
		foreach (HdPackManager.HdModule m in queueMods)
		{
			HdPackManager.ModuleState st = HdPackManager.GetModuleState(m);
			if (st == HdPackManager.ModuleState.Disabled)
			{
				try
				{
					HdPackManager.EnableModule(m);
					enabledNow++;
				}
				catch
				{
				}
			}
			else if (st == HdPackManager.ModuleState.NotDownloaded)
			{
				string url = HdPackManager.GetDownloadUrl(manifest, m);
				if (!string.IsNullOrWhiteSpace(url))
				{
					tasks.Add(new HdPackDownloadForm.DownloadTask
					{
						Name = m.Name,
						Url = url,
						TargetPath = HdPackManager.GetEnabledPath(m),
						Sha256 = m.Sha256,
						ExpectedSize = m.SizeBytes
					});
				}
			}
		}

		if (tasks.Count == 0)
		{
			RefreshList();
			statusLabel.Text = enabledNow > 0
				? string.Format("已启用 {0} 个模块（含依赖），重启游戏后生效。", enabledNow)
				: (mod.Name + " 及其依赖均已启用。");
			return;
		}

		using (HdPackDownloadForm dlg = new HdPackDownloadForm(tasks))
		{
			if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Succeeded)
			{
				statusLabel.Text = string.Format("已完成队列下载（{0} 个模块，已放入 Data 并启用）。", dlg.CompletedCount);
			}
			else if (!string.IsNullOrEmpty(dlg.ErrorMessage))
			{
				statusLabel.Text = "下载已暂停：" + dlg.ErrorMessage;
			}
		}
		RefreshList();
	}

	private void OnToggleClick(object sender, EventArgs e)
	{
		HdPackManager.HdModule mod = GetSelectedModule();
		if (mod == null)
		{
			return;
		}
		HdPackManager.ModuleState st = HdPackManager.GetModuleState(mod);
		if (st == HdPackManager.ModuleState.NotDownloaded)
		{
			MessageBox.Show(this, "该模块尚未下载。", "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		if (st == HdPackManager.ModuleState.Enabled)
		{
			try
			{
				HdPackManager.DisableModule(mod);
				statusLabel.Text = "已禁用：" + mod.Name + "（重启游戏后生效）。";
				RefreshList();
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "禁用失败：" + ex.Message, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
		}
		else
		{
			try
			{
				HdPackManager.EnableModule(mod);
				statusLabel.Text = "已启用：" + mod.Name + "（重启游戏后生效）。";
				RefreshList();
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "启用失败：" + ex.Message, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
		}
	}

	private void OnDeleteClick(object sender, EventArgs e)
	{
		HdPackManager.HdModule mod = GetSelectedModule();
		if (mod == null)
		{
			return;
		}
		if (HdPackManager.GetModuleState(mod) == HdPackManager.ModuleState.NotDownloaded)
		{
			return;
		}
		if (MessageBox.Show(this, "确定删除本地文件 " + mod.FileName + " 吗？", "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
		{
			return;
		}
		try
		{
			HdPackManager.DeleteModuleFiles(mod);
			statusLabel.Text = "已删除：" + mod.FileName;
			RefreshList();
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "删除失败：" + ex.Message, "北境酒馆登录器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
	}

	private void OnRestoreAllClick(object sender, EventArgs e)
	{
		if (MessageBox.Show(this, "将禁用所有已启用的高清包模块（保留本地文件，不会删除）。是否继续？", "一键还原原版", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
		{
			return;
		}
		int count = 0;
		if (manifest != null)
		{
			foreach (HdPackManager.HdModule m in manifest.Modules)
			{
				if (HdPackManager.GetModuleState(m) == HdPackManager.ModuleState.Enabled)
				{
					try
					{
						HdPackManager.DisableModule(m);
						count++;
					}
					catch
					{
					}
				}
			}
		}
		statusLabel.Text = string.Format("已禁用 {0} 个高清模块，已还原为原版画质。", count);
		RefreshList();
	}

	private void OnToggleLaaClick(object sender, EventArgs e)
	{
		string exe = HdPackManager.GetWowExePath();
		bool current = HdPackManager.IsLargeAddressAware(exe);
		string msg;
		HdPackManager.SetLargeAddressAware(exe, !current, out msg);
		statusLabel.Text = msg;
		RefreshLaaStatus();
		MessageBox.Show(this, msg, "4GB (LAA) 补丁", MessageBoxButtons.OK, MessageBoxIcon.Information);
	}

	private HdPackManager.HdModule FindModule(string key)
	{
		if (manifest == null)
		{
			return null;
		}
		foreach (HdPackManager.HdModule m in manifest.Modules)
		{
			if (string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase))
			{
				return m;
			}
		}
		return null;
	}
}
