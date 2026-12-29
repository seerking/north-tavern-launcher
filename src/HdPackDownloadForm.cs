using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

internal class HdPackDownloadForm : Form
{
	public class DownloadTask
	{
		public string Name;

		public string Url;

		public string TargetPath;

		public string Sha256;

		public long ExpectedSize;
	}

	private readonly List<DownloadTask> tasks;

	private readonly Label titleLabel;

	private readonly Label queueLabel;

	private readonly Label detailLabel;

	private readonly ProgressBar progressBar;

	private readonly Button cancelButton;

	private volatile bool cancelled;

	public bool Succeeded { get; private set; }

	public int CompletedCount { get; private set; }

	public string ErrorMessage { get; private set; }

	public HdPackDownloadForm(string moduleName, string url, string destPath, string sha256)
		: this(new List<DownloadTask>
		{
			new DownloadTask
			{
				Name = moduleName,
				Url = url,
				TargetPath = destPath,
				Sha256 = sha256 ?? ""
			}
		})
	{
	}

	public HdPackDownloadForm(List<DownloadTask> taskList)
	{
		tasks = taskList ?? new List<DownloadTask>();

		Text = "正在下载";
		ClientSize = new Size(480, 178);
		StartPosition = FormStartPosition.CenterParent;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		MinimizeBox = false;
		BackColor = Color.FromArgb(15, 21, 30);
		ForeColor = Color.FromArgb(230, 232, 236);
		Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

		titleLabel = new Label
		{
			Text = "准备下载…",
			ForeColor = Color.FromArgb(214, 168, 79),
			Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
			AutoSize = false,
			Location = new Point(20, 16),
			Size = new Size(440, 24)
		};
		Controls.Add(titleLabel);

		queueLabel = new Label
		{
			Text = "",
			ForeColor = Color.FromArgb(120, 205, 235),
			Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular),
			AutoSize = false,
			Location = new Point(20, 42),
			Size = new Size(440, 20)
		};
		Controls.Add(queueLabel);

		progressBar = new ProgressBar
		{
			Location = new Point(20, 68),
			Size = new Size(440, 22),
			Style = ProgressBarStyle.Marquee
		};
		Controls.Add(progressBar);

		detailLabel = new Label
		{
			Text = "正在连接服务器…",
			ForeColor = Color.FromArgb(160, 172, 188),
			AutoSize = false,
			Location = new Point(20, 98),
			Size = new Size(440, 22)
		};
		Controls.Add(detailLabel);

		cancelButton = new Button
		{
			Text = "取消（支持断点续传）",
			Location = new Point(296, 130),
			Size = new Size(164, 32),
			FlatStyle = FlatStyle.Flat,
			BackColor = Color.FromArgb(34, 44, 58),
			ForeColor = Color.White
		};
		cancelButton.FlatAppearance.BorderSize = 0;
		cancelButton.Click += delegate
		{
			cancelled = true;
			cancelButton.Enabled = false;
			detailLabel.Text = "正在取消并保留 .part 以便续传…";
		};
		Controls.Add(cancelButton);

