using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FridaySettings
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SettingsForm());
        }
    }

    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(14, 15, 22);
        public static readonly Color Surface = Color.FromArgb(29, 31, 43);
        public static readonly Color Surface2 = Color.FromArgb(39, 42, 57);
        public static readonly Color Border = Color.FromArgb(62, 66, 86);
        public static readonly Color Text = Color.FromArgb(246, 247, 251);
        public static readonly Color Muted = Color.FromArgb(166, 171, 190);
        public static readonly Color Pink = Color.FromArgb(255, 110, 199);
        public static readonly Color Cyan = Color.FromArgb(90, 200, 250);
        public static readonly Color Good = Color.FromArgb(87, 224, 151);
        public static readonly Color Warn = Color.FromArgb(255, 196, 92);
        public static readonly Color Bad = Color.FromArgb(255, 122, 112);
        public static Font Font(float size, FontStyle style = FontStyle.Regular)
        { return new Font("Segoe UI", size, style, GraphicsUnit.Point); }
        public static Font Semi(float size) { return new Font("Segoe UI Semibold", size, GraphicsUnit.Point); }
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath(); int d = radius * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    class GlassPanel : Panel
    {
        public int Radius = 18;
        public GlassPanel() { DoubleBuffered = true; BackColor = Color.Transparent; Padding = new Padding(18); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath p = Theme.Round(r, Radius))
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(232, Theme.Surface2), Color.FromArgb(220, Theme.Surface), 135f))
            using (Pen edge = new Pen(Color.FromArgb(95, Theme.Border), 1f))
            { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(edge, p); }
            base.OnPaint(e);
        }
    }

    class AccentButton : Button
    {
        public bool Primary;
        bool hover;
        public AccentButton() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Height = 38; Cursor = Cursors.Hand; Font = Theme.Semi(9.5f); ForeColor = Theme.Text; BackColor = Color.Transparent; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Round(r, 10))
            {
                if (Primary)
                    using (LinearGradientBrush b = new LinearGradientBrush(r, hover ? Color.FromArgb(255, 132, 212) : Theme.Pink, hover ? Color.FromArgb(110, 215, 255) : Theme.Cyan, 0f)) e.Graphics.FillPath(b, p);
                else
                {
                    using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(66, 70, 91) : Color.FromArgb(46, 49, 66))) e.Graphics.FillPath(b, p);
                    using (Pen pen = new Pen(Theme.Border)) e.Graphics.DrawPath(pen, p);
                }
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, r, Primary ? Color.FromArgb(20, 21, 30) : ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    class NavButton : Button
    {
        public bool Selected;
        bool hover;
        public NavButton() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Height = 44; TextAlign = ContentAlignment.MiddleLeft; Padding = new Padding(18, 0, 0, 0); Cursor = Cursors.Hand; Font = Theme.Semi(10); ForeColor = Theme.Muted; BackColor = Color.Transparent; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(5, 2, Width - 10, Height - 4);
            if (Selected || hover) using (GraphicsPath p = Theme.Round(r, 11)) using (SolidBrush b = new SolidBrush(Selected ? Color.FromArgb(48, Theme.Cyan) : Color.FromArgb(24, Color.White))) e.Graphics.FillPath(b, p);
            if (Selected) using (SolidBrush b = new SolidBrush(Theme.Cyan)) e.Graphics.FillRectangle(b, 5, 13, 3, 18);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(18, 0, Width - 24, Height), Selected ? Theme.Text : Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    class ToggleSwitch : CheckBox
    {
        public ToggleSwitch() { Appearance = Appearance.Button; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Size = new Size(44, 24); Cursor = Cursors.Hand; BackColor = Color.Transparent; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 2, 43, 20);
            using (GraphicsPath p = Theme.Round(track, 10)) using (SolidBrush b = new SolidBrush(Checked ? Theme.Cyan : Color.FromArgb(80, 84, 104))) e.Graphics.FillPath(b, p);
            int x = Checked ? 23 : 3;
            using (SolidBrush b = new SolidBrush(Checked ? Color.FromArgb(18, 22, 30) : Color.White)) e.Graphics.FillEllipse(b, x, 4, 16, 16);
        }
    }

    class StyledTextBox : TextBox
    {
        public StyledTextBox() { BorderStyle = BorderStyle.FixedSingle; BackColor = Color.FromArgb(23, 25, 35); ForeColor = Theme.Text; Font = Theme.Font(10); Height = 32; }
    }

    class ConfigStore
    {
        public string Root, Path;
        public Dictionary<string, object> Data = new Dictionary<string, object>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        public ConfigStore()
        {
            Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(PathSeparator());
            if (new DirectoryInfo(Root).Name.Equals("settings", StringComparison.OrdinalIgnoreCase)) Root = Directory.GetParent(Root).FullName;
            Path = System.IO.Path.Combine(Root, "config.json");
        }
        char PathSeparator() { return System.IO.Path.DirectorySeparatorChar; }
        public void Load()
        {
            if (!File.Exists(Path)) { Data = new Dictionary<string, object>(); return; }
            Data = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path, Encoding.UTF8));
            if (Data == null) Data = new Dictionary<string, object>();
        }
        public string String(string key, string fallback = "") { object v; return Data.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : fallback; }
        public bool Bool(string key, bool fallback)
        {
            object v; if (!Data.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v; string s = Convert.ToString(v).ToLowerInvariant(); return !(s == "false" || s == "0" || s == "off" || s == "no");
        }
        public Dictionary<string, object> Section(string key)
        {
            object v; return Data.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }
        public void Save()
        {
            string text = PrettyJson(Data) + Environment.NewLine, temp = Path + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(Path)) File.Copy(Path, Path + ".bak", true);
            if (File.Exists(Path)) File.Replace(temp, Path, null); else File.Move(temp, Path);
        }
        static string PrettyJson(object value)
        {
            JavaScriptSerializer j = new JavaScriptSerializer(); string raw = j.Serialize(value);
            StringBuilder s = new StringBuilder(); bool quote = false, escape = false; int indent = 0;
            foreach (char c in raw)
            {
                if (quote) { s.Append(c); if (escape) escape = false; else if (c == '\\') escape = true; else if (c == '"') quote = false; continue; }
                if (c == '"') { quote = true; s.Append(c); }
                else if (c == '{' || c == '[') { s.Append(c).AppendLine(); indent++; s.Append(' ', indent * 2); }
                else if (c == '}' || c == ']') { s.AppendLine(); indent--; s.Append(' ', indent * 2).Append(c); }
                else if (c == ',') { s.Append(c).AppendLine().Append(' ', indent * 2); }
                else if (c == ':') s.Append(": "); else s.Append(c);
            }
            return s.ToString();
        }
    }

    class Page : Panel
    {
        public FlowLayoutPanel Body;
        public Page(string title, string subtitle)
        {
            Dock = DockStyle.Fill; BackColor = Color.Transparent; AutoScroll = false;
            Label h = new Label { Text = title, ForeColor = Theme.Text, Font = Theme.Semi(22), AutoSize = true, Location = new Point(4, 4) };
            Label sub = new Label { Text = subtitle, ForeColor = Theme.Muted, Font = Theme.Font(9.5f), AutoSize = true, Location = new Point(6, 43) };
            Body = new FlowLayoutPanel { Location = new Point(0, 78), Dock = DockStyle.Bottom, Height = 500, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 0, 14, 16) };
            Body.SizeChanged += delegate { foreach (Control c in Body.Controls) c.Width = Math.Max(200, Body.ClientSize.Width - 25); };
            Controls.Add(h); Controls.Add(sub); Controls.Add(Body);
        }
    }

    class SettingsForm : Form
    {
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_SYSTEMBACKDROP_TYPE = 38;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        ConfigStore store = new ConfigStore();
        Panel content, sidebar, topbar; Label status; Dictionary<string, Page> pages = new Dictionary<string, Page>();
        Dictionary<string, Control> fields = new Dictionary<string, Control>(); List<NavButton> nav = new List<NavButton>();
        DataGridView apps, folders, hotkeys, moods, modes, schedule;
        TextBox deadlines, notes, rawJson, diagnostics;

        public SettingsForm()
        {
            Text = "Friday Settings"; StartPosition = FormStartPosition.CenterScreen; Size = new Size(1100, 730); MinimumSize = new Size(930, 640);
            FormBorderStyle = FormBorderStyle.None; BackColor = Theme.Back; Font = Theme.Font(9.5f); DoubleBuffered = true;
            try { Icon = new Icon(System.IO.Path.Combine(store.Root, "friday.ico")); } catch { }
            BuildChrome(); BuildPages(); LoadAll(); ApplyDwm();
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); ApplyDwm(); ShowPage("General"); }
        void ApplyDwm()
        {
            try { int corner = 2, backdrop = 2; DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4); DwmSetWindowAttribute(Handle, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4); } catch { }
        }
        void BuildChrome()
        {
            topbar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Color.FromArgb(20, 21, 30) };
            topbar.MouseDown += Drag; Label title = new Label { Text = "FRIDAY  /  SETTINGS", ForeColor = Theme.Text, Font = Theme.Semi(10), AutoSize = true, Location = new Point(24, 21) }; title.MouseDown += Drag;
            Label dot = new Label { Text = "●", ForeColor = Theme.Cyan, Font = Theme.Font(9), AutoSize = true, Location = new Point(8, 20) };
            Button close = ChromeButton("×", delegate { Close(); }), min = ChromeButton("—", delegate { WindowState = FormWindowState.Minimized; }); close.Dock = DockStyle.Right; min.Dock = DockStyle.Right;
            topbar.Controls.Add(title); topbar.Controls.Add(dot); topbar.Controls.Add(close); topbar.Controls.Add(min); Controls.Add(topbar);

            sidebar = new Panel { Dock = DockStyle.Left, Width = 220, BackColor = Color.FromArgb(19, 20, 29), Padding = new Padding(10, 14, 10, 8) };
            Label brand = new Label { Text = "Friday", ForeColor = Theme.Text, Font = Theme.Semi(20), Height = 38, Dock = DockStyle.Top, Padding = new Padding(12, 0, 0, 0) };
            Label caption = new Label { Text = "PRIVATE AI COMPANION", ForeColor = Theme.Muted, Font = Theme.Font(7.5f, FontStyle.Bold), Height = 34, Dock = DockStyle.Top, Padding = new Padding(13, 0, 0, 0) };
            FlowLayoutPanel menu = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
            string[] names = { "General", "Listening", "Conversation", "Appearance", "Behavior", "Apps & folders", "Schedule", "Data", "Diagnostics", "Advanced" };
            string[] labels = { "◉  General", "◌  Listening", "✦  Conversation", "◇  Appearance", "⌁  Behavior", "▦  Apps & folders", "▤  Schedule", "▱  Data", "✓  Diagnostics", "⌘  Advanced" };
            for (int i = 0; i < names.Length; i++) { string key = names[i]; NavButton b = new NavButton { Text = labels[i], Width = 194 }; b.Click += delegate { ShowPage(key); }; nav.Add(b); menu.Controls.Add(b); }
            sidebar.Controls.Add(menu); sidebar.Controls.Add(caption); sidebar.Controls.Add(brand); Controls.Add(sidebar);

            Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Color.FromArgb(20, 21, 30), Padding = new Padding(18, 14, 20, 12) };
            status = new Label { Text = "Ready", ForeColor = Theme.Muted, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            AccentButton restart = new AccentButton { Text = "Save & restart", Width = 142, Dock = DockStyle.Right, Primary = true }; restart.Click += delegate { if (SaveAll()) RestartFriday(); };
            AccentButton save = new AccentButton { Text = "Save", Width = 92, Dock = DockStyle.Right, Margin = new Padding(0, 0, 8, 0) }; save.Click += delegate { SaveAll(); };
            bottom.Controls.Add(status); bottom.Controls.Add(restart); bottom.Controls.Add(save); Controls.Add(bottom);
            content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(34, 25, 34, 18), BackColor = Color.Transparent }; Controls.Add(content); content.BringToFront();
        }
        Button ChromeButton(string text, EventHandler click)
        {
            Button b = new Button { Text = text, Width = 50, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.Font(12) }; b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = Color.FromArgb(45, 47, 62); b.Click += click; return b;
        }
        void Drag(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } }
        void BuildPages()
        {
            AddPage("General", "General", "Identity, location, and project defaults.");
            AddPage("Listening", "Listening", "Wake word and offline speech recognition.");
            AddPage("Conversation", "Conversation", "Local Ollama model and Indonesian voice.");
            AddPage("Appearance", "Appearance", "Glass overlay, orb, and notifications.");
            AddPage("Behavior", "Behavior", "Proactive offers, quiet hours, and talk mode.");
            AddPage("Apps & folders", "Apps & folders", "Programs, paths, hotkeys, moods, and custom modes.");
            AddPage("Schedule", "Class schedule", "Weekly schedule used by briefings and reminders.");
            AddPage("Data", "Personal data", "Deadlines and notes stored locally.");
            AddPage("Diagnostics", "Diagnostics", "Check local dependencies without loading models.");
            AddPage("Advanced", "Advanced JSON", "Direct access to config.json. Invalid JSON cannot be saved.");
            BuildForms(); BuildTables(); BuildData(); BuildDiagnostics();
        }
        void AddPage(string key, string title, string subtitle) { Page p = new Page(title, subtitle) { Visible = false }; pages[key] = p; content.Controls.Add(p); }
        void ShowPage(string key)
        {
            foreach (KeyValuePair<string, Page> p in pages) p.Value.Visible = p.Key == key;
            foreach (NavButton b in nav) { b.Selected = nav.IndexOf(b) == Array.IndexOf(new[] { "General", "Listening", "Conversation", "Appearance", "Behavior", "Apps & folders", "Schedule", "Data", "Diagnostics", "Advanced" }, key); b.Invalidate(); }
            pages[key].BringToFront();
        }
        GlassPanel Card(Page p, string title, string hint)
        {
            GlassPanel card = new GlassPanel { Height = 80, Width = 720, Margin = new Padding(0, 0, 0, 12) };
            Label t = new Label { Text = title, ForeColor = Theme.Text, Font = Theme.Semi(11), AutoSize = true, Location = new Point(18, 14) };
            Label h = new Label { Text = hint, ForeColor = Theme.Muted, Font = Theme.Font(8.5f), AutoSize = true, Location = new Point(18, 39) };
            card.Controls.Add(t); card.Controls.Add(h); p.Body.Controls.Add(card); return card;
        }
        void TextField(Page p, string key, string title, string hint, string fallback = "", string[] choices = null)
        {
            GlassPanel card = Card(p, title, hint); Control input;
            if (choices != null) { ComboBox c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, BackColor = Color.FromArgb(23, 25, 35), ForeColor = Theme.Text, Font = Theme.Font(9.5f) }; c.Items.AddRange(choices); input = c; }
            else input = new StyledTextBox();
            input.Tag = fallback; input.SetBounds(420, 21, 250, 32); input.Anchor = AnchorStyles.Top | AnchorStyles.Right; card.Controls.Add(input); fields[key] = input;
        }
        void ToggleField(Page p, string key, string title, string hint, bool fallback, bool textFlag = false)
        {
            GlassPanel card = Card(p, title, hint); ToggleSwitch t = new ToggleSwitch { Tag = textFlag ? "flag" : "bool", Checked = fallback, Location = new Point(625, 27), Anchor = AnchorStyles.Top | AnchorStyles.Right }; card.Controls.Add(t); fields[key] = t;
        }
        void BuildForms()
        {
            Page g = pages["General"]; TextField(g, "assistant_name", "Assistant name", "Wake word and displayed name.", "Friday"); TextField(g, "user_name", "Your name", "How Friday addresses you.");
            TextField(g, "voice", "Command voice", "Microsoft edge-tts voice.", "en-GB-SoniaNeural", new[] { "en-GB-SoniaNeural", "en-US-JennyNeural", "id-ID-GadisNeural", "id-ID-ArdiNeural" });
            TextField(g, "latitude", "Latitude", "Sent to Open-Meteo for weather.", "-7.2575"); TextField(g, "longitude", "Longitude", "Sent to Open-Meteo for weather.", "112.7521"); TextField(g, "project_folder", "Project folder", "Opened by coding mode.");
            Page l = pages["Listening"]; ToggleField(l, "wake_word", "Wake word", "Off means Ctrl+Alt+Space only.", true); ToggleField(l, "verify_wake", "Verify with Whisper", "Slower; reduces false triggers.", false); ToggleField(l, "follow_up", "Follow-up commands", "Listen again after repeatable commands.", false);
            TextField(l, "whisper_model", "Command model", "English model stays offline after download.", "small.en", new[] { "tiny.en", "base.en", "small.en", "medium.en" });
            Page c = pages["Conversation"]; TextField(c, "chat_model", "Chat model", "Local model served by Ollama.", "llama3:8b"); TextField(c, "vision_model", "Vision model", "Only used when an image is attached.", "gemma3:4b"); TextField(c, "chat_language", "Language", "Whisper and Supertonic language.", "id", new[] { "id", "en" });
            TextField(c, "chat_whisper_model", "Conversation Whisper", "Multilingual model; command small.en remains installed.", "small", new[] { "tiny", "base", "small", "medium" }); TextField(c, "local_voice", "Local voice", "F1 or M1; off uses edge-tts.", "F1", new[] { "F1", "M1", "off" }); TextField(c, "chat_voice", "Fallback voice", "edge-tts voice when local voice is off.", "id-ID-GadisNeural"); TextField(c, "volume_soft", "Quiet-volume warning", "Percentage 0–100.", "15"); TextField(c, "volume_loud", "Loud-volume warning", "Percentage 0–100.", "70");
            Page a = pages["Appearance"]; TextField(a, "orb", "Floating orb", "auto, always, or false.", "auto", new[] { "auto", "always", "false" }); TextField(a, "orb_position", "Orb position", "Screen side.", "right", new[] { "left", "right" }); ToggleField(a, "clipboard_toasts", "Clipboard notifications", "Copy, cut, paste, undo, and delete toasts.", true, true); ToggleField(a, "alerts", "System alerts", "Battery, Wi-Fi, and drive notifications.", true, true);
            Page b = pages["Behavior"]; ToggleField(b, "proactive", "Proactive assistance", "Offer breaks, classes, and deadline reminders.", true, true); TextField(b, "proactive_gap", "Offer gap", "Minimum minutes between offers. 0 disables gap.", "20"); TextField(b, "snooze_minutes", "Snooze", "Minutes after saying “later”.", "30"); TextField(b, "break_after", "Break reminder", "Minutes of activity before offering a break.", "120"); TextField(b, "quiet_from", "Quiet hours start", "Hour 0–23.", "22"); TextField(b, "quiet_to", "Quiet hours end", "Hour 0–23.", "7"); ToggleField(b, "talk_close", "Close apps for talk mode", "Uses WM_CLOSE so unsaved apps can ask first.", true, true); TextField(b, "talk_keep", "Keep open", "Process names separated by commas."); TextField(b, "type_key", "Type-box key", "Optional extra key."); TextField(b, "task_view_offset", "Window-number offset", "Adjust “window N” selection.", "0");
        }
        DataGridView Grid(params string[] columns)
        {
            DataGridView g = new DataGridView { Height = 330, Width = 720, BackgroundColor = Color.FromArgb(22, 24, 34), BorderStyle = BorderStyle.None, GridColor = Theme.Border, ForeColor = Theme.Text, Font = Theme.Font(9), RowHeadersVisible = false, AllowUserToAddRows = true, AllowUserToDeleteRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, Margin = new Padding(0, 0, 0, 16) };
            g.EnableHeadersVisualStyles = false; g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(40, 43, 58); g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text; g.ColumnHeadersDefaultCellStyle.Font = Theme.Semi(9); g.ColumnHeadersHeight = 36; g.DefaultCellStyle.BackColor = Color.FromArgb(27, 29, 40); g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(48, 91, 116); g.DefaultCellStyle.SelectionForeColor = Theme.Text; g.RowTemplate.Height = 32;
            foreach (string col in columns) g.Columns.Add(col.ToLowerInvariant().Replace(" ", "_"), col); return g;
        }
        void GridCard(Page p, string title, string hint, DataGridView grid)
        {
            Label h = new Label { Text = title, ForeColor = Theme.Text, Font = Theme.Semi(12), AutoSize = true, Margin = new Padding(0, 8, 0, 2) }; Label sub = new Label { Text = hint, ForeColor = Theme.Muted, Font = Theme.Font(8.5f), AutoSize = true, Margin = new Padding(0, 0, 0, 8) }; p.Body.Controls.Add(h); p.Body.Controls.Add(sub); p.Body.Controls.Add(grid);
        }
        void BuildTables()
        {
            Page p = pages["Apps & folders"]; apps = Grid("Name", "Path or URL", "Arguments"); GridCard(p, "Applications", "Say “open <name>”.", apps); folders = Grid("Name", "Path"); GridCard(p, "Folders", "Use {n} in a path for numbered semesters.", folders); hotkeys = Grid("Shortcut", "Action"); GridCard(p, "Hotkeys", "ctrl+alt+letter/number → folder:name or open:name.", hotkeys); moods = Grid("Words / regex", "YouTube search"); GridCard(p, "Music moods", "Examples: sedih|galau → lagu Indonesia menenangkan.", moods); modes = Grid("Mode", "Steps separated by ;", "Focus minutes"); GridCard(p, "Custom modes", "Steps: open:spotify; folder:college.", modes);
            schedule = Grid("Day", "Time", "Class", "Room"); GridCard(pages["Schedule"], "Weekly classes", "Use English weekdays and 24-hour HH:MM time.", schedule);
        }
        TextBox Editor(Page p, string hint)
        {
            Label h = new Label { Text = hint, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 4, 0, 8) }; TextBox t = new TextBox { Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(22, 24, 34), ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 10), Height = 210, Width = 720, Margin = new Padding(0, 0, 0, 18) }; p.Body.Controls.Add(h); p.Body.Controls.Add(t); return t;
        }
        void BuildData() { Page p = pages["Data"]; deadlines = Editor(p, "Deadlines — one per line: 2026-12-30 | Report"); notes = Editor(p, "Notes — read with “read my notes”."); rawJson = Editor(pages["Advanced"], "Changes here replace the form state after Save. Unknown keys are supported."); rawJson.Height = 440; }
        void BuildDiagnostics()
        {
            Page p = pages["Diagnostics"]; AccentButton run = new AccentButton { Text = "Run diagnostics", Width = 150, Margin = new Padding(0, 5, 0, 10) }; run.Click += async delegate { await RunDoctor(); }; p.Body.Controls.Add(run); diagnostics = Editor(p, "Local check output"); diagnostics.ReadOnly = true; diagnostics.Height = 390;
        }
        void LoadAll()
        {
            try { store.Load(); LoadFields(); LoadTables(); LoadFiles(); rawJson.Text = File.Exists(store.Path) ? File.ReadAllText(store.Path, Encoding.UTF8) : "{}"; status.Text = "Loaded  •  " + store.Path; }
            catch (Exception e) { MessageBox.Show("Could not load config.json\n\n" + e.Message, "Friday Settings", MessageBoxButtons.OK, MessageBoxIcon.Error); status.Text = "Config error"; }
        }
        void LoadFields()
        {
            foreach (KeyValuePair<string, Control> pair in fields)
            {
                ToggleSwitch t = pair.Value as ToggleSwitch;
                if (t != null) t.Checked = store.Bool(pair.Key, t.Checked);
                else { string fallback = Convert.ToString(pair.Value.Tag); string value = store.String(pair.Key, fallback); TextBox tb = pair.Value as TextBox; ComboBox cb = pair.Value as ComboBox; if (tb != null) tb.Text = value; else if (cb != null) cb.Text = value; }
            }
        }
        void LoadTables()
        {
            FillMap(apps, "apps", delegate(string name, object val) { Dictionary<string, object> d = val as Dictionary<string, object>; return new[] { name, d == null ? "" : Convert.ToString(d.ContainsKey("path") ? d["path"] : ""), d == null ? "" : Convert.ToString(d.ContainsKey("args") ? d["args"] : "") }; });
            FillMap(folders, "folders", delegate(string n, object v) { return new[] { n, Convert.ToString(v) }; }); FillMap(hotkeys, "hotkeys", delegate(string n, object v) { return new[] { n, Convert.ToString(v) }; }); FillMap(moods, "moods", delegate(string n, object v) { return new[] { n, Convert.ToString(v) }; });
            modes.Rows.Clear(); Dictionary<string, object> ms = store.Section("modes"); if (ms != null) foreach (KeyValuePair<string, object> kv in ms) { Dictionary<string, object> d = kv.Value as Dictionary<string, object>; string steps = "", focus = "0"; object v; if (d != null && d.TryGetValue("open", out v) && v is IEnumerable) { List<string> list = new List<string>(); foreach (object x in (IEnumerable)v) list.Add(Convert.ToString(x)); steps = string.Join("; ", list.ToArray()); } if (d != null && d.TryGetValue("focus", out v)) focus = Convert.ToString(v); modes.Rows.Add(kv.Key, steps, focus); }
            schedule.Rows.Clear(); Dictionary<string, object> week = store.Section("schedule"); if (week != null) foreach (KeyValuePair<string, object> day in week) if (day.Value is IEnumerable) foreach (object item in (IEnumerable)day.Value) { Dictionary<string, object> d = item as Dictionary<string, object>; if (d != null) schedule.Rows.Add(day.Key, Get(d, "time"), Get(d, "name"), Get(d, "room")); }
        }
        string Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? Convert.ToString(v) : ""; }
        void FillMap(DataGridView grid, string key, Func<string, object, string[]> row) { grid.Rows.Clear(); Dictionary<string, object> d = store.Section(key); if (d != null) foreach (KeyValuePair<string, object> kv in d) grid.Rows.Add(row(kv.Key, kv.Value)); }
        void LoadFiles() { deadlines.Text = Read("tugas.txt"); notes.Text = Read("catatan.txt"); }
        string Read(string file) { string p = System.IO.Path.Combine(store.Root, file); return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : ""; }
        bool SaveAll()
        {
            try
            {
                // Advanced JSON wins only when user changed it directly.
                string disk = File.Exists(store.Path) ? File.ReadAllText(store.Path, Encoding.UTF8).Trim() : "{}";
                if (rawJson.Focused && rawJson.Text.Trim() != disk) { JavaScriptSerializer j = new JavaScriptSerializer(); Dictionary<string, object> parsed = j.Deserialize<Dictionary<string, object>>(rawJson.Text); if (parsed == null) throw new Exception("Advanced JSON must contain an object."); store.Data = parsed; LoadFields(); LoadTables(); }
                SaveFields(); SaveTables(); ValidateConfig(); store.Save(); Write("tugas.txt", deadlines.Text); Write("catatan.txt", notes.Text); rawJson.Text = File.ReadAllText(store.Path, Encoding.UTF8); status.Text = "Saved  •  Backup: config.json.bak"; return true;
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Cannot save", MessageBoxButtons.OK, MessageBoxIcon.Warning); status.Text = "Not saved"; return false; }
        }
        void SaveFields()
        {
            foreach (KeyValuePair<string, Control> pair in fields)
            {
                ToggleSwitch t = pair.Value as ToggleSwitch; if (t != null) store.Data[pair.Key] = Convert.ToString(t.Tag) == "flag" ? (object)(t.Checked ? "true" : "false") : t.Checked;
                else { TextBox tb = pair.Value as TextBox; ComboBox cb = pair.Value as ComboBox; store.Data[pair.Key] = tb != null ? tb.Text.Trim() : cb.Text.Trim(); }
            }
        }
        IEnumerable<DataGridViewRow> RealRows(DataGridView g) { foreach (DataGridViewRow r in g.Rows) if (!r.IsNewRow && Convert.ToString(r.Cells[0].Value).Trim().Length > 0) yield return r; }
        void SaveTables()
        {
            Dictionary<string, object> a = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(apps))
                a[Cell(r, 0).ToLowerInvariant()] = new Dictionary<string, object> {
                    { "path", Cell(r, 1) }, { "args", Cell(r, 2) }
                };
            store.Data["apps"] = a;
            store.Data["folders"] = Map(folders);
            store.Data["hotkeys"] = Map(hotkeys);
            if (HasRows(moods) || store.Data.ContainsKey("moods")) store.Data["moods"] = Map(moods);

            Dictionary<string, object> m = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(modes))
            {
                int focus;
                if (!int.TryParse(Cell(r, 2), out focus)) throw new Exception("Focus minutes must be a number.");
                List<string> steps = new List<string>();
                foreach (string step in Cell(r, 1).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    steps.Add(step.Trim());
                m[Cell(r, 0).ToLowerInvariant()] = new Dictionary<string, object> {
                    { "open", steps }, { "focus", focus }
                };
            }
            store.Data["modes"] = m;

            Dictionary<string, object> week = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(schedule))
            {
                string day = Cell(r, 0).ToLowerInvariant(); object old; List<object> list;
                if (!week.TryGetValue(day, out old)) { list = new List<object>(); week[day] = list; }
                else list = (List<object>)old;
                list.Add(new Dictionary<string, object> {
                    { "time", Cell(r, 1) }, { "name", Cell(r, 2) }, { "room", Cell(r, 3) }
                });
            }
            store.Data["schedule"] = week;
        }
        bool HasRows(DataGridView g) { foreach (DataGridViewRow r in RealRows(g)) return true; return false; }
        Dictionary<string, object> Map(DataGridView g) { Dictionary<string, object> d = new Dictionary<string, object>(); foreach (DataGridViewRow r in RealRows(g)) d[Cell(r, 0).ToLowerInvariant()] = Cell(r, 1); return d; }
        string Cell(DataGridViewRow r, int i) { return Convert.ToString(r.Cells[i].Value).Trim(); }
        void ValidateConfig()
        {
            int n; foreach (string k in new[] { "volume_soft", "volume_loud" }) { if (!int.TryParse(store.String(k), out n) || n < 0 || n > 100) throw new Exception(k + " must be 0–100."); }
            foreach (DataGridViewRow r in RealRows(hotkeys)) if (!Regex.IsMatch(Cell(r, 0), @"^ctrl\+alt\+[a-z0-9]$", RegexOptions.IgnoreCase)) throw new Exception("Invalid hotkey: " + Cell(r, 0));
            foreach (DataGridViewRow r in RealRows(schedule)) { if (!Regex.IsMatch(Cell(r, 1), @"^([01]?\d|2[0-3]):[0-5]\d$")) throw new Exception("Invalid schedule time: " + Cell(r, 1)); if (Cell(r, 2).Length == 0) throw new Exception("Class name cannot be empty."); }
            foreach (DataGridViewRow r in RealRows(moods)) try { Regex.Match("", Cell(r, 0)); } catch (ArgumentException e) { throw new Exception("Invalid mood pattern: " + e.Message); }
        }
        void Write(string file, string text) { string p = System.IO.Path.Combine(store.Root, file), tmp = p + ".tmp"; File.WriteAllText(tmp, text.TrimEnd() + (text.Trim().Length > 0 ? Environment.NewLine : ""), new UTF8Encoding(false)); if (File.Exists(p)) File.Delete(p); File.Move(tmp, p); }
        async Task RunDoctor()
        {
            diagnostics.Text = "Running diagnostics…"; status.Text = "Checking local services";
            string output = await Task.Run(delegate { try { ProcessStartInfo i = new ProcessStartInfo("python", "\"" + System.IO.Path.Combine(store.Root, "friday_doctor.py") + "\"") { WorkingDirectory = store.Root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }; using (Process p = Process.Start(i)) { string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit(60000); return o; } } catch (Exception e) { return "Doctor failed: " + e.Message; } });
            diagnostics.Text = output; status.Text = "Diagnostics complete";
        }
        void RestartFriday()
        {
            if (MessageBox.Show("Friday will stop and start again. Continue?", "Restart Friday", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { string script = "$me=$PID; Get-CimInstance Win32_Process | ? { $_.ProcessId -ne $me -and $_.CommandLine -like '*ClipboardOverlay.ps1*' } | % { taskkill /PID $_.ProcessId /F /T | Out-Null }; Start-Process wscript.exe -ArgumentList '\"" + System.IO.Path.Combine(store.Root, "friday.vbs").Replace("'", "''") + "\"'"; Process.Start(new ProcessStartInfo("powershell", "-NoProfile -WindowStyle Hidden -Command \"" + script.Replace("\"", "\\\"") + "\"") { UseShellExecute = false, CreateNoWindow = true }); status.Text = "Friday is restarting…"; } catch (Exception e) { MessageBox.Show(e.Message, "Restart failed"); }
        }
    }
}
