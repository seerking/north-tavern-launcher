using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// 云端同步窗体：游戏账号登录（密码不落盘、token 只存内存），
// 上传本机配置 / 恢复云端版本。游戏运行中禁止上传与恢复。
internal class SyncSettingsForm : Form
{
	private readonly TextBox userBox;
	private readonly TextBox passBox;
	private readonly Button loginBtn;
	private readonly Label loginStatus;
	private readonly CheckBox rememberCheck;
	private readonly TextBox deviceNameBox;
	private readonly Label deviceInfoLabel;
	private readonly Button logoutBtn;
	private readonly Label summaryLabel;
	private readonly Button uploadBtn;
	private readonly Button cancelUploadBtn;
	private readonly ListView versionList;
	private readonly Button refreshBtn;
	private readonly Button restoreBtn;
	private readonly CheckBox graphicsCheck;
	private readonly ProgressBar progressBar;
	private readonly Label statusLabel;

	private string token;
	private string account;
	private AddonManager.AddonManifest manifest;
	private SyncManager.PackageInfo packageInfo;
	private bool busy;
	private bool uploading;

	public SyncSettingsForm()
	{
		Text = "云端同步 · 插件 / 字体 / 配置";
		ClientSize = new Size(720, 614);
		StartPosition = FormStartPosition.CenterParent;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		BackColor = Color.FromArgb(15, 21, 30);
		ForeColor = Color.FromArgb(230, 232, 236);
		Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);

		Label title = new Label
		{
			Text = "云端同步",
			Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
			ForeColor = Color.FromArgb(214, 168, 79),
			AutoSize = true,
			Location = new Point(22, 14)
		};
		Controls.Add(title);

		Label sub = new Label
		{
			Text = "用 wow.0910.men 游戏账号登录。配置包存私有云端，换电脑登录同一账号即可恢复。密码不保存，记住登录为本机加密。",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = true,
			Location = new Point(24, 44)
		};
		Controls.Add(sub);

		Label userLbl = MakeLabel("账号", 24, 78);
		Controls.Add(userLbl);
		userBox = new TextBox
		{
			Location = new Point(64, 74),
			Size = new Size(160, 26),
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.White,
			BorderStyle = BorderStyle.FixedSingle,
			Text = Program.ReadIni("sync_username", "")
		};
		Controls.Add(userBox);

