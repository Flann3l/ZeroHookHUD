using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ZeroHookHUD {
    internal static class AppIconFactory {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateHudIcon(int size = 32) {
            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                using (var g = Graphics.FromImage(bmp)) {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                    float pad = size * 0.06f;
                    var bgRect = new RectangleF(pad, pad, size - pad * 2f - 1f, size - pad * 2f - 1f);
                    float radius = size * 0.24f;

                    using (var bgPath = UiDraw.RoundedRect(bgRect, radius))
                    using (var bgBr = new LinearGradientBrush(bgRect, Color.FromArgb(24, 30, 42), Color.FromArgb(14, 17, 24), 45f))
                    using (var bdrPen = new Pen(Color.FromArgb(165, 52, 199, 132), Math.Max(1.2f, size * 0.055f))) {
                        g.FillPath(bgBr, bgPath);
                        g.DrawPath(bdrPen, bgPath);
                    }

                    // Minimalist HUD pill silhouette inside the badge (emerald dot + crisp bar lines)
                    float dotD = size * 0.22f;
                    float dotX = size * 0.20f;
                    float midY = size * 0.50f;
                    using (var glowBr = new SolidBrush(Color.FromArgb(65, 52, 199, 132)))
                    using (var dotBr  = new SolidBrush(Color.FromArgb(72, 224, 152))) {
                        g.FillEllipse(glowBr, dotX - size * 0.05f, midY - dotD / 2f - size * 0.05f, dotD + size * 0.10f, dotD + size * 0.10f);
                        g.FillEllipse(dotBr, dotX, midY - dotD / 2f, dotD, dotD);
                    }

                    // Two sleek horizontal readout bars to the right of the dot
                    float barX = size * 0.49f;
                    float barW1 = size * 0.31f;
                    float barW2 = size * 0.22f;
                    float barH = Math.Max(2f, size * 0.10f);
                    using (var br1 = new SolidBrush(Color.FromArgb(236, 240, 246)))
                    using (var br2 = new SolidBrush(Color.FromArgb(140, 154, 176)))
                    using (var p1 = UiDraw.RoundedRect(new RectangleF(barX, midY - barH * 1.15f, barW1, barH), barH / 2f))
                    using (var p2 = UiDraw.RoundedRect(new RectangleF(barX, midY + barH * 0.25f, barW2, barH), barH / 2f)) {
                        g.FillPath(br1, p1);
                        g.FillPath(br2, p2);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try {
                    using (var tmp = Icon.FromHandle(hIcon)) {
                        return (Icon)tmp.Clone();
                    }
                } finally {
                    DestroyIcon(hIcon);
                }
            }
        }
    }

    internal class DarkMenuColorTable : ProfessionalColorTable {
        public override Color ToolStripDropDownBackground { get { return Color.FromArgb(20, 24, 32); } }
        public override Color MenuBorder                  { get { return Color.FromArgb(46, 54, 70); } }
        public override Color MenuItemBorder              { get { return Color.Transparent; } }
        public override Color MenuItemSelected            { get { return Color.FromArgb(34, 42, 56); } }
        public override Color ImageMarginGradientBegin    { get { return Color.FromArgb(20, 24, 32); } }
        public override Color ImageMarginGradientMiddle   { get { return Color.FromArgb(20, 24, 32); } }
        public override Color ImageMarginGradientEnd      { get { return Color.FromArgb(20, 24, 32); } }
        public override Color SeparatorDark               { get { return Color.FromArgb(40, 47, 62); } }
        public override Color SeparatorLight              { get { return Color.Transparent; } }
    }

    internal class DarkMenuRenderer : ToolStripProfessionalRenderer {
        public DarkMenuRenderer() : base(new DarkMenuColorTable()) {
            this.RoundedEdges = false;
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
            using (var pen = new Pen(Color.FromArgb(48, 56, 74), 1f)) {
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.Item.Selected && e.Item.Enabled) {
                var r = new RectangleF(5, 2, e.Item.Width - 10, e.Item.Height - 4);
                using (var path = UiDraw.RoundedRect(r, 6f))
                using (var br = new SolidBrush(Color.FromArgb(35, 43, 58))) {
                    g.FillPath(br, path);
                }
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Color.FromArgb(42, 49, 64), 1f)) {
                e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (!e.Item.Enabled) {
                e.TextColor = Color.FromArgb(52, 199, 132); // Header label
            } else if (e.Item.Tag as string == "danger") {
                e.TextColor = Color.FromArgb(242, 118, 118);
            } else {
                e.TextColor = e.Item.Selected ? Color.White : Color.FromArgb(228, 233, 240);
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) {
            // Draw sleek emerald dot instead of default Win32 checkmark box
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = 7;
            int x = e.ImageRectangle.X + (e.ImageRectangle.Width - d) / 2;
            int y = e.ImageRectangle.Y + (e.ImageRectangle.Height - d) / 2;
            using (var br = new SolidBrush(Color.FromArgb(52, 199, 132))) {
                g.FillEllipse(br, x, y, d, d);
            }
        }
    }

    internal static class UiDraw {
        public static GraphicsPath RoundedRect(RectangleF bounds, float radius) {
            float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            if (d <= 0.5f) {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class RoundedPanel : Panel {
        public Color FillColor   { get; set; }
        public Color BorderColor { get; set; }
        public float Radius      { get; set; }

        public RoundedPanel() {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FillColor   = Color.FromArgb(24, 28, 37);
            BorderColor = Color.FromArgb(42, 49, 64);
            Radius      = 10f;
        }

        protected override void OnPaintBackground(PaintEventArgs e) {
            Color parentBg = (this.Parent != null) ? this.Parent.BackColor : Color.FromArgb(15, 18, 24);
            using (var br = new SolidBrush(parentBg)) {
                e.Graphics.FillRectangle(br, this.ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
            using (var path = UiDraw.RoundedRect(rect, Radius))
            using (var fill = new SolidBrush(FillColor))
            using (var pen  = new Pen(BorderColor, 1f)) {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    internal class RoundedButton : Control {
        public Color FillColor        { get; set; }
        public Color HoverFillColor   { get; set; }
        public Color BorderColor      { get; set; }
        public Color HoverBorderColor { get; set; }
        public Color TextColor        { get; set; }
        public float Radius           { get; set; }

        private bool _hover;
        private bool _pressed;

        public RoundedButton() {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            FillColor        = Color.FromArgb(20, 24, 32);
            HoverFillColor   = Color.FromArgb(32, 38, 50);
            BorderColor      = Color.FromArgb(46, 54, 70);
            HoverBorderColor = Color.FromArgb(72, 84, 108);
            TextColor        = Color.FromArgb(232, 236, 242);
            Radius           = 7f;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true;  this.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; this.Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; this.Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; this.Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color parentBg = (this.Parent != null) ? this.Parent.BackColor : Color.FromArgb(24, 28, 37);
            using (var bg = new SolidBrush(parentBg)) g.FillRectangle(bg, this.ClientRectangle);

            Color fill = _pressed ? HoverFillColor : (_hover ? HoverFillColor : FillColor);
            Color bdr  = _hover ? HoverBorderColor : BorderColor;

            var rect = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
            using (var path = UiDraw.RoundedRect(rect, Radius))
            using (var br = new SolidBrush(fill))
            using (var pen = new Pen(bdr, 1f)) {
                g.FillPath(br, path);
                if (bdr.A > 0) g.DrawPath(pen, path);
            }

            using (var tbr = new SolidBrush(TextColor))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }) {
                g.DrawString(this.Text, this.Font, tbr, new RectangleF(4, 0, this.Width - 8, this.Height), sf);
            }
        }
    }

    internal class ToggleRow : Control {
        private bool _checked;
        private bool _hover;
        private readonly double _scale;

        public event EventHandler CheckedChanged;

        public bool Checked {
            get { return _checked; }
            set {
                if (_checked != value) {
                    _checked = value;
                    this.Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public ToggleRow(string text, bool initialChecked, double scale, Font font) {
            _scale = scale;
            _checked = initialChecked;
            this.Text = text;
            this.Font = font;
            this.Cursor = Cursors.Hand;
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        private float S(double v) { return (float)(v * _scale); }

        protected override void OnMouseEnter(EventArgs e) { _hover = true;  this.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; this.Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color cardBg = (this.Parent != null) ? this.Parent.BackColor : Color.FromArgb(24, 28, 37);
            using (var bg = new SolidBrush(cardBg)) g.FillRectangle(bg, this.ClientRectangle);

            if (_hover) {
                var hovRect = new RectangleF(0, 1, this.Width - 1, this.Height - 2);
                using (var hp = UiDraw.RoundedRect(hovRect, S(6)))
                using (var hbr = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) {
                    g.FillPath(hbr, hp);
                }
            }

            float swW = S(36);
            float swH = S(19);
            float swX = this.Width - swW - S(6);
            float swY = (this.Height - swH) / 2f;

            using (var tbr = new SolidBrush(Color.FromArgb(228, 233, 240)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }) {
                g.DrawString(this.Text, this.Font, tbr, new RectangleF(S(6), 0, swX - S(14), this.Height), sf);
            }

            Color trackCol = _checked ? Color.FromArgb(36, 168, 110) : Color.FromArgb(46, 53, 68);
            Color borderCol = _checked ? Color.FromArgb(64, 208, 142) : Color.FromArgb(66, 75, 96);
            using (var trackPath = UiDraw.RoundedRect(new RectangleF(swX, swY, swW, swH), swH / 2f))
            using (var trackBr = new SolidBrush(trackCol))
            using (var trackPen = new Pen(borderCol, 1f)) {
                g.FillPath(trackBr, trackPath);
                g.DrawPath(trackPen, trackPath);
            }

            float knobPad = S(2.5);
            float knobD   = swH - knobPad * 2f;
            float knobX   = _checked ? (swX + swW - knobD - knobPad) : (swX + knobPad);
            float knobY   = swY + knobPad;
            using (var knobBr = new SolidBrush(_checked ? Color.White : Color.FromArgb(185, 194, 210))) {
                g.FillEllipse(knobBr, knobX, knobY, knobD, knobD);
            }
        }
    }

    internal class ModernSlider : Control {
        private int _min;
        private int _max;
        private int _step;
        private int _value;
        private bool _dragging;
        private bool _hover;
        private readonly double _scale;
        private readonly string _suffix;
        private readonly Font _labelFont;
        private readonly Font _valFont;

        public event EventHandler ValueChanged;

        public int Value {
            get { return _value; }
            set {
                int snapped = Snap(value);
                if (_value != snapped) {
                    _value = snapped;
                    this.Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModernSlider(string label, string suffix, int min, int max, int step, int initialVal, double scale, Font labelFont, Font valFont) {
            _min = min;
            _max = max;
            _step = Math.Max(1, step);
            _suffix = suffix ?? "";
            _scale = scale;
            _labelFont = labelFont;
            _valFont = valFont;
            _value = Snap(initialVal);
            this.Text = label;
            this.Cursor = Cursors.Hand;
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        private float S(double v) { return (float)(v * _scale); }

        private int Snap(int v) {
            if (v < _min) v = _min;
            if (v > _max) v = _max;
            int offset = v - _min;
            int snapped = _min + (int)Math.Round((double)offset / _step) * _step;
            return Math.Max(_min, Math.Min(_max, snapped));
        }

        private void UpdateFromX(int mouseX) {
            float pad = S(7);
            float trackW = Math.Max(1f, this.Width - pad * 2f);
            double ratio = Math.Max(0.0, Math.Min(1.0, (mouseX - pad) / trackW));
            Value = _min + (int)Math.Round(ratio * (_max - _min));
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true;  this.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; this.Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) {
                _dragging = true;
                this.Capture = true;
                UpdateFromX(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            if (_dragging) UpdateFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e) {
            if (_dragging) {
                _dragging = false;
                this.Capture = false;
                this.Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e) {
            Value = _value + (e.Delta > 0 ? _step : -_step);
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bgCol = (this.Parent != null) ? this.Parent.BackColor : Color.FromArgb(24, 28, 37);
            using (var bg = new SolidBrush(bgCol)) g.FillRectangle(bg, this.ClientRectangle);

            float textH = S(18);
            string valStr = _value + _suffix;
            float valW = g.MeasureString(valStr, _valFont).Width + S(4);
            using (var lblBr = new SolidBrush(Color.FromArgb(148, 160, 180)))
            using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) {
                g.DrawString(this.Text, _labelFont, lblBr, new RectangleF(0, 0, Math.Max(10f, this.Width - valW), textH), sfL);
            }

            using (var valBr = new SolidBrush(Color.FromArgb(232, 236, 242)))
            using (var sfR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) {
                g.DrawString(valStr, _valFont, valBr, new RectangleF(this.Width - valW, 0, valW, textH), sfR);
            }

            float pad    = S(7);
            float trackH = S(4.5);
            float trackY = textH + S(11);
            float trackW = Math.Max(4f, this.Width - pad * 2f);
            float pct    = (_max > _min) ? (float)(_value - _min) / (_max - _min) : 0f;
            float fillW  = trackW * pct;

            using (var trPath = UiDraw.RoundedRect(new RectangleF(pad, trackY, trackW, trackH), trackH / 2f))
            using (var trBr = new SolidBrush(Color.FromArgb(14, 17, 23))) {
                g.FillPath(trBr, trPath);
            }

            if (fillW > 1f) {
                using (var flPath = UiDraw.RoundedRect(new RectangleF(pad, trackY, Math.Max(trackH, fillW), trackH), trackH / 2f))
                using (var flBr = new SolidBrush(Color.FromArgb(52, 199, 132))) {
                    g.FillPath(flBr, flPath);
                }
            }

            float thumbD = (_hover || _dragging) ? S(13.5) : S(12);
            float thumbX = pad + fillW - thumbD / 2f;
            float thumbY = trackY + trackH / 2f - thumbD / 2f;

            if (_hover || _dragging) {
                float haloD = thumbD + S(5);
                using (var haloBr = new SolidBrush(Color.FromArgb(45, 52, 199, 132))) {
                    g.FillEllipse(haloBr, pad + fillW - haloD / 2f, trackY + trackH / 2f - haloD / 2f, haloD, haloD);
                }
            }

            using (var thBr = new SolidBrush(Color.White))
            using (var thPen = new Pen(Color.FromArgb(52, 199, 132), 1.5f)) {
                g.FillEllipse(thBr, thumbX, thumbY, thumbD, thumbD);
                g.DrawEllipse(thPen, thumbX, thumbY, thumbD, thumbD);
            }
        }
    }

    internal class SettingsForm : Form {
        private readonly double _dpiScale = 1.0;
        private readonly AppSettings _settings;
        private readonly SessionAlertLog _sessionLog;
        private readonly Action _onSettingsApplied;
        private readonly Action<AppSettings> _onTestPreview;
        private readonly Action _onUninstallExit;
        private readonly Action _onVramBoostChanged;

        private readonly Color _cBg        = Color.FromArgb(15, 18, 24);
        private readonly Color _cCard      = Color.FromArgb(23, 27, 36);
        private readonly Color _cBorder    = Color.FromArgb(40, 47, 62);
        private readonly Color _cInputBg   = Color.FromArgb(16, 19, 26);
        private readonly Color _cText      = Color.FromArgb(232, 236, 242);
        private readonly Color _cMuted     = Color.FromArgb(146, 158, 178);
        private readonly Color _cAccent    = Color.FromArgb(52, 199, 132);
        private readonly Color _cAccentBtn = Color.FromArgb(34, 158, 104);
        private readonly Color _cAccentHov = Color.FromArgb(44, 180, 120);
        private readonly Color _cDangerBg  = Color.FromArgb(40, 22, 26);
        private readonly Color _cDangerHov = Color.FromArgb(58, 28, 34);
        private readonly Color _cDangerFg  = Color.FromArgb(242, 112, 112);
        private readonly Color _cBtnHov    = Color.FromArgb(34, 40, 52);

        private readonly Font _fTitle = new Font("Segoe UI Semibold", 15f, FontStyle.Regular);
        private readonly Font _fSub   = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        private readonly Font _fSec   = new Font("Segoe UI Semibold", 8.25f, FontStyle.Regular);
        private readonly Font _fBody  = new Font("Segoe UI", 9.25f, FontStyle.Regular);
        private readonly Font _fVal   = new Font("Segoe UI Semibold", 8.75f, FontStyle.Regular);
        private readonly Font _fBtn   = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);

        private ToggleRow _togShowFps;
        private ToggleRow _togAlwaysStats;
        private ToggleRow _togAutoStart;
        private ToggleRow _togShortcut;
        private string _selectedCorner;
        private readonly Dictionary<string, RoundedButton> _cornerButtons = new Dictionary<string, RoundedButton>();
        private string _bindOverlay;
        private string _bindMode;
        private string _bindVramBoost;
        private RoundedButton _btnBindOverlay;
        private RoundedButton _btnBindMode;
        private RoundedButton _btnBindVramBoost;
        private int _capturingSlot = 0;
        private ModernSlider _sldOffsetX;
        private ModernSlider _sldOffsetY;
        private ModernSlider _sldOpacity;
        private ModernSlider _sldUiScale;
        private ModernSlider _sldVramWarn;
        private ModernSlider _sldVramCrit;
        private ModernSlider _sldGpuTemp;
        private RoundedButton _btnVramBoost;
        private Label _lblBoostEst;
        private System.Windows.Forms.Timer _boostPollTimer;
        private volatile bool _boostProbing;
        private RoundedButton _btnTest;
        private Label _lblStatus;
        private bool _syncing;
        private bool _testing;
        private bool _vramBoostBusy;

        private int S(double v) { return (int)Math.Round(v * _dpiScale); }

        public SettingsForm(AppSettings settings, SessionAlertLog sessionLog, Action onSettingsApplied, Action<AppSettings> onTestPreview, Action onUninstallExit, Action onVramBoostChanged) {
            _settings = settings;
            _sessionLog = sessionLog;
            _onSettingsApplied = onSettingsApplied;
            _onTestPreview = onTestPreview;
            _onUninstallExit = onUninstallExit;
            _onVramBoostChanged = onVramBoostChanged;

            try {
                uint dpi = HudOverlayForm.GetDpiForSystem();
                if (dpi >= 96 && dpi <= 288) _dpiScale = dpi / 96.0;
            } catch {}

            int winW  = S(572);
            int pad   = S(22);
            int cardW = winW - (pad * 2);

            this.Text = "ZeroHookHUD";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = _cBg;
            this.ForeColor = _cText;
            this.AutoScaleMode = AutoScaleMode.None;
            this.KeyPreview = true;
            this.KeyDown += OnFormKeyDown;
            this.Activated += (s, e) => { if (!_vramBoostBusy) UpdateVramBoostButton(); };
            this.HandleCreated += (s, e) => HardwareNative.EnableDarkTitleBar(this.Handle);
            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    StopTestMode();
                    if (_boostPollTimer != null) _boostPollTimer.Stop();
                    this.Hide();
                }
            };
            this.VisibleChanged += (s, e) => {
                if (_boostPollTimer != null) {
                    if (this.Visible) {
                        RefreshBoostEstimateAsync();
                        _boostPollTimer.Start();
                    } else {
                        _boostPollTimer.Stop();
                    }
                }
            };

            // Header with subtle accent dot
            this.Paint += (s, e) => {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float d = S(9);
                using (var br = new SolidBrush(_cAccent)) {
                    e.Graphics.FillEllipse(br, pad, S(24), d, d);
                }
            };

            this.Controls.Add(new Label {
                Text = "ZeroHookHUD",
                Font = _fTitle,
                ForeColor = _cText,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(pad + S(16), S(14))
            });

            this.Controls.Add(new Label {
                Text = "Minimal FPS counter with live alerts for performance degradation",
                Font = _fSub,
                ForeColor = _cMuted,
                AutoSize = true,
                Location = new Point(pad, S(46))
            });

            // Card 1: Overlay & Startup (modern toggle switches)
            int cardOptsY = S(76);
            int cardOptsH = S(162);
            var cardOpts = NewCard(pad, cardOptsY, cardW, cardOptsH);
            this.Controls.Add(cardOpts);
            AddSectionHeader(cardOpts, "OVERLAY & STARTUP");

            _togShowFps     = AddToggleRow(cardOpts, "Show FPS counter while a game is in focus",                   S(36),  _settings.ShowFps);
            _togAlwaysStats = AddToggleRow(cardOpts, "Always show compact VRAM / GPU / RAM stats (off = alert-only)", S(66),  _settings.ShowStatsAlways);
            _togAutoStart   = AddToggleRow(cardOpts, "Auto-start at Windows login (Task Scheduler, no UAC)",        S(96),  SystemIntegration.IsAutoStartEnabled() || _settings.IsFirstRun);
            _togShortcut    = AddToggleRow(cardOpts, "Create Desktop shortcut",                                     S(126), File.Exists(AppSettings.DesktopLnk));

            // Card 2: HUD Position & Appearance (rounded buttons + modern sliders)
            int cardPosY = cardOptsY + cardOptsH + S(12);
            int cardPosH = S(178);
            var cardPos = NewCard(pad, cardPosY, cardW, cardPosH);
            this.Controls.Add(cardPos);
            AddSectionHeader(cardPos, "HUD POSITION & APPEARANCE");

            _selectedCorner = AppSettings.NormalizeCorner(_settings.Corner);
            string[] cornerKeys   = { "TopLeft", "TopRight", "BottomLeft", "BottomRight" };
            string[] cornerLabels = { "Top Left", "Top Right", "Bottom Left", "Bottom Right" };
            int cGap  = S(8);
            int cBtnW = (cardW - S(32) - (cGap * 3)) / 4;
            for (int i = 0; i < 4; i++) {
                string key = cornerKeys[i];
                var b = new RoundedButton {
                    Text = cornerLabels[i],
                    Font = _fSub,
                    Radius = S(7),
                    Size = new Size(cBtnW, S(28)),
                    Location = new Point(S(16) + i * (cBtnW + cGap), S(38))
                };
                b.Click += (s, e) => {
                    _selectedCorner = key;
                    UpdateCornerButtons();
                    RefreshTestIfActive();
                };
                cardPos.Controls.Add(b);
                _cornerButtons[key] = b;
            }
            UpdateCornerButtons();

            int slGap = S(22);
            int slW   = (cardW - S(32) - slGap) / 2;
            _sldOffsetX = AddSlider(cardPos, "Offset X", " px", 0,  400, 2, _settings.OffsetX,    S(16),           S(78),  slW);
            _sldOffsetY = AddSlider(cardPos, "Offset Y", " px", 0,  400, 2, _settings.OffsetY,    S(16) + slW + slGap, S(78),  slW);
            _sldOpacity = AddSlider(cardPos, "Opacity",  "%",  25,  100, 5, _settings.OpacityPct, S(16),           S(126), slW);
            _sldUiScale = AddSlider(cardPos, "UI Scale", "%",  75,  150, 5, _settings.UiScalePct, S(16) + slW + slGap, S(126), slW);

            // Card 3: Global Hotkeys
            int cardHkY = cardPosY + cardPosH + S(12);
            int cardHkH = S(96);
            var cardHk = NewCard(pad, cardHkY, cardW, cardHkH);
            this.Controls.Add(cardHk);
            AddSectionHeader(cardHk, "GLOBAL HOTKEYS  ·  click to rebind, Esc to clear");

            _bindOverlay   = _settings.HotkeyToggleOverlay;
            _bindMode      = _settings.HotkeyToggleMode;
            _bindVramBoost = _settings.HotkeyVramBoost;

            int hkGap  = S(10);
            int hkColW = (cardW - S(32) - (hkGap * 2)) / 3;

            cardHk.Controls.Add(new Label { Text = "Toggle Overlay", Font = _fSub, ForeColor = _cMuted, AutoSize = true, Location = new Point(S(16), S(36)) });
            _btnBindOverlay = new RoundedButton {
                Font = _fVal, Radius = S(7),
                Size = new Size(hkColW, S(30)), Location = new Point(S(16), S(56))
            };
            _btnBindOverlay.Click += (s, e) => BeginCapture(1);
            cardHk.Controls.Add(_btnBindOverlay);

            cardHk.Controls.Add(new Label { Text = "Switch HUD Mode", Font = _fSub, ForeColor = _cMuted, AutoSize = true, Location = new Point(S(16) + hkColW + hkGap, S(36)) });
            _btnBindMode = new RoundedButton {
                Font = _fVal, Radius = S(7),
                Size = new Size(hkColW, S(30)), Location = new Point(S(16) + hkColW + hkGap, S(56))
            };
            _btnBindMode.Click += (s, e) => BeginCapture(2);
            cardHk.Controls.Add(_btnBindMode);

            cardHk.Controls.Add(new Label { Text = "Toggle VRAM Boost", Font = _fSub, ForeColor = _cMuted, AutoSize = true, Location = new Point(S(16) + (hkColW + hkGap) * 2, S(36)) });
            _btnBindVramBoost = new RoundedButton {
                Font = _fVal, Radius = S(7),
                Size = new Size(hkColW, S(30)), Location = new Point(S(16) + (hkColW + hkGap) * 2, S(56))
            };
            _btnBindVramBoost.Click += (s, e) => BeginCapture(3);
            cardHk.Controls.Add(_btnBindVramBoost);
            UpdateBindButtons();

            // Card 4: Alert Thresholds (3 modern sliders + Alert Guide button)
            int cardThreshY = cardHkY + cardHkH + S(12);
            int cardThreshH = S(92);
            var cardThresh = NewCard(pad, cardThreshY, cardW, cardThreshH);
            this.Controls.Add(cardThresh);
            AddSectionHeader(cardThresh, "ALERT THRESHOLDS");

            int guideW = S(96);
            int logW   = S(86);
            int rstW   = S(104);
            int hdrGap = S(8);

            var btnResetThresh = new RoundedButton {
                Text = "Reset Defaults",
                Font = _fSec,
                Radius = S(6),
                FillColor = _cInputBg,
                HoverFillColor = _cBtnHov,
                BorderColor = _cBorder,
                HoverBorderColor = _cAccent,
                TextColor = _cMuted,
                Size = new Size(rstW, S(22)),
                Location = new Point(cardW - S(16) - guideW - hdrGap - logW - hdrGap - rstW, S(9))
            };
            btnResetThresh.Click += (s, e) => {
                var def = new AppSettings();
                _sldVramWarn.Value = def.WarnVramPct;
                _sldVramCrit.Value = def.CritVramPct;
                _sldGpuTemp.Value  = def.GpuTempWarnC;
                RefreshTestIfActive();
                _lblStatus.ForeColor = _cAccent;
                _lblStatus.Text = string.Format("Alert thresholds reset to defaults ({0}% / {1}% / {2}\u00B0C). Click Save & Apply to save.",
                    def.WarnVramPct, def.CritVramPct, def.GpuTempWarnC);
            };
            cardThresh.Controls.Add(btnResetThresh);

            var btnLog = new RoundedButton {
                Text = "Alert Log",
                Font = _fSec,
                Radius = S(6),
                FillColor = _cInputBg,
                HoverFillColor = _cBtnHov,
                BorderColor = _cBorder,
                HoverBorderColor = _cAccent,
                TextColor = _cText,
                Size = new Size(logW, S(22)),
                Location = new Point(cardW - S(16) - guideW - hdrGap - logW, S(9))
            };
            btnLog.Click += (s, e) => {
                using (var dlg = new AlertLogForm(_dpiScale, _sessionLog, _settings, this.Icon)) {
                    dlg.ShowDialog(this);
                }
            };
            cardThresh.Controls.Add(btnLog);

            var btnGuide = new RoundedButton {
                Text = "Alert Guide",
                Font = _fSec,
                Radius = S(6),
                FillColor = _cInputBg,
                HoverFillColor = _cBtnHov,
                BorderColor = _cBorder,
                HoverBorderColor = _cAccent,
                TextColor = _cText,
                Size = new Size(guideW, S(22)),
                Location = new Point(cardW - S(16) - guideW, S(9))
            };
            btnGuide.Click += (s, e) => {
                using (var guide = new AlertGuideForm(_dpiScale, _settings, this.Icon)) {
                    guide.ShowDialog(this);
                }
            };
            cardThresh.Controls.Add(btnGuide);

            int thGap = S(18);
            int thW   = (cardW - S(32) - thGap * 2) / 3;
            _sldVramWarn = AddSlider(cardThresh, "VRAM Warning",  "%",       50,  98, 1, _settings.WarnVramPct,  S(16),                   S(38), thW);
            _sldVramCrit = AddSlider(cardThresh, "VRAM Critical", "%",       55,  99, 1, _settings.CritVramPct,  S(16) + (thW + thGap),   S(38), thW);
            _sldGpuTemp  = AddSlider(cardThresh, "GPU Temp",      "\u00B0C", 60, 100, 1, _settings.GpuTempWarnC, S(16) + (thW + thGap)*2, S(38), thW);

            EventHandler onDraftChanged = (s, e) => RefreshTestIfActive();
            _togShowFps.CheckedChanged     += onDraftChanged;
            _togAlwaysStats.CheckedChanged += onDraftChanged;
            _sldOffsetX.ValueChanged       += onDraftChanged;
            _sldOffsetY.ValueChanged       += onDraftChanged;
            _sldOpacity.ValueChanged       += onDraftChanged;
            _sldUiScale.ValueChanged       += onDraftChanged;
            _sldVramWarn.ValueChanged      += onDraftChanged;
            _sldVramCrit.ValueChanged      += onDraftChanged;
            _sldGpuTemp.ValueChanged       += onDraftChanged;

            // Card 5: VRAM Boost / Gaming Mode (one-click toggle)
            int cardBoostY = cardThreshY + cardThreshH + S(12);
            int cardBoostH = S(106);
            var cardBoost = NewCard(pad, cardBoostY, cardW, cardBoostH);
            this.Controls.Add(cardBoost);
            AddSectionHeader(cardBoost, "VRAM BOOST / GAMING MODE");

            int boostCfgW = S(110);
            var btnBoostCfg = new RoundedButton {
                Text = "Boost Settings",
                Font = _fSec,
                Radius = S(6),
                FillColor = _cInputBg,
                HoverFillColor = _cBtnHov,
                BorderColor = _cBorder,
                HoverBorderColor = _cAccent,
                TextColor = _cText,
                Size = new Size(boostCfgW, S(22)),
                Location = new Point(cardW - S(16) - boostCfgW, S(9))
            };
            btnBoostCfg.Click += (s, e) => {
                using (var dlg = new VramBoostSettingsForm(_dpiScale, _settings, this.Icon)) {
                    if (dlg.ShowDialog(this) == DialogResult.OK) {
                        UpdateVramBoostButton();
                        if (_onVramBoostChanged != null) _onVramBoostChanged();
                        _lblStatus.ForeColor = _cAccent;
                        _lblStatus.Text = "VRAM Boost settings saved.";
                    }
                }
            };
            cardBoost.Controls.Add(btnBoostCfg);

            int boostBtnW = S(146);
            int boostTextW = cardW - S(32) - boostBtnW - S(14);
            cardBoost.Controls.Add(new Label {
                Text = "Reclaim significant VRAM used by extra displays & overlays",
                Font = _fVal,
                ForeColor = _cText,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                Size = new Size(boostTextW, S(18)),
                Location = new Point(S(16), S(34))
            });
            cardBoost.Controls.Add(new Label {
                Text = "Turns off selected VRAM-heavy features & refreshes Windows Desktop Manager.",
                Font = _fSub,
                ForeColor = _cMuted,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                Size = new Size(boostTextW, S(28)),
                Location = new Point(S(16), S(53))
            });
            _lblBoostEst = new Label {
                Font = _fSec,
                ForeColor = _cAccent,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                Size = new Size(boostTextW, S(18)),
                Location = new Point(S(16), S(82))
            };
            cardBoost.Controls.Add(_lblBoostEst);

            _btnVramBoost = new RoundedButton {
                Font = _fBtn,
                Radius = S(8),
                Size = new Size(boostBtnW, S(36)),
                Location = new Point(cardW - S(16) - boostBtnW, S(48))
            };
            _btnVramBoost.Click += OnVramBoostClick;
            cardBoost.Controls.Add(_btnVramBoost);
            UpdateVramBoostButton();

            // Status line
            int statusY = cardBoostY + cardBoostH + S(10);
            _lblStatus = new Label {
                Text = "Click 'Test HUD' to preview live changes before pressing Save & Apply.",
                Font = _fSub,
                ForeColor = _cMuted,
                UseMnemonic = false,
                Size = new Size(cardW, S(20)),
                Location = new Point(pad, statusY)
            };
            this.Controls.Add(_lblStatus);

            // Footer Buttons (all smooth rounded)
            int btnY = statusY + S(26);
            int btnH = S(36);

            var btnUninstall = new RoundedButton {
                Text = "Uninstall",
                Font = _fBtn,
                Radius = S(8),
                FillColor = _cDangerBg,
                HoverFillColor = _cDangerHov,
                BorderColor = Color.FromArgb(110, 242, 112, 112),
                HoverBorderColor = _cDangerFg,
                TextColor = _cDangerFg,
                Size = new Size(S(104), btnH),
                Location = new Point(pad, btnY)
            };
            btnUninstall.Click += OnUninstallClick;
            this.Controls.Add(btnUninstall);

            int btnApplyW = S(148);
            int btnTestW  = S(124);
            int btnGap    = S(10);

            _btnTest = new RoundedButton {
                Text = "Test HUD",
                Font = _fBtn,
                Radius = S(8),
                Size = new Size(btnTestW, btnH),
                Location = new Point(winW - pad - btnApplyW - btnGap - btnTestW, btnY)
            };
            _btnTest.Click += (s, e) => {
                _testing = !_testing;
                UpdateTestButton();
                if (_testing) {
                    _onTestPreview(BuildDraftSettings());
                    _lblStatus.ForeColor = _cAccent;
                    _lblStatus.Text = "Live Test active — tweak any slider or toggle to preview before saving.";
                } else {
                    _onTestPreview(null);
                    _lblStatus.ForeColor = _cMuted;
                    _lblStatus.Text = "Test HUD stopped.";
                }
            };
            UpdateTestButton();
            this.Controls.Add(_btnTest);

            var btnApply = new RoundedButton {
                Text = "Save & Apply",
                Font = _fBtn,
                Radius = S(8),
                FillColor = _cAccentBtn,
                HoverFillColor = _cAccentHov,
                BorderColor = Color.FromArgb(80, 96, 224, 160),
                HoverBorderColor = _cAccent,
                TextColor = Color.White,
                Size = new Size(btnApplyW, btnH),
                Location = new Point(winW - pad - btnApplyW, btnY)
            };
            btnApply.Click += OnSaveApplyClick;
            this.Controls.Add(btnApply);

            this.ClientSize = new Size(winW, btnY + btnH + S(20));

            _boostPollTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            _boostPollTimer.Tick += (s, e) => {
                if (this.Visible && !_vramBoostBusy) RefreshBoostEstimateAsync();
            };
        }

        private RoundedPanel NewCard(int x, int y, int w, int h) {
            return new RoundedPanel {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = _cCard,
                FillColor = _cCard,
                BorderColor = _cBorder,
                Radius = S(10)
            };
        }

        private void AddSectionHeader(Panel parent, string text) {
            parent.Controls.Add(new Label {
                Text = text,
                Font = _fSec,
                ForeColor = _cAccent,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                AutoSize = true,
                Location = new Point(S(16), S(12))
            });
        }

        private ToggleRow AddToggleRow(Panel parent, string text, int y, bool isChecked) {
            var row = new ToggleRow(text, isChecked, _dpiScale, _fBody) {
                Size = new Size(parent.Width - S(24), S(28)),
                Location = new Point(S(12), y)
            };
            parent.Controls.Add(row);
            return row;
        }

        private ModernSlider AddSlider(Panel parent, string label, string suffix, int min, int max, int step, int val, int x, int y, int width) {
            var sld = new ModernSlider(label, suffix, min, max, step, val, _dpiScale, _fSub, _fVal) {
                Size = new Size(width, S(42)),
                Location = new Point(x, y)
            };
            parent.Controls.Add(sld);
            return sld;
        }

        private AppSettings BuildDraftSettings() {
            return new AppSettings {
                ShowFps             = _togShowFps.Checked,
                ShowStatsAlways     = _togAlwaysStats.Checked,
                HotkeyToggleOverlay = _bindOverlay,
                HotkeyToggleMode    = _bindMode,
                HotkeyVramBoost     = _bindVramBoost,
                Corner              = _selectedCorner,
                OffsetX             = _sldOffsetX.Value,
                OffsetY             = _sldOffsetY.Value,
                OpacityPct          = _sldOpacity.Value,
                UiScalePct          = _sldUiScale.Value,
                WarnVramPct         = _sldVramWarn.Value,
                CritVramPct         = _sldVramCrit.Value,
                SpillEvictMB        = _settings.SpillEvictMB,
                GpuTempWarnC        = _sldGpuTemp.Value
            };
        }

        private void RefreshTestIfActive() {
            if (_syncing || !_testing) return;
            _onTestPreview(BuildDraftSettings());
        }

        private void UpdateTestButton() {
            if (_btnTest == null) return;
            if (_testing) {
                _btnTest.Text = "Stop Test";
                _btnTest.FillColor = Color.FromArgb(26, 46, 38);
                _btnTest.HoverFillColor = Color.FromArgb(32, 56, 46);
                _btnTest.BorderColor = _cAccent;
                _btnTest.HoverBorderColor = _cAccent;
                _btnTest.TextColor = _cAccent;
            } else {
                _btnTest.Text = "Test HUD";
                _btnTest.FillColor = _cCard;
                _btnTest.HoverFillColor = _cBtnHov;
                _btnTest.BorderColor = _cBorder;
                _btnTest.HoverBorderColor = Color.FromArgb(72, 84, 108);
                _btnTest.TextColor = _cText;
            }
            _btnTest.Invalidate();
        }

        private void StopTestMode() {
            if (!_testing) return;
            _testing = false;
            UpdateTestButton();
            _onTestPreview(null);
        }

        private void BeginCapture(int slot) {
            _capturingSlot = (_capturingSlot == slot) ? 0 : slot;
            UpdateBindButtons();
            if (_capturingSlot != 0) {
                _lblStatus.ForeColor = _cAccent;
                _lblStatus.Text = "Press desired key combination (or Esc to clear)...";
            }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e) {
            if (_capturingSlot == 0) return;
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Escape) {
                if (_capturingSlot == 1) _bindOverlay = "None";
                else if (_capturingSlot == 2) _bindMode = "None";
                else if (_capturingSlot == 3) _bindVramBoost = "None";
                _capturingSlot = 0;
                UpdateBindButtons();
                _lblStatus.ForeColor = _cMuted;
                _lblStatus.Text = "Hotkey cleared. Click Save & Apply to confirm.";
                return;
            }

            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu ||
                e.KeyCode == Keys.LControlKey || e.KeyCode == Keys.RControlKey ||
                e.KeyCode == Keys.LShiftKey || e.KeyCode == Keys.RShiftKey ||
                e.KeyCode == Keys.LMenu || e.KeyCode == Keys.RMenu ||
                e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) {
                return;
            }

            string combo = GlobalHotkeyHost.FormatCombo(e.Control, e.Alt, e.Shift, e.KeyCode);
            if (_capturingSlot == 1) _bindOverlay = combo;
            else if (_capturingSlot == 2) _bindMode = combo;
            else if (_capturingSlot == 3) _bindVramBoost = combo;
            _capturingSlot = 0;
            UpdateBindButtons();
            _lblStatus.ForeColor = _cAccent;
            _lblStatus.Text = "Bound to " + combo + ". Click Save & Apply to activate.";
        }

        private void UpdateBindButtons() {
            StyleBindButton(_btnBindOverlay,   _bindOverlay,   _capturingSlot == 1);
            StyleBindButton(_btnBindMode,      _bindMode,      _capturingSlot == 2);
            StyleBindButton(_btnBindVramBoost, _bindVramBoost, _capturingSlot == 3);
        }

        private void StyleBindButton(RoundedButton b, string combo, bool capturing) {
            if (b == null) return;
            if (capturing) {
                b.Text = "Press keys... (Esc = clear)";
                b.FillColor = Color.FromArgb(26, 46, 38);
                b.HoverFillColor = Color.FromArgb(32, 56, 46);
                b.BorderColor = _cAccent;
                b.HoverBorderColor = _cAccent;
                b.TextColor = _cAccent;
            } else {
                b.Text = string.IsNullOrWhiteSpace(combo) ? "None" : combo.Replace("+", " + ");
                b.FillColor = _cInputBg;
                b.HoverFillColor = _cBtnHov;
                b.BorderColor = _cBorder;
                b.HoverBorderColor = Color.FromArgb(72, 84, 108);
                b.TextColor = (b.Text == "None") ? _cMuted : _cText;
            }
            b.Invalidate();
        }

        private void UpdateCornerButtons() {
            foreach (var kv in _cornerButtons) {
                bool active = kv.Key.Equals(_selectedCorner, StringComparison.OrdinalIgnoreCase);
                kv.Value.FillColor        = active ? _cAccentBtn : _cInputBg;
                kv.Value.HoverFillColor   = active ? _cAccentHov : _cBtnHov;
                kv.Value.BorderColor      = active ? _cAccent    : _cBorder;
                kv.Value.HoverBorderColor = active ? _cAccent    : Color.FromArgb(72, 84, 108);
                kv.Value.TextColor        = active ? Color.White : _cText;
                kv.Value.Invalidate();
            }
        }

        public void SyncFromSettings() {
            _syncing = true;
            try {
                _togShowFps.Checked     = _settings.ShowFps;
                _togAlwaysStats.Checked = _settings.ShowStatsAlways;
                _bindOverlay            = _settings.HotkeyToggleOverlay;
                _bindMode               = _settings.HotkeyToggleMode;
                _bindVramBoost          = _settings.HotkeyVramBoost;
                _capturingSlot          = 0;
                UpdateBindButtons();
                _togAutoStart.Checked   = SystemIntegration.IsAutoStartEnabled();
                _togShortcut.Checked    = File.Exists(AppSettings.DesktopLnk);
                _selectedCorner         = AppSettings.NormalizeCorner(_settings.Corner);
                UpdateCornerButtons();
                _sldOffsetX.Value       = _settings.OffsetX;
                _sldOffsetY.Value       = _settings.OffsetY;
                _sldOpacity.Value       = _settings.OpacityPct;
                _sldUiScale.Value       = _settings.UiScalePct;
                _sldVramWarn.Value      = _settings.WarnVramPct;
                _sldVramCrit.Value      = _settings.CritVramPct;
                _sldGpuTemp.Value       = _settings.GpuTempWarnC;
                UpdateVramBoostButton();
            } finally {
                _syncing = false;
            }
        }

        public void UpdateVramBoostButton() {
            if (_btnVramBoost == null) return;
            if (_vramBoostBusy) {
                bool wasActive = VramBoostController.IsActive(_settings);
                _btnVramBoost.Text = wasActive ? "Restoring..." : "Applying...";
                _btnVramBoost.FillColor = _cInputBg;
                _btnVramBoost.HoverFillColor = _cInputBg;
                _btnVramBoost.BorderColor = _cBorder;
                _btnVramBoost.HoverBorderColor = _cBorder;
                _btnVramBoost.TextColor = _cMuted;
                _btnVramBoost.Enabled = false;
            } else if (VramBoostController.IsActive(_settings)) {
                _btnVramBoost.Text = "Restore Desktop";
                _btnVramBoost.FillColor = Color.FromArgb(52, 38, 18);
                _btnVramBoost.HoverFillColor = Color.FromArgb(68, 48, 22);
                _btnVramBoost.BorderColor = Color.FromArgb(245, 176, 65);
                _btnVramBoost.HoverBorderColor = Color.FromArgb(255, 196, 92);
                _btnVramBoost.TextColor = Color.FromArgb(245, 176, 65);
                _btnVramBoost.Enabled = true;
            } else {
                _btnVramBoost.Text = "Enable VRAM Boost";
                _btnVramBoost.FillColor = _cInputBg;
                _btnVramBoost.HoverFillColor = Color.FromArgb(26, 46, 38);
                _btnVramBoost.BorderColor = Color.FromArgb(90, 52, 199, 132);
                _btnVramBoost.HoverBorderColor = _cAccent;
                _btnVramBoost.TextColor = _cAccent;
                _btnVramBoost.Enabled = true;
            }
            _btnVramBoost.Invalidate();
            RefreshBoostEstimateAsync();
        }

        private void RefreshBoostEstimateAsync() {
            if (_lblBoostEst == null || _boostProbing) return;
            _boostProbing = true;
            if (string.IsNullOrEmpty(_lblBoostEst.Text)) {
                _lblBoostEst.Text = "Measuring live VRAM usage...";
            }
            var t = new System.Threading.Thread(() => {
                try {
                    string txt = VramBoostController.EstimateSavings(_settings).FormatSummary();
                    if (!this.IsDisposed && this.IsHandleCreated) {
                        this.BeginInvoke((Action)(() => {
                            if (_lblBoostEst != null && !_lblBoostEst.IsDisposed) _lblBoostEst.Text = txt;
                        }));
                    }
                } catch {
                } finally {
                    _boostProbing = false;
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnVramBoostClick(object sender, EventArgs e) {
            if (_vramBoostBusy) return;
            bool turningOff = VramBoostController.IsActive(_settings);
            _vramBoostBusy = true;
            _btnVramBoost.Enabled = false;
            _btnVramBoost.Text = turningOff ? "Restoring..." : "Applying...";
            _btnVramBoost.Invalidate();
            _lblStatus.ForeColor = _cMuted;
            _lblStatus.Text = turningOff
                ? "Restoring extra monitors, NVIDIA Overlay & paused apps..."
                : "Applying VRAM Boost settings & freeing GPU memory...";

            var t = new System.Threading.Thread(() => {
                var res = VramBoostController.Toggle(_settings);
                try {
                    if (!this.IsDisposed && this.IsHandleCreated) {
                        this.BeginInvoke((Action)(() => {
                            _vramBoostBusy = false;
                            UpdateVramBoostButton();
                            _lblStatus.ForeColor = res.Success ? _cAccent : _cDangerFg;
                            _lblStatus.Text = res.Summary;
                            // Ensure Settings window stays visible on primary display if secondary monitors turned off
                            var prim = Screen.PrimaryScreen.WorkingArea;
                            if (!prim.IntersectsWith(this.Bounds)) {
                                this.Location = new Point(
                                    prim.Left + Math.Max(0, (prim.Width - this.Width) / 2),
                                    prim.Top + Math.Max(0, (prim.Height - this.Height) / 2));
                            }
                            if (_onVramBoostChanged != null) _onVramBoostChanged();
                        }));
                    }
                } catch {}
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnSaveApplyClick(object sender, EventArgs e) {
            try {
                int vWarn = _sldVramWarn.Value;
                int vCrit = _sldVramCrit.Value;
                if (vCrit <= vWarn) {
                    vCrit = Math.Min(99, vWarn + 2);
                    _sldVramCrit.Value = vCrit;
                }

                _settings.ShowFps             = _togShowFps.Checked;
                _settings.ShowStatsAlways     = _togAlwaysStats.Checked;
                _settings.HotkeyToggleOverlay = _bindOverlay;
                _settings.HotkeyToggleMode    = _bindMode;
                _settings.HotkeyVramBoost     = _bindVramBoost;
                _settings.Corner              = _selectedCorner;
                _settings.OffsetX             = _sldOffsetX.Value;
                _settings.OffsetY             = _sldOffsetY.Value;
                _settings.OpacityPct          = _sldOpacity.Value;
                _settings.UiScalePct          = _sldUiScale.Value;
                _settings.WarnVramPct         = vWarn;
                _settings.CritVramPct         = vCrit;
                _settings.GpuTempWarnC        = _sldGpuTemp.Value;
                _settings.Save();

                SystemIntegration.SetAutoStart(_togAutoStart.Checked);
                SystemIntegration.SetDesktopShortcut(_togShortcut.Checked, _togAutoStart.Checked);

                _onSettingsApplied();

                _lblStatus.ForeColor = _cAccent;
                _lblStatus.Text = "Saved & applied! Close this window anytime to keep running in the tray.";
            } catch (Exception ex) {
                _lblStatus.ForeColor = _cDangerFg;
                _lblStatus.Text = "Error: " + ex.Message;
            }
        }

        private void OnUninstallClick(object sender, EventArgs e) {
            if (MessageBox.Show("Remove auto-start, Desktop shortcut, saved settings, and exit ZeroHookHUD?", "Uninstall ZeroHookHUD", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) {
                return;
            }
            try {
                SystemIntegration.SetAutoStart(false);
                SystemIntegration.SetDesktopShortcut(false, false);
                if (File.Exists(AppSettings.SettingsPath)) File.Delete(AppSettings.SettingsPath);
                VramBoostController.ClearSavedState();
                MessageBox.Show("ZeroHookHUD auto-start and settings have been removed. Exiting now.", "ZeroHookHUD Uninstalled", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _onUninstallExit();
            } catch (Exception ex) {
                _lblStatus.ForeColor = _cDangerFg;
                _lblStatus.Text = "Uninstall error: " + ex.Message;
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (_boostPollTimer != null) { _boostPollTimer.Stop(); _boostPollTimer.Dispose(); _boostPollTimer = null; }
                _fTitle.Dispose(); _fSub.Dispose(); _fSec.Dispose(); _fBody.Dispose(); _fVal.Dispose(); _fBtn.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal class AlertGuideForm : Form {
        private readonly double _scale;
        private readonly Font _fTitle = new Font("Segoe UI Semibold", 13f, FontStyle.Regular);
        private readonly Font _fSub   = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        private readonly Font _fBadge = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
        private readonly Font _fDesc  = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
        private readonly Font _fImp   = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        private readonly Font _fBtn   = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);

        private int S(double v) { return (int)Math.Round(v * _scale); }

        public AlertGuideForm(double dpiScale, AppSettings settings, Icon icon) {
            _scale = dpiScale;
            if (icon != null) this.Icon = icon;

            Color cBg     = Color.FromArgb(15, 18, 24);
            Color cCard   = Color.FromArgb(23, 27, 36);
            Color cBorder = Color.FromArgb(40, 47, 62);
            Color cText   = Color.FromArgb(232, 236, 242);
            Color cMuted  = Color.FromArgb(148, 160, 180);
            Color cAmber  = Color.FromArgb(245, 176, 65);
            Color cRed    = Color.FromArgb(242, 112, 112);

            int winW  = S(640);
            int pad   = S(20);
            int cardW = winW - pad * 2;

            this.Text = "ZeroHookHUD — Alert Guide";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = cBg;
            this.ForeColor = cText;
            this.AutoScaleMode = AutoScaleMode.None;
            this.KeyPreview = true;
            this.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) this.Close(); };
            this.HandleCreated += (s, e) => HardwareNative.EnableDarkTitleBar(this.Handle);

            this.Controls.Add(new Label {
                Text = "Alert Guide — What Each Warning Means",
                Font = _fTitle,
                ForeColor = cText,
                AutoSize = true,
                Location = new Point(pad, S(14))
            });

            this.Controls.Add(new Label {
                Text = "Normal 100% GPU/CPU load never triggers alerts. Warnings only appear when something is hurting performance.",
                Font = _fSub,
                ForeColor = cMuted,
                AutoSize = true,
                Location = new Point(pad, S(42))
            });

            var rows = new[] {
                Tuple.Create(string.Format("VRM {0}%", settings.WarnVramPct),         cAmber, "VRAM usage reached your Warning threshold.",
                    "Approaching full—upcoming scenes or high-res textures may begin to stutter."),
                Tuple.Create(string.Format("VRM {0}%", settings.CritVramPct),         cRed,   "VRAM critically full (or under 700 MB free).",
                    "High risk of sudden FPS drops and blurry texture pop-in; lower texture quality."),
                Tuple.Create(string.Format("VRM {0}% SPILL", Math.Min(99, settings.CritVramPct + 2)), cRed, "Dedicated VRAM is spilling into slower system RAM.",
                    "Causes severe stuttering and massive FPS drops—lower textures or ray tracing."),
                Tuple.Create(string.Format("GPU {0}\u00B0C", settings.GpuTempWarnC),  cAmber, "GPU temperature reached your Temp Warning threshold.",
                    "Getting hot—GPU boost clocks may start stepping down."),
                Tuple.Create(string.Format("GPU {0}\u00B0C THROT", settings.GpuTempWarnC + 4), cRed, "NVIDIA NVML reports active thermal throttling.",
                    "GPU is actively cutting clocks to cool down—check fan curves or case airflow."),
                Tuple.Create("GPU PWR BRAKE",                                         cRed,   "NVIDIA hardware power-brake is capping GPU clocks.",
                    "Severe FPS loss caused by power delivery/cable protection or thermal safety."),
                Tuple.Create("CPU THROT 82%",                                         cRed,   "CPU clocks dropped below 88% of base under load.",
                    "CPU thermal or power throttling—causes poor 1% lows and uneven frametimes."),
                Tuple.Create("CPU QUEUE 28",                                          cAmber, "Too many threads waiting for CPU cores.",
                    "Background apps are starving the game—causes microstutter and input lag."),
                Tuple.Create("RAM 90%",                                               cAmber, "System RAM >= 90% used (or under 3 GB free).",
                    "Close heavy background apps (browsers, Discord) before Windows starts paging."),
                Tuple.Create("RAM 95% PAGE",                                          cRed,   "System RAM exhausted (>= 94% or under 2 GB free).",
                    "Windows is swapping memory to disk—causes heavy freezing and frametime spikes.")
            };

            int rowH  = S(44);
            int cardY = S(68);
            int cardH = S(14) + rows.Length * rowH;

            var card = new RoundedPanel {
                Location = new Point(pad, cardY),
                Size = new Size(cardW, cardH),
                BackColor = cCard,
                FillColor = cCard,
                BorderColor = cBorder,
                Radius = S(10)
            };
            card.Paint += (s, e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                int badgeW = S(132);
                int badgeH = S(24);
                int y = S(7);

                using (var descBr = new SolidBrush(Color.FromArgb(228, 233, 240)))
                using (var impBr  = new SolidBrush(Color.FromArgb(148, 160, 180)))
                using (var divPen = new Pen(Color.FromArgb(34, 40, 54), 1f))
                using (var sfC = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }) {
                    for (int i = 0; i < rows.Length; i++) {
                        var row = rows[i];
                        Color accent = row.Item2;
                        Color pillBg = (accent == cRed) ? Color.FromArgb(46, 22, 26) : Color.FromArgb(44, 34, 18);

                        var bRect = new RectangleF(S(14), y + (rowH - badgeH) / 2f, badgeW, badgeH);
                        using (var bp = UiDraw.RoundedRect(bRect, S(6)))
                        using (var bBr = new SolidBrush(pillBg))
                        using (var bPen = new Pen(Color.FromArgb(110, accent), 1f)) {
                            g.FillPath(bBr, bp);
                            g.DrawPath(bPen, bp);
                        }

                        float dotD = S(6);
                        using (var dBr = new SolidBrush(accent)) {
                            g.FillEllipse(dBr, bRect.X + S(8), bRect.Y + (badgeH - dotD) / 2f, dotD, dotD);
                        }
                        using (var tBr = new SolidBrush(accent)) {
                            g.DrawString(row.Item1, _fBadge, tBr, new RectangleF(bRect.X + S(19), bRect.Y, badgeW - S(22), badgeH), sfC);
                        }

                        float textX = S(14) + badgeW + S(14);
                        float textW = cardW - textX - S(14);
                        g.DrawString(row.Item3, _fDesc, descBr, new RectangleF(textX, y + S(4),  textW, S(18)), sfC);
                        g.DrawString(row.Item4, _fImp,  impBr,  new RectangleF(textX, y + S(22), textW, S(18)), sfC);

                        if (i < rows.Length - 1) {
                            g.DrawLine(divPen, S(14), y + rowH, cardW - S(14), y + rowH);
                        }
                        y += rowH;
                    }
                }
            };
            this.Controls.Add(card);

            int btnY = cardY + cardH + S(14);
            int btnW = S(104);
            int btnH = S(34);
            var btnClose = new RoundedButton {
                Text = "Close",
                Font = _fBtn,
                Radius = S(8),
                FillColor = Color.FromArgb(34, 158, 104),
                HoverFillColor = Color.FromArgb(44, 180, 120),
                BorderColor = Color.FromArgb(80, 96, 224, 160),
                HoverBorderColor = Color.FromArgb(52, 199, 132),
                TextColor = Color.White,
                Size = new Size(btnW, btnH),
                Location = new Point(winW - pad - btnW, btnY)
            };
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);

            this.ClientSize = new Size(winW, btnY + btnH + S(18));
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                _fTitle.Dispose(); _fSub.Dispose(); _fBadge.Dispose(); _fDesc.Dispose(); _fImp.Dispose(); _fBtn.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal class AlertLogForm : Form {
        private readonly double _scale;
        private readonly SessionAlertLog _log;
        private readonly AppSettings _settings;
        private readonly Font _fTitle = new Font("Segoe UI Semibold", 13f, FontStyle.Regular);
        private readonly Font _fSub   = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        private readonly Font _fTime  = new Font("Consolas", 8.75f, FontStyle.Regular);
        private readonly Font _fBadge = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
        private readonly Font _fGame  = new Font("Segoe UI", 9f, FontStyle.Regular);
        private readonly Font _fBtn   = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);

        private Panel _listHost;
        private Label _lblCount;

        private int S(double v) { return (int)Math.Round(v * _scale); }

        public AlertLogForm(double dpiScale, SessionAlertLog log, AppSettings settings, Icon icon) {
            _scale = dpiScale;
            _log = log;
            _settings = settings;
            if (icon != null) this.Icon = icon;

            Color cBg     = Color.FromArgb(15, 18, 24);
            Color cCard   = Color.FromArgb(23, 27, 36);
            Color cBorder = Color.FromArgb(40, 47, 62);
            Color cText   = Color.FromArgb(232, 236, 242);
            Color cMuted  = Color.FromArgb(148, 160, 180);

            int winW  = S(540);
            int pad   = S(20);
            int cardW = winW - pad * 2;

            this.Text = "ZeroHookHUD — Session Alert Log";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = cBg;
            this.ForeColor = cText;
            this.AutoScaleMode = AutoScaleMode.None;
            this.KeyPreview = true;
            this.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) this.Close(); };
            this.HandleCreated += (s, e) => HardwareNative.EnableDarkTitleBar(this.Handle);

            this.Controls.Add(new Label {
                Text = "Session Alert Log",
                Font = _fTitle,
                ForeColor = cText,
                AutoSize = true,
                Location = new Point(pad, S(14))
            });

            _lblCount = new Label {
                Font = _fSub,
                ForeColor = cMuted,
                AutoSize = true,
                Location = new Point(pad, S(42))
            };
            this.Controls.Add(_lblCount);

            int cardY = S(68);
            int cardH = S(320);
            var card = new RoundedPanel {
                Location = new Point(pad, cardY),
                Size = new Size(cardW, cardH),
                BackColor = cCard,
                FillColor = cCard,
                BorderColor = cBorder,
                Radius = S(10)
            };
            this.Controls.Add(card);

            _listHost = new Panel {
                Location = new Point(S(8), S(8)),
                Size = new Size(cardW - S(16), cardH - S(16)),
                BackColor = cCard,
                AutoScroll = true
            };
            card.Controls.Add(_listHost);

            int btnY = cardY + cardH + S(14);
            int btnH = S(34);

            var btnClear = new RoundedButton {
                Text = "Clear Log",
                Font = _fBtn,
                Radius = S(8),
                FillColor = Color.FromArgb(40, 22, 26),
                HoverFillColor = Color.FromArgb(58, 28, 34),
                BorderColor = Color.FromArgb(110, 242, 112, 112),
                HoverBorderColor = Color.FromArgb(242, 112, 112),
                TextColor = Color.FromArgb(242, 112, 112),
                Size = new Size(S(102), btnH),
                Location = new Point(pad, btnY)
            };
            btnClear.Click += (s, e) => { _log.Clear(); RebuildList(); };
            this.Controls.Add(btnClear);

            int btnCloseW = S(100);
            int btnGuideW = S(118);
            int btnGap    = S(10);

            var btnGuide = new RoundedButton {
                Text = "Alert Guide",
                Font = _fBtn,
                Radius = S(8),
                FillColor = cCard,
                HoverFillColor = Color.FromArgb(34, 40, 52),
                BorderColor = cBorder,
                HoverBorderColor = Color.FromArgb(52, 199, 132),
                TextColor = cText,
                Size = new Size(btnGuideW, btnH),
                Location = new Point(winW - pad - btnCloseW - btnGap - btnGuideW, btnY)
            };
            btnGuide.Click += (s, e) => {
                using (var guide = new AlertGuideForm(_scale, _settings, this.Icon)) {
                    guide.ShowDialog(this);
                }
            };
            this.Controls.Add(btnGuide);

            var btnClose = new RoundedButton {
                Text = "Close",
                Font = _fBtn,
                Radius = S(8),
                FillColor = Color.FromArgb(34, 158, 104),
                HoverFillColor = Color.FromArgb(44, 180, 120),
                BorderColor = Color.FromArgb(80, 96, 224, 160),
                HoverBorderColor = Color.FromArgb(52, 199, 132),
                TextColor = Color.White,
                Size = new Size(btnCloseW, btnH),
                Location = new Point(winW - pad - btnCloseW, btnY)
            };
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);

            this.ClientSize = new Size(winW, btnY + btnH + S(18));
            RebuildList();
        }

        private void RebuildList() {
            _listHost.Controls.Clear();
            var entries = _log.GetSnapshot();
            _lblCount.Text = (entries.Count == 0)
                ? "In-memory session log (0 alerts recorded — zero disk usage)."
                : string.Format("In-memory session log ({0} alert{1}, newest first — 30s dedup per type).", entries.Count, entries.Count == 1 ? "" : "s");

            if (entries.Count == 0) {
                _listHost.Controls.Add(new Label {
                    Text = "No performance warnings recorded this session.\n\nIf VRAM spill, GPU/CPU throttling, or RAM paging occurs while gaming, it will appear here.",
                    Font = _fSub,
                    ForeColor = Color.FromArgb(130, 142, 162),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Size = new Size(_listHost.Width - S(16), _listHost.Height - S(16)),
                    Location = new Point(S(8), S(8))
                });
                return;
            }

            int rowH = S(34);
            int canvasH = Math.Max(_listHost.Height, entries.Count * rowH + S(4));
            int canvasW = _listHost.Width - (canvasH > _listHost.Height ? SystemInformation.VerticalScrollBarWidth + S(4) : 0);

            var canvas = new Panel {
                Location = new Point(0, 0),
                Size = new Size(canvasW, canvasH),
                BackColor = _listHost.BackColor
            };
            canvas.Paint += (s, e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                int timeW  = S(68);
                int badgeW = S(136);
                int badgeH = S(22);
                int y = 0;

                using (var timeBr = new SolidBrush(Color.FromArgb(146, 158, 178)))
                using (var gameBr = new SolidBrush(Color.FromArgb(228, 233, 240)))
                using (var divPen = new Pen(Color.FromArgb(34, 40, 54), 1f))
                using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }) {
                    for (int i = 0; i < entries.Count; i++) {
                        var item = entries[i];
                        bool isRed = (item.Accent.R >= 220 && item.Accent.G < 130);
                        Color accent = isRed ? Color.FromArgb(242, 112, 112) : Color.FromArgb(245, 176, 65);
                        Color pillBg = isRed ? Color.FromArgb(46, 22, 26) : Color.FromArgb(44, 34, 18);

                        g.DrawString(item.Timestamp.ToString("HH:mm:ss"), _fTime, timeBr, new RectangleF(S(6), y, timeW, rowH), sf);

                        var bRect = new RectangleF(S(6) + timeW + S(6), y + (rowH - badgeH) / 2f, badgeW, badgeH);
                        using (var bp = UiDraw.RoundedRect(bRect, S(6)))
                        using (var bBr = new SolidBrush(pillBg))
                        using (var bPen = new Pen(Color.FromArgb(110, accent), 1f)) {
                            g.FillPath(bBr, bp);
                            g.DrawPath(bPen, bp);
                        }
                        float dotD = S(6);
                        using (var dBr = new SolidBrush(accent)) {
                            g.FillEllipse(dBr, bRect.X + S(8), bRect.Y + (badgeH - dotD) / 2f, dotD, dotD);
                        }
                        using (var tBr = new SolidBrush(accent)) {
                            g.DrawString(item.Badge, _fBadge, tBr, new RectangleF(bRect.X + S(19), bRect.Y, badgeW - S(22), badgeH), sf);
                        }

                        float gx = bRect.Right + S(12);
                        g.DrawString(item.GameName, _fGame, gameBr, new RectangleF(gx, y, canvasW - gx - S(8), rowH), sf);

                        if (i < entries.Count - 1) {
                            g.DrawLine(divPen, S(6), y + rowH, canvasW - S(6), y + rowH);
                        }
                        y += rowH;
                    }
                }
            };
            _listHost.Controls.Add(canvas);
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                _fTitle.Dispose(); _fSub.Dispose(); _fTime.Dispose(); _fBadge.Dispose(); _fGame.Dispose(); _fBtn.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal class VramBoostSettingsForm : Form {
        private readonly double _scale;
        private readonly AppSettings _settings;
        private readonly Font _fTitle = new Font("Segoe UI Semibold", 13f, FontStyle.Regular);
        private readonly Font _fSub   = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        private readonly Font _fRow   = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);
        private readonly Font _fDesc  = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        private readonly Font _fBtn   = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);

        private int S(double v) { return (int)Math.Round(v * _scale); }

        public VramBoostSettingsForm(double dpiScale, AppSettings settings, Icon icon) {
            _scale = dpiScale;
            _settings = settings;
            if (icon != null) this.Icon = icon;

            Color cBg        = Color.FromArgb(15, 18, 24);
            Color cCard      = Color.FromArgb(23, 27, 36);
            Color cBorder    = Color.FromArgb(40, 47, 62);
            Color cText      = Color.FromArgb(232, 236, 242);
            Color cMuted     = Color.FromArgb(148, 160, 180);
            Color cAccent    = Color.FromArgb(52, 199, 132);
            Color cAccentBtn = Color.FromArgb(34, 158, 104);
            Color cAccentHov = Color.FromArgb(44, 180, 120);
            Color cBtnHov    = Color.FromArgb(34, 40, 52);

            int winW  = S(600);
            int pad   = S(20);
            int cardW = winW - pad * 2;

            this.Text = "ZeroHookHUD — VRAM Boost Settings";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = cBg;
            this.ForeColor = cText;
            this.AutoScaleMode = AutoScaleMode.None;
            this.KeyPreview = true;
            this.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) this.Close(); };
            this.HandleCreated += (s, e) => HardwareNative.EnableDarkTitleBar(this.Handle);

            this.Controls.Add(new Label {
                Text = "VRAM Boost — Game Mode Settings",
                Font = _fTitle,
                ForeColor = cText,
                UseMnemonic = false,
                AutoSize = true,
                Location = new Point(pad, S(14))
            });

            this.Controls.Add(new Label {
                Text = "Choose which VRAM-heavy features to turn off when VRAM Boost is enabled.",
                Font = _fSub,
                ForeColor = cMuted,
                UseMnemonic = false,
                AutoSize = true,
                Location = new Point(pad, S(42))
            });

            var items = new[] {
                Tuple.Create("Turn off secondary monitors",
                    "Switches to primary display only (pauses AIDA64 if active). Restores on exit.",
                    _settings.BoostDisableMonitors),
                Tuple.Create("Turn off NVIDIA Overlay",
                    "Disables ShadowPlay & stops NVIDIA Container. Re-enables on exit.",
                    _settings.BoostDisableNvidiaOverlay),
                Tuple.Create("Refresh Windows Desktop Manager",
                    "Refreshes the Windows compositor to immediately reclaim stale GPU memory.",
                    _settings.BoostRefreshDwm),
                Tuple.Create("Close Chromium-based browsers",
                    "Gracefully closes Chrome, Edge, Brave, Opera, Vivaldi & Arc. Tabs restore.",
                    _settings.BoostCloseBrowsers),
                Tuple.Create("Pause Wallpaper Engine",
                    "Stops animated desktop wallpapers to free GPU memory. Relaunches on exit.",
                    _settings.BoostPauseWallpaperEngine),
                Tuple.Create("Close Discord & Spotify",
                    "Closes GPU-accelerated Electron apps (leaves active voice calls). Relaunches on exit.",
                    _settings.BoostCloseElectronApps)
            };

            int rowH  = S(72);
            int cardY = S(68);
            int cardH = S(16) + items.Length * rowH;

            var card = new RoundedPanel {
                Location = new Point(pad, cardY),
                Size = new Size(cardW, cardH),
                BackColor = cCard,
                FillColor = cCard,
                BorderColor = cBorder,
                Radius = S(10)
            };

            var toggles = new ToggleRow[items.Length];
            var badgeLabels = new Label[items.Length];
            for (int i = 0; i < items.Length; i++) {
                int y = S(8) + i * rowH;
                var tog = new ToggleRow(items[i].Item1, items[i].Item3, _scale, _fRow) {
                    Size = new Size(cardW - S(24), S(24)),
                    Location = new Point(S(12), y)
                };
                card.Controls.Add(tog);
                toggles[i] = tog;

                card.Controls.Add(new Label {
                    Text = items[i].Item2,
                    Font = _fDesc,
                    ForeColor = cMuted,
                    BackColor = Color.Transparent,
                    UseMnemonic = false,
                    Size = new Size(cardW - S(36), S(18)),
                    Location = new Point(S(18), y + S(25))
                });

                var lblLive = new Label {
                    Text = "Measuring live VRAM...",
                    Font = _fDesc,
                    ForeColor = cMuted,
                    BackColor = Color.Transparent,
                    UseMnemonic = false,
                    Size = new Size(cardW - S(36), S(18)),
                    Location = new Point(S(18), y + S(44))
                };
                card.Controls.Add(lblLive);
                badgeLabels[i] = lblLive;
            }

            card.Paint += (s, e) => {
                using (var divPen = new Pen(Color.FromArgb(34, 40, 54), 1f)) {
                    for (int i = 0; i < items.Length - 1; i++) {
                        int divY = S(8) + (i + 1) * rowH - S(3);
                        e.Graphics.DrawLine(divPen, S(16), divY, cardW - S(16), divY);
                    }
                }
            };
            this.Controls.Add(card);

            VramBoostProbe probe = null;
            int estY = cardY + cardH + S(12);
            int estH = S(34);
            var estCard = new RoundedPanel {
                Location = new Point(pad, estY),
                Size = new Size(cardW, estH),
                BackColor = Color.FromArgb(20, 32, 28),
                FillColor = Color.FromArgb(20, 32, 28),
                BorderColor = Color.FromArgb(75, 52, 199, 132),
                Radius = S(8)
            };
            var lblEst = new Label {
                Text = "Measuring live VRAM & RAM usage...",
                Font = _fRow,
                ForeColor = cAccent,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Size = new Size(cardW - S(24), estH),
                Location = new Point(S(12), 0)
            };
            estCard.Controls.Add(lblEst);
            this.Controls.Add(estCard);

            Action refreshEstimate = () => {
                if (probe == null) return;
                var est = VramBoostController.EstimateSavings(
                    toggles[0].Checked, toggles[1].Checked, toggles[2].Checked,
                    toggles[3].Checked, toggles[4].Checked, toggles[5].Checked,
                    probe);
                lblEst.Text = est.FormatSummary();
                if (est.PerToggleBadges != null) {
                    for (int i = 0; i < badgeLabels.Length && i < est.PerToggleBadges.Length; i++) {
                        string bTxt = est.PerToggleBadges[i] ?? "";
                        badgeLabels[i].Text = bTxt;
                        bool hasLive = bTxt.IndexOf("Live:", StringComparison.OrdinalIgnoreCase) >= 0
                            || bTxt.IndexOf("Desktop Manager live:", StringComparison.OrdinalIgnoreCase) >= 0;
                        badgeLabels[i].ForeColor = (hasLive && toggles[i].Checked) ? cAccent : cMuted;
                    }
                }
            };
            for (int i = 0; i < toggles.Length; i++) {
                toggles[i].CheckedChanged += (s, e) => refreshEstimate();
            }

            bool probing = false;
            Action pollLive = () => {
                if (probing || this.IsDisposed) return;
                probing = true;
                var t = new System.Threading.Thread(() => {
                    try {
                        var measured = VramBoostController.CaptureProbe();
                        if (!this.IsDisposed && this.IsHandleCreated) {
                            this.BeginInvoke((Action)(() => {
                                probe = measured;
                                refreshEstimate();
                            }));
                        }
                    } catch {
                    } finally {
                        probing = false;
                    }
                });
                t.IsBackground = true;
                t.Start();
            };

            var liveTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            liveTimer.Tick += (s, e) => pollLive();
            this.Shown += (s, e) => { pollLive(); liveTimer.Start(); };
            this.FormClosed += (s, e) => { liveTimer.Stop(); liveTimer.Dispose(); };

            int btnY = estY + estH + S(12);
            int btnH = S(34);
            int btnSaveW = S(132);
            int btnCancelW = S(96);
            int btnResetW = S(124);

            var btnResetBoost = new RoundedButton {
                Text = "Reset Defaults",
                Font = _fBtn,
                Radius = S(8),
                FillColor = cCard,
                HoverFillColor = cBtnHov,
                BorderColor = cBorder,
                HoverBorderColor = Color.FromArgb(72, 84, 108),
                TextColor = cMuted,
                Size = new Size(btnResetW, btnH),
                Location = new Point(pad, btnY)
            };
            btnResetBoost.Click += (s, e) => {
                var def = new AppSettings();
                toggles[0].Checked = def.BoostDisableMonitors;
                toggles[1].Checked = def.BoostDisableNvidiaOverlay;
                toggles[2].Checked = def.BoostRefreshDwm;
                toggles[3].Checked = def.BoostCloseBrowsers;
                toggles[4].Checked = def.BoostPauseWallpaperEngine;
                toggles[5].Checked = def.BoostCloseElectronApps;
                refreshEstimate();
            };
            this.Controls.Add(btnResetBoost);

            var btnCancel = new RoundedButton {
                Text = "Cancel",
                Font = _fBtn,
                Radius = S(8),
                FillColor = cCard,
                HoverFillColor = cBtnHov,
                BorderColor = cBorder,
                HoverBorderColor = Color.FromArgb(72, 84, 108),
                TextColor = cText,
                Size = new Size(btnCancelW, btnH),
                Location = new Point(winW - pad - btnSaveW - S(10) - btnCancelW, btnY)
            };
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(btnCancel);

            var btnSave = new RoundedButton {
                Text = "Save Settings",
                Font = _fBtn,
                Radius = S(8),
                FillColor = cAccentBtn,
                HoverFillColor = cAccentHov,
                BorderColor = Color.FromArgb(80, 96, 224, 160),
                HoverBorderColor = cAccent,
                TextColor = Color.White,
                Size = new Size(btnSaveW, btnH),
                Location = new Point(winW - pad - btnSaveW, btnY)
            };
            btnSave.Click += (s, e) => {
                _settings.BoostDisableMonitors      = toggles[0].Checked;
                _settings.BoostDisableNvidiaOverlay = toggles[1].Checked;
                _settings.BoostRefreshDwm           = toggles[2].Checked;
                _settings.BoostCloseBrowsers        = toggles[3].Checked;
                _settings.BoostPauseWallpaperEngine = toggles[4].Checked;
                _settings.BoostCloseElectronApps    = toggles[5].Checked;
                try { _settings.Save(); } catch {}
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            this.ClientSize = new Size(winW, btnY + btnH + S(18));
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                _fTitle.Dispose(); _fSub.Dispose(); _fRow.Dispose(); _fDesc.Dispose(); _fBtn.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
