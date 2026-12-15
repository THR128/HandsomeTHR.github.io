using System;
using System.Drawing;
using System.Windows.Forms;

namespace GamepadMouse
{
    /// <summary>远程控制设置：Windows App / 远程桌面场景的手柄桥接。</summary>
    internal sealed class RemoteDialog : Form
    {
        private readonly Config cfg;
        private readonly Engine engine;
        private readonly RadioButton rbOff;
        private readonly RadioButton rbSend;
        private readonly RadioButton rbRecv;
        private readonly TextBox hostBox;
        private readonly NumericUpDown portBox;
        private readonly CheckBox autoRelay;
        private readonly Label statusLabel;
        private readonly Timer timer;

        public RemoteDialog(Config config, Engine eng)
        {
            cfg = config;
            engine = eng;

            Text = "远程控制（Windows App / 远程桌面）";
            ClientSize = new Size(540, 306);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(246, 248, 249);

            Label head = new Label();
            head.Text = "本地会话读手柄 → 网络 → 目标会话注入鼠标";
            head.SetBounds(16, 14, 500, 20);
            Controls.Add(head);

            rbOff = new RadioButton();
            rbOff.Text = "关闭远程模式（只用本机手柄）";
            rbOff.SetBounds(16, 48, 360, 22);
            Controls.Add(rbOff);

            rbSend = new RadioButton();
            rbSend.Text = "发送端：本机有手柄，发到远端地址";
            rbSend.SetBounds(16, 80, 340, 22);
            Controls.Add(rbSend);

            rbRecv = new RadioButton();
            rbRecv.Text = "接收端：在被控电脑上监听，收到后注入鼠标";
            rbRecv.SetBounds(16, 112, 360, 22);
            Controls.Add(rbRecv);

            Label hl = new Label();
            hl.Text = "地址";
            hl.SetBounds(380, 82, 40, 20);
            Controls.Add(hl);
            hostBox = new TextBox();
            hostBox.SetBounds(420, 78, 104, 25);
            Controls.Add(hostBox);

            Label pl = new Label();
            pl.Text = "端口";
            pl.SetBounds(380, 114, 40, 20);
            Controls.Add(pl);
            portBox = new NumericUpDown();
            portBox.Minimum = 1;
            portBox.Maximum = 65535;
            portBox.SetBounds(420, 110, 104, 25);
            Controls.Add(portBox);

            autoRelay = new CheckBox();
            autoRelay.Text = "自动中继：Windows App 远程控制时，把控制台会话的手柄桥到远程会话";
            autoRelay.SetBounds(16, 148, 516, 22);
            Controls.Add(autoRelay);

            Label hint = new Label();
            hint.SetBounds(16, 176, 512, 66);
            hint.ForeColor = Color.FromArgb(110, 120, 130);
            hint.Text = "同一台电脑（iPad 用 Windows App 连这台）：控制台会话里的实例自动把状态发到 127.0.0.1:端口，\r\n"
                      + "远程桌面登录后启动的实例自动收下来并注入鼠标。\r\n"
                      + "跨电脑：远端跑接收端，本地用 --remote-send <远端IP> 当发送端。共用同一套按键与手感设置。";
            Controls.Add(hint);

            statusLabel = new Label();
            statusLabel.SetBounds(16, 246, 510, 20);
            statusLabel.ForeColor = Color.FromArgb(110, 120, 130);
            Controls.Add(statusLabel);

            Button ok = new Button();
            ok.Text = "保存并应用";
            ok.SetBounds(318, 270, 104, 28);
            ok.Click += OnOk;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(428, 270, 96, 28);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;

            rbOff.Checked = cfg.RemoteMode == "off";
            rbSend.Checked = cfg.RemoteMode == "send";
            rbRecv.Checked = cfg.RemoteMode == "recv";
            hostBox.Text = cfg.RemoteHost;
            portBox.Value = Math.Max(portBox.Minimum, Math.Min(portBox.Maximum, cfg.RemotePort));
            autoRelay.Checked = cfg.AutoRdpRelay;

            rbSend.CheckedChanged += delegate { SyncEnabled(); };
            rbRecv.CheckedChanged += delegate { SyncEnabled(); };
            rbOff.CheckedChanged += delegate { SyncEnabled(); };
            SyncEnabled();

            timer = new Timer();
            timer.Interval = 300;
            timer.Tick += delegate
            {
                statusLabel.Text = "当前状态：" + (string.IsNullOrEmpty(engine.RemoteStatus) ? "关闭" : engine.RemoteStatus);
            };
            timer.Start();
            FormClosed += delegate { timer.Stop(); timer.Dispose(); };
            statusLabel.Text = "当前状态：" + engine.RemoteStatus;
        }

        private void SyncEnabled()
        {
            hostBox.Enabled = rbSend.Checked;
            portBox.Enabled = !rbOff.Checked;
        }

        private void OnOk(object sender, EventArgs e)
        {
            if (rbSend.Checked && hostBox.Text.Trim().Length == 0)
            {
                MessageBox.Show(this, "发送端需要填远端地址（同一台电脑的远程桌面填 127.0.0.1）。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            cfg.RemoteMode = rbOff.Checked ? "off" : (rbSend.Checked ? "send" : "recv");
            cfg.RemoteHost = hostBox.Text.Trim();
            cfg.RemotePort = (int)portBox.Value;
            cfg.AutoRdpRelay = autoRelay.Checked;

            engine.ApplyRemoteMode();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
