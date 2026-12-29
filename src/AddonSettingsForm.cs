using System;
using System.Diagnostics;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Threading;

internal class AddonSettingsForm : Form
{
	private AddonManager.AddonManifest manifest;

	private readonly ListView listView;

	private bool viewLocalMode = false;
	private readonly Button modeSwitchBtn;
	private readonly Button localBtn1;
	private readonly Button localBtn2;
	private Button btnInstall;
	private Button btnUninstall;
	private Button btnUpdateAll;

	private readonly Label detailLabel;

	private readonly Label statusLabel;

	private readonly ProgressBar progressBar;

	private volatile bool busy;

	public AddonSettingsForm()
	{
		Text = "插件管理 · 自动安装至 Interface\\AddOns";
		ClientSize = new Size(800, 500);
		StartPosition = FormStartPosition.CenterParent;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		BackColor = Color.FromArgb(15, 21, 30);
		ForeColor = Color.FromArgb(230, 232, 236);
		Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);

		Label title = new Label
		{
			Text = "推荐插件管理（自动解压到插件目录）",
			Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
			ForeColor = Color.FromArgb(214, 168, 79),
			AutoSize = true,
			Location = new Point(22, 16)
		};
		Controls.Add(title);

		Label sub = new Label
		{
			Text = "安装后直接进入游戏，在角色选择界面左下角「插件」中启用即可使用。",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = true,
			Location = new Point(24, 48)
		};
		Controls.Add(sub);

		Button refreshBtn = MakeButton("刷新列表", Color.FromArgb(34, 44, 58), Color.White, 686, 20, 92, 28);
		refreshBtn.Click += delegate { LoadManifest(showAlert: true); };
		Controls.Add(refreshBtn);

		listView = new ListView
		{
			Location = new Point(22, 82),
			Size = new Size(756, 224),
			View = View.Details,
			FullRowSelect = true,
			GridLines = false,
			MultiSelect = false,
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.FromArgb(230, 232, 236),
			BorderStyle = BorderStyle.FixedSingle
		};
		listView.Columns.Add("插件名称", 250);
		listView.Columns.Add("分类", 96);
		listView.Columns.Add("版本", 76);
		listView.Columns.Add("状态", 84);
		listView.Columns.Add("大小", 86);
		listView.Columns.Add("简要说明", 156);
		listView.SelectedIndexChanged += delegate { UpdateDetail(); };
		Controls.Add(listView);

		detailLabel = new Label
		{
			Location = new Point(22, 316),
			Size = new Size(756, 68),
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.FromArgb(220, 228, 238),
			Padding = new Padding(10, 8, 10, 8),
			Text = "点击上方任意插件，可查看简单用法与完整介绍，并一键下载安装到 Interface\\AddOns\\。"
		};
		Controls.Add(detailLabel);

