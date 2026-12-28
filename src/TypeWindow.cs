using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

public partial class ClipboardOverlay
{
    // Kotak ketik kaca dengan editor sendiri: blok teks, salin/tempel, lampiran (tempel, tarik, atau tombol +)
    class TypeWindow : GlassWindow
    {
        const int W = 560, H = 92, LEFT = 62, VIEW = 448;
        readonly float s;
        readonly string footer;
        readonly System.Windows.Forms.Timer blink = new System.Windows.Forms.Timer();
        readonly List<string> files = new List<string>();
        bool caretOn = true, dragging, picking;
        int caret, anchor;
        float shift;                    // geser horizontal untuk teks panjang
        string notice = "";
        public string Value = "", Last = "";
        public event Action<string, string[]> Submitted;
        public Func<bool> CanAttach;

        public TypeWindow(float scale, string footer)
        {
            s = scale;
            this.footer = footer;
            AllowDrop = true;
            blink.Interval = 530;
            blink.Tick += (x, e) => { caretOn = !caretOn; Render(); };
        }

        protected override bool ShowWithoutActivation { get { return false; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle &= ~0x08000000;      // harus bisa menerima ketikan
                return cp;
            }
        }

        static StringFormat Tight()
        {
            StringFormat f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return f;
        }

        float Measure(Graphics g, Font font, int count)
        {
            if (count == 0) return 0;
            using (StringFormat tight = Tight())
                return g.MeasureString(Value.Substring(0, count), font, 100000, tight).Width;
        }

        public Bitmap Compose(Bitmap backdrop)
        {
            Bitmap bmp = new Bitmap((int)((W + Glass.PAD * 2) * s), (int)((H + Glass.PAD * 2) * s), PixelFormat.Format32bppArgb);
            using (Graphics g = Glass.Begin(bmp, W, H, s, backdrop))
            using (Font big = Glass.Text(20, false))
            using (Font plus = Glass.Text(22, false))
            using (Font small = Glass.Text(12, true))
            using (SolidBrush ink = new SolidBrush(Color.White))
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
            using (SolidBrush mark = new SolidBrush(Color.FromArgb(110, 90, 200, 250)))
            using (Pen divider = new Pen(Color.FromArgb(35, 255, 255, 255)))
            using (Pen cursor = new Pen(Color.FromArgb(90, 200, 250), 2))
            using (StringFormat tight = Tight())
            {
                float x = Glass.PAD, y = Glass.PAD;
                DialogPainter.Avatar(g, x + 18, y + 14, 0, false);

                float at = Measure(g, big, caret);
                if (at - shift > VIEW) shift = at - VIEW;
                if (at - shift < 0) shift = at;
                g.SetClip(new RectangleF(x + LEFT - 2, y + 10, VIEW + 4, 40));
                float origin = x + LEFT - shift;
                if (caret != anchor)
                {
                    float a = Measure(g, big, Math.Min(caret, anchor)), b = Measure(g, big, Math.Max(caret, anchor));
                    g.FillRectangle(mark, origin + a, y + 16, b - a, 28);
                }
                if (Value.Length == 0) g.DrawString("Type a command...", big, soft, x + LEFT, y + 16, tight);
                else g.DrawString(Value, big, ink, origin, y + 16, tight);
                if (caretOn) g.DrawLine(cursor, origin + at, y + 18, origin + at, y + 42);
                g.ResetClip();

                g.DrawString("+", plus, soft, x + W - 36, y + 15);
                g.DrawLine(divider, x + 18, y + 58, x + W - 18, y + 58);
                string bottom = notice.Length > 0 ? notice : footer;
                if (notice.Length == 0 && files.Count > 0)
                    bottom = "\u2715 " + string.Join(", ", files.ConvertAll(Path.GetFileName).ToArray());
                using (StringFormat cut = new StringFormat(StringFormatFlags.NoWrap))
                {
                    cut.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(bottom, small, soft, new RectangleF(x + 18, y + 66, W - 36, 20), cut);
                }
            }
            return bmp;
        }

        public void Render()
        {
            if (IsDisposed) return;
            using (Bitmap image = Compose(Backdrop)) Present(image, Left, Top);
        }

        public void Open()
        {
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size size = new Size((int)((W + Glass.PAD * 2) * s), (int)((H + Glass.PAD * 2) * s));
            Bounds = new Rectangle(area.Left + (area.Width - size.Width) / 2, area.Top + area.Height / 4, size.Width, size.Height);
            Grab(Bounds);
            Show();
            Render();
            blink.Start();
        }

        // ---------- EDITOR ----------
        string Selected { get { return Value.Substring(Math.Min(caret, anchor), Math.Abs(caret - anchor)); } }

        void Refresh2() { caretOn = true; Render(); }

        void Replace(string text)
        {
            int start = Math.Min(caret, anchor);
            string rest = Value.Remove(start, Math.Abs(caret - anchor));
            text = text.Substring(0, Math.Max(0, Math.Min(text.Length, 2000 - rest.Length)));
            Value = rest.Insert(start, text);
            caret = anchor = start + text.Length;
            notice = "";
            Refresh2();
        }

