using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public partial class ClipboardOverlay
{
    // Jendela obrolan: bisa digeser (header), diubah ukurannya (pojok kanan bawah), dan di-scroll
    class ChatWindow : GlassWindow
    {
        class Line { public bool Mine; public string Text; public RectangleF Box; }

        [DllImport("dwmapi.dll", EntryPoint = "DwmFlush")] static extern int Flush();

        static int width = 400, height = 500;          // diingat selama Friday berjalan
        static Point? place;                           // pojok kiri atas kartu di layar
        readonly List<Line> lines = new List<Line>();
        readonly float s;
        Bitmap desktop;                                // layar yang sudah diburamkan
        string status = "";
        float scroll, maxScroll;                       // 0 = paling bawah
        int mode;                                      // 1 = geser, 2 = ubah ukuran
        Point grabbed, startPlace;
        Size startSize;
        public event Action Closing2;

        public ChatWindow(float scale) { s = scale; }

        public void Add(bool mine, string text)
        {
            lines.Add(new Line { Mine = mine, Text = text });
            if (lines.Count > 60) lines.RemoveAt(0);
            scroll = 0;
            if (mode == 0) Snapshot();
            Render();
        }

        public void SetStatus(string text) { status = text; Render(); }

        public void Open()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            height = Math.Min(height, (int)(area.Height / s) - 120);
            if (place == null)
                place = new Point(area.Right - (int)((width + 16) * s), area.Bottom - (int)((height + 96) * s));
            Show();
            Snapshot();
            Render();
        }

        // Potret seluruh layar tanpa jendela ini, supaya kaca tetap benar saat digeser
        void Snapshot()
        {
            try
            {
                using (Bitmap empty = new Bitmap(1, 1, PixelFormat.Format32bppArgb))
                    Present(empty, Left, Top);
                Flush();
                Thread.Sleep(20);
                Rectangle all = Screen.PrimaryScreen.Bounds;
                using (Bitmap shot = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(shot))
                        g.CopyFromScreen(all.X, all.Y, 0, 0, all.Size);
                    if (desktop != null) desktop.Dispose();
                    desktop = DialogPainter.Blur(shot);
                }
            }
            catch (Exception) { }
        }

        public Bitmap Compose(Bitmap backdrop)
        {
            Bitmap bmp = new Bitmap((int)((width + Glass.PAD * 2) * s), (int)((height + Glass.PAD * 2) * s),
                                    PixelFormat.Format32bppArgb);
            using (Graphics g = Glass.Begin(bmp, width, height, s, backdrop))
            using (Font small = Glass.Text(12, true))
            using (Font body = Glass.Text(14, false))
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(185, 255, 255, 255)))
            using (SolidBrush ink = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
            using (Pen divider = new Pen(Color.FromArgb(35, 255, 255, 255)))
            {
                float x = Glass.PAD, y = Glass.PAD;
                DialogPainter.Avatar(g, x + 18, y + 14, 0, false);
                g.DrawString(ASSISTANT_NAME.ToUpper(), small, soft, x + 58, y + 16);
                g.DrawString("Mode bicara", small, ink, x + 58, y + 31);
                g.DrawString("\u2715", body, soft, x + width - 34, y + 20);
                g.DrawLine(divider, x + 18, y + 58, x + width - 18, y + 58);

                float view = height - 102, total = 0;
                int text = width - 100;
                var sizes = new SizeF[lines.Count];
                for (int i = 0; i < lines.Count; i++)
                {
                    SizeF size = g.MeasureString(lines[i].Text, body, text);
                    sizes[i] = new SizeF((float)Math.Ceiling(size.Width) + 10, (float)Math.Ceiling(size.Height) + 2);
                    total += sizes[i].Height + 28;
                }
                maxScroll = Math.Max(0, total - view);
                scroll = Math.Max(0, Math.Min(scroll, maxScroll));

                float top = y + 66 - (maxScroll - scroll);
                g.SetClip(new RectangleF(x, y + 62, width, view));
                for (int i = 0; i < lines.Count; i++)
                {
                    float w = sizes[i].Width + 24, h = sizes[i].Height + 18;
                    float left = lines[i].Mine ? x + width - w - 18 : x + 18;
                    lines[i].Box = new RectangleF(left, top, w, h);
                    if (top + h > y + 62 && top < y + 62 + view)
                    {
                        using (GraphicsPath bubble = Glass.Round(left, top, w, h, 14))
                        {
                            if (lines[i].Mine)
                                using (LinearGradientBrush fill = new LinearGradientBrush(new RectangleF(left - 1, top - 1, w + 2, h + 2),
                                           Color.FromArgb(120, 255, 110, 199), Color.FromArgb(120, 90, 200, 250), 20f))
                                    g.FillPath(fill, bubble);
                            else
                                using (SolidBrush fill = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                                    g.FillPath(fill, bubble);
                            using (Pen rim = new Pen(Color.FromArgb(45, 255, 255, 255)))
                                g.DrawPath(rim, bubble);
                        }
                        g.DrawString(lines[i].Text, body, ink, new RectangleF(left + 12, top + 9, sizes[i].Width, sizes[i].Height));
                    }
                    top += h + 10;
                }
                g.ResetClip();

                if (maxScroll > 0)          // batang scroll
                {
                    float bar = Math.Max(24, view * view / total);
                    float at = y + 62 + (view - bar) * (1 - scroll / maxScroll);
                    using (SolidBrush thumb = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                    using (GraphicsPath p = Glass.Round(x + width - 9, at, 4, bar, 2))
                        g.FillPath(thumb, p);
                }

                g.DrawString(status, small, ink, x + 18, y + height - 28);
                using (StringFormat right = new StringFormat())
                {
                    right.Alignment = StringAlignment.Far;
                    g.DrawString("Ctrl+Alt+X untuk keluar", small, soft,
                                 new RectangleF(x + width - 240, y + height - 28, 206, 20), right);
                }
                for (int i = 0; i < 3; i++)     // pegangan ubah ukuran
                    g.DrawLine(divider, x + width - 8 - i * 5, y + height - 8, x + width - 8, y + height - 8 - i * 5);
            }
            return bmp;
        }

        void Render()
        {
            if (place == null || IsDisposed) return;
            int x = place.Value.X - (int)(Glass.PAD * s), y = place.Value.Y - (int)(Glass.PAD * s);
            Bitmap crop = null;
            if (desktop != null)
            {
                crop = new Bitmap((int)((width + Glass.PAD * 2) * s), (int)((height + Glass.PAD * 2) * s),
                                  PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(crop))
                    g.DrawImageUnscaled(desktop, -x, -y);
            }
            using (Bitmap image = Compose(crop)) Present(image, x, y);
            if (crop != null) crop.Dispose();
        }

        PointF Logical(MouseEventArgs e) { return new PointF(e.X / s - Glass.PAD, e.Y / s - Glass.PAD); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF p = Logical(e);
            if (e.Button == MouseButtons.Right)         // klik kanan bubble = salin
            {
                foreach (Line line in lines)
                    if (line.Box.Contains(e.X / s, e.Y / s))
                    {
                        Clipboard.SetText(line.Text);
                        SetStatus("Teks disalin");
                        return;
                    }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (p.Y < 58 && p.X > width - 46) { if (Closing2 != null) Closing2(); return; }
            mode = p.X > width - 28 && p.Y > height - 28 ? 2 : p.Y < 58 ? 1 : 0;
            if (mode == 0) return;
            grabbed = Cursor.Position;
            startPlace = place.Value;
            startSize = new Size(width, height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = Logical(e);
            Cursor = mode == 2 || (p.X > width - 28 && p.Y > height - 28) ? Cursors.SizeNWSE
                   : p.Y < 58 && p.X < width - 46 ? Cursors.SizeAll : Cursors.Default;
            if (mode == 0) return;
            Point now = Cursor.Position;
            int dx = now.X - grabbed.X, dy = now.Y - grabbed.Y;
            if (mode == 1) place = new Point(startPlace.X + dx, startPlace.Y + dy);
            else
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                width = Math.Max(320, Math.Min(760, startSize.Width + (int)(dx / s)));
                height = Math.Max(240, Math.Min((int)(area.Height / s), startSize.Height + (int)(dy / s)));
            }
            Render();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            mode = 0;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll += e.Delta / 120f * 48;
            Render();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (desktop != null) { desktop.Dispose(); desktop = null; }
            base.OnFormClosed(e);
        }
    }
}