		Shown += delegate
		{
			ThreadPool.QueueUserWorkItem(RunQueue);
		};
	}

	private void RunQueue(object state)
	{
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
			for (int i = 0; i < tasks.Count; i++)
			{
				if (cancelled)
				{
					throw new OperationCanceledException("已取消下载。");
				}
				DownloadTask t = tasks[i];
				SetHeader(t.Name, string.Format("队列进度：{0} / {1}", i + 1, tasks.Count));
				DownloadSingleWithResume(t);
				CompletedCount++;
			}
			Succeeded = true;
			FinishOnUi(DialogResult.OK);
		}
		catch (Exception ex)
		{
			ErrorMessage = ex.Message;
			FinishOnUi(DialogResult.Cancel);
		}
	}

	private void DownloadSingleWithResume(DownloadTask t)
	{
		string partPath = t.TargetPath + ".part";
		string dir = Path.GetDirectoryName(t.TargetPath);
		if (!string.IsNullOrEmpty(dir))
		{
			Directory.CreateDirectory(dir);
		}

		long existing = 0L;
		if (File.Exists(partPath))
		{
			existing = new FileInfo(partPath).Length;
		}

		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(t.Url);
		req.Timeout = 15000;
		req.ReadWriteTimeout = 30000;
		req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
		if (existing > 0)
		{
			req.AddRange(existing);
		}

		HttpWebResponse resp = null;
		try
		{
			resp = (HttpWebResponse)req.GetResponse();
		}
		catch (WebException wex)
		{
			HttpWebResponse httpResp = wex.Response as HttpWebResponse;
			if (httpResp != null && httpResp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
			{
				httpResp.Close();
				if (File.Exists(partPath))
				{
					existing = new FileInfo(partPath).Length;
					if (t.ExpectedSize > 0 && existing >= t.ExpectedSize)
					{
						FinalizeFile(partPath, t);
						return;
					}
					File.Delete(partPath);
					existing = 0L;
				}
				req = (HttpWebRequest)WebRequest.Create(t.Url);
				req.Timeout = 15000;
				req.ReadWriteTimeout = 30000;
				req.UserAgent = "NorthTavernWOW/" + Program.AppVersion;
				resp = (HttpWebResponse)req.GetResponse();
			}
			else
			{
				throw;
			}
		}

		using (resp)
		{
			bool resumed = resp.StatusCode == HttpStatusCode.PartialContent && existing > 0;
			if (!resumed && existing > 0)
			{
				existing = 0L;
			}
			long total = resp.ContentLength > 0 ? (existing + resp.ContentLength) : t.ExpectedSize;
			long received = existing;
			long sessionBytes = 0L;
			DateTime startTime = DateTime.UtcNow;
			DateTime lastUi = DateTime.MinValue;

			FileMode mode = resumed ? FileMode.Append : FileMode.Create;
			using (Stream src = resp.GetResponseStream())
			using (FileStream dst = new FileStream(partPath, mode, FileAccess.Write, FileShare.None))
			{
				byte[] buf = new byte[65536];
				int read;
				while ((read = src.Read(buf, 0, buf.Length)) > 0)
				{
					if (cancelled)
					{
						throw new OperationCanceledException("已取消下载，下次可断点续传。");
					}
					dst.Write(buf, 0, read);
					received += read;
					sessionBytes += read;
					if ((DateTime.UtcNow - lastUi).TotalMilliseconds >= 150)
					{
						lastUi = DateTime.UtcNow;
						double elapsed = Math.Max(0.2, (DateTime.UtcNow - startTime).TotalSeconds);
						double bps = sessionBytes / elapsed;
						UpdateProgress(received, total, bps, resumed);
					}
				}
				double totalElapsed = Math.Max(0.2, (DateTime.UtcNow - startTime).TotalSeconds);
				UpdateProgress(received, total, sessionBytes / totalElapsed, resumed);
			}
		}

		FinalizeFile(partPath, t);
	}

	private void FinalizeFile(string partPath, DownloadTask t)
	{
		if (!string.IsNullOrWhiteSpace(t.Sha256))
		{
			SetStatus("正在校验 SHA256…");
			string actual = HdPackManager.ComputeSha256(partPath);
			if (!string.Equals(actual, t.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				File.Delete(partPath);
				throw new InvalidDataException("SHA256 校验失败，文件可能已损坏。");
			}
		}
		if (File.Exists(t.TargetPath))
		{
			File.Delete(t.TargetPath);
		}
		File.Move(partPath, t.TargetPath);
	}

	private void SetHeader(string name, string qText)
	{
		if (IsDisposed)
		{
			return;
		}
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				titleLabel.Text = "下载：" + name;
				queueLabel.Text = qText;
				progressBar.Style = ProgressBarStyle.Marquee;
				detailLabel.Text = "正在连接服务器…";
			});
		}
		catch
		{
		}
	}

	private void UpdateProgress(long received, long total, double bytesPerSec, bool resumed)
	{
		if (IsDisposed)
		{
			return;
		}
		try
		{
			string speedStr = (bytesPerSec / 1024.0 / 1024.0).ToString("0.00") + " MB/s";
			string etaStr = "";
			if (total > received && bytesPerSec > 1024)
			{
				TimeSpan eta = TimeSpan.FromSeconds((total - received) / bytesPerSec);
				etaStr = eta.TotalHours >= 1
					? string.Format(" · 剩余 {0}h{1:00}m", (int)eta.TotalHours, eta.Minutes)
					: string.Format(" · 剩余 {0:00}:{1:00}", eta.Minutes, eta.Seconds);
			}
			string tag = resumed ? "（续传）" : "";
			BeginInvoke((MethodInvoker)delegate
			{
				if (total > 0)
				{
					progressBar.Style = ProgressBarStyle.Continuous;
					int pct = (int)Math.Min(100L, received * 100L / total);
					progressBar.Value = Math.Max(0, pct);
					detailLabel.Text = string.Format("{0} / {1} ({2}%) · {3}{4}{5}", HdPackManager.FormatBytes(received), HdPackManager.FormatBytes(total), pct, speedStr, etaStr, tag);
				}
				else
				{
					progressBar.Style = ProgressBarStyle.Marquee;
					detailLabel.Text = string.Format("已下载 {0} · {1}{2}", HdPackManager.FormatBytes(received), speedStr, tag);
				}
			});
		}
		catch
		{
		}
	}

	private void SetStatus(string text)
	{
		if (IsDisposed)
		{
			return;
		}
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				progressBar.Style = ProgressBarStyle.Marquee;
				detailLabel.Text = text;
			});
		}
		catch
		{
		}
	}

	private void FinishOnUi(DialogResult result)
	{
		if (IsDisposed)
		{
			return;
		}
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				DialogResult = result;
				Close();
			});
		}
		catch
		{
		}
	}
}