        void Go(int to, bool keep)
        {
            caret = Math.Max(0, Math.Min(Value.Length, to));
            if (!keep) anchor = caret;
            Refresh2();
        }

        int Word(int from, int step)        // lompat per kata
        {
            int i = from;
            while (i + step >= 0 && i + step <= Value.Length && Value[step < 0 ? i - 1 : i] == ' ') i += step;
            while (i + step >= 0 && i + step <= Value.Length && Value[step < 0 ? i - 1 : i] != ' ') i += step;
            return i;
        }

        public void Attach(IEnumerable<string> paths)
        {
            if (CanAttach != null && !CanAttach()) notice = "Lampiran hanya bisa dibaca di mode bicara (ketik: let's talk)";
            else
            {
                notice = "";
                foreach (string path in paths)
                    if (File.Exists(path) && files.Count < 4 && !files.Contains(path)) files.Add(path);
            }
            Refresh2();
        }

        void Paste()
        {
            if (Clipboard.ContainsFileDropList())
            {
                var list = new List<string>();
                foreach (string path in Clipboard.GetFileDropList()) list.Add(path);
                Attach(list);
            }
            else if (Clipboard.ContainsText()) Replace(Clipboard.GetText().Replace("\r", "").Replace("\n", " "));
            else if (Clipboard.ContainsImage())
            {
                Directory.CreateDirectory(voiceDir);
                string file = Path.Combine(voiceDir, "tempel_" + DateTime.Now.ToString("HHmmss") + ".png");
                using (Image image = Clipboard.GetImage()) image.Save(file, ImageFormat.Png);
                Attach(new[] { file });
            }
        }

        void Send()
        {
            string text = Value.Trim();
            if (text.Length == 0 && files.Count == 0) { Close(); return; }
            if (text.Length == 0) text = "Tolong lihat lampiran ini";
            Action<string, string[]> send = Submitted;
            string[] attached = files.ToArray();
            Close();
            if (send != null) send(text, attached);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            bool sel = (key & Keys.Shift) != 0, ctrl = (key & Keys.Control) != 0;
            switch (key & Keys.KeyCode)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Enter: Send(); return true;
                case Keys.Up: Value = Last; caret = anchor = Value.Length; Refresh2(); return true;
                case Keys.Left: Go(ctrl ? Word(caret, -1) : caret - 1, sel); return true;
                case Keys.Right: Go(ctrl ? Word(caret, 1) : caret + 1, sel); return true;
                case Keys.Home: Go(0, sel); return true;
                case Keys.End: Go(Value.Length, sel); return true;
                case Keys.Back:
                case Keys.Delete:
                    bool back = (key & Keys.KeyCode) == Keys.Back;
                    if (caret == anchor)
                    {
                        if (Value.Length == 0 && files.Count > 0) { files.RemoveAt(files.Count - 1); Refresh2(); return true; }
                        anchor = back ? (ctrl ? Word(caret, -1) : Math.Max(0, caret - 1))
                                      : (ctrl ? Word(caret, 1) : Math.Min(Value.Length, caret + 1));
                    }
                    Replace("");
                    return true;
            }
            if (ctrl && !sel)
                switch (key & Keys.KeyCode)
                {
                    case Keys.A: anchor = 0; caret = Value.Length; Refresh2(); return true;
                    case Keys.C: if (caret != anchor) Clipboard.SetText(Selected); return true;
                    case Keys.X: if (caret != anchor) { Clipboard.SetText(Selected); Replace(""); } return true;
                    case Keys.V: Paste(); return true;
                }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (!char.IsControl(e.KeyChar)) Replace(e.KeyChar.ToString());
        }

        // ---------- MOUSE & TARIK-LEPAS ----------
        int IndexAt(int pixel)
        {
            float want = pixel / s - Glass.PAD - LEFT + shift;
            using (Bitmap probe = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(probe))
            using (Font big = Glass.Text(20, false))
            {
                for (int i = 1; i <= Value.Length; i++)
                    if ((Measure(g, big, i - 1) + Measure(g, big, i)) / 2 > want) return i - 1;
                return Value.Length;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            float x = e.X / s - Glass.PAD, y = e.Y / s - Glass.PAD;
            if (y < 58 && x > W - 46)
            {
                using (OpenFileDialog pick = new OpenFileDialog())
                {
                    pick.Multiselect = true;
                    picking = true;
                    if (pick.ShowDialog(this) == DialogResult.OK) Attach(pick.FileNames);
                    picking = false;
                    Activate();
                }
            }
            else if (y > 60 && files.Count > 0 && x < 40) { files.Clear(); Refresh2(); }
            else if (y < 58)
            {
                dragging = true;
                Go(IndexAt(e.X), (ModifierKeys & Keys.Shift) != 0);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = e.Y / s - Glass.PAD < 58 && e.X / s - Glass.PAD < W - 46 ? Cursors.IBeam : Cursors.Default;
            if (dragging && !picking) Go(IndexAt(e.X), true);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            anchor = 0;
            caret = Value.Length;
            Refresh2();
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null) Attach(paths);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            blink.Dispose();
            if (Backdrop != null) Backdrop.Dispose();
            base.OnFormClosed(e);
        }
    }
}
