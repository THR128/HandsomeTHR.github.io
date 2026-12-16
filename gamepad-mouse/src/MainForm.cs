using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace GamepadMouse
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(7, 193, 96);
        private static readonly Color Muted = Color.FromArgb(110, 120, 130);
        private static readonly Color PageBg = Color.FromArgb(246, 248, 249);
        private const string Version = "1.4.1";
        private const string ReadmeUrl = "https://github.com/THR128/HandsomeTHR.github.io/tree/main/gamepad-mouse";

        private static readonly string[,] Actions =
        {
            { "leftClick", "左键" },
            { "rightClick", "右键" },
            { "doubleClick", "双击" },
            { "middleClick", "中键" },
            { "sensitivityDown", "灵敏度 −" },
            { "sensitivityUp", "灵敏度 +" },
            { "pause", "暂停 / 恢复" },
            { "exit", "退出（按住）" },
        };

        private readonly Config cfg;
        private readonly string configPath;
        private readonly Engine engine;
        private readonly Timer uiTimer;

        private Label padLabel;
        private Label backendLabel;
        private Label sensLabel;
        private Panel statusDot;
        private Label statusLabel;
        private Label hintLabel;
        private Button startPauseButton;
        private CheckBox trayCheck;
        private NotifyIcon tray;
        private bool exiting;
        private readonly bool startHidden;

        private readonly Dictionary<string, Label> bindingValues = new Dictionary<string, Label>();
        private readonly Dictionary<string, Button> bindingEditButtons = new Dictionary<string, Button>();
        private string learningAction;

        private TrackBar speedBar;
        private TrackBar scrollBar;
        private TrackBar deadzoneBar;
        private TrackBar scrollDeadzoneBar;
        private TrackBar curveBar;
        private Label speedValue;
        private Label scrollValue;
        private Label deadzoneValue;
        private Label scrollDeadzoneValue;
        private Label curveValue;
        private Button driftButton;
        private bool loading;
        private Label liveInputLabel;
        private CheckBox gameModeCheck;
        private Label gameStatusLabel;
        private CheckBox invertMoveX;
        private CheckBox invertMoveY;
        private CheckBox invertScrollX;
        private CheckBox invertScrollY;

        public MainForm(Config config, string path, bool startHidden)
        {
            cfg = config;
            configPath = path;
            this.startHidden = startHidden;

            engine = new Engine(cfg);
            engine.Log += OnEngineLog;

            BuildUi();
            LoadValuesIntoUi();

            uiTimer = new Timer();
            uiTimer.Interval = 100;
            uiTimer.Tick += OnUiTick;
            uiTimer.Start();

            engine.Start();
        }

        // ---------------- 界面搭建 ----------------

        private void BuildUi()
        {
            SuspendLayout();

            Text = "手柄当鼠标 " + Version;
            ClientSize = new Size(660, 806);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = PageBg;
            Font = new Font("Microsoft YaHei UI", 9F);
            DoubleBuffered = true;
            Icon = LoadAppIcon();

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 70;
            header.BackColor = Color.White;
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(226, 232, 236)))
                    e.Graphics.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            Controls.Add(header);

            Label title = new Label();
            title.Text = "手柄当鼠标";
            title.Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(28, 36, 44);
            title.SetBounds(20, 12, 260, 30);
            header.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "v" + Version + " · 左摇杆移动 · 右摇杆滚轮 · 按键可自定义";
            sub.ForeColor = Muted;
            sub.Font = new Font("Microsoft YaHei UI", 8.5F);
            sub.SetBounds(21, 42, 420, 20);
            header.Controls.Add(sub);

            statusDot = new Panel();
            statusDot.SetBounds(486, 26, 12, 12);
            statusDot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color c = !engine.Running ? Color.FromArgb(180, 187, 194)
                    : engine.GameModeActive ? Color.FromArgb(240, 170, 30)
                    : (engine.Connected ? (engine.Paused ? Color.FromArgb(240, 170, 30) : Accent)
                                        : Color.FromArgb(180, 187, 194));
                using (SolidBrush b = new SolidBrush(c)) e.Graphics.FillEllipse(b, 0, 0, 11, 11);
            };
            header.Controls.Add(statusDot);

            statusLabel = new Label();
            statusLabel.SetBounds(504, 21, 136, 22);
            statusLabel.TextAlign = ContentAlignment.MiddleRight;
            statusLabel.ForeColor = Color.FromArgb(28, 36, 44);
            header.Controls.Add(statusLabel);

            // --- 状态 ---
            GroupBox g1 = Section("状态", 82, 112);
            Controls.Add(g1);

            padLabel = Field(g1, 14, 22, 366);
            backendLabel = Field(g1, 14, 48, 300);
            sensLabel = Field(g1, 320, 48, 290);

            liveInputLabel = Field(g1, 388, 22, 216);
            liveInputLabel.ForeColor = Muted;
            liveInputLabel.TextAlign = ContentAlignment.MiddleRight;

            gameModeCheck = new CheckBox();
            gameModeCheck.Text = "游戏模式（全屏 / 游戏进程时自动让路）";
            gameModeCheck.SetBounds(14, 76, 330, 24);
            gameModeCheck.ForeColor = Color.FromArgb(28, 36, 44);
            gameModeCheck.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.GameMode.Enabled = gameModeCheck.Checked;
            };
            g1.Controls.Add(gameModeCheck);

            gameStatusLabel = Field(g1, 350, 78, 254);
            gameStatusLabel.ForeColor = Muted;
            gameStatusLabel.TextAlign = ContentAlignment.MiddleRight;

            // --- 按键映射 ---
            GroupBox g2 = Section("按键映射（点「改」，再按手柄上的键）", 204, 302);
            Controls.Add(g2);

            for (int i = 0; i < Actions.GetLength(0); i++)
            {
                string key = Actions[i, 0];
                int y = 26 + i * 32;

                Label name = new Label();
                name.Text = Actions[i, 1];
                name.SetBounds(16, y + 3, 96, 22);
                name.ForeColor = Color.FromArgb(28, 36, 44);
                g2.Controls.Add(name);

                Label val = new Label();
                val.SetBounds(116, y + 2, 88, 24);
                val.BorderStyle = BorderStyle.FixedSingle;
                val.TextAlign = ContentAlignment.MiddleCenter;
                val.BackColor = Color.White;
                g2.Controls.Add(val);
                bindingValues[key] = val;

                Button edit = new Button();
                edit.Text = "改";
                edit.SetBounds(214, y, 60, 27);
                edit.Tag = key;
                edit.Click += OnEditBinding;
                g2.Controls.Add(edit);
                bindingEditButtons[key] = edit;

                Button clear = new Button();
                clear.Text = "清空";
                clear.SetBounds(280, y, 62, 27);
                clear.Tag = key;
                clear.Click += OnClearBinding;
                g2.Controls.Add(clear);
            }

            // --- 手感 ---
            GroupBox g3 = Section("手感", 516, 206);
            Controls.Add(g3);

            speedBar = SliderRow(g3, 20, "光标速度", 4, 80, out speedValue);
            speedBar.ValueChanged += delegate
            {
                if (!loading) cfg.MaxSpeed = speedBar.Value * 50.0;
                speedValue.Text = (speedBar.Value * 50) + " px/s";
                UpdateSensText();
            };

            scrollBar = SliderRow(g3, 54, "滚轮速度", 2, 60, out scrollValue);
            scrollBar.ValueChanged += delegate
            {
                if (!loading) cfg.ScrollRate = scrollBar.Value / 2.0;
                scrollValue.Text = (scrollBar.Value / 2.0).ToString("0.#") + " 格/秒";
            };

            deadzoneBar = SliderRow(g3, 88, "摇杆死区", 0, 60, out deadzoneValue);
            deadzoneBar.ValueChanged += delegate
            {
                if (!loading) cfg.Deadzone = deadzoneBar.Value / 100.0;
                deadzoneValue.Text = deadzoneBar.Value + "%";
            };

            scrollDeadzoneBar = SliderRow(g3, 122, "滚轮死区", 0, 60, out scrollDeadzoneValue);
            scrollDeadzoneBar.ValueChanged += delegate
            {
                if (!loading) cfg.ScrollDeadzone = scrollDeadzoneBar.Value / 100.0;
                scrollDeadzoneValue.Text = scrollDeadzoneBar.Value + "%";
            };

            curveBar = SliderRow(g3, 156, "响应曲线", 10, 40, out curveValue);
            curveBar.ValueChanged += delegate
            {
                if (!loading) cfg.Curve = curveBar.Value / 10.0;
                curveValue.Text = (curveBar.Value / 10.0).ToString("0.0");
            };

            invertMoveX = Check(g3, 386, 24, "反转光标 X");
            invertMoveX.CheckedChanged += delegate { cfg.InvertMoveX = invertMoveX.Checked; };
            invertMoveY = Check(g3, 386, 50, "反转光标 Y");
            invertMoveY.CheckedChanged += delegate { cfg.InvertMoveY = invertMoveY.Checked; };
            invertScrollX = Check(g3, 386, 76, "反转滚轮 X");
            invertScrollX.CheckedChanged += delegate { cfg.InvertScrollX = invertScrollX.Checked; };
            invertScrollY = Check(g3, 386, 102, "反转滚轮 Y");
            invertScrollY.CheckedChanged += delegate { cfg.InvertScrollY = invertScrollY.Checked; };

            driftButton = new Button();
            driftButton.Text = "自动测漂移";
            driftButton.SetBounds(386, 134, 150, 28);
            driftButton.Click += delegate { OnCalibrate(); };
            g3.Controls.Add(driftButton);

            Label driftHint = Caption(g3, 386, 168, "点一下，2 秒内别碰摇杆，按漂移量自动算死区");
            driftHint.SetBounds(386, 168, 224, 34);

            // --- 底部 ---
            startPauseButton = new Button();
            startPauseButton.Text = "暂停";
            startPauseButton.SetBounds(20, 736, 140, 38);
            startPauseButton.FlatStyle = FlatStyle.Flat;
            startPauseButton.FlatAppearance.BorderSize = 0;
            startPauseButton.BackColor = Accent;
            startPauseButton.ForeColor = Color.White;
            startPauseButton.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            startPauseButton.Click += delegate { ToggleEngine(); };
            Controls.Add(startPauseButton);

            Button save = new Button();
            save.Text = "保存配置";
            save.SetBounds(168, 740, 96, 30);
            save.Click += delegate { SaveConfig(false); };
            Controls.Add(save);

            Button reset = new Button();
            reset.Text = "恢复默认";
            reset.SetBounds(272, 740, 96, 30);
            reset.Click += delegate { ResetToDefaults(); };
            Controls.Add(reset);

            Button openCfg = new Button();            openCfg.Text = "打开配置";
            openCfg.SetBounds(376, 740, 96, 30);
            openCfg.Click += delegate { OpenConfigFile(); };
            Controls.Add(openCfg);

            Button remoteBtn = new Button();
            remoteBtn.Text = "远程…";
            remoteBtn.SetBounds(480, 740, 84, 30);
            remoteBtn.Click += delegate { OnRemoteClick(); };
            Controls.Add(remoteBtn);

            trayCheck = new CheckBox();
            trayCheck.Text = "关窗缩托盘";
            trayCheck.SetBounds(570, 744, 86, 24);
            trayCheck.Checked = true;
            Controls.Add(trayCheck);

            hintLabel = new Label();
            hintLabel.SetBounds(20, 776, 620, 20);
            hintLabel.ForeColor = Muted;
            hintLabel.Text = "配置文件：" + configPath;
            Controls.Add(hintLabel);

            LinkLabel readme = new LinkLabel();
            readme.Text = "使用说明";
            readme.SetBounds(566, 44, 74, 20);
            readme.LinkColor = Color.FromArgb(0, 120, 200);
            readme.LinkClicked += delegate { OpenUrl(ReadmeUrl); };
            header.Controls.Add(readme);

            BuildTray();

            FormClosing += OnFormClosing;
            ResumeLayout();
        }

        private GroupBox Section(string title, int y, int height)
        {
            GroupBox box = new GroupBox();
            box.Text = title;
            box.SetBounds(20, y, 620, height);
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(60, 70, 80);
            return box;
        }

        private static Label Field(Control parent, int x, int y, int w)
        {
            Label l = new Label();
            l.SetBounds(x, y, w, 20);
            l.ForeColor = Color.FromArgb(28, 36, 44);
            l.Text = "—";
            parent.Controls.Add(l);
            return l;
        }

        private static Label Caption(Control parent, int x, int y, string text)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 150, 20);
            l.ForeColor = Muted;
            parent.Controls.Add(l);
            return l;
        }

        private static CheckBox Check(Control parent, int x, int y, string text)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.SetBounds(x, y, 140, 22);
            c.ForeColor = Color.FromArgb(28, 36, 44);
            parent.Controls.Add(c);
            return c;
        }

        private void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("显示窗口", null, delegate { ShowFromTray(); });
            menu.Items.Add("暂停 / 继续", null, delegate { ToggleEngine(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitApp(); });

            tray = new NotifyIcon();
            tray.Icon = LoadAppIcon();
            tray.Text = "手柄当鼠标 " + Version;
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowFromTray(); };
        }

        /// <summary>优先用编译进 exe 的多尺寸图标（icon.ico），没有再退回现画的。</summary>
        private static Icon LoadAppIcon()
        {
            try
            {
                Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("GamepadMouse.icon.ico");
                if (s != null)
                {
                    using (s)
                    {
                        Icon icon = new Icon(s, 32, 32);
                        if (icon != null) return icon;
                    }
                }
            }
            catch (Exception) { }

            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null) return exeIcon;
            }
            catch (Exception) { }

            return BuildIcon();
        }

        private static Icon BuildIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush bg = new SolidBrush(Accent)) g.FillEllipse(bg, 0, 0, 31, 31);
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillEllipse(fg, 6, 11, 11, 10);
                    g.FillEllipse(fg, 15, 11, 11, 10);
                    g.FillRectangle(fg, 10, 12, 12, 8);
                }
                using (SolidBrush dot = new SolidBrush(Accent))
                {
                    g.FillEllipse(dot, 10, 15, 3, 3);
                    g.FillEllipse(dot, 19, 15, 3, 3);
                }
            }
            IntPtr h = bmp.GetHicon();
            Icon icon = Icon.FromHandle(h);
            return icon;
        }

        // ---------------- 值 <-> 界面 ----------------

        private static TrackBar SliderRow(Control parent, int y, string caption, int min, int max, out Label value)
        {
            Label cap = new Label();
            cap.Text = caption;
            cap.SetBounds(16, y + 6, 88, 20);
            cap.ForeColor = Color.FromArgb(28, 36, 44);
            parent.Controls.Add(cap);

            TrackBar bar = new TrackBar();
            bar.SetBounds(106, y + 2, 178, 35);
            bar.TickStyle = TickStyle.None;
            bar.Minimum = min;
            bar.Maximum = max;
            bar.SmallChange = 1;
            bar.LargeChange = Math.Max(1, (max - min) / 10);
            parent.Controls.Add(bar);

            value = new Label();
            value.SetBounds(290, y + 6, 86, 20);
            value.ForeColor = Muted;
            parent.Controls.Add(value);
            return bar;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private void LoadValuesIntoUi()
        {
            foreach (string key in AllActionKeys())
                RefreshBindingRow(key);

            loading = true;
            speedBar.Value = ClampInt((int)Math.Round(cfg.MaxSpeed / 50.0), speedBar.Minimum, speedBar.Maximum);
            speedValue.Text = ((int)Math.Round(speedBar.Value * 50.0)) + " px/s";

            scrollBar.Value = ClampInt((int)Math.Round(cfg.ScrollRate * 2), scrollBar.Minimum, scrollBar.Maximum);
            scrollValue.Text = (scrollBar.Value / 2.0).ToString("0.#") + " 格/秒";

            deadzoneBar.Value = ClampInt((int)Math.Round(cfg.Deadzone * 100), deadzoneBar.Minimum, deadzoneBar.Maximum);
            deadzoneValue.Text = deadzoneBar.Value + "%";

            scrollDeadzoneBar.Value = ClampInt((int)Math.Round(cfg.ScrollDeadzone * 100),
                scrollDeadzoneBar.Minimum, scrollDeadzoneBar.Maximum);
            scrollDeadzoneValue.Text = scrollDeadzoneBar.Value + "%";

            curveBar.Value = ClampInt((int)Math.Round(cfg.Curve * 10), curveBar.Minimum, curveBar.Maximum);
            curveValue.Text = (curveBar.Value / 10.0).ToString("0.0");
            loading = false;

            invertMoveX.Checked = cfg.InvertMoveX;
            invertMoveY.Checked = cfg.InvertMoveY;
            invertScrollX.Checked = cfg.InvertScrollX;
            invertScrollY.Checked = cfg.InvertScrollY;
            gameModeCheck.Checked = cfg.GameMode.Enabled;

            UpdateSensText();
        }

        private static string[] AllActionKeys()
        {
            string[] keys = new string[Actions.GetLength(0)];
            for (int i = 0; i < keys.Length; i++) keys[i] = Actions[i, 0];
            return keys;
        }

        private string GetBinding(string key)
        {
            switch (key)
            {
                case "leftClick": return cfg.Bindings.LeftClick;
                case "rightClick": return cfg.Bindings.RightClick;
                case "doubleClick": return cfg.Bindings.DoubleClick;
                case "middleClick": return cfg.Bindings.MiddleClick;
                case "sensitivityDown": return cfg.Bindings.SensitivityDown;
                case "sensitivityUp": return cfg.Bindings.SensitivityUp;
                case "pause": return cfg.Bindings.Pause;
                case "exit": return cfg.Bindings.Exit;
                default: return "";
            }
        }

        private void SetBinding(string key, string value)
        {
            value = value ?? "";
            switch (key)
            {
                case "leftClick": cfg.Bindings.LeftClick = value; break;
                case "rightClick": cfg.Bindings.RightClick = value; break;
                case "doubleClick": cfg.Bindings.DoubleClick = value; break;
                case "middleClick": cfg.Bindings.MiddleClick = value; break;
                case "sensitivityDown": cfg.Bindings.SensitivityDown = value; break;
                case "sensitivityUp": cfg.Bindings.SensitivityUp = value; break;
                case "pause": cfg.Bindings.Pause = value; break;
                case "exit": cfg.Bindings.Exit = value; break;
            }
        }

        private static string ActionTitle(string key)
        {
            for (int i = 0; i < Actions.GetLength(0); i++)
                if (Actions[i, 0] == key) return Actions[i, 1];
            return key;
        }

        private void RefreshBindingRow(string key)
        {
            string bound = GetBinding(key);
            Label val = bindingValues[key];
            val.Text = string.IsNullOrEmpty(bound) ? "（禁用）" : bound;
            val.ForeColor = string.IsNullOrEmpty(bound) ? Muted : Color.FromArgb(28, 36, 44);

            Button edit = bindingEditButtons[key];
            edit.Text = (learningAction == key) ? "按键…" : "改";
            edit.BackColor = (learningAction == key) ? Color.FromArgb(255, 238, 200) : SystemColors.Control;
        }

        // ---------------- 交互 ----------------

        private void OnEditBinding(object sender, EventArgs e)
        {
            string key = (string)((Button)sender).Tag;

            if (learningAction == key)
            {
                learningAction = null;
                engine.CancelLearn();
                RefreshBindingRow(key);
                hintLabel.Text = "已取消。";
                return;
            }

            if (learningAction != null) RefreshBindingRow(learningAction);

            learningAction = key;
            engine.BeginLearn(key);
            RefreshBindingRow(key);
            hintLabel.Text = "现在按手柄上任意一个键，绑定到「" + ActionTitle(key) + "」。再点一次「按键…」取消。";
        }

        private void OnClearBinding(object sender, EventArgs e)
        {
            string key = (string)((Button)sender).Tag;
            if (learningAction == key)
            {
                learningAction = null;
                engine.CancelLearn();
            }
            SetBinding(key, "");
            engine.ApplyBindingChange();
            RefreshBindingRow(key);
            SaveConfig(true);
            hintLabel.Text = "已清空「" + ActionTitle(key) + "」的绑定。";
        }

        private void ToggleEngine()
        {
            if (engine.Running)
            {
                engine.CancelCalibrate();
                engine.Stop();
                hintLabel.Text = "已暂停：手柄不再控制鼠标。";
            }
            else
            {
                engine.Start();
                hintLabel.Text = "已启动。";
            }
            UpdateStartButton();
            statusDot.Invalidate();
        }

        private void UpdateStartButton()
        {
            startPauseButton.Text = engine.Running ? "暂停" : "启动";
            startPauseButton.BackColor = engine.Running ? Accent : Color.FromArgb(140, 150, 160);
        }

        private void ResetToDefaults()
        {
            DialogResult r = MessageBox.Show(this, "把所有映射和手感都恢复成默认值？", "恢复默认",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;

            Config defaults = new Config();
            cfg.Bindings = defaults.Bindings;
            cfg.MaxSpeed = defaults.MaxSpeed;
            cfg.Deadzone = defaults.Deadzone;
            cfg.ScrollDeadzone = defaults.ScrollDeadzone;
            cfg.Curve = defaults.Curve;
            cfg.ScrollRate = defaults.ScrollRate;
            cfg.InvertMoveX = false;
            cfg.InvertMoveY = false;
            cfg.InvertScrollX = false;
            cfg.InvertScrollY = false;

            learningAction = null;
            engine.CancelLearn();
            engine.ApplyBindingChange();
            LoadValuesIntoUi();
            SaveConfig(true);
            hintLabel.Text = "已恢复默认并保存。";
        }

        private void OpenConfigFile()
        {
            try
            {
                if (!File.Exists(configPath)) SaveConfig(true);
                Process.Start("explorer.exe", "/select,\"" + configPath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打不开资源管理器：" + ex.Message, "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(url); }
            catch (Exception) { }
        }

        private void SaveConfig(bool silent)
        {
            try
            {
                cfg.Sanitize();
                File.WriteAllText(configPath, cfg.ToJson(), new System.Text.UTF8Encoding(false));
                if (!silent) hintLabel.Text = "已保存到 " + configPath;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message, "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateSensText()
        {
            sensLabel.Text = "灵敏度 " + engine.Sensitivity.ToString("0.00")
                + " · 满杆 " + (cfg.MaxSpeed * engine.Sensitivity).ToString("0") + " px/s";
        }

        // ---------------- 定时刷新 ----------------

        private void OnRemoteClick()
        {
            using (RemoteDialog dlg = new RemoteDialog(cfg, engine, configPath))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SaveConfig(true);
                    hintLabel.Text = cfg.RemoteMode == "off"
                        ? (cfg.AutoRdpRelay ? "远程模式：自动中继" : "远程模式：已关闭")
                        : (cfg.RemoteMode == "send"
                            ? "远程发送到 " + cfg.RemoteHost + ":" + cfg.RemotePort
                            : "远程接收，端口 " + cfg.RemotePort);
                }
            }
        }

        private void OnCalibrate()
        {
            if (!engine.Connected)
            {
                hintLabel.Text = "现在没读到手柄，先插上手柄再测。";
                return;
            }
            engine.BeginCalibrate(2000);
            driftButton.Text = "测漂移中…";
            driftButton.Enabled = false;
        }

        private void ApplyCalibration(double driftMove, double driftScroll)
        {
            driftButton.Text = "自动测漂移";
            driftButton.Enabled = true;

            // 漂移量乘 1.5 再留 2% 余量，避免刚好压线；上下限防止把摇杆锁死
            double dz, sdz;
            Engine.SuggestDeadzones(driftMove, driftScroll, out dz, out sdz);

            cfg.Deadzone = dz;
            cfg.ScrollDeadzone = sdz;

            loading = true;
            deadzoneBar.Value = ClampInt((int)Math.Round(dz * 100), deadzoneBar.Minimum, deadzoneBar.Maximum);
            scrollDeadzoneBar.Value = ClampInt((int)Math.Round(sdz * 100),
                scrollDeadzoneBar.Minimum, scrollDeadzoneBar.Maximum);
            loading = false;
            deadzoneValue.Text = deadzoneBar.Value + "%";
            scrollDeadzoneValue.Text = scrollDeadzoneBar.Value + "%";

            SaveConfig(true);

            hintLabel.Text = "漂移采样：" + driftMove.ToString("0.000") + "（滚轮 " + driftScroll.ToString("0.000")
                + "）→ 死区已设为 " + Math.Round(dz * 100) + "% / " + Math.Round(sdz * 100) + "%，已保存。";
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            string learned = engine.TakeLearnResult();
            if (learned != null && learningAction != null)
            {
                string key = learningAction;
                learningAction = null;
                SetBinding(key, learned);
                engine.ApplyBindingChange();
                RefreshBindingRow(key);
                SaveConfig(true);
                hintLabel.Text = "已把「" + ActionTitle(key) + "」绑定到 " + learned + "（已保存）。";
            }

            if (engine.ExitRequested && !exiting)
            {
                ExitApp();
                return;
            }

            double driftMove, driftScroll;
            if (engine.TakeCalibration(out driftMove, out driftScroll))
            {
                ApplyCalibration(driftMove, driftScroll);
            }
            else if (engine.IsCalibrating)
            {
                hintLabel.Text = "正在测漂移：还剩 "
                    + (engine.CalibrationRemainingMs / 1000.0).ToString("0.0") + " 秒，摇杆别动。";
            }
            else if (driftButton != null && !driftButton.Enabled)
            {
                driftButton.Text = "自动测漂移";
                driftButton.Enabled = true;
            }

            UpdateStartButton();
            statusDot.Invalidate();

            if (cfg.RemoteMode == "send") statusLabel.Text = "远程发送";
            else if (cfg.RemoteMode == "recv") statusLabel.Text = engine.Connected ? "远程接收中" : "等待发送端";
            else if (!engine.Running) statusLabel.Text = "已暂停";
            else if (!engine.Connected) statusLabel.Text = "等待手柄…";
            else if (engine.Paused) statusLabel.Text = "手柄暂停中";
            else statusLabel.Text = "运行中";

            padLabel.Text = engine.Connected
                ? "手柄：" + engine.Device
                : "手柄：未连接（插上手柄，或按一下 Xbox 键唤醒）";

            liveInputLabel.Text = engine.Connected
                ? "输入 " + engine.LiveMoveX.ToString("0.00") + ", " + engine.LiveMoveY.ToString("0.00")
                  + " · 死区 " + deadzoneBar.Value + "%"
                : "";

            if (!cfg.GameMode.Enabled)
            {
                gameStatusLabel.Text = "游戏模式：已关闭";
            }
            else if (engine.GameModeActive)
            {
                gameStatusLabel.Text = "游戏中，手柄让路";
            }
            else
            {
                string fg = engine.ForegroundProcess;
                gameStatusLabel.Text = "待命" + (string.IsNullOrEmpty(fg) ? "" : " · " + fg);
            }

            backendLabel.Text = "后端：" + engine.Backend;
            UpdateSensText();
        }

        private void OnEngineLog(string message)
        {
            if (exiting || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate { hintLabel.Text = message; });
            }
            catch (Exception) { }
        }

        // ---------------- 托盘 / 退出 ----------------

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (startHidden)
            {
                ShowInTaskbar = false;
                Hide();
            }
        }

        private void ShowFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            // 判定缩托盘不看 CloseReason（外部 WM_CLOSE、Alt+F4 的原因值都不一样），
            // 只认 exiting：只有托盘菜单的「退出」和手柄 Start 才会把它置 true。
            bool windowsShutdown = e.CloseReason == CloseReason.WindowsShutDown
                                   || e.CloseReason == CloseReason.ApplicationExitCall;

            if (!exiting && !windowsShutdown && trayCheck != null && trayCheck.Checked)
            {
                e.Cancel = true;
                Hide();
                tray.ShowBalloonTip(1500, "手柄当鼠标", "还在后台跑，从托盘图标可以回来。", ToolTipIcon.Info);
                return;
            }
            Shutdown();
        }

        private void ExitApp()
        {
            exiting = true;
            Close();
        }

        private void Shutdown()
        {
            try
            {
                uiTimer.Stop();
                uiTimer.Dispose();
                engine.Stop();
                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                }
            }
            catch (Exception) { }
        }
    }
}
