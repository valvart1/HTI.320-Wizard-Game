using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Wand.Core.Pointing;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// calibrate-pointing's full-screen window on the TV: dark background, large text readable from 3 m, the dots, the
    /// results and the test mode. It only draws <see cref="CalibrationRunner.Session"/> and passes the keys on; the
    /// timer (every 15 ms, on this window's STA thread) calls <see cref="CalibrationRunner.Step"/>. The Kinect is read on
    /// another thread (<see cref="CalibrationSensorLoop"/>). Keys: ENTER (or SPACE), T, ESC; Alt+F4 finishes too.
    /// Anything that throws while stepping or drawing is shown in red at the top, and the window keeps going; ESC and
    /// Alt+F4 always close it.
    /// </summary>
    internal sealed class CalibrationWindow : Form
    {
        private static readonly Color Background = Color.FromArgb(10, 11, 16);
        private static readonly Color TextColor = Color.FromArgb(235, 235, 240);
        private static readonly Color Dim = Color.FromArgb(140, 145, 160);
        private static readonly Color Good = Color.FromArgb(90, 220, 120);
        private static readonly Color Warn = Color.FromArgb(250, 200, 70);
        private static readonly Color Bad = Color.FromArgb(255, 95, 80);
        private static readonly Color Accent = Color.FromArgb(90, 190, 255);
        private static readonly Color DotColor = Color.FromArgb(255, 245, 200);

        private readonly CalibrationRunner _runner;
        private readonly Func<string> _problem;     // the Kinect side's problem (null when fine)
        private readonly string _handName;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private Font _title, _big, _text, _small, _mono;
        private string _error;
        private int _errors;
        private bool _cursorHidden;
        private bool _closing;

        /// <param name="problem">Called on every repaint: a line about the Kinect side (frame loop stopped, recording failed), or null.</param>
        public CalibrationWindow(CalibrationRunner runner, Screen screen, Func<string> problem)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _problem = problem ?? (() => null);
            _handName = runner.Session.Options.LeftHanded ? "left" : "right";

            Text = "WandBridge: wand pointing calibration";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = (screen ?? Screen.PrimaryScreen).Bounds;
            BackColor = Background;
            ForeColor = TextColor;
            TopMost = true;
            KeyPreview = true;
            ShowInTaskbar = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            MakeFonts();
            _timer.Tick += (sender, e) => OnTimer();
        }

        /// <summary>From any thread: close the window (Ctrl+C in the console, the end of the command).</summary>
        public void RequestClose()
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(() => { if (!IsDisposed) Close(); }));
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ObjectDisposedException)
            {
            }
        }

        /// <summary>From any thread: a key pressed in the console window (when the TV window does not have the focus).</summary>
        public void ForwardKey(CalibrationKey key)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(() => HandleKey(key)));
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ObjectDisposedException)
            {
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                Activate();
                BringToFront();
                Focus();
                if (!_cursorHidden)
                {
                    Cursor.Hide();
                    _cursorHidden = true;
                }
                KeepDisplayOn(true);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                ShowError(ex);
            }
            _timer.Start();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            MakeFonts();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            CalibrationKey? key = MapKey(e.KeyCode);
            if (key.HasValue)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                HandleKey(key.Value);
            }
        }

        /// <summary>The keys of the window and the console: ENTER / SPACE, T, ESC.</summary>
        public static CalibrationKey? MapKey(Keys key)
        {
            switch (key)
            {
                case Keys.Enter:
                case Keys.Space:
                    return CalibrationKey.Enter;
                case Keys.T:
                    return CalibrationKey.Test;
                case Keys.Escape:
                    return CalibrationKey.Escape;
                default:
                    return null;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4, the X of the taskbar, RequestClose or the end: the session is finished (the runner keeps its files).
            _closing = true;
            _timer.Stop();
            try { _runner.Session.Finish(_runner.Now); }
            catch (Exception) { }
            if (_cursorHidden)
            {
                try { Cursor.Show(); } catch (Exception) { }
                _cursorHidden = false;
            }
            KeepDisplayOn(false);
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                DisposeFonts();
            }
            base.Dispose(disposing);
        }

        private void HandleKey(CalibrationKey key)
        {
            try
            {
                _runner.Press(key);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                ShowError(ex);
                if (key == CalibrationKey.Escape)
                {
                    Close(); // ESC always gets out, even when the session is broken
                    return;
                }
            }
            if (_runner.Session.Phase == CalibrationPhase.Done)
                Close();
            else
                Invalidate();
        }

        private void OnTimer()
        {
            if (_closing)
                return;
            try
            {
                _runner.Step();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                ShowError(ex);
            }
            if (_runner.Session.Phase == CalibrationPhase.Done)
            {
                Close();
                return;
            }
            Invalidate();
        }

        private void ShowError(Exception ex)
        {
            _errors++;
            _error = "error: " + ex.GetType().Name + ": " + ex.Message + (_errors > 1 ? Invariant($" ({_errors} errors)") : "");
            if (_errors <= 3)
                Console.Error.WriteLine("calibrate-pointing window: " + ex);
        }

        // ------------------------------------------------------------ drawing

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // everything is painted in OnPaint (no flicker)
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            try
            {
                g.Clear(Background);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Draw(g, _runner.Now);
            }
            catch (Exception ex)
            {
                // Also OutOfMemoryException: GDI+ throws that for a bad drawing parameter, not only for a full memory.
                _errors++;
                _error = "error while drawing: " + ex.GetType().Name + ": " + ex.Message;
                try
                {
                    g.Clear(Background);
                    using (var font = new Font(FontFamily.GenericSansSerif, Math.Max(12, H / 30f), GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(Bad))
                        g.DrawString(_error + "\nESC = finish", font, brush, 20, 20);
                }
                catch (Exception)
                {
                }
            }
        }

        private float W => Math.Max(1, ClientSize.Width);
        private float H => Math.Max(1, ClientSize.Height);

        private PointF ToScreen(float u, float v) => new PointF(u * W, (1f - v) * H);

        private void Draw(Graphics g, double now)
        {
            CalibrationSession s = _runner.Session;
            switch (s.Phase)
            {
                case CalibrationPhase.Intro: DrawIntro(g, s, now); break;
                case CalibrationPhase.Countdown: DrawCountdown(g, s, now); break;
                case CalibrationPhase.Move:
                case CalibrationPhase.Hold: DrawDot(g, s, now); break;
                case CalibrationPhase.Paused: DrawPaused(g, s); break;
                case CalibrationPhase.Fitting: DrawFitting(g, s, now); break;
                case CalibrationPhase.Results: DrawResults(g, s, now); break;
                case CalibrationPhase.Test: DrawTest(g, s); break;
                case CalibrationPhase.Done: Centered(g, "Finished.", _title, TextColor, 0.45f); break;
            }

            // Problems on top of everything, in red at the very top.
            string problem = _problem() ?? (_runner.FileProblem != null ? "warning: " + _runner.FileProblem : null)
                             ?? (s.NoFrames && s.Phase != CalibrationPhase.Done ? "No frames from the Kinect right now (it stalls now and then; wait a few seconds)." : null);
            float y = 0.01f * H;
            if (_error != null)
            {
                Centered(g, _error, _small, Bad, y / H);
                y += _small.Height * 1.2f;
            }
            if (problem != null)
                Centered(g, problem, _small, Bad, y / H);
        }

        private void DrawIntro(Graphics g, CalibrationSession s, double now)
        {
            int next = s.Round + 1;
            bool auto = s.Options.Auto;
            Centered(g, next == 1 ? "Wand pointing calibration" : Invariant($"Round {next}"), _title, Accent, 0.08f);
            Centered(g, s.Plan.Where, _big, TextColor, 0.25f);
            Centered(g, "Wand in your " + _handName + " hand, the tape at its tip not covered.", _text, TextColor, 0.35f);
            Centered(g, s.Options.Quick
                ? Invariant($"Point the wand at each dot and hold it still there until the dot is full ({s.DotsPerRound} dots).")
                : "Point the wand at each dot and hold it there until the dot is full (13 dots, about 45 s).", _text, Dim, 0.42f);
            if (!auto)
                Centered(g, "Hold the wand the way you do when you play: no need to stretch your arm.", _text, Dim, 0.48f);
            else if (next == 1)
                Centered(g, "A few rounds with different grips; it finishes by itself when the calibration is good.", _text, Dim, 0.48f);

            DrawLiveStatus(g, s, 0.55f);

            if (auto)
            {
                if (s.PlayerSeen)
                    Centered(g, Invariant($"Starting in {Math.Max(1, s.AutoSecondsLeft(now))} s"), _big, Good, 0.75f);
                else
                    Centered(g, "Step in front of the TV: it starts by itself.", _big, Warn, 0.75f);
                Centered(g, "ENTER = start now      ESC = stop", _text, Dim, 0.85f);
                return;
            }
            Centered(g, "ENTER = start", _big, Good, 0.75f);
            Centered(g, (s.CanTest ? "T = test the pointer      " : "") + "ESC = finish", _text, Dim, 0.85f);
        }

        private void DrawLiveStatus(Graphics g, CalibrationSession s, float v)
        {
            string player;
            Color playerColor;
            if (s.PlayerSeen)
            {
                player = Invariant($"Player: seen, {s.PlayerDistance:0.0} m from the Kinect");
                playerColor = Good;
            }
            else
            {
                player = "Player: not seen yet - stand in front of the Kinect";
                playerColor = Warn;
            }
            Centered(g, player, _big, playerColor, v);

            float share = s.RecentTapeShare;
            string tape = s.PlayerSeen ? Invariant($"Tape: seen {Math.Round(share * 100):0} % of the time") : "Tape: -";
            Color tapeColor = !s.PlayerSeen ? Dim : share >= 0.6f ? Good : share >= 0.3f ? Warn : Bad;
            Centered(g, tape, _big, tapeColor, v + 0.08f);
            if (s.PlayerSeen && share < 0.3f)
                Centered(g, "Hold the wand so the Kinect sees its tip (not pointing straight at the Kinect, not behind your hand).", _small, Dim, v + 0.145f);
        }

        private void DrawCountdown(Graphics g, CalibrationSession s, double now)
        {
            DrawTarget(g, s.CurrentDot, 1f, 0f, false, false);
            Centered(g, Invariant($"Get ready: {s.CountdownLeft(now)}"), _title, Accent, 0.2f);
            Centered(g, "Point at the dot.  (ENTER = start now)", _text, Dim, 0.3f);
            DrawRoundStatus(g, s);
        }

        private void DrawDot(Graphics g, CalibrationSession s, double now)
        {
            float progress = s.Progress(now);
            if (s.Phase == CalibrationPhase.Move)
                DrawTarget(g, s.CurrentDot, 1f - progress, 0f, false, false);
            else
                DrawTarget(g, s.CurrentDot, 0f, progress, true, s.TapeNow);
            DrawRoundStatus(g, s);
        }

        private void DrawPaused(Graphics g, CalibrationSession s)
        {
            DrawTarget(g, s.CurrentDot, 0f, 0f, false, false, dim: true);
            Centered(g, "I cannot see you.", _title, Warn, 0.2f);
            Centered(g, "Stand in front of the Kinect again: the dot starts again when you are back.", _text, TextColor, 0.3f);
            DrawRoundStatus(g, s);
        }

        /// <summary>
        /// A dot: its core, a ring that shrinks onto it while moving (<paramref name="ring"/> 1 = large, 0 = on the dot),
        /// and while holding (<paramref name="holding"/>) a pie that fills the outline by <paramref name="fill"/>, green while
        /// the tape is seen, orange while not.
        /// </summary>
        private void DrawTarget(Graphics g, CalibrationDot dot, float ring, float fill, bool holding, bool tape, bool dim = false)
        {
            PointF c = ToScreen(dot.U, dot.V);
            float r = 0.022f * H;
            float outline = 2.0f * r;
            Color core = dim ? Dim : DotColor;
            if (holding)
            {
                using (var brush = new SolidBrush(Color.FromArgb(200, tape ? Good : Warn)))
                {
                    if (fill > 0f)
                        g.FillPie(brush, c.X - outline, c.Y - outline, 2 * outline, 2 * outline, -90f, 360f * Math.Min(1f, fill));
                }
            }
            using (var pen = new Pen(dim ? Dim : TextColor, Math.Max(2f, 0.004f * H)))
                g.DrawEllipse(pen, c.X - outline, c.Y - outline, 2 * outline, 2 * outline);
            if (ring > 0.01f)
            {
                float rr = outline + ring * 0.16f * H;
                using (var pen = new Pen(Accent, Math.Max(2f, 0.005f * H)))
                    g.DrawEllipse(pen, c.X - rr, c.Y - rr, 2 * rr, 2 * rr);
            }
            using (var brush = new SolidBrush(core))
                g.FillEllipse(brush, c.X - r, c.Y - r, 2 * r, 2 * r);
            using (var brush = new SolidBrush(Background))
                g.FillEllipse(brush, c.X - r * 0.25f, c.Y - r * 0.25f, r * 0.5f, r * 0.5f);
        }

        /// <summary>The small lines in the bottom corners during a round: which dot, and whether the tape is seen now.</summary>
        private void DrawRoundStatus(Graphics g, CalibrationSession s)
        {
            int total = s.Queue.Count;
            string left = Invariant($"Round {s.Round}   dot {Math.Min(s.DotsDone + 1, total)} of {total}") + (s.CurrentDot.Repeat ? "   (again: the tape was hidden)" : "")
                          + "      ESC = stop";
            using (var brush = new SolidBrush(Dim))
                g.DrawString(left, _small, brush, 0.01f * W, H - _small.Height * 1.3f);

            string right = !s.PlayerSeen ? "player not seen" : s.TapeNow ? "tape seen" : "tape NOT seen";
            Color color = !s.PlayerSeen ? Warn : s.TapeNow ? Good : Warn;
            SizeF size = g.MeasureString(right, _small);
            using (var brush = new SolidBrush(color))
                g.DrawString(right, _small, brush, W - size.Width - 0.01f * W, H - _small.Height * 1.3f);
        }

        private void DrawFitting(Graphics g, CalibrationSession s, double now)
        {
            Centered(g, Invariant($"Round {s.Round} done"), _title, Accent, 0.25f);
            int dots = (int)((now - s.PhaseStart) * 2) % 4;
            Centered(g, "Computing the calibration" + new string('.', dots) + new string(' ', 3 - dots), _big, TextColor, 0.45f);
            Centered(g, Invariant($"{now - s.PhaseStart:0} s"), _text, Dim, 0.55f);
            Centered(g, "ESC = finish (the calibration is still saved when it is ready)", _text, Dim, 0.85f);
        }

        private void DrawResults(Graphics g, CalibrationSession s, double now)
        {
            CalibrationFitOutcome fit = s.LastFit;
            Centered(g, Invariant($"Round {s.Round} done"), _title, Accent, 0.06f);
            float y = 0.17f;
            if (fit == null || fit.Error != null)
            {
                Centered(g, fit?.Error ?? "No calibration yet.", _text, Bad, y);
                y += 0.07f;
                if (s.Calibration != null)
                {
                    Centered(g, "The calibration saved earlier is still in use.", _text, Dim, y);
                    y += 0.06f;
                }
                if (fit != null)
                    DrawTable(g, fit.Table, y);
            }
            else
            {
                Color headline = !fit.ErrorCm.HasValue ? TextColor : fit.ErrorCm.Value < 8 ? Good : fit.ErrorCm.Value < 15 ? Warn : Bad;
                Centered(g, fit.Headline, _big, headline, y);
                y += 0.08f;
                y = DrawTable(g, fit.Table, y);
                y += 0.02f;
                if (fit.SavedTo != null)
                    Centered(g, "Saved to " + fit.SavedTo, _text, Good, y);
                if (fit.SaveError != null)
                {
                    y += fit.SavedTo != null ? 0.055f : 0f;
                    Centered(g, fit.SaveError, _small, Bad, y);
                }
            }

            if (s.Options.Auto)
            {
                if (fit != null && fit.DroppedRound == s.Round)
                    Centered(g, Invariant($"Round {s.Round} is left out: it made the calibration worse (the tape hidden, or the aim off)."), _text, Warn, 0.71f);
                int left = Math.Max(1, s.AutoSecondsLeft(now));
                double? q = fit?.QualityCm;
                string across = q.HasValue && s.Round >= 2 ? Invariant($" (across your grips: {q.Value:0} cm)") : "";
                if (s.AutoFinished && s.Calibration != null && s.Round < s.Options.AutoMaxRounds)
                    Centered(g, "Good enough" + across + ": the calibration is saved. Finishing in " + left + " s.", _big, Good, 0.78f);
                else if (s.AutoFinished)
                    Centered(g, (s.Calibration != null ? "That was the last round: the best calibration is saved" + across : "No calibration could be made: check the tape and try again")
                                + Invariant($". Finishing in {left} s."), _text, s.Calibration != null ? Warn : Bad, 0.78f);
                else
                    Centered(g, Invariant($"Next round in {left} s") + across + ": " + s.NextPlan.Where, _text, TextColor, 0.78f);
                Centered(g, "ESC = stop now (the calibration so far stays saved)", _text, Dim, 0.86f);
                return;
            }
            Centered(g, "ENTER = another round: " + s.NextPlan.Where, _text, TextColor, 0.76f);
            Centered(g, (s.CanTest ? "T = test the pointer      " : "") + "ESC = finish", _big, s.CanTest ? Good : TextColor, 0.86f);
        }

        /// <summary>
        /// The fit's table in monospace, centred as a block, as many lines as fit above the keys (the font made smaller
        /// when the widest line would not fit across); returns the y below it.
        /// </summary>
        private float DrawTable(Graphics g, List<string> lines, float v)
        {
            if (lines == null || lines.Count == 0)
                return v;
            float width = 0;
            foreach (string line in lines)
                width = Math.Max(width, g.MeasureString(line, _mono).Width);
            float scale = width > 0.96f * W ? 0.96f * W / width : 1f;
            Font font = scale < 1f ? new Font(_mono.FontFamily, Math.Max(9f, _mono.Size * scale), _mono.Style, GraphicsUnit.Pixel) : _mono;
            try
            {
                float lineHeight = font.Height * 1.15f;
                int max = Math.Max(1, (int)((0.66f - v) * H / lineHeight));
                float x = Math.Max(0.02f * W, (W - width * scale) / 2);
                float y = v * H;
                using (var brush = new SolidBrush(TextColor))
                {
                    for (int i = 0; i < lines.Count && i < max; i++)
                    {
                        g.DrawString(lines[i], font, brush, x, y);
                        y += lineHeight;
                    }
                }
                return y / H;
            }
            finally
            {
                if (!ReferenceEquals(font, _mono))
                    font.Dispose();
            }
        }

        private void DrawTest(Graphics g, CalibrationSession s)
        {
            // The target, with the dwell as an arc around it.
            PointF t = ToScreen(s.TargetU, s.TargetV);
            float r = s.Options.TestTargetRadius * H;
            using (var pen = new Pen(Accent, Math.Max(3f, 0.006f * H)))
                g.DrawEllipse(pen, t.X - r, t.Y - r, 2 * r, 2 * r);
            float progress = s.TargetProgress;
            if (progress > 0f)
            {
                using (var pen = new Pen(Good, Math.Max(6f, 0.014f * H)))
                    g.DrawArc(pen, t.X - r, t.Y - r, 2 * r, 2 * r, -90f, 360f * progress);
            }

            // The cursor where the wand points, coloured by where the pointer comes from.
            PointingOutput p = s.TestOutput;
            string source = p.Tracked ? PointingAim.SourceName(p.Source) : "none";
            if (PointingAim.IsFinite(p.U) && PointingAim.IsFinite(p.V) && (p.Tracked || p.U != 0f || p.V != 0f))
            {
                PointF c = ToScreen(PointingAim.Clamp01(p.U), PointingAim.Clamp01(p.V));
                float cr = 0.02f * H;
                Color color = !p.Tracked ? Dim : p.Source == PointingSource.Tape ? Good : p.Source == PointingSource.Hold ? Warn : Color.FromArgb(255, 150, 60);
                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, c.X - cr, c.Y - cr, 2 * cr, 2 * cr);
                using (var pen = new Pen(TextColor, Math.Max(2f, 0.003f * H)))
                    g.DrawEllipse(pen, c.X - cr, c.Y - cr, 2 * cr, 2 * cr);
            }

            Centered(g, Invariant($"Test: keep the pointer on the circle for 1 s.     Hits: {s.Hits}     Pointer from: {source}"), _text, TextColor, 0.045f);
            using (var brush = new SolidBrush(Dim))
                g.DrawString("ESC = back      green = tape, yellow = holding after the tape was lost, orange = arm", _small, brush, 0.01f * W, H - _small.Height * 1.3f);
        }

        /// <summary>One line centred horizontally, its top at <paramref name="v"/> of the height (shrunk to fit the width).</summary>
        private void Centered(Graphics g, string text, Font font, Color color, float v)
        {
            if (string.IsNullOrEmpty(text))
                return;
            SizeF size = g.MeasureString(text, font);
            float maxWidth = W * 0.96f;
            using (var brush = new SolidBrush(color))
            {
                if (size.Width <= maxWidth)
                {
                    g.DrawString(text, font, brush, (W - size.Width) / 2, v * H);
                    return;
                }
                // Too wide: a smaller copy of the font (never below 10 px).
                float scale = maxWidth / size.Width;
                using (var smaller = new Font(font.FontFamily, Math.Max(10f, font.Size * scale), font.Style, GraphicsUnit.Pixel))
                {
                    SizeF s2 = g.MeasureString(text, smaller);
                    g.DrawString(text, smaller, brush, Math.Max(0, (W - s2.Width) / 2), v * H);
                }
            }
        }

        private void MakeFonts()
        {
            DisposeFonts();
            float h = H;
            _title = MakeFont("Segoe UI Semibold", h / 13f, FontStyle.Regular);
            _big = MakeFont("Segoe UI", h / 19f, FontStyle.Regular);
            _text = MakeFont("Segoe UI", h / 27f, FontStyle.Regular);
            _small = MakeFont("Segoe UI", h / 38f, FontStyle.Regular);
            _mono = MakeFont("Consolas", h / 36f, FontStyle.Regular);
        }

        private static Font MakeFont(string family, float pixels, FontStyle style)
        {
            pixels = Math.Max(10f, pixels);
            try
            {
                return new Font(family, pixels, style, GraphicsUnit.Pixel); // a missing family falls back to the default
            }
            catch (ArgumentException)
            {
                return new Font(FontFamily.GenericSansSerif, pixels, style, GraphicsUnit.Pixel);
            }
        }

        private void DisposeFonts()
        {
            _title?.Dispose();
            _big?.Dispose();
            _text?.Dispose();
            _small?.Dispose();
            _mono?.Dispose();
            _title = _big = _text = _small = _mono = null;
        }

        // ------------------------------------------------------------ Windows helpers

        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        private const uint EsContinuous = 0x80000000, EsSystemRequired = 0x00000001, EsDisplayRequired = 0x00000002;

        /// <summary>No screen saver or display sleep while the window is open.</summary>
        private static void KeepDisplayOn(bool on)
        {
            try { SetThreadExecutionState(on ? EsContinuous | EsSystemRequired | EsDisplayRequired : EsContinuous); }
            catch (Exception) { }
        }

        /// <summary>
        /// Before the first window: real pixels on a scaled TV (sharp text, the window exactly the screen). Harmless if it fails.
        /// </summary>
        public static void MakeDpiAware()
        {
            try { SetProcessDPIAware(); }
            catch (Exception) { }
        }
    }
}
