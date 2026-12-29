using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

internal class FontDownloadForm : Form
{
	private List<Program.RecommendedFont> missing;

	private Label statusLabel;

	private ProgressBar bar;

	public bool AllOk;

	public string FailureMessage;

	public FontDownloadForm(List<Program.RecommendedFont> missing)
	{
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Expected Obj, but got Unknown
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Expected Obj, but got Unknown
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Expected Obj, but got Unknown
		//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Expected Obj, but got Unknown
		//IL_017b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0185: Expected Obj, but got Unknown
		this.missing = missing;
		((Control)this).Text = "下载推荐字体 - 北境酒馆登录器";
		((Form)this).ClientSize = new Size(420, 128);
		((Form)this).StartPosition = (FormStartPosition)4;
		((Form)this).FormBorderStyle = (FormBorderStyle)3;
		((Form)this).MaximizeBox = false;
		((Form)this).MinimizeBox = false;
		((Form)this).ShowInTaskbar = false;
		((Form)this).ControlBox = false;
		((Control)this).BackColor = Color.FromArgb(15, 21, 30);
		((Control)this).ForeColor = Color.FromArgb(230, 232, 236);
		((Control)this).Font = new Font("Microsoft YaHei UI", 9.5f, (FontStyle)0);
		Label val = new Label();
		((Control)val).Text = "正在从官网下载推荐字体（有爱字体家族）";
		((Control)val).Font = new Font("Microsoft YaHei UI", 10.5f, (FontStyle)1);
		((Control)val).ForeColor = Color.FromArgb(214, 168, 79);
		((Control)val).AutoSize = true;
		((Control)val).Location = new Point(20, 16);
		((Control)this).Controls.Add((Control)(object)val);
		statusLabel = new Label();
		((Control)statusLabel).Text = "准备下载…";
		((Control)statusLabel).ForeColor = Color.FromArgb(160, 172, 188);
		((Control)statusLabel).AutoSize = false;
		((Control)statusLabel).Size = new Size(380, 20);
		((Control)statusLabel).Location = new Point(20, 50);
		((Control)this).Controls.Add((Control)(object)statusLabel);
		bar = new ProgressBar();
		bar.Minimum = 0;
		bar.Maximum = missing.Count;
		bar.Value = 0;
		((Control)bar).Location = new Point(20, 80);
		((Control)bar).Size = new Size(380, 16);
		bar.Style = (ProgressBarStyle)1;
		((Control)this).Controls.Add((Control)(object)bar);
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		Thread thread = new Thread(DoDownload);
		thread.IsBackground = true;
		thread.Start();
	}

	private void Report(int index)
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected Obj, but got Unknown
		MethodInvoker val = null;
		try
		{
			if (val == null)
			{
				val = () =>
				{
					if (index >= missing.Count)
					{
						bar.Value = bar.Maximum;
						((Control)statusLabel).Text = "下载完成";
					}
					else
					{
						bar.Value = index;
						((Control)statusLabel).Text = "正在下载 " + (index + 1) + "/" + missing.Count + "：" + missing[index].Name;
					}
				};
			}
			((Control)this).BeginInvoke((Delegate)(object)val);
		}
		catch
		{
		}
	}

	private void DoDownload()
	{
		for (int i = 0; i < missing.Count; i++)
		{
			Report(i);
			if (!Program.DownloadRecommendedFont(missing[i], out var error))
			{
				FailureMessage = "「" + missing[i].Name + "」：" + error;
				AllOk = false;
				Report(missing.Count);
				CloseFromThread();
				return;
			}
		}
		AllOk = true;
		Report(missing.Count);
		CloseFromThread();
	}

	private void CloseFromThread()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Expected Obj, but got Unknown
		MethodInvoker val = null;
		try
		{
			if (val == null)
			{
				val = () =>
				{
					((Form)this).Close();
				};
			}
			((Control)this).BeginInvoke((Delegate)(object)val);
		}
		catch
		{
		}
	}
}
