using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("ZeroHookHUD Setup")]
[assembly: AssemblyDescription("Installer & configurator for ZeroHookHUD")]
[assembly: AssemblyProduct("ZeroHookHUD")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ZeroHookHUD.Setup {
    internal static class SetupNative {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForSystem();

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void EnableDarkTitleBar(IntPtr hwnd) {
            try {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                DwmSetWindowAttribute(hwnd, 19, ref dark, 4);
            } catch {}
        }
    }

    internal class SetupForm : Form {
        private const string TaskName = "ZeroHookHUD";
        private readonly double _dpiScale = 1.0;
        private readonly string _sourceExe;
        private readonly string _desktopShortcut;

        private readonly Color _cBg        = Color.FromArgb(18, 21, 27);
        private readonly Color _cCard      = Color.FromArgb(25, 29, 38);
        private readonly Color _cBorder    = Color.FromArgb(44, 51, 66);
        private readonly Color _cInputBg   = Color.FromArgb(15, 18, 24);
        private readonly Color _cText      = Color.FromArgb(232, 236, 242);
        private readonly Color _cMuted     = Color.FromArgb(148, 160, 180);
        private readonly Color _cAccent    = Color.FromArgb(52, 199, 132);
        private readonly Color _cAccentBtn = Color.FromArgb(34, 158, 104);
        private readonly Color _cAccentHov = Color.FromArgb(42, 178, 118);
        private readonly Color _cDangerBg  = Color.FromArgb(44, 22, 26);
        private readonly Color _cDangerHov = Color.FromArgb(62, 28, 34);
        private readonly Color _cDangerFg  = Color.FromArgb(242, 112, 112);
        private readonly Color _cBtnHov    = Color.FromArgb(36, 42, 54);

        private readonly Font _fTitle = new Font("Segoe UI Semibold", 15f, FontStyle.Regular);
        private readonly Font _fSub   = new Font("Segoe UI", 9f, FontStyle.Regular);
        private readonly Font _fSec   = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
        private readonly Font _fBody  = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        private readonly Font _fBtn   = new Font("Segoe UI Semibold", 9.5f, FontStyle.Regular);

        private CheckBox _chkShowFps;
        private CheckBox _chkAlwaysStats;
        private CheckBox _chkAutoStart;
        private CheckBox _chkShortcut;
        private CheckBox _chkLaunch;
        private NumericUpDown _numVramWarn;
        private NumericUpDown _numVramCrit;
        private NumericUpDown _numGpuTemp;
        private TextBox _txtPath;
        private Label _lblStatus;

        private int S(double v) { return (int)Math.Round(v * _dpiScale); }

        public SetupForm(string sourceExe) {
            _sourceExe = sourceExe;
            _desktopShortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "ZeroHookHUD.lnk");

            try {
                uint dpi = SetupNative.GetDpiForSystem();
                if (dpi >= 96 && dpi <= 288) _dpiScale = dpi / 96.0;
            } catch {}

            int winW = S(560);
            int pad  = S(22);
            int cardW = winW - (pad * 2);

            this.Text = "ZeroHookHUD Setup";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = _cBg;
            this.ForeColor = _cText;
            this.AutoScaleMode = AutoScaleMode.None;
            this.HandleCreated += (s, e) => SetupNative.EnableDarkTitleBar(this.Handle);

            var lblTitle = new Label {
                Text = "ZeroHookHUD",
                Font = _fTitle,
                ForeColor = _cText,
                AutoSize = true,
                Location = new Point(pad, S(16))
            };
            this.Controls.Add(lblTitle);

            var lblSub = new Label {
                Text = "Zero-injection ETW FPS counter & alert-only hardware watchdog",
                Font = _fSub,
                ForeColor = _cMuted,
                AutoSize = true,
                Location = new Point(pad + S(2), S(48))
            };
            this.Controls.Add(lblSub);

            // Card 1: Options
            int cardOptsY = S(80);
            int cardOptsH = S(198);
            var cardOpts = NewCard(pad, cardOptsY, cardW, cardOptsH);
            this.Controls.Add(cardOpts);
            AddSectionHeader(cardOpts, "OPTIONS");

            _chkShowFps     = AddCheckRow(cardOpts, "Show FPS counter while a game is in focus",                    S(40),  true);
            _chkAlwaysStats = AddCheckRow(cardOpts, "Always show compact VRAM / GPU / RAM stats (off = alert-only)", S(70),  false);
            _chkAutoStart   = AddCheckRow(cardOpts, "Auto-start at Windows login (Task Scheduler, no UAC prompt)",   S(100), true);
            _chkShortcut    = AddCheckRow(cardOpts, "Create Desktop shortcut",                                       S(130), false);
            _chkLaunch      = AddCheckRow(cardOpts, "Launch ZeroHookHUD right after setup",                          S(160), true);

            // Card 2: Thresholds
            int cardThreshY = cardOptsY + cardOptsH + S(14);
            int cardThreshH = S(102);
            var cardThresh = NewCard(pad, cardThreshY, cardW, cardThreshH);
            this.Controls.Add(cardThresh);
            AddSectionHeader(cardThresh, "ALERT THRESHOLDS");

            int colStep = (cardW - S(32)) / 3;
            _numVramWarn = AddNumField(cardThresh, "VRAM Warn (%)",     S(16),               50,  98, 90);
            _numVramCrit = AddNumField(cardThresh, "VRAM Critical (%)", S(16) + colStep,     55,  99, 95);
            _numGpuTemp  = AddNumField(cardThresh, "GPU Temp (\u00B0C)", S(16) + colStep * 2, 60, 100, 83);

            // Card 3: Install Location
            int cardPathY = cardThreshY + cardThreshH + S(14);
            int cardPathH = S(86);
            var cardPath = NewCard(pad, cardPathY, cardW, cardPathH);
            this.Controls.Add(cardPath);
            AddSectionHeader(cardPath, "INSTALL LOCATION");

            int browseW = S(88);
            int gapX = S(10);
            int txtW = cardW - S(32) - browseW - gapX;

            _txtPath = new TextBox {
                Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroHookHUD"),
                Font = _fBody,
                BackColor = _cInputBg,
                ForeColor = _cText,
                BorderStyle = BorderStyle.FixedSingle,
                Size = new Size(txtW, S(26)),
                Location = new Point(S(16), S(42))
            };
            cardPath.Controls.Add(_txtPath);

            var btnBrowse = new Button {
                Text = "Browse...",
                Font = _fSub,
                FlatStyle = FlatStyle.Flat,
                BackColor = _cBg,
                ForeColor = _cText,
                Cursor = Cursors.Hand,
                Size = new Size(browseW, S(26)),
                Location = new Point(S(16) + txtW + gapX, S(42))
            };
            btnBrowse.FlatAppearance.BorderColor = _cBorder;
            btnBrowse.FlatAppearance.MouseOverBackColor = _cBtnHov;
            btnBrowse.Click += (s, e) => {
                using (var fbd = new FolderBrowserDialog { SelectedPath = _txtPath.Text }) {
                    if (fbd.ShowDialog() == DialogResult.OK) _txtPath.Text = fbd.SelectedPath;
                }
            };
            cardPath.Controls.Add(btnBrowse);

            // Status
            int statusY = cardPathY + cardPathH + S(12);
            _lblStatus = new Label {
                Text = "Ready to install.",
                Font = _fSub,
                ForeColor = _cMuted,
                Size = new Size(cardW, S(20)),
                Location = new Point(pad, statusY)
            };
            this.Controls.Add(_lblStatus);

            // Buttons
            int btnY = statusY + S(28);
            int btnH = S(36);

            var btnUninstall = new Button {
                Text = "Uninstall",
                Font = _fBtn,
                FlatStyle = FlatStyle.Flat,
                BackColor = _cDangerBg,
                ForeColor = _cDangerFg,
                Cursor = Cursors.Hand,
                Size = new Size(S(116), btnH),
                Location = new Point(pad, btnY)
            };
            btnUninstall.FlatAppearance.BorderColor = _cDangerFg;
            btnUninstall.FlatAppearance.MouseOverBackColor = _cDangerHov;
            btnUninstall.Click += OnUninstall;
            this.Controls.Add(btnUninstall);

            int btnInstallW = S(164);
            var btnInstall = new Button {
                Text = "Install / Apply",
                Font = _fBtn,
                FlatStyle = FlatStyle.Flat,
                BackColor = _cAccentBtn,
                ForeColor = Color.White,
                Cursor = Cursors.Hand,
                Size = new Size(btnInstallW, btnH),
                Location = new Point(winW - pad - btnInstallW, btnY)
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.FlatAppearance.MouseOverBackColor = _cAccentHov;
            btnInstall.Click += OnInstall;
            this.Controls.Add(btnInstall);

            this.ClientSize = new Size(winW, btnY + btnH + S(20));
        }

        private Panel NewCard(int x, int y, int w, int h) {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = _cCard };
            p.Paint += (s, e) => {
                using (var pen = new Pen(_cBorder, 1f)) {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }

        private void AddSectionHeader(Panel parent, string text) {
            parent.Controls.Add(new Label {
                Text = text,
                Font = _fSec,
                ForeColor = _cAccent,
                AutoSize = true,
                Location = new Point(S(16), S(14))
            });
        }

        private CheckBox AddCheckRow(Panel parent, string text, int y, bool isChecked) {
            var cb = new CheckBox {
                Text = text,
                Font = _fBody,
                ForeColor = _cText,
                Checked = isChecked,
                AutoSize = false,
                Size = new Size(parent.Width - S(32), S(24)),
                Location = new Point(S(16), y),
                Cursor = Cursors.Hand
            };
            parent.Controls.Add(cb);
            return cb;
        }

        private NumericUpDown AddNumField(Panel parent, string label, int x, int min, int max, int val) {
            parent.Controls.Add(new Label {
                Text = label,
                Font = _fSub,
                ForeColor = _cMuted,
                AutoSize = true,
                Location = new Point(x, S(38))
            });
            var n = new NumericUpDown {
                Minimum = min,
                Maximum = max,
                Value = val,
                Font = _fBody,
                BackColor = _cInputBg,
                ForeColor = _cText,
                BorderStyle = BorderStyle.FixedSingle,
                Size = new Size(S(100), S(26)),
                Location = new Point(x, S(60))
            };
            parent.Controls.Add(n);
            return n;
        }

        private static void StopRunningHud() {
            foreach (var p in Process.GetProcessesByName("ZeroHookHUD")) {
                try { p.Kill(); p.WaitForExit(2000); } catch {}
                finally { p.Dispose(); }
            }
        }

        private static int RunHidden(string exe, string args) {
            var psi = new ProcessStartInfo(exe, args) {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = Process.Start(psi)) {
                p.WaitForExit(15000);
                return p.ExitCode;
            }
        }

        private static void RegisterScheduledTask(string exePath, string args) {
            string userId = WindowsIdentity.GetCurrent().Name;
            string xml = string.Format(
@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{0}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{0}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{1}</Command>
      <Arguments>{2}</Arguments>
    </Exec>
  </Actions>
</Task>",
                SecurityElement.Escape(userId),
                SecurityElement.Escape(exePath),
                SecurityElement.Escape(args)
            );

            string tmpXml = Path.Combine(Path.GetTempPath(), "ZeroHookHUD_task.xml");
            File.WriteAllText(tmpXml, xml, Encoding.Unicode);
            try {
                int code = RunHidden("schtasks.exe", string.Format("/Create /TN \"{0}\" /XML \"{1}\" /F", TaskName, tmpXml));
                if (code != 0) throw new Exception("schtasks failed with exit code " + code);
            } finally {
                try { File.Delete(tmpXml); } catch {}
            }
        }

        private static void CreateShortcut(string lnkPath, string target, string args, string workDir) {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = target;
            sc.Arguments = args;
            sc.WorkingDirectory = workDir;
            sc.Description = "Launch ZeroHookHUD";
            sc.Save();
        }

        private void OnInstall(object sender, EventArgs e) {
            try {
                string installDir = _txtPath.Text.Trim();
                if (string.IsNullOrWhiteSpace(installDir)) throw new Exception("Please choose a valid install folder.");

                int vWarn = (int)_numVramWarn.Value;
                int vCrit = (int)_numVramCrit.Value;
                if (vCrit <= vWarn) {
                    vCrit = Math.Min(99, vWarn + 2);
                    _numVramCrit.Value = vCrit;
                }
                int gTemp = (int)_numGpuTemp.Value;

                _lblStatus.ForeColor = _cMuted;
                _lblStatus.Text = "Installing ZeroHookHUD...";
                this.Refresh();

                StopRunningHud();
                Directory.CreateDirectory(installDir);

                string destExe = Path.Combine(installDir, "ZeroHookHUD.exe");
                if (!string.Equals(Path.GetFullPath(_sourceExe), Path.GetFullPath(destExe), StringComparison.OrdinalIgnoreCase)) {
                    File.Copy(_sourceExe, destExe, true);
                }

                var sb = new StringBuilder();
                sb.AppendFormat("-WarnVramPct {0} -CritVramPct {1} -GpuTempWarnC {2}", vWarn, vCrit, gTemp);
                if (!_chkShowFps.Checked) sb.Append(" -HideFps");
                if (_chkAlwaysStats.Checked) sb.Append(" -ShowStatsAlways");
                string hudArgs = sb.ToString();

                if (_chkAutoStart.Checked) {
                    RegisterScheduledTask(destExe, hudArgs);
                } else {
                    RunHidden("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", TaskName));
                }

                if (_chkShortcut.Checked) {
                    if (_chkAutoStart.Checked) {
                        CreateShortcut(_desktopShortcut, "schtasks.exe", string.Format("/Run /TN \"{0}\"", TaskName), installDir);
                    } else {
                        CreateShortcut(_desktopShortcut, destExe, hudArgs, installDir);
                    }
                } else if (File.Exists(_desktopShortcut)) {
                    File.Delete(_desktopShortcut);
                }

                if (_chkLaunch.Checked) {
                    if (_chkAutoStart.Checked) {
                        RunHidden("schtasks.exe", string.Format("/Run /TN \"{0}\"", TaskName));
                    } else {
                        Process.Start(new ProcessStartInfo(destExe, hudArgs) { WorkingDirectory = installDir, UseShellExecute = true });
                    }
                }

                _lblStatus.ForeColor = _cAccent;
                _lblStatus.Text = "Installed successfully! Look for ZeroHookHUD in your system tray.";
                MessageBox.Show(
                    "ZeroHookHUD has been installed to:\n" + installDir + "\n\nRight-click the system tray icon -> 'Preview Alerts (5s)' to test it.",
                    "ZeroHookHUD Setup Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            } catch (Exception ex) {
                _lblStatus.ForeColor = _cDangerFg;
                _lblStatus.Text = "Error: " + ex.Message;
                MessageBox.Show("Installation failed:\n" + ex.Message, "ZeroHookHUD Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnUninstall(object sender, EventArgs e) {
            if (MessageBox.Show("Stop ZeroHookHUD, remove auto-start, shortcut, and installed files?", "Uninstall ZeroHookHUD", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) {
                return;
            }
            try {
                StopRunningHud();
                RunHidden("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", TaskName));
                if (File.Exists(_desktopShortcut)) File.Delete(_desktopShortcut);

                string installDir = _txtPath.Text.Trim();
                string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir)) {
                    if (!string.Equals(Path.GetFullPath(installDir).TrimEnd('\\'), Path.GetFullPath(exeDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) {
                        Directory.Delete(installDir, true);
                    }
                }

                _lblStatus.ForeColor = _cAccent;
                _lblStatus.Text = "ZeroHookHUD uninstalled.";
                MessageBox.Show("ZeroHookHUD has been uninstalled.", "ZeroHookHUD Uninstalled", MessageBoxButtons.OK, MessageBoxIcon.Information);
            } catch (Exception ex) {
                _lblStatus.ForeColor = _cDangerFg;
                _lblStatus.Text = "Uninstall error: " + ex.Message;
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                _fTitle.Dispose(); _fSub.Dispose(); _fSec.Dispose(); _fBody.Dispose(); _fBtn.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program {
        [STAThread]
        static int Main() {
            try { SetupNative.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch {}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string baseDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
            string sourceExe = Path.Combine(baseDir, "ZeroHookHUD.exe");
            if (!File.Exists(sourceExe)) {
                MessageBox.Show("Could not find ZeroHookHUD.exe next to ZeroHookHUD-Setup.exe.", "ZeroHookHUD Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            Application.Run(new SetupForm(sourceExe));
            return 0;
        }
    }
}