		Button installBtn = MakeButton("下载 / 更新选中插件", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), 22, 398, 174, 36);
		installBtn.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
		installBtn.Click += OnInstallClick;
		Controls.Add(installBtn);

		Button uninstallBtn = MakeButton("删除选中插件", Color.FromArgb(72, 42, 42), Color.White, 208, 398, 108, 36);
		uninstallBtn.Click += OnUninstallClick;
		Controls.Add(uninstallBtn);

		Button openDirBtn = MakeButton("打开 AddOns 目录", Color.FromArgb(34, 44, 58), Color.White, 328, 398, 146, 36);
		openDirBtn.Click += delegate
		{
			string dir = AddonManager.GetAddOnsDir();
			Directory.CreateDirectory(dir);
			Process.Start("explorer.exe", dir);
		};
		Controls.Add(openDirBtn);

		Button updateAllBtn = MakeButton("一键安装 / 更新全部", Color.FromArgb(38, 82, 62), Color.White, 486, 398, 292, 36);
		updateAllBtn.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
		updateAllBtn.Click += OnUpdateAllClick;
		Controls.Add(updateAllBtn);
		btnInstall = installBtn;
		btnUninstall = uninstallBtn;
		btnUpdateAll = updateAllBtn;

		modeSwitchBtn = MakeButton("查看官网推荐清单", Color.FromArgb(38, 48, 62), Color.FromArgb(235, 190, 105), 560, 20, 118, 28);
		modeSwitchBtn.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
		modeSwitchBtn.Visible = false;

		localBtn1 = MakeButton("移出停用（备份）", Color.FromArgb(72, 42, 42), Color.White, 22, 398, 210, 34);
		localBtn1.Click += OnLocalDisableClick;
		localBtn1.Visible = false;

		localBtn2 = MakeButton("恢复选中备份插件", Color.FromArgb(38, 82, 62), Color.White, 222, 398, 176, 34);
		localBtn2.Click += OnLocalRestoreClick;
		localBtn2.Visible = false;

		ApplyViewMode();


		progressBar = new ProgressBar
		{
			Location = new Point(24, 474),
			Size = new Size(752, 14),
			Style = ProgressBarStyle.Continuous,
			Visible = false
		};
		Controls.Add(progressBar);

		statusLabel = new Label
		{
			Location = new Point(24, 448),
			Size = new Size(752, 24),
			ForeColor = Color.FromArgb(160, 172, 188),
			Text = "正在同步插件清单…"
		};
		Controls.Add(statusLabel);

		Shown += delegate { UiTheme.ApplyAmberProgressBar(progressBar); LoadManifest(showAlert: false); };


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
			ForeColor = fg,
			Cursor = Cursors.Hand
		};
		b.FlatAppearance.BorderSize = 0;
		return b;
	}

	public void RefreshPage()
	{
		LoadManifest(showAlert: false);
	}

	private void LoadManifest(bool showAlert)
	{
		string err;
		manifest = AddonManager.FetchManifest(out err);
		RefreshList();
		if (viewLocalMode) return;
		if (string.IsNullOrEmpty(err))
		{
			int unknown;
			int updates = AddonManager.CountUpdates(manifest, out unknown);
			string extra = "";
			if (updates > 0)
			{
				extra += "，" + updates + " 个插件有更新";
			}
			if (unknown > 0)
			{
				extra += "，" + unknown + " 个版本未知，建议更新一次";
			}
			statusLabel.Text = "插件清单已同步（" + manifest.Addons.Count + " 个可用插件" + extra + "）。";
			statusLabel.ForeColor = (updates > 0 || unknown > 0)
				? Color.FromArgb(255, 196, 84)
				: Color.FromArgb(160, 172, 188);
		}
		else
		{
			statusLabel.Text = "远端清单暂不可用，已加载内置插件列表。";
			if (showAlert)
			{
				MessageBox.Show(this, "拉取远端插件清单失败：\n" + err, "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Information);
			}
		}
	}

	private void ApplyViewMode()
	{
		viewLocalMode = false;
		modeSwitchBtn.Visible = false;
		if (btnInstall != null) btnInstall.Visible = true;
		if (btnUninstall != null) btnUninstall.Visible = true;
		if (btnUpdateAll != null) btnUpdateAll.Visible = true;
		if (localBtn1 != null) localBtn1.Visible = false;
		if (localBtn2 != null) localBtn2.Visible = false;
		if (listView.Columns.Count != 6)
		{
			listView.Columns.Clear();
			listView.Columns.Add("插件名称", 250);
			listView.Columns.Add("分类", 96);
			listView.Columns.Add("版本", 76);
			listView.Columns.Add("状态", 84);
			listView.Columns.Add("大小", 86);
			listView.Columns.Add("简要说明", 156);
		}
	}

		private void RefreshLocalList()
	{
		if (IsDisposed) return;
		List<AddonManager.LocalAddonEntry> entries;
		try { entries = AddonManager.ScanLocalAddons(manifest); }
		catch { entries = new List<AddonManager.LocalAddonEntry>(); }

		int active = 0, manifestCnt = 0, localCnt = 0, bakCnt = 0;
		listView.BeginUpdate();
		listView.Items.Clear();
		foreach (AddonManager.LocalAddonEntry e in entries)
		{
			string srcStatus;
			Color fore;
			if (e.IsBackup)
			{
				bakCnt++;
				srcStatus = "已停用（在备份目录，可恢复）";
				fore = Color.FromArgb(150, 162, 178);
			}
			else if (e.InManifest)
			{
				active++; manifestCnt++;
				srcStatus = "已安装 · 官网清单插件";
				fore = Color.FromArgb(145, 224, 165);
			}
			else
			{
				active++; localCnt++;
				srcStatus = "已安装 · 本地自装/整合包";
				fore = Color.FromArgb(240, 202, 128);
			}
			ListViewItem item = new ListViewItem(e.FolderName);
			item.Tag = e;
			item.SubItems.Add(string.IsNullOrEmpty(e.TocTitle) ? "（无 .toc 标题）" : e.TocTitle);
			item.SubItems.Add(string.IsNullOrEmpty(e.TocVersion) ? "-" : e.TocVersion);
			item.SubItems.Add(AddonManager.FormatSizeFriendly(e.SizeBytes));
			item.SubItems.Add(srcStatus);
			item.ForeColor = fore;
			listView.Items.Add(item);
		}
		listView.EndUpdate();

		statusLabel.Text = "本地实装扫描：启用中 " + active + " 个（官网清单内 " + manifestCnt + " · 本地自装/整合包 " + localCnt + "），已移出备份停用 " + bakCnt + " 个。目录：" + Program.RootDir;
		statusLabel.ForeColor = Color.FromArgb(160, 172, 188);
		UpdateDetail();
	}

	private void OnLocalDisableClick(object sender, EventArgs e)
	{
		AddonManager.LocalAddonEntry le = null;
		if (listView.SelectedItems.Count > 0) le = listView.SelectedItems[0].Tag as AddonManager.LocalAddonEntry;
		if (le == null || le.IsBackup)
		{
			statusLabel.Text = "请先选中一行「已安装」状态的插件，再点「移出停用（备份）」。";
			statusLabel.ForeColor = Color.FromArgb(255, 196, 84);
			return;
		}
		if (MessageBox.Show(this, "确定把插件文件夹「" + le.FolderName + "」移出 Interface\\AddOns 停用吗？\r\n\r\n文件不会删除，会完整移入 Interface\\_AddonBackup 备份目录，以后可随时点「恢复选中备份插件」还原。", "移出停用插件", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
		{
			return;
		}
		string err;
		if (AddonManager.MoveLocalAddonToBackup(le.FolderName, out err))
		{
			RefreshLocalList();
			statusLabel.Text = "已移出停用：" + le.FolderName + "（文件已完整备份至 Interface\\_AddonBackup，重进游戏生效）。";
			statusLabel.ForeColor = Color.FromArgb(145, 224, 165);
		}
		else
		{
			MessageBox.Show(this, "移出失败：\r\n" + err, "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
	}

	private void OnLocalRestoreClick(object sender, EventArgs e)
	{
		AddonManager.LocalAddonEntry le = null;
		if (listView.SelectedItems.Count > 0) le = listView.SelectedItems[0].Tag as AddonManager.LocalAddonEntry;
		if (le == null || !le.IsBackup)
		{
			statusLabel.Text = "请在列表中选中「已停用（在备份目录，可恢复）」那一行，再点恢复。";
			statusLabel.ForeColor = Color.FromArgb(255, 196, 84);
			return;
		}
		string err;
		if (AddonManager.RestoreLocalAddonFromBackup(le.FolderName, out err))
		{
			RefreshLocalList();
			statusLabel.Text = "已恢复回 Interface\\AddOns：" + le.FolderName + "（重进游戏生效）。";
			statusLabel.ForeColor = Color.FromArgb(145, 224, 165);
		}
		else
		{
			MessageBox.Show(this, "恢复未执行：\r\n" + err, "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
	}

	private void RefreshList()
	{
		if (viewLocalMode)
		{
			RefreshLocalList();
			return;
		}
		listView.BeginUpdate();
		listView.Items.Clear();
		if (manifest != null)
		{
			foreach (AddonManager.AddonItem a in manifest.Addons)
			{
				AddonManager.AddonState state = AddonManager.GetState(a);
				ListViewItem item = new ListViewItem(a.Name);
				item.Tag = a;
				item.SubItems.Add(a.Category ?? "");
				item.SubItems.Add(a.Version ?? "");
				item.SubItems.Add(StateText(state));
				item.SubItems.Add(HdPackManager.FormatBytes(a.SizeBytes));
				item.SubItems.Add(a.Description ?? "");
				Color subCol = Color.FromArgb(196, 206, 218);
				item.UseItemStyleForSubItems = false;
				if (state == AddonManager.AddonState.UpdateAvailable)
				{
					subCol = Color.FromArgb(255, 196, 84);
					item.Font = new Font(listView.Font, FontStyle.Bold);
				}
				else if (state == AddonManager.AddonState.UnknownVersion)
				{
					subCol = Color.FromArgb(240, 220, 160);
				}
				else if (state == AddonManager.AddonState.UpToDate)
				{
					subCol = Color.FromArgb(145, 224, 165);
				}
				for (int ci = 0; ci < item.SubItems.Count; ci++) item.SubItems[ci].ForeColor = (ci == 3) ? subCol : Color.FromArgb(196, 206, 218);
				listView.Items.Add(item);
			}
		}
		listView.EndUpdate();
		UpdateDetail();
	}

	private void UpdateDetail()
	{
		if (viewLocalMode)
		{
			if (listView.SelectedItems.Count == 0 || listView.SelectedItems[0].Tag as AddonManager.LocalAddonEntry == null)
			{
				detailLabel.Text = "本地实装列表直接读取当前客户端 Interface\\AddOns 下真实存在的插件目录（含手动安装和大脚整合包）。停用只移动到 Interface\\_AddonBackup 备份，绝不删文件。";
				return;
			}
			AddonManager.LocalAddonEntry le = (AddonManager.LocalAddonEntry)listView.SelectedItems[0].Tag;
			string stateDesc = le.IsBackup ? "已移出停用（位于备份目录）" : "在 AddOns 目录中（游戏会加载）";
			string extra = le.InManifest ? "官网清单插件：" + le.ManifestName : "本地自装/整合包插件（不在官网推荐清单内）";
			detailLabel.Text = string.Format("【{0}】 标题：{1} · 版本 {2} · 大小 {3}\r\n状态：{4} · {5}\r\n路径：{6}{7}{8}", le.FolderName, le.TocTitle, string.IsNullOrEmpty(le.TocVersion) ? "-" : le.TocVersion, HdPackManager.FormatBytes(le.SizeBytes), stateDesc, extra, le.FullPath, string.IsNullOrEmpty(le.TocAuthor) ? "" : "\r\n作者：" + le.TocAuthor, string.IsNullOrEmpty(le.TocNotes) ? "" : " · 说明：" + le.TocNotes);
			if (detailLabel.Text.Length > 260) detailLabel.Text = detailLabel.Text.Substring(0, 260) + "…";
			return;
		}
		if (listView.SelectedItems.Count == 0)
		{
			detailLabel.Text = "点击上方任意插件，可查看简单用法与完整介绍，并一键下载安装到 Interface\\AddOns\\。";
			return;
		}
		AddonManager.AddonItem a = listView.SelectedItems[0].Tag as AddonManager.AddonItem;
		if (a == null)
		{
			return;
		}
		string folderInfo = (a.Folders != null && a.Folders.Length > 0) ? string.Join("、", a.Folders) : a.Key;
		AddonManager.AddonState state = AddonManager.GetState(a);
		string stateInfo = StateText(state);
		if (state == AddonManager.AddonState.UpdateAvailable)
		{
			stateInfo += "（本地 rev " + AddonManager.GetLocalRev(a) + " → 最新 rev " + a.Rev + "，点「下载 / 更新选中插件」或「一键更新全部」）";
		}
		else if (state == AddonManager.AddonState.UnknownVersion)
		{
			stateInfo += "（无本地版本记录，建议更新一次以便以后提示）";
		}
		string usageText = string.IsNullOrWhiteSpace(a.Usage) ? "" : "\r\n用法：" + a.Usage;
		detailLabel.Text = string.Format("【{0}】 v{1} · {2} · 状态：{3} · 目标目录：Interface\\AddOns\\{4}{5}\r\n{6}", a.Name, a.Version, HdPackManager.FormatBytes(a.SizeBytes), stateInfo, folderInfo, usageText, a.Description);
	}

	private AddonManager.AddonItem GetSelected()
	{
		if (listView.SelectedItems.Count == 0)
		{
			MessageBox.Show(this, "请先在列表中选择一个插件。", "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return null;
		}
		return listView.SelectedItems[0].Tag as AddonManager.AddonItem;
	}

	private static string StateText(AddonManager.AddonState state)
	{
		switch (state)
		{
			case AddonManager.AddonState.UpToDate:
				return "已安装";
			case AddonManager.AddonState.UpdateAvailable:
				return "有更新";
			case AddonManager.AddonState.UnknownVersion:
				return "版本未知";
			default:
				return "未安装";
		}
	}

	// Inline install with in-page progress; no download dialog, no success popup.
	private void ShowProgress(string text, int pct)
	{
		try
		{
			if (IsDisposed || !IsHandleCreated) return;
			BeginInvoke((MethodInvoker)delegate
			{
				progressBar.Visible = true;
				statusLabel.Text = text;
				if (pct >= 0)
				{
					progressBar.Style = ProgressBarStyle.Continuous;
					progressBar.Value = Math.Max(0, Math.Min(100, pct));
				}
				else progressBar.Style = ProgressBarStyle.Marquee;
			});
		}
		catch { }
	}

	private void FinishProgress(string text, bool warn)
	{
		try
		{
			if (IsDisposed || !IsHandleCreated) return;
			BeginInvoke((MethodInvoker)delegate
			{
				progressBar.Style = ProgressBarStyle.Continuous;
				progressBar.Value = 100;
				statusLabel.Text = text;
				statusLabel.ForeColor = warn ? Color.FromArgb(255, 196, 84) : Color.FromArgb(145, 224, 165);
				RefreshList();
			});
		}
		catch { }
	}

	private void OnInstallClick(object sender, EventArgs e)
	{
		AddonManager.AddonItem a = GetSelected();
		if (a == null || busy) return;
		busy = true;
		ThreadPool.QueueUserWorkItem(delegate
		{
			string error;
			bool ok = AddonManager.InstallInline(a, delegate(string stage, int pct) { ShowProgress(stage + "…", pct); }, out error);
			busy = false;
			if (ok) FinishProgress("已安装：" + a.Name + "（直接进游戏启用即可）。", false);
			else
			{
				FinishProgress("安装失败：" + error, true);
				try { BeginInvoke((MethodInvoker)delegate { MessageBox.Show(this, "安装失败：\r\n" + error, "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Warning); }); } catch { }
			}
		});
	}

	private void OnUpdateAllClick(object sender, EventArgs e)
	{
		if (manifest == null || busy) return;
		List<AddonManager.AddonItem> targets = new List<AddonManager.AddonItem>();
		foreach (AddonManager.AddonItem a in manifest.Addons)
		{
			AddonManager.AddonState state = AddonManager.GetState(a);
			if (state != AddonManager.AddonState.UpToDate)
				targets.Add(a);
		}
		if (targets.Count == 0)
		{
			statusLabel.Text = "官网全部插件均已安装且为最新版本。";
			return;
		}
		busy = true;
		ThreadPool.QueueUserWorkItem(delegate
		{
			int ok = 0;
			List<string> failed = new List<string>();
			for (int i = 0; i < targets.Count; i++)
			{
				AddonManager.AddonItem a = targets[i];
				int idx = i;
				string error;
				bool done = AddonManager.InstallInline(a, delegate(string stage, int pct)
				{
					ShowProgress(stage + "（" + (idx + 1) + "/" + targets.Count + "）…", pct);
				}, out error);
				if (done) ok++; else failed.Add(a.Name + "（" + error + "）");
			}
			busy = false;
			FinishProgress("一键安装/更新完成：成功 " + ok + " 个" + (failed.Count > 0 ? "，失败 " + failed.Count + " 个" : "，已是最新") + "。", failed.Count > 0);
			if (failed.Count > 0)
			{
				try { BeginInvoke((MethodInvoker)delegate { MessageBox.Show(this, "更新失败：\r\n" + string.Join("\r\n", failed.ToArray()), "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Warning); }); } catch { }
			}
		});
	}

	private void OnUninstallClick(object sender, EventArgs e)
	{
		if (busy) return;
		AddonManager.AddonItem a = GetSelected();
		if (a == null) return;
		if (!AddonManager.IsInstalled(a))
		{
			statusLabel.Text = "「" + a.Name + "」当前未安装，无需删除。";
			statusLabel.ForeColor = Color.FromArgb(160, 172, 188);
			return;
		}
		if (MessageBox.Show(this, "确定删除插件「" + a.Name + "」吗？\r\n\r\n将直接从 Interface\\AddOns 删除对应的本地插件目录（不做备份保留），删除后需要时可随时重新下载安装。", "删除选中插件", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
		{
			return;
		}
		try
		{
			AddonManager.UninstallAddon(a);
			statusLabel.Text = "已删除插件：" + a.Name;
			statusLabel.ForeColor = Color.FromArgb(145, 224, 165);
			RefreshList();
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "删除失败：" + ex.Message, "插件管理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
	}
}