		Label passLbl = MakeLabel("密码", 238, 78);
		Controls.Add(passLbl);
		passBox = new TextBox
		{
			Location = new Point(278, 74),
			Size = new Size(160, 26),
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.White,
			BorderStyle = BorderStyle.FixedSingle,
			UseSystemPasswordChar = true
		};
		passBox.KeyDown += delegate(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Enter) OnLoginClick();
		};
		Controls.Add(passBox);

		loginBtn = MakeButton("登录", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), 452, 73, 84, 28);
		loginBtn.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
		loginBtn.Click += delegate { OnLoginClick(); };
		Controls.Add(loginBtn);

		loginStatus = new Label
		{
			Text = "未登录",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = false,
			Location = new Point(548, 78),
			Size = new Size(150, 22)
		};
		Controls.Add(loginStatus);

		rememberCheck = new CheckBox
		{
			Text = "记住登录（本机加密保存，30 天内免输密码）",
			ForeColor = Color.FromArgb(220, 228, 238),
			AutoSize = true,
			Checked = true,
			Location = new Point(64, 106)
		};
		Controls.Add(rememberCheck);

		logoutBtn = MakeButton("退出登录", Color.FromArgb(34, 44, 58), Color.White, 620, 102, 78, 26);
		logoutBtn.Enabled = false;
		logoutBtn.Click += delegate { OnLogoutClick(); };
		Controls.Add(logoutBtn);

		Label deviceLbl = MakeLabel("本机设备名", 24, 140);
		Controls.Add(deviceLbl);
		deviceNameBox = new TextBox
		{
			Location = new Point(104, 136),
			Size = new Size(180, 26),
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.White,
			BorderStyle = BorderStyle.FixedSingle,
			MaxLength = 32,
			Text = SyncManager.GetDeviceName()
		};
		Controls.Add(deviceNameBox);
		deviceInfoLabel = new Label
		{
			Text = "分辨率 " + (SyncManager.GetResolution().Length > 0 ? SyncManager.GetResolution() : "未知")
				+ "。每台电脑单独备份、互不覆盖；改名后新上传用新名。",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = true,
			Location = new Point(296, 140)
		};
		Controls.Add(deviceInfoLabel);

		Label uploadTitle = MakeSection("上传本机配置", 174);
		Controls.Add(uploadTitle);
		summaryLabel = new Label
		{
			Text = "正在统计本机配置…",
			ForeColor = Color.FromArgb(220, 228, 238),
			BackColor = Color.FromArgb(22, 30, 42),
			Padding = new Padding(10, 8, 10, 8),
			Location = new Point(22, 202),
			Size = new Size(676, 58)
		};
		Controls.Add(summaryLabel);

		uploadBtn = MakeButton("上传本机配置到云端", Color.FromArgb(38, 82, 62), Color.White, 22, 268, 190, 36);
		uploadBtn.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
		uploadBtn.Enabled = false;
		uploadBtn.Click += delegate { OnUploadClick(); };
		Controls.Add(uploadBtn);

		cancelUploadBtn = MakeButton("取消上传", Color.FromArgb(34, 44, 58), Color.White, 222, 268, 90, 36);
		cancelUploadBtn.Enabled = false;
		cancelUploadBtn.Click += delegate
		{
			cancelUploadBtn.Enabled = false;
			statusLabel.Text = "正在取消上传…";
			SyncManager.RequestCancelUpload();
		};
		Controls.Add(cancelUploadBtn);

		Label uploadNote = new Label
		{
			Text = "每台设备各自保留最近 3 个版本，单包上限 200 MB。大包分片上传，中断可断点续传。",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = true,
			Location = new Point(322, 278)
		};
		Controls.Add(uploadNote);

		Label restoreTitle = MakeSection("恢复云端配置", 318);
		Controls.Add(restoreTitle);

		refreshBtn = MakeButton("刷新版本列表", Color.FromArgb(34, 44, 58), Color.White, 584, 314, 114, 28);
		refreshBtn.Enabled = false;
		refreshBtn.Click += delegate { RefreshVersions(); };
		Controls.Add(refreshBtn);

		versionList = new ListView
		{
			Location = new Point(22, 348),
			Size = new Size(676, 106),
			View = View.Details,
			FullRowSelect = true,
			GridLines = false,
			MultiSelect = false,
			BackColor = Color.FromArgb(22, 30, 42),
			ForeColor = Color.FromArgb(230, 232, 236),
			BorderStyle = BorderStyle.FixedSingle
		};
		versionList.Columns.Add("上传时间", 170);
		versionList.Columns.Add("来源设备", 190);
		versionList.Columns.Add("分辨率", 110);
		versionList.Columns.Add("大小", 90);
		versionList.Columns.Add("校验", 100);
		Controls.Add(versionList);

		graphicsCheck = new CheckBox
		{
			Text = "同步画质设置（覆盖本机 Config.wtf，分辨率等）",
			ForeColor = Color.FromArgb(220, 228, 238),
			AutoSize = true,
			Location = new Point(24, 462)
		};
		Controls.Add(graphicsCheck);

		restoreBtn = MakeButton("恢复选中版本", Color.FromArgb(214, 168, 79), Color.FromArgb(28, 30, 34), 22, 488, 160, 36);
		restoreBtn.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
		restoreBtn.Enabled = false;
		restoreBtn.Click += delegate { OnRestoreClick(); };
		Controls.Add(restoreBtn);

		Label restoreNote = new Label
		{
			Text = "恢复前自动备份本机 WTF。清单插件缺失/旧版会自动按清单下载。",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = true,
			Location = new Point(196, 498)
		};
		Controls.Add(restoreNote);

		progressBar = new ProgressBar
		{
			Location = new Point(22, 532),
			Size = new Size(676, 18),
			Minimum = 0,
			Maximum = 100,
			Value = 0
		};
		Controls.Add(progressBar);

		statusLabel = new Label
		{
			Text = "就绪。",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = false,
			Location = new Point(24, 558),
			Size = new Size(676, 40)
		};
		Controls.Add(statusLabel);

		Shown += delegate
		{
			LoadLocalSummary();
			string savedAccount, savedToken;
			if (SyncManager.LoadSavedLogin(out savedAccount, out savedToken))
			{
				token = savedToken;
				account = savedAccount;
				userBox.Text = account;
				loginStatus.Text = "已登录：" + account;
				loginStatus.ForeColor = Color.FromArgb(120, 220, 160);
				SetBusy(false, "已恢复记住的登录。");
				RefreshVersions();
			}
		};
	}

	private Label MakeLabel(string text, int x, int y)
	{
		return new Label
		{
			Text = text,
			ForeColor = Color.FromArgb(220, 228, 238),
			AutoSize = true,
			Location = new Point(x, y)
		};
	}

	private Label MakeSection(string text, int y)
	{
		return new Label
		{
			Text = text,
			Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
			ForeColor = Color.FromArgb(120, 205, 235),
			AutoSize = true,
			Location = new Point(22, y)
		};
	}

	private Button MakeButton(string text, Color back, Color fore, int x, int y, int w, int h)
	{
		return new Button
		{
			Text = text,
			BackColor = back,
			ForeColor = fore,
			FlatStyle = FlatStyle.Flat,
			Location = new Point(x, y),
			Size = new Size(w, h)
		};
	}

	private void SetBusy(bool value, string status)
	{
		busy = value;
		loginBtn.Enabled = !value;
		deviceNameBox.Enabled = !value;
		logoutBtn.Enabled = !value && token != null;
		uploadBtn.Enabled = !value && token != null;
		cancelUploadBtn.Enabled = value && uploading;
		refreshBtn.Enabled = !value && token != null;
		restoreBtn.Enabled = !value && token != null;
		if (!string.IsNullOrEmpty(status)) statusLabel.Text = status;
		if (!value) progressBar.Value = 0;
	}

	private void ReportProgress(int percent, string text)
	{
		if (IsDisposed) return;
		BeginInvoke((MethodInvoker)delegate
		{
			progressBar.Value = Math.Max(0, Math.Min(100, percent));
			if (!string.IsNullOrEmpty(text)) statusLabel.Text = text;
		});
	}

	private void LoadLocalSummary()
	{
		statusLabel.Text = "正在统计本机配置…";
		ThreadPool.QueueUserWorkItem(delegate
		{
			string error;
			manifest = AddonManager.FetchManifest(out error);
			packageInfo = SyncManager.Collect(manifest);
			BeginInvoke((MethodInvoker)delegate
			{
				summaryLabel.Text = SyncManager.Describe(packageInfo);
				if (!busy) statusLabel.Text = token == null ? "就绪。登录后可上传或恢复。" : "就绪。";
			});
		});
	}

	private void OnLoginClick()
	{
		if (busy) return;
		string username = userBox.Text.Trim();
		string password = passBox.Text;
		if (username.Length == 0 || password.Length == 0)
		{
			MessageBox.Show(this, "请输入游戏账号和密码。", "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		SetBusy(true, "正在登录…");
		ThreadPool.QueueUserWorkItem(delegate
		{
			string tok, acc, error;
			long expiresIn;
			bool ok = SyncManager.Login(username, password, out tok, out acc, out expiresIn, out error);
			BeginInvoke((MethodInvoker)delegate
			{
				passBox.Text = "";
				if (!ok)
				{
					SetBusy(false, "登录失败：" + error);
					MessageBox.Show(this, "登录失败：\r\n" + error, "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return;
				}
				token = tok;
				account = acc;
				if (rememberCheck.Checked) SyncManager.SaveLogin(account, token, expiresIn);
				else SyncManager.ClearSavedLogin();
				Program.WriteIni("sync_username", account);
				loginStatus.Text = "已登录：" + account;
				loginStatus.ForeColor = Color.FromArgb(120, 220, 160);
				SetBusy(false, "登录成功。");
				RefreshVersions();
			});
		});
	}

	private void OnLogoutClick()
	{
		token = null;
		account = null;
		SyncManager.ClearSavedLogin();
		versionList.Items.Clear();
		loginStatus.Text = "未登录";
		loginStatus.ForeColor = Color.FromArgb(160, 172, 188);
		SetBusy(false, "已退出登录，本机保存的登录已清除。");
	}

	private void OnLoginExpired()
	{
		token = null;
		account = null;
		SyncManager.ClearSavedLogin();
		versionList.Items.Clear();
		loginStatus.Text = "未登录";
		loginStatus.ForeColor = Color.FromArgb(160, 172, 188);
		SetBusy(false, "登录已过期，请重新登录。");
	}

	private void RefreshVersions()
	{
		if (token == null || busy) return;
		SetBusy(true, "正在读取云端版本…");
		ThreadPool.QueueUserWorkItem(delegate
		{
			string error;
			List<SyncManager.SyncVersion> versions = SyncManager.ListVersions(token, out error);
			BeginInvoke((MethodInvoker)delegate
			{
				versionList.Items.Clear();
				string ownId = SyncManager.GetDeviceId();
				int selectIndex = -1;
				foreach (SyncManager.SyncVersion v in versions)
				{
					DateTime local = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
						.AddSeconds(v.Ts).ToLocalTime();
					bool own = !string.IsNullOrEmpty(v.DeviceId)
						&& string.Equals(v.DeviceId, ownId, StringComparison.OrdinalIgnoreCase);
					string name = !string.IsNullOrEmpty(v.DeviceName) ? v.DeviceName
						: (!string.IsNullOrEmpty(v.Device) ? v.Device : "未标记设备");
					ListViewItem item = new ListViewItem(local.ToString("yyyy-MM-dd HH:mm:ss"));
					item.SubItems.Add(name + (own ? "（本机）" : ""));
					item.SubItems.Add(string.IsNullOrEmpty(v.Resolution) ? "未知" : v.Resolution);
					item.SubItems.Add(SyncManager.FormatBytes(v.Size));
					item.SubItems.Add(v.Sha256.Length >= 8 ? v.Sha256.Substring(0, 8) + "…" : v.Sha256);
					item.Tag = v;
					if (own)
					{
						item.Font = new Font(versionList.Font, FontStyle.Bold);
						item.ForeColor = Color.FromArgb(120, 220, 160);
						if (selectIndex < 0) selectIndex = versionList.Items.Count;
					}
					versionList.Items.Add(item);
				}
				if (versionList.Items.Count > 0)
				{
					if (selectIndex < 0) selectIndex = 0;
					versionList.Items[selectIndex].Selected = true;
					versionList.Items[selectIndex].EnsureVisible();
				}
				if (error != null && SyncManager.LastErrorWasUnauthorized)
				{
					OnLoginExpired();
					return;
				}
				SetBusy(false, error != null
					? "读取版本失败：" + error
					: string.Format("云端共 {0} 个版本。", versions.Count));
			});
		});
	}

	private bool EnsureGameNotRunning(string action)
	{
		if (!Program.IsWowRunning()) return true;
		MessageBox.Show(this, "游戏正在运行，不能" + action + "（WTF 会被游戏覆盖）。\r\n请先退出游戏再试。",
			"云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		return false;
	}

	private void OnUploadClick()
	{
		if (busy || token == null) return;
		string nameError;
		if (!SyncManager.SaveDeviceName(deviceNameBox.Text, out nameError))
		{
			MessageBox.Show(this, nameError + "\r\n请改一个设备名，如「家里台式」「公司电脑」。",
				"云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			deviceNameBox.Focus();
			return;
		}
		deviceNameBox.Text = SyncManager.GetDeviceName();
		if (!EnsureGameNotRunning("上传")) return;
		// 重新统计，避免打开窗口后配置已变化
		string error;
		manifest = AddonManager.FetchManifest(out error);
		packageInfo = SyncManager.Collect(manifest);
		summaryLabel.Text = SyncManager.Describe(packageInfo);
		if (packageInfo.WtfFiles.Count == 0 && packageInfo.FontFiles.Count == 0
			&& packageInfo.CustomAddonFolders.Count == 0)
		{
			MessageBox.Show(this, "未找到可同步的配置（WTF / Fonts / 自定义插件均为空）。\r\n登录器是否在游戏根目录？",
				"云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			return;
		}
		DialogResult confirm = MessageBox.Show(this,
			"将上传以下配置到账号 " + account + " 的云端（设备「" + SyncManager.GetDeviceName()
			+ "」" + (SyncManager.GetResolution().Length > 0 ? "，" + SyncManager.GetResolution() : "")
			+ "，每台设备各自保留最近 3 版）：\r\n\r\n" + SyncManager.Describe(packageInfo)
			+ "\r\n\r\n继续吗？",
			"云端同步", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
		if (confirm != DialogResult.Yes) return;

		uploading = true;
		SetBusy(true, "正在打包…");
		ThreadPool.QueueUserWorkItem(delegate
		{
			string zipPath = SyncManager.PendingUploadZipPath;
			string err = null;
			bool ok = false;
			long zipSize = 0;
			try
			{
				SyncManager.BuildPackage(zipPath, packageInfo, account);
				zipSize = new FileInfo(zipPath).Length;
				ReportProgress(0, "打包完成 " + SyncManager.FormatBytes(zipSize) + "，开始上传…");
				ok = SyncManager.Upload(token, account, zipPath, ReportProgress, out err);
			}
			catch (Exception ex)
			{
				err = ex.Message;
			}
			if (ok)
			{
				try { File.Delete(zipPath); } catch { }
			}
			uploading = false;
			BeginInvoke((MethodInvoker)delegate
			{
				if (ok)
				{
					SetBusy(false, "上传成功：" + SyncManager.FormatBytes(zipSize) + "，"
						+ DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
					string skipped = SyncManager.SkippedSummary(packageInfo.SkippedFiles);
					MessageBox.Show(this, "上传成功。\r\n在另一台电脑登录同一账号即可恢复。"
						+ (skipped.Length == 0 ? "" : "\r\n" + skipped + "。"),
						"云端同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
					RefreshVersions();
				}
				else if (SyncManager.LastUploadCancelled)
				{
					SetBusy(false, "已取消上传。");
					if (SyncManager.HasPendingUpload())
					{
						DialogResult abandon = MessageBox.Show(this,
							"已取消上传。已传分片还保留着，下次点上传可断点续传。\r\n\r\n要放弃已传分片、从头开始吗？",
							"云端同步", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
						if (abandon == DialogResult.Yes)
						{
							string tok = token;
							ThreadPool.QueueUserWorkItem(delegate { SyncManager.AbandonPendingUpload(tok); });
							statusLabel.Text = "已放弃未完成的上传。";
						}
						else
						{
							statusLabel.Text = "已取消。点「上传本机配置到云端」可断点续传。";
						}
					}
				}
				else if (SyncManager.LastErrorWasUnauthorized)
				{
					OnLoginExpired();
					MessageBox.Show(this, "登录已过期，请重新登录后再上传。", "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				}
				else
				{
					SetBusy(false, "上传失败：" + err);
					MessageBox.Show(this, "上传失败：\r\n" + err, "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				}
			});
		});
	}

	private void OnRestoreClick()
	{
		if (busy || token == null) return;
		if (versionList.SelectedItems.Count == 0)
		{
			MessageBox.Show(this, "请先选择一个云端版本。", "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		if (!EnsureGameNotRunning("恢复")) return;
		SyncManager.SyncVersion version = versionList.SelectedItems[0].Tag as SyncManager.SyncVersion;
		bool ownDevice = !string.IsNullOrEmpty(version.DeviceId)
			&& string.Equals(version.DeviceId, SyncManager.GetDeviceId(), StringComparison.OrdinalIgnoreCase);
		if (!ownDevice)
		{
			string srcName = !string.IsNullOrEmpty(version.DeviceName) ? version.DeviceName
				: (!string.IsNullOrEmpty(version.Device) ? version.Device : "未标记设备");
			string srcRes = string.IsNullOrEmpty(version.Resolution) ? "未知分辨率" : version.Resolution;
			string ownRes = SyncManager.GetResolution();
			DialogResult warn = MessageBox.Show(this,
				"这是其他设备的备份（「" + srcName + "」，" + srcRes + "），不是本机「"
				+ SyncManager.GetDeviceName() + "」" + (ownRes.Length > 0 ? "（" + ownRes + "）" : "") + "的。\r\n\r\n"
				+ "两台电脑分辨率不同时，恢复后插件窗口位置可能错位。\r\n确定要恢复这个版本吗？",
				"云端同步 · 其他设备备份", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
			if (warn != DialogResult.Yes) return;
		}
		bool syncGraphics = graphicsCheck.Checked;
		DialogResult confirm = MessageBox.Show(this,
			"将恢复该版本到本机（会覆盖同名配置，恢复前自动备份本机 WTF）。\r\n"
			+ (syncGraphics ? "包含画质设置 Config.wtf。" : "不覆盖本机画质设置 Config.wtf。")
			+ "\r\n\r\n继续吗？",
			"云端同步", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
		if (confirm != DialogResult.Yes) return;

		SetBusy(true, "正在下载云端配置…");
		ThreadPool.QueueUserWorkItem(delegate
		{
			string zipPath = SyncManager.RestoreTempPath(version);
			string err = null;
			SyncManager.RestoreReport report = null;
			string backupPath = null;
			bool ok = false;
			try
			{
				if (!SyncManager.Download(token, version, zipPath, ReportProgress, out err))
				{
					// err 已填
				}
				else
				{
					ReportProgress(100, "下载校验通过，正在备份本机 WTF…");
					backupPath = Program.BackupWtf();
					ReportProgress(100, "正在恢复文件…");
					report = SyncManager.RestorePackage(zipPath, syncGraphics, out err);
					ok = err == null;
				}
			}
			catch (Exception ex)
			{
				err = ex.Message;
			}
			if (ok)
			{
				try { File.Delete(zipPath); } catch { }
			}
			BeginInvoke((MethodInvoker)delegate
			{
				if (!ok && SyncManager.LastErrorWasUnauthorized)
				{
					OnLoginExpired();
					MessageBox.Show(this, "登录已过期，请重新登录后再恢复。", "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return;
				}
				if (!ok)
				{
					SetBusy(false, "恢复失败：" + err);
					MessageBox.Show(this, "恢复失败：\r\n" + err, "云端同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return;
				}
				// 清单插件：缺失/旧版按清单下载安装
				List<string> lines = new List<string>(report.Lines);
				if (backupPath != null) lines.Add("本机 WTF 已备份：" + Path.GetFileName(backupPath));
				string manifestError;
				manifest = AddonManager.FetchManifest(out manifestError);
				foreach (string key in report.KnownAddonKeys)
				{
					AddonManager.AddonItem item = null;
					foreach (AddonManager.AddonItem a in manifest.Addons)
					{
						if (string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)) { item = a; break; }
					}
					if (item == null)
					{
						lines.Add("清单插件 " + key + "：当前清单无此插件，跳过");
						continue;
					}
					if (AddonManager.GetState(item) == AddonManager.AddonState.UpToDate)
					{
						lines.Add("清单插件 " + item.Name + "：已是最新，跳过");
						continue;
					}
					string installError;
					bool installed = InstallAddon(item, out installError);
					lines.Add("清单插件 " + item.Name + "：" + (installed ? "已下载安装" : "安装失败（" + installError + "）"));
				}
				SetBusy(false, "恢复完成。");
				MessageBox.Show(this, "恢复完成：\r\n\r\n" + string.Join("\r\n", lines.ToArray()),
					"云端同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
				LoadLocalSummary();
			});
		});
	}

	// 与插件管理相同的下载+校验+解压路径。
	private bool InstallAddon(AddonManager.AddonItem a, out string error)
	{
		error = null;
		string tmpZip = Path.Combine(Path.GetTempPath(), "wow_addon_" + a.Key + ".zip");
		using (HdPackDownloadForm dlg = new HdPackDownloadForm(a.Name, a.Url, tmpZip, ""))
		{
			if (dlg.ShowDialog(this) != DialogResult.OK || !dlg.Succeeded)
			{
				error = string.IsNullOrEmpty(dlg.ErrorMessage) ? "下载已取消" : dlg.ErrorMessage;
				return false;
			}
		}
		try
		{
			if (!AddonManager.VerifySha256(tmpZip, a.Sha256))
			{
				error = "下载文件校验失败（sha256 不匹配）";
				return false;
			}
			AddonManager.ExtractAddonZip(tmpZip, a);
			AddonManager.RecordInstalled(a);
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return false;
		}
		finally
		{
			try { File.Delete(tmpZip); } catch { }
		}
	}
}
