using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Namp
{
    class MainForm : LayerForm
    {
        // ---- shell ----
        readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        readonly Dictionary<string, NavItem> navs = new Dictionary<string, NavItem>();
        Panel content;
        string currentPage = "overview";
        FlatButton toggleAll;
        Label busyLabel;
        Pill sideStatus;

        // ---- overview ----
        class ServiceCard { public Pill Status; public Label Sub, Detail; public FlatButton Toggle, Open, Logs; }
        readonly ServiceCard web = new ServiceCard(), db = new ServiceCard();
        LogView activity;

        // ---- sites ----
        TextBox siteName, siteFolder;
        Hint siteHint;
        Table siteList;

        // ---- databases ----
        TextBox dbName;
        Hint dbHint;
        Table dbList;
        Label dbFoot;
        bool dbListUp;
        int dbLoad, dbCount = -1;

        // ---- logs ----
        Select logSource;
        TextBox logSearch;
        Label logPath, logCount;
        LogView logBox;
        long lastLogSize = -1;
        string lastLogPath, wantedLog;
        List<string> logLines = new List<string>();

        // ---- settings ----
        NumberField httpPort, httpsPort, dbPort, backupKeep;
        Toggle https, autoStart, autoRestart, lan, snapshot;
        Select phpVersion, backupEvery;
        FlatButton save;
        Hint saveHint;
        Label aboutLabel, backupInfo;
        bool filling;

        Timer timer;
        volatile bool refreshing;
        bool closing, reallyClose, prepared, apacheUp, dbUp;
        volatile bool httpsTrusted;
        volatile string lanIp;

        public MainForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Scale = g.DpiX / 96f;
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Text = "NAMP";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Font = Theme.Base;
            ClientSize = new Size(Ui.S(1220), Ui.S(800));
            StartPosition = FormStartPosition.CenterScreen;
            FitToScreen(Screen.FromPoint(Cursor.Position).WorkingArea);

            BuildShell();
            pages["overview"] = BuildOverview();
            pages["sites"] = BuildSites();
            pages["databases"] = BuildDatabases();
            pages["logs"] = BuildLogs();
            pages["settings"] = BuildSettings();
            foreach (var p in pages.Values) { p.Visible = false; content.Controls.Add(p); }
            ShowPage("overview");
            ResumeLayout(false);
            PerformLayout();

            Stack.Confirm = ConfirmFromWorker;
            Stack.BusyChanged += () => SafeInvoke(UpdateBusy);
        }

        /// <summary>Small or enlarged laptop screens: the window never opens larger than the visible desktop.</summary>
        internal void FitToScreen(Rectangle area)
        {
            MinimumSize = new Size(Math.Min(Ui.S(1060), area.Width), Math.Min(Ui.S(700), area.Height));
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        }

        // ==================================================================
        // Shell
        // ==================================================================
        void BuildShell()
        {
            content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = Ui.P(12, 0, 26, 0) };

            var sidebar = new Panel { Dock = DockStyle.Left, Width = Ui.S(240), BackColor = Theme.Page, Padding = Ui.P(18, 20, 12, 18) };
            var side = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Page };
            side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var brand = new Panel { Width = Ui.S(200), Height = Ui.S(48), BackColor = Theme.Page, Margin = Ui.P(0, 0, 0, 22) };
            var logo = new PictureBox { Size = new Size(Ui.S(42), Ui.S(42)), Location = new Point(0, Ui.S(2)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Page };
            try
            {
                var stream = typeof(MainForm).Assembly.GetManifestResourceStream("Namp.logo.png");
                if (stream != null) logo.Image = Image.FromStream(stream);
            }
            catch { }
            var name = new Label { Text = "NAMP", Font = Theme.Brand, AutoSize = true, Location = new Point(Ui.S(52), Ui.S(2)), ForeColor = Theme.Text, BackColor = Theme.Page };
            var tag = new Label { Text = "by Lvato", Font = Theme.Small, AutoSize = true, Location = new Point(Ui.S(53), Ui.S(26)), ForeColor = Theme.Muted, BackColor = Theme.Page };
            brand.Controls.AddRange(new Control[] { logo, name, tag });

            toggleAll = new FlatButton("Start all", BtnKind.Primary, Glyph.Play);
            toggleAll.FixedWidth = Ui.S(200);
            toggleAll.Width = Ui.S(200);
            toggleAll.Margin = Ui.P(0, 0, 0, 6);
            toggleAll.Click += (s, e) =>
            {
                if (apacheUp || dbUp) Stack.RunOp("stop all", () => Stack.StopAll(true));
                else Stack.RunOp("start all", () => Stack.StartAll());
            };
            busyLabel = new Label { Text = "", Font = Theme.Small, ForeColor = Theme.Accent, AutoSize = true, Margin = Ui.P(2, 0, 0, 14), BackColor = Theme.Page };

            var nav = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Theme.Page, Margin = new Padding(0) };
            foreach (var item in new[] {
                new[] { "overview", Glyph.Home, "Overview" }, new[] { "sites", Glyph.Globe, "Sites" },
                new[] { "databases", Glyph.Database, "Databases" }, new[] { "logs", Glyph.Logs, "Logs" },
                new[] { "settings", Glyph.Settings, "Settings" } })
            {
                var n = new NavItem(item[1], item[2]);
                string key = item[0];
                n.Click += (s, e) => ShowPage(key);
                navs[key] = n;
                nav.Controls.Add(n);
            }

            sideStatus = new Pill { Margin = Ui.P(0, 0, 0, 8) };
            var ver = new Label
            {
                Text = "NAMP " + Versions.Namp, Font = Theme.Small, ForeColor = Theme.Faint, AutoSize = true, BackColor = Theme.Page, Margin = new Padding(0)
            };

            var rows = new Control[] { brand, toggleAll, busyLabel, nav, new Panel { BackColor = Theme.Page }, sideStatus, ver };
            side.RowCount = rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                side.RowStyles.Add(i == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
                side.Controls.Add(rows[i], 0, i);
            }
            sidebar.Controls.Add(side);

            Controls.Add(content);
            Controls.Add(sidebar);
        }

        protected override Rectangle MessageArea { get { return content.Bounds; } }

        internal void ShowPage(string key)
        {
            currentPage = key;
            HideToast();
            foreach (var kv in pages) kv.Value.Visible = kv.Key == key;
            foreach (var kv in navs) kv.Value.Active = kv.Key == key;
            if (key == "sites") RefreshSites();
            if (key == "databases") RefreshDatabases();
            if (key == "logs") { PopulateLogSources(); LoadLog(true); }
            if (key == "settings" && !save.Enabled) LoadSettingsIntoForm(); // unsaved changes stay in the form
        }

        // ==================================================================
        // Overview
        // ==================================================================
        Control BuildOverview()
        {
            var webCard = ServiceCardView(web, Glyph.Globe, Theme.AccentSoft, Theme.Accent, "Web server", true);
            var dbCard = ServiceCardView(db, Glyph.Database, Theme.BlueSoft, Theme.Blue, "Database", false);
            var services = Ui.Columns(14, webCard, dbCard);

            var tiles = Ui.Columns(14,
                MakeTile(Glyph.Open, "Open localhost", "Default website", () => OpenAdmin("web")),
                MakeTile(Glyph.Database, "phpMyAdmin", "Your databases", () => OpenAdmin("db")),
                MakeTile(Glyph.Add, "Add a site", "New .local name", () => { ShowPage("sites"); siteName.Focus(); }),
                MakeTile(Glyph.Folder, "www folder", Paths.Www ?? "", () => Util.OpenPath(Paths.Www)));

            var card = new RoundPanel { Tag = "fill", Margin = new Padding(0), Padding = Ui.P(20, 16, 8, 12) };
            var inner = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.White };
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var head = Ui.Lbl("Activity", Theme.H2, Theme.Text);
            head.Margin = Ui.P(0, 0, 0, 8);
            inner.Controls.Add(head, 0, 0);
            activity = new LogView(11);
            inner.Controls.Add(activity, 0, 1);
            card.Controls.Add(inner);

            return Ui.Stack(Ui.P(0, 22, 0, 20), Ui.PageTitle("Overview", "Apache, PHP and MariaDB on this PC - protected against power cuts"), services, tiles, card);
        }

        Control MakeTile(string glyph, string title, string caption, Action click)
        {
            var t = new Tile(glyph, title, caption);
            t.Click += (s, e) => click();
            return t;
        }

        Control ServiceCardView(ServiceCard sc, string glyph, Color soft, Color strong, string title, bool isWeb)
        {
            var card = new RoundPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            var grid = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, BackColor = Color.White };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Color.White, Margin = new Padding(0) };
            var t = Ui.Lbl(title, Theme.H2, Theme.Text);
            t.Margin = new Padding(0);
            sc.Sub = Ui.Lbl("", Theme.Small, Theme.Muted);
            sc.Sub.Margin = new Padding(0);
            titles.Controls.Add(t);
            titles.Controls.Add(sc.Sub);
            var head = Ui.Row(new IconBadge(glyph, soft, strong), titles);
            grid.Controls.Add(head, 0, 0);
            sc.Status = new Pill { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            grid.Controls.Add(sc.Status, 1, 0);

            sc.Detail = Ui.Lbl("", Theme.Base, Theme.Muted);
            sc.Detail.Margin = Ui.P(0, 16, 0, 16);
            grid.Controls.Add(sc.Detail, 0, 1);
            grid.SetColumnSpan(sc.Detail, 2);

            sc.Toggle = new FlatButton("Start", BtnKind.Primary, Glyph.Play);
            sc.Toggle.Click += (s, e) => ToggleService(isWeb);
            sc.Logs = new FlatButton("Logs", BtnKind.Soft, Glyph.Logs);
            sc.Logs.Click += (s, e) => OpenLogFor(isWeb ? Paths.ApacheErrorLog : Paths.MariaErrorLog);
            sc.Open = new FlatButton(isWeb ? "Open" : "phpMyAdmin", BtnKind.Soft, Glyph.Open);
            sc.Open.Click += (s, e) => OpenAdmin(isWeb ? "web" : "db");
            var buttons = Ui.Row(sc.Toggle, sc.Open, sc.Logs);
            grid.Controls.Add(buttons, 0, 2);
            grid.SetColumnSpan(buttons, 2);
            card.Controls.Add(grid);
            return card;
        }

        void ToggleService(bool isWeb)
        {
            if (isWeb)
            {
                if (apacheUp) Stack.RunOp("stop Apache", Stack.StopApache);
                else Stack.RunOp("start Apache", () => Stack.StartApache());
            }
            else
            {
                if (dbUp) Stack.RunOp("stop MariaDB", () => Stack.StopDb(true));
                else Stack.RunOp("start MariaDB", () => Stack.StartDb());
            }
        }

        void OpenAdmin(string what)
        {
            string page = what == "db" ? "/phpmyadmin/" : "/";
            if (Stack.Apache.IsRunning && (what != "db" || Stack.Db.IsRunning)) { Util.OpenUrl(AdminBase() + page); return; }
            Stack.RunOp("open " + what, () =>
            {
                if (what == "db" && !Stack.Db.IsRunning && !Stack.StartDb()) return;
                if (!Stack.Apache.IsRunning && !Stack.StartApache()) return;
                Util.OpenUrl(AdminBase() + page);
            });
        }

        static string AdminBase()
        {
            var s = Settings.Current;
            return Configs.HttpsActive ? "https://localhost" + (s.HttpsPort == 443 ? "" : ":" + s.HttpsPort) : s.BaseUrl;
        }

        // ==================================================================
        // Sites
        // ==================================================================
        Control BuildSites()
        {
            var card = new RoundPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            var grid = new TableLayoutPanel { ColumnCount = 4, Dock = DockStyle.Top, AutoSize = true, BackColor = Color.White };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var h = Ui.Lbl("Add a site", Theme.H2, Theme.Text);
            siteHint = new Hint("Pick a project folder, or type an address like http://127.0.0.1:8780 to forward to a dev server.");
            grid.Controls.Add(h, 0, 0); grid.SetColumnSpan(h, 4);
            grid.Controls.Add(siteHint, 0, 1); grid.SetColumnSpan(siteHint, 4);
            var nameBox = Ui.Input("myshop.local", out siteName);
            var folderBox = Ui.Input("Folder (empty = new one in www), or http://127.0.0.1:port", out siteFolder);
            foreach (var box in new[] { siteName, siteFolder })
            {
                box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddSite(); } };
                siteHint.Watch(box);
            }
            nameBox.Dock = DockStyle.Fill;
            folderBox.Dock = DockStyle.Fill;
            var browse = new FlatButton("Browse", BtnKind.Soft, Glyph.Folder);
            browse.Click += (s, e) => { var f = PickFolder("Choose the project folder", siteFolder.Text); if (f != null) siteFolder.Text = f; };
            var add = new FlatButton("Add site", BtnKind.Primary, Glyph.Add);
            add.Margin = new Padding(0);
            add.Click += (s, e) => AddSite();
            grid.Controls.Add(nameBox, 0, 2);
            grid.Controls.Add(folderBox, 1, 2);
            grid.Controls.Add(browse, 2, 2);
            grid.Controls.Add(add, 3, 2);
            card.Controls.Add(grid);

            var listCard = new RoundPanel { Tag = "fill", Padding = Ui.P(8, 8, 8, 8), Margin = new Padding(0) };
            siteList = new Table(new[] { "Site|3.2", "Address|2.3", "On your network|2" }, new[] { "Open|68|tint", "Manage v|102" }, 60);
            siteList.LinkClicked = (row, col) =>
            {
                string link = row.Cells[col].Link;
                if (link == "settings") ShowPage("settings"); else OpenSite((DomainEntry)row.Tag, link);
            };
            siteList.ButtonClicked = (row, button, at) =>
            {
                if (button == 0) OpenSite((DomainEntry)row.Tag);
                else OpenMenu(InWindow(siteList, at), SiteMenu((DomainEntry)row.Tag));
            };
            siteList.RightClicked = (row, at) => OpenMenu(InWindow(siteList, new Rectangle(at, Size.Empty)), SiteMenu((DomainEntry)row.Tag));
            siteList.Opened = row => OpenSite((DomainEntry)row.Tag);
            listCard.Controls.Add(siteList);

            return Ui.Stack(Ui.P(0, 22, 0, 20), Ui.PageTitle("Sites", "Local domains for your projects - each one gets HTTP, HTTPS and its own logs"), card, listCard);
        }

        Rectangle InWindow(Control c, Rectangle r) { return RectangleToClient(c.RectangleToScreen(r)); }

        static bool IsLocalhost(DomainEntry d) { return d.Domain == "localhost"; }

        /// <summary>Everything that can be done with one site ("Manage" button or right-click).</summary>
        List<MenuRow> SiteMenu(DomainEntry d)
        {
            string net = NetworkUrl(d);
            var rows = new List<MenuRow> { MenuRow.Item(Glyph.Folder, d.IsProxy() ? "Serve a folder instead…" : "Change folder…", () => ChangeSiteFolder(d)) };
            if (IsLocalhost(d) && !string.IsNullOrEmpty(Settings.Current.LocalhostRoot))
                rows.Add(MenuRow.Item(Glyph.Undo, "Use the default www folder", () => SetSiteFolder(d.Domain, null)));
            if (!d.IsProxy()) rows.Add(MenuRow.Item(Glyph.Explorer, "Open folder", () => Util.OpenPath(d.Root)));
            rows.Add(MenuRow.Divider());
            rows.Add(MenuRow.Item(Glyph.Copy, "Copy address", () => CopyAddress(Settings.Current.UrlFor(d.Domain))));
            if (net != null) rows.Add(MenuRow.Item(Glyph.Phone, "Copy address for phones", () => CopyAddress(net)));
            else if (!Settings.Current.LanAccess) rows.Add(MenuRow.Item(Glyph.Phone, "Open on phones…", () => ShowPage("settings")));
            rows.Add(MenuRow.Item(Glyph.Logs, "View logs", () => OpenLogFor(IsLocalhost(d) ? Paths.ApacheErrorLog : SiteLog(d.Domain, "error"))));
            if (!IsLocalhost(d))
            {
                rows.Add(MenuRow.Divider());
                var remove = MenuRow.Item(Glyph.Delete, "Remove site…", () => RemoveSite(d));
                remove.Danger = true;
                rows.Add(remove);
            }
            return rows;
        }

        void CopyAddress(string url)
        {
            try { Clipboard.SetDataObject(url, true, 5, 100); Say("Copied " + url); }
            catch { Tell(Tone.Warning, "Could not copy", "Another program is using the clipboard. The address is:\n" + url); }
        }

        void ChangeSiteFolder(DomainEntry d)
        {
            var folder = PickFolder("Choose the folder for " + d.Domain, d.Root);
            if (folder != null && !string.Equals(folder, d.Root, StringComparison.OrdinalIgnoreCase)) SetSiteFolder(d.Domain, folder);
        }

        void SetSiteFolder(string domain, string folder)
        {
            Stack.RunOp("change folder", () =>
            {
                string err = Stack.ChangeDomainRoot(domain, folder);
                SafeInvoke(() =>
                {
                    RefreshSites();
                    if (err != null) Tell(Tone.Warning, "Folder not changed", err);
                    else Say("New folder for " + domain + " is active");
                });
            });
        }

        /// <summary>The address other devices on the same network use for this site, or null when sharing is off.</summary>
        string NetworkUrl(DomainEntry d)
        {
            var s = Settings.Current;
            string ip = lanIp ?? Util.LanAddress();
            if (!s.LanAccess || ip == null) return null;
            if (IsLocalhost(d)) return "http://" + ip + (s.ApachePort == 80 ? "" : ":" + s.ApachePort) + "/";
            if (d.LanPort <= 0) return null;
            if (Configs.LanPorts.Count > 0 && !Configs.LanPorts.Contains(d.Domain)) return null; // port was busy
            return "http://" + ip + ":" + d.LanPort + "/";
        }

        static string SiteLog(string domain, string kind) { return Path.Combine(Paths.SiteLogs, domain + "-" + kind + ".log"); }

        void AddSite()
        {
            string domain = siteName.Text, root = siteFolder.Text;
            Stack.RunOp("add site", () =>
            {
                string err = Stack.AddDomain(domain, root);
                SafeInvoke(() =>
                {
                    if (err != null) { siteHint.Fail(err.Contains("folder") || err.Contains("address") ? siteFolder : siteName, err); return; }
                    siteName.Text = "";
                    siteFolder.Text = "";
                    RefreshSites();
                    Say("Site added");
                });
                if (err == null && !Stack.Apache.IsRunning) Stack.StartApache();
            });
        }

        /// <summary>Opens the site (starting Apache first if needed); url = null means its normal address.</summary>
        void OpenSite(DomainEntry d, string url = null)
        {
            if (url == null) url = Settings.Current.UrlFor(d.Domain);
            if (Stack.Apache.IsRunning) { Util.OpenUrl(url); return; }
            Stack.RunOp("open site", () => { if (Stack.StartApache()) Util.OpenUrl(url); });
        }

        void RemoveSite(DomainEntry d)
        {
            string domain = d.Domain;
            Ask(Tone.Danger, "Remove " + domain + "?", "The address stops working. " + (d.IsProxy() ? "The program it forwards to is not touched." : "Your project folder and its files stay where they are."), "Remove site",
                () => Stack.RunOp("remove site", () => { Stack.RemoveDomain(domain); SafeInvoke(() => { RefreshSites(); Say(domain + " removed"); }); }));
        }

        void RefreshSites()
        {
            if (siteList == null) return;
            var s = Settings.Current;
            siteList.Rows.Clear();
            // localhost first: always there, its folder can be changed like any other site's
            foreach (var d in new[] { new DomainEntry { Domain = "localhost", Root = s.LocalhostDir() } }.Concat(s.Domains))
            {
                string url = s.UrlFor(d.Domain), net = NetworkUrl(d);
                bool proxy = d.IsProxy(), found = proxy || Directory.Exists(d.Root);
                siteList.Rows.Add(new TableRow
                {
                    Tag = d,
                    Glyph = IsLocalhost(d) ? Glyph.Home : proxy ? Glyph.Forward : Glyph.Globe,
                    Soft = proxy ? Theme.BlueSoft : Theme.AccentSoft,
                    Strong = proxy ? Theme.Blue : Theme.Accent,
                    Cells = new[]
                    {
                        new TableCell { Text = d.Domain, Strong = true, Sub = proxy ? "Forwards to " + d.ProxyTarget : found ? d.Root : "Folder missing: " + d.Root, SubIsPath = !proxy && found, SubColor = found ? Theme.Muted : Theme.Red },
                        new TableCell { Text = url.TrimEnd('/'), Link = url, Color = Theme.Accent },
                        net != null ? new TableCell { Text = net.TrimEnd('/'), Link = net, Color = Theme.Blue }
                            : new TableCell { Text = s.LanAccess ? "Not available" : "Not shared", Link = s.LanAccess ? null : "settings", Color = Theme.Faint }
                    }
                });
            }
            siteList.Reload();
        }

        string PickFolder(string title, string start)
        {
            return FolderPicker.Choose(this, title, !string.IsNullOrEmpty(start) && Directory.Exists(start) ? start : Paths.Www);
        }

        // ==================================================================
        // Databases
        // ==================================================================
        Control BuildDatabases()
        {
            var card = new RoundPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            var inner = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Top, BackColor = Color.White };
            inner.Controls.Add(Ui.Lbl("New database", Theme.H2, Theme.Text));
            dbHint = new Hint("Connect from PHP with host 127.0.0.1, user root and an empty password.");
            inner.Controls.Add(dbHint);
            var nameBox = Ui.Input("my_database", out dbName);
            nameBox.Width = Ui.S(320);
            dbName.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CreateDatabase(); } };
            dbHint.Watch(dbName);
            var create = new FlatButton("Create", BtnKind.Primary, Glyph.Add);
            create.Click += (s, e) => CreateDatabase();
            var pma = new FlatButton("Open phpMyAdmin", BtnKind.Soft, Glyph.Open);
            pma.Click += (s, e) => OpenAdmin("db");
            inner.Controls.Add(Ui.Row(nameBox, create, pma));
            card.Controls.Add(inner);

            var listCard = new RoundPanel { Tag = "fill", Padding = Ui.P(8, 8, 8, 8), Margin = Ui.P(0, 0, 0, 12) };
            dbList = new Table(new[] { "Database|3", "Size|1.1", "Last backup|1.5" }, new[] { "phpMyAdmin|106|tint", "Back up|78", "Restore|78" }, 56);
            dbList.ButtonClicked = (row, button, at) =>
            {
                string name = (string)row.Tag;
                if (button == 0) OpenDbInPma(name); else if (button == 1) BackUp(name); else Restore(name);
            };
            dbList.Opened = row => OpenDbInPma((string)row.Tag);
            dbList.SetEmpty(Glyph.Clock, "One moment…", "NAMP is getting ready.");
            listCard.Controls.Add(dbList);

            dbFoot = Ui.Lbl("", Theme.Small, Theme.Muted);
            return Ui.Stack(Ui.P(0, 22, 0, 20), Ui.PageTitle("Databases", "MariaDB " + Versions.MariaDb + " - every change is written safely to disk"), card, listCard, dbFoot);
        }

        void CreateDatabase()
        {
            string name = dbName.Text.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z0-9_$-]{1,64}$"))
            {
                dbHint.Fail(dbName, name.Length == 0 ? "Type a name for the new database first." : "Use letters, digits, underscore, $ or hyphen (up to 64 characters).");
                return;
            }
            Stack.RunOp("create database", () =>
            {
                string err = "The database could not be started. The Logs page shows why.";
                bool ok = (Stack.Db.IsRunning || Stack.StartDb()) && Stack.Db.Exec("CREATE DATABASE `" + name + "` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci", out err);
                if (ok) Log.Ok("mariadb", "Created database " + name);
                SafeInvoke(() =>
                {
                    if (!ok) { dbHint.Fail(dbName, err.Contains("database exists") ? "There is already a database called " + name + "." : err); return; }
                    dbName.Text = "";
                    RefreshDatabases();
                    Say("Database " + name + " created");
                });
            });
        }

        void OpenDbInPma(string name)
        {
            string url = AdminBase() + "/phpmyadmin/index.php?route=/database/structure&db=" + Uri.EscapeDataString(name);
            if (Stack.Apache.IsRunning) Util.OpenUrl(url);
            else Stack.RunOp("open phpMyAdmin", () => { if (Stack.StartApache()) Util.OpenUrl(url); });
        }

        void BackUp(string name)
        {
            Stack.RunOp("backup", () =>
            {
                var file = Backups.BackupDatabase(Stack.Db, name, true);
                if (file != null) Log.Ok("backup", name + " saved to " + file);
                SafeInvoke(() =>
                {
                    RefreshDatabases();
                    if (file != null) Say(name + " is backed up");
                    else Tell(Tone.Warning, "No backup was made", "NAMP could not back up " + name + ". The activity list on the Overview page says why.");
                });
            });
        }

        void Restore(string name)
        {
            var files = Backups.ListBackups(name);
            if (files.Count == 0)
            {
                Ask(Tone.Info, "No backups of " + name + " yet", "NAMP backs up every database automatically. You can also make the first backup now.", "Back up now", () => BackUp(name), "Close");
                return;
            }
            var list = new Table(new[] { "|2.4", "|1" }, new string[0], 54) { Pick = true, Picked = 0, Dock = DockStyle.None, Height = Ui.S(54) * Math.Min(5, files.Count) };
            foreach (var f in files)
                list.Rows.Add(new TableRow { Tag = f.FullName, Glyph = Glyph.Clock, Soft = Theme.GraySoft, Strong = Theme.Muted, Cells = new[] {
                    new TableCell { Text = When(f.LastWriteTime), Sub = f.Name, Strong = true },
                    new TableCell { Text = Util.FormatBytes(f.Length), Color = Theme.Muted } } });
            ShowCard(new DialogCard(Tone.Question, Glyph.Restore, "Restore " + name, "Choose the version to go back to. The current state is backed up first, so you can undo this.", list, "Restore this version", "Cancel"),
                () => RestoreFrom(name, (string)list.Rows[list.Picked].Tag, false), null);
        }

        void RestoreFrom(string name, string file, bool withoutBackup)
        {
            Stack.RunOp("restore", () =>
            {
                if (!withoutBackup)
                {
                    Log.Info("backup", "Saving the current state of " + name + " before restoring...");
                    if (Backups.BackupDatabase(Stack.Db, name, true) == null)
                    {
                        SafeInvoke(() => Ask(Tone.Danger, "Restore without a backup?", "The current state of " + name + " could not be backed up, so this restore could not be undone.", "Restore anyway", () => RestoreFrom(name, file, true)));
                        return;
                    }
                }
                Log.Info("backup", "Restoring " + name + " from " + Path.GetFileName(file) + "...");
                bool ok = Backups.Import(Stack.Db, file, null);
                SafeInvoke(() =>
                {
                    RefreshDatabases();
                    if (ok) Say(name + " is restored");
                    else Tell(Tone.Warning, "Restore did not finish", "Something went wrong while restoring " + name + ". The activity list on the Overview page says what.");
                });
            });
        }

        static string When(DateTime t)
        {
            int days = (DateTime.Today - t.Date).Days;
            return (days == 0 ? "Today" : days == 1 ? "Yesterday" : t.ToString("ddd d MMM yyyy")) + ", " + t.ToString("HH:mm");
        }

        void RefreshDatabases()
        {
            if (!prepared) return;
            int load = ++dbLoad;
            Task.Run(() =>
            {
                string err = null;
                var rows = new List<TableRow>();
                bool running = Stack.Db.IsRunning;
                if (running)
                    foreach (var d in Stack.Db.ListDatabases(false, out err))
                    {
                        var last = Backups.ListBackups(d.Name).FirstOrDefault();
                        rows.Add(new TableRow { Tag = d.Name, Glyph = Glyph.Database, Soft = Theme.BlueSoft, Strong = Theme.Blue, Cells = new[] {
                            new TableCell { Text = d.Name, Strong = true, Sub = d.Tables == 0 ? "No tables yet" : d.Tables == 1 ? "1 table" : d.Tables + " tables" },
                            new TableCell { Text = Util.FormatBytes(d.Size) },
                            new TableCell { Text = last == null ? "Not yet" : Util.Ago(last.LastWriteTime), Color = last == null ? Theme.Faint : Theme.Text } } });
                    }
                SafeInvoke(() =>
                {
                    if (load != dbLoad) return; // a newer request is on its way
                    dbListUp = running;
                    dbCount = running && err == null ? rows.Count : -1;
                    if (!running) dbList.SetEmpty(Glyph.Database, "The database is stopped", "Your data is safe on disk. Start the database to see it here.", "Start database", StartDbHere);
                    else if (err != null) dbList.SetEmpty(Glyph.Warning, "Could not read the databases", err, "Try again", RefreshDatabases);
                    else dbList.SetEmpty(Glyph.Database, "No databases yet", "Create your first one above.");
                    dbList.Rows.Clear();
                    dbList.Rows.AddRange(rows);
                    dbList.Reload();
                    UpdateProtection();
                });
            });
        }

        void StartDbHere()
        {
            dbList.SetEmpty(Glyph.Clock, "Starting the database…", "This takes a few seconds.");
            dbList.Reload();
            Stack.RunOp("start MariaDB", () => { Stack.StartDb(); SafeInvoke(RefreshDatabases); });
        }

        // ==================================================================
        // Logs
        // ==================================================================
        Control BuildLogs()
        {
            var bar = new RoundPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = Ui.P(14, 12, 14, 10) };
            var inner = new TableLayoutPanel { ColumnCount = 4, Dock = DockStyle.Top, AutoSize = true, BackColor = Color.White };
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logSource = new Select(260) { Dock = DockStyle.Fill };
            logSource.Changed += (s, e) => LoadLog(true);
            var search = Ui.Input("Search in this log", out logSearch);
            search.Dock = DockStyle.Fill;
            logSearch.TextChanged += (s, e) => RenderLog();
            var clear = new FlatButton("Clear", BtnKind.Soft, Glyph.Delete);
            clear.Click += (s, e) => ClearLog();
            var open = new FlatButton("Open file", BtnKind.Soft, Glyph.Doc) { Margin = new Padding(0) };
            open.Click += (s, e) => { if (File.Exists(LogFile)) Util.OpenPath(LogFile); else Say("This log is still empty"); };
            inner.Controls.Add(logSource, 0, 0);
            inner.Controls.Add(search, 1, 0);
            inner.Controls.Add(clear, 2, 0);
            inner.Controls.Add(open, 3, 0);
            logPath = new Label { Font = Theme.Small, ForeColor = Theme.Faint, AutoEllipsis = true, Dock = DockStyle.Fill, Height = Ui.S(18), Margin = Ui.P(0, 8, 8, 0), UseMnemonic = false };
            logCount = new Label { Font = Theme.Small, ForeColor = Theme.Muted, TextAlign = ContentAlignment.TopRight, Dock = DockStyle.Fill, Height = Ui.S(18), Margin = Ui.P(0, 8, 0, 0) };
            inner.Controls.Add(logPath, 0, 1);
            inner.SetColumnSpan(logPath, 2);
            inner.Controls.Add(logCount, 2, 1);
            inner.SetColumnSpan(logCount, 2);
            bar.Controls.Add(inner);

            var card = new RoundPanel { Tag = "fill", Padding = Ui.P(16, 12, 6, 10), Margin = new Padding(0) };
            logBox = new LogView(2);
            card.Controls.Add(logBox);
            return Ui.Stack(Ui.P(0, 22, 0, 20), Ui.PageTitle("Logs", "Live view - newest lines at the bottom"), bar, card);
        }

        string LogFile { get { return logSource.Selected == null ? null : (string)logSource.Selected.Tag; } }

        void PopulateLogSources()
        {
            string wanted = wantedLog ?? LogFile ?? Paths.ApacheErrorLog;
            wantedLog = null;
            var list = new List<Choice>();
            Action<string, string, string, string> add = (group, label, text, path) =>
            {
                long size = Util.FileSize(path);
                list.Add(new Choice { Group = group, Label = label, Text = text, Tag = path, Hint = size > 0 ? Util.FormatBytes(size) : "empty" });
            };
            add("Servers", "Web server errors", "Web server errors", Paths.ApacheErrorLog);
            add("Servers", "Web server visits", "Web server visits", Paths.ApacheAccessLog);
            add("Servers", "Database", "Database", Paths.MariaErrorLog);
            add("Servers", "PHP errors", "PHP errors", Paths.PhpErrorLog);
            add("Servers", "NAMP itself", "NAMP itself", Paths.AppLog);
            foreach (var d in Settings.Current.Domains)
            {
                add(d.Domain, "Errors", d.Domain + " - errors", SiteLog(d.Domain, "error"));
                add(d.Domain, "PHP errors", d.Domain + " - PHP errors", SiteLog(d.Domain, "php"));
                add(d.Domain, "Visits", d.Domain + " - visits", SiteLog(d.Domain, "access"));
            }
            logSource.Fill(list, Math.Max(0, list.FindIndex(c => string.Equals((string)c.Tag, wanted, StringComparison.OrdinalIgnoreCase))));
        }

        void OpenLogFor(string path)
        {
            wantedLog = path;
            logSearch.Text = "";
            ShowPage("logs");
        }

        void LoadLog(bool force)
        {
            string file = LogFile;
            if (file == null) return;
            long size = Util.FileSize(file);
            if (!force && file == lastLogPath && (size == lastLogSize || logBox.Reading)) return;
            lastLogPath = file;
            lastLogSize = size;
            logPath.Text = file;
            logLines = size > 0 ? Util.TailLines(file, 2000) : new List<string>();
            RenderLog();
        }

        void RenderLog()
        {
            string q = logSearch.Text.Trim();
            var lines = q.Length == 0 ? logLines : logLines.Where(l => l.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            logCount.Text = q.Length > 0 ? lines.Count + " of " + logLines.Count + " lines" : lines.Count == 1 ? "1 line" : lines.Count + " lines";
            if (lines.Count == 0) logBox.Show(new[] { new LogLine { Text = q.Length > 0 ? "No line contains \"" + q + "\"." : "Nothing logged yet.", Color = Theme.Faint } });
            else logBox.Show(lines.Select(l => new LogLine { Text = l, Color = LogColour(l) }));
        }

        static readonly string[] Bad = { "error", "fatal", "crit", "emerg" }, Calm = { "[note]", "notice" };
        static Color LogColour(string line)
        {
            Func<string, bool> has = word => line.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
            return Bad.Any(has) ? Theme.Red : has("warn") ? Theme.Amber : Calm.Any(has) ? Theme.Muted : Theme.Text;
        }

        void ClearLog()
        {
            string file = LogFile;
            if (file == null || Util.FileSize(file) <= 0) { Say("This log is already empty"); return; }
            Ask(Tone.Danger, "Clear this log?", "All lines of \"" + logSource.Text + "\" are deleted. Your sites and databases are not affected.", "Clear log", () =>
            {
                try
                {
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) fs.SetLength(0);
                    PopulateLogSources();
                    LoadLog(true);
                    Say("Log cleared");
                }
                catch (Exception ex) { Tell(Tone.Warning, "Log not cleared", ex.Message + "\nStop the server that writes it and try again."); }
            });
        }

        // ==================================================================
        // Settings
        // ==================================================================
        Control BuildSettings()
        {
            httpPort = new NumberField(1, 65535, 104);
            httpsPort = new NumberField(1, 65535, 104);
            dbPort = new NumberField(1, 65535, 104);
            phpVersion = new Select(210);
            phpVersion.Fill(Versions.PhpBranches.Select(b => new Choice { Tag = b, Text = "PHP " + b, Hint = b == "8.5" ? "recommended" : b == Versions.PhpBranches[0] ? "newest" : "for older projects" }), 1);
            var server = Card("Server", Ui.Row(Field("PHP version", phpVersion), Field("HTTP port", httpPort), Field("HTTPS port", httpsPort), Field("Database port", dbPort)));

            https = new Toggle("HTTPS for local sites", "Trusted on this PC, for local names only", false);
            autoStart = new Toggle("Start servers when NAMP opens", "Web server and database");
            autoRestart = new Toggle("Restart after a crash", "A server that stops by itself is started again");
            lan = new Toggle("Open my sites on phones", "Also on other computers in this network");
            var options = Card("Options", https, autoStart, autoRestart, lan);

            backupEvery = new Select(180);
            backupKeep = new NumberField(1, 500, 104);
            snapshot = new Toggle("Keep a safe copy of the data", "Saved each time the database stops cleanly");
            var numbers = Ui.Row(Field("Automatic backup", backupEvery), Field("Versions to keep", backupKeep));
            numbers.Margin = Ui.P(0, 0, 0, 12);
            backupInfo = Ui.Lbl("", Theme.Small, Theme.Muted);
            backupInfo.Margin = Ui.P(0, 8, 0, 10);
            var show = new FlatButton("Open backups", BtnKind.Soft, Glyph.Folder);
            show.Click += (s, e) => { Directory.CreateDirectory(Paths.Backups); Util.OpenPath(Paths.Backups); };
            var backups = Card("Backups", numbers, snapshot, backupInfo, show);

            save = new FlatButton("Save changes", BtnKind.Primary) { Enabled = false };
            save.Click += (s, e) => SaveSettings();
            var folder = new FlatButton("Open NAMP folder", BtnKind.Soft, Glyph.Folder);
            folder.Click += (s, e) => Util.OpenPath(Paths.Root);
            saveHint = new Hint("") { Margin = Ui.P(6, 8, 0, 0) };
            var actions = Ui.Row(save, folder, saveHint);
            actions.Margin = Ui.P(0, 0, 0, 12);
            aboutLabel = Ui.Lbl("", Theme.Small, Theme.Muted);

            foreach (var n in new[] { httpPort, httpsPort, dbPort, backupKeep }) n.Changed += SettingChanged;
            foreach (var t in new[] { https, autoStart, autoRestart, lan, snapshot }) t.Changed += SettingChanged;
            phpVersion.Changed += SettingChanged;
            backupEvery.Changed += SettingChanged;

            return new ScrollPage(Ui.Stack(Ui.P(0, 22, 0, 20), Ui.PageTitle("Settings", null), server, Ui.Columns(14, options, backups), actions, aboutLabel));
        }

        static RoundPanel Card(string title, params Control[] rows)
        {
            var card = new RoundPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, BackColor = Color.White };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var h = Ui.Lbl(title, Theme.H2, Theme.Text);
            h.Margin = Ui.P(0, 0, 0, 10);
            t.Controls.Add(h);
            foreach (var r in rows)
            {
                if (r is Toggle) r.Dock = DockStyle.Fill;
                t.Controls.Add(r);
            }
            card.Controls.Add(t);
            return card;
        }

        static Control Field(string label, Control input)
        {
            var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White, Margin = Ui.P(0, 0, 8, 0) };
            var l = Ui.Lbl(label, Theme.Small, Theme.Muted);
            l.Margin = Ui.P(0, 0, 0, 4);
            input.Margin = new Padding(0);
            f.Controls.Add(l);
            f.Controls.Add(input);
            return f;
        }

        int ChosenBackup { get { return backupEvery.Selected == null ? Settings.Current.BackupIntervalMinutes : (int)backupEvery.Selected.Tag; } }

        static string Every(int minutes)
        {
            return minutes <= 0 ? "Off" : minutes == 60 ? "Every hour" : minutes == 1440 ? "Once a day" :
                minutes % 60 == 0 ? "Every " + minutes / 60 + " hours" : "Every " + minutes + " minutes";
        }

        string ChosenPhp { get { return phpVersion.Selected == null ? Settings.Current.PhpVersion : (string)phpVersion.Selected.Tag; } }

        void SettingChanged(object sender, EventArgs e)
        {
            if (filling) return;
            var s = Settings.Current;
            save.Enabled = ChosenPhp != s.PhpVersion || httpPort.Value != s.ApachePort || httpsPort.Value != s.HttpsPort || dbPort.Value != s.MySqlPort ||
                https.Checked != s.EnableHttps || autoStart.Checked != s.AutoStart || autoRestart.Checked != s.AutoRestart || lan.Checked != s.LanAccess ||
                snapshot.Checked != s.SnapshotOnStop || ChosenBackup != s.BackupIntervalMinutes || backupKeep.Value != s.BackupKeep;
            saveHint.Say(save.Enabled ? "Not saved yet" : "", Theme.Amber);
        }

        void LoadSettingsIntoForm()
        {
            var s = Settings.Current;
            filling = true;
            foreach (var c in phpVersion.Items) c.Text = "PHP " + Versions.PhpFull((string)c.Tag);
            phpVersion.Fill(phpVersion.Items.ToList(), Math.Max(0, Array.IndexOf(Versions.PhpBranches, s.PhpVersion)));
            httpPort.Value = s.ApachePort;
            httpsPort.Value = s.HttpsPort;
            dbPort.Value = s.MySqlPort;
            https.Checked = s.EnableHttps;
            autoStart.Checked = s.AutoStart;
            autoRestart.Checked = s.AutoRestart;
            lan.Checked = s.LanAccess;
            snapshot.Checked = s.SnapshotOnStop;
            var times = new[] { 0, 15, 30, 60, 180, 360, 1440, Math.Max(0, s.BackupIntervalMinutes) }.Distinct().OrderBy(m => m).ToList();
            backupEvery.Fill(times.Select(m => new Choice { Tag = m, Text = Every(m), Hint = m == 60 ? "recommended" : null }), times.IndexOf(Math.Max(0, s.BackupIntervalMinutes)));
            backupKeep.Value = s.BackupKeep;
            filling = false;
            save.Enabled = false;
            saveHint.Say("", Theme.Muted);
            aboutLabel.Text = "NAMP " + Versions.Namp + "  ·  Apache " + Versions.Apache + "  ·  PHP " + Versions.Php + "  ·  MariaDB " + Versions.MariaDb +
                "  ·  phpMyAdmin " + Versions.PhpMyAdmin;
        }

        void SaveSettings()
        {
            var s = Settings.Current;
            if (new[] { httpPort.Value, httpsPort.Value, dbPort.Value }.Distinct().Count() != 3)
            {
                saveHint.Say("The three ports must be different.", Theme.Red);
                return;
            }
            bool dbChanged = dbPort.Value != s.MySqlPort;
            bool webChanged = dbChanged || httpPort.Value != s.ApachePort || httpsPort.Value != s.HttpsPort || https.Checked != s.EnableHttps || lan.Checked != s.LanAccess || ChosenPhp != s.PhpVersion;
            s.PhpVersion = ChosenPhp;
            s.ApachePort = httpPort.Value;
            s.HttpsPort = httpsPort.Value;
            s.MySqlPort = dbPort.Value;
            s.EnableHttps = https.Checked;
            s.LanAccess = lan.Checked;
            s.AutoStart = autoStart.Checked;
            s.AutoRestart = autoRestart.Checked;
            s.SnapshotOnStop = snapshot.Checked;
            s.BackupIntervalMinutes = ChosenBackup;
            s.BackupKeep = backupKeep.Value;
            save.Enabled = false;
            saveHint.Say("Saving…", Theme.Muted);
            Stack.RunOp("save settings", () =>
            {
                s.Save();
                Configs.WriteAll();
                if (!Stack.TestMode) Configs.EnsurePhpOnPath();
                Log.Ok("main", "Settings saved.");
                if (dbChanged && Stack.Db.IsRunning) { Stack.StopDb(false); Stack.StartDb(); }
                if (webChanged && Stack.Apache.IsRunning) { Stack.Apache.Stop(); Stack.Apache.Start(); }
                SafeInvoke(() =>
                {
                    RefreshSites();
                    if (!save.Enabled) LoadSettingsIntoForm(); // unless something was changed again meanwhile
                    Say("Settings saved");
                });
            });
        }

        // ==================================================================
        // Status
        // ==================================================================
        void Tick()
        {
            if (refreshing || closing) return;
            refreshing = true;
            Task.Run(() =>
            {
                try
                {
                    bool a = Stack.Apache.IsRunning;
                    httpsTrusted = Configs.HttpsActive && Ssl.IsTrusted();
                    string ip = Util.LanAddress();
                    bool moved = ip != lanIp; // other Wi-Fi: the addresses for phones change
                    lanIp = ip;
                    bool d = Stack.Db.IsRunning;
                    SafeInvoke(() => { ApplyStatus(a, d); if (moved && currentPage == "sites") RefreshSites(); });
                }
                catch { }
                finally { refreshing = false; }
            });
            if (currentPage == "logs") LoadLog(false);
        }

        void ApplyStatus(bool a, bool d)
        {
            apacheUp = a;
            dbUp = d;
            var s = Settings.Current;
            bool busy = Stack.Busy, enabled = prepared && !busy;

            web.Sub.Text = "Apache " + Versions.Apache + "  ·  PHP " + Versions.Php;
            web.Status.Set(a ? "Running" : "Stopped", a ? Theme.GreenSoft : Theme.GraySoft, a ? Theme.Green : Theme.Muted);
            if (a)
            {
                string http = s.BaseUrl;
                web.Detail.Text = http + (Configs.HttpsActive ? "\nhttps://localhost" + (s.HttpsPort == 443 ? "" : ":" + s.HttpsPort) + (httpsTrusted ? "  -  secure, trusted certificate" : "  -  certificate not trusted yet") : "\nHTTPS off") +
                    "\n" + s.Domains.Count + (s.Domains.Count == 1 ? " local site" : " local sites") +
                    (s.LanAccess && lanIp != null ? "  ·  on your network: http://" + lanIp + (s.ApachePort == 80 ? "" : ":" + s.ApachePort) : "");
            }
            else web.Detail.Text = "Not running.\nStart it to open your sites.\n ";
            web.Toggle.Set(a ? "Stop" : "Start", a ? BtnKind.Soft : BtnKind.Primary, a ? Glyph.Stop : Glyph.Play);
            web.Toggle.Enabled = enabled;

            db.Sub.Text = "MariaDB " + Versions.MariaDb + " LTS";
            db.Status.Set(d ? "Running" : "Stopped", d ? Theme.GreenSoft : Theme.GraySoft, d ? Theme.Green : Theme.Muted);
            var last = Backups.LastBackupRun();
            var snap = Backups.LatestSnapshot();
            db.Detail.Text = (d ? "127.0.0.1:" + s.MySqlPort + "  -  user root, no password" : "Not running - your data is safe on disk.") +
                "\nLast backup: " + (last.HasValue ? Util.Ago(last.Value) : "not yet") + "   ·   Safe copy: " + (snap != null ? Util.Ago(snap.Time) : "after first clean stop") +
                "\nPower-loss protection on";
            db.Toggle.Set(d ? "Stop" : "Start", d ? BtnKind.Soft : BtnKind.Primary, d ? Glyph.Stop : Glyph.Play);
            db.Toggle.Enabled = enabled;

            bool any = a || d;
            toggleAll.Set(any ? "Stop all" : "Start all", any ? BtnKind.Dark : BtnKind.Primary, any ? Glyph.Stop : Glyph.Play);
            toggleAll.Enabled = enabled;
            if (a && d) sideStatus.Set("All running", Theme.GreenSoft, Theme.Green);
            else if (any) sideStatus.Set("Partly running", Theme.AmberSoft, Theme.Amber);
            else sideStatus.Set("Stopped", Theme.GraySoft, Theme.Muted);
            UpdateProtection();
            // The list follows the server: load it again when the database was started or stopped meanwhile.
            if (!busy && currentPage == "databases" && dbListUp != d) { dbListUp = d; RefreshDatabases(); }
        }

        void UpdateProtection()
        {
            if (!prepared || dbFoot == null) return;
            var snap = Backups.LatestSnapshot();
            int every = Settings.Current.BackupIntervalMinutes;
            string copy = "Safe copy: " + (snap != null ? When(snap.Time).ToLowerInvariant() : "after the first clean stop");
            var last = Backups.LastBackupRun();
            dbFoot.Text = (dbCount < 0 ? "" : dbCount == 1 ? "1 database  ·  " : dbCount + " databases  ·  ") + "Protected against power cuts  ·  " + copy + "  ·  " +
                (every > 0 ? "Backup " + Every(every).ToLowerInvariant() + ", " + Settings.Current.BackupKeep + " kept" : "Automatic backups are off");
            backupInfo.Text = "Last backup: " + (last.HasValue ? Util.Ago(last.Value) : "not yet") + "  ·  " + copy;
        }

        void UpdateBusy()
        {
            busyLabel.Text = Stack.Busy ? "Working…" : "";
            Tick();
        }

        // ==================================================================
        // Activity feed
        // ==================================================================
        static LogLine Line(LogEntry e)
        {
            return new LogLine { Time = e.Time.ToString("HH:mm:ss") + "   ", Text = e.Message,
                Color = e.Level == LogLevel.Error ? Theme.Red : e.Level == LogLevel.Warn ? Theme.Amber : e.Level == LogLevel.Ok ? Theme.Green : Theme.Text };
        }

        // ==================================================================
        // Lifecycle
        // ==================================================================
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            activity.Show(Log.Recent().Select(Line));
            Log.Added += entry => SafeInvoke(() => activity.Add(Line(entry)));
            timer = new Timer { Interval = 1500 };
            timer.Tick += (s, ev) => Tick();
            timer.Start();
            ApplyStatus(false, false);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Log.Info("main", "NAMP " + Versions.Namp + " starting.");
            Stack.RunOp("startup", () =>
            {
                Stack.Prepare();
                prepared = true;
                SafeInvoke(() => { LoadSettingsIntoForm(); RefreshSites(); Tick(); });
                if (Settings.Current.AutoStart) Stack.StartAll();
                else Log.Info("main", "Ready. Click \"Start all\" to start.");
                SafeInvoke(() => { RefreshSites(); if (currentPage == "databases") RefreshDatabases(); });
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (reallyClose || e.CloseReason == CloseReason.WindowsShutDown)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown && !Stack.ShuttingDown) Stack.EmergencyStop();
                base.OnFormClosing(e);
                return;
            }
            e.Cancel = true;
            if (closing) return;
            closing = true;
            CancelLayers(); // a question that is still open counts as "no"
            if (apacheUp || dbUp || Stack.Busy) ShowWait("Stopping safely", "NAMP closes the database properly so that nothing can be lost. This takes a few seconds.");
            Stack.RunOp("shutdown", () => Stack.StopAll(true)).ContinueWith(t => SafeInvoke(() => { reallyClose = true; Close(); }));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_QUERYENDSESSION)
            {
                // Windows is shutting down / restarting / logging off: stop the database now.
                Native.ShutdownBlockReasonCreate(Handle, "Stopping the MariaDB database safely...");
                Log.Warn("main", "Windows is shutting down - stopping services safely...");
                Stack.EmergencyStop();
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == Native.WM_ENDSESSION)
            {
                if (m.WParam != IntPtr.Zero)
                {
                    Stack.EmergencyStop();
                    reallyClose = true;
                }
                else
                {
                    Stack.ShuttingDown = false;
                    Log.Info("main", "Windows shutdown was cancelled. Click \"Start all\" to start the services again.");
                }
                Native.ShutdownBlockReasonDestroy(Handle);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>A question from a background operation; waits for the answer.</summary>
        bool ConfirmFromWorker(string title, string message, string yes)
        {
            bool result = false;
            var answered = new ManualResetEvent(false);
            if (closing || IsDisposed || !IsHandleCreated) return false;
            BeginInvoke(new Action(() =>
            {
                if (closing) { answered.Set(); return; }
                Ask(Tone.Warning, title, message, yes, () => { result = true; answered.Set(); }, "Not now", () => answered.Set());
                Activate();
            }));
            answered.WaitOne();
            return result;
        }

        void SafeInvoke(Action a)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch { }
        }
    }
}
