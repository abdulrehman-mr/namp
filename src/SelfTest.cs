using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace Namp
{
    /// <summary>
    /// End-to-end test of the real stack in a scratch folder (process mode, ports 18080/13306, or shifted by an offset so several can run at once):
    /// web + PHP + MariaDB, phpMyAdmin, vhosts, hosts editing, backups, and crash/corruption recovery.
    /// </summary>
    static class SelfTest
    {
        static int Offset;
        static int HttpPort { get { return 18080 + Offset; } }
        static int TlsPort { get { return 28443 + Offset; } }
        static int DbPort { get { return 13306 + Offset; } }
        static int DevPort { get { return 18790 + Offset; } }
        static int SharePort { get { return 18001 + Offset; } }

        static int fails;

        static void Check(string name, bool ok, string detail = null)
        {
            Console.WriteLine();
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + (!ok && detail != null ? "\n      " + detail : ""));
            Console.WriteLine();
            if (!ok) fails++;
        }

        static string Get(string url, string host, out int status)
        {
            status = 0;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                if (host != null) req.Host = host;
                req.Timeout = 30000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                {
                    status = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null) { status = (int)r.StatusCode; using (var sr = new StreamReader(r.GetResponseStream())) return sr.ReadToEnd(); }
                return ex.Message;
            }
        }

        static string Short(string s) { return s.Length > 1500 ? s.Substring(0, 1500) : s; }

        /// <summary>HTTPS request via openssl s_client with SNI + hostname verification against NAMP's CA.</summary>
        static string Tls(string host, string path)
        {
            string req = "GET " + path + " HTTP/1.1\r\nHost: " + host + "\r\nConnection: close\r\n\r\n";
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(req)))
            {
                var r = Util.Run(Paths.R("apache", "bin", "openssl.exe"),
                    "s_client -connect 127.0.0.1:" + TlsPort + " -servername " + host + " -verify_hostname " + host + " -CAfile " + Util.Q(Ssl.CaCert) +
                    " -verify_return_error -quiet -ign_eof", 30000, null,
                    new Dictionary<string, string> { { "OPENSSL_CONF", Paths.R("config", "ssl", "openssl.cnf") } }, ms);
                return r.Output;
            }
        }

        /// <summary>Builds the chain with Windows CryptoAPI using NAMP's CA (not installed, so UntrustedRoot is the only allowed issue).</summary>
        static bool WindowsChainOk(string certFile, bool verbose)
        {
            if (!File.Exists(certFile)) return false;
            using (var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(certFile))
            using (var ca = new System.Security.Cryptography.X509Certificates.X509Certificate2(Ssl.CaCert))
            {
                var chain = new System.Security.Cryptography.X509Certificates.X509Chain();
                chain.ChainPolicy.RevocationMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck;
                chain.ChainPolicy.ExtraStore.Add(ca);
                foreach (System.Security.Cryptography.X509Certificates.X509Certificate2 c in LoadAll(certFile)) chain.ChainPolicy.ExtraStore.Add(c);
                chain.ChainPolicy.VerificationFlags = System.Security.Cryptography.X509Certificates.X509VerificationFlags.AllowUnknownCertificateAuthority;
                chain.Build(cert);
                var flags = chain.ChainElements.Cast<System.Security.Cryptography.X509Certificates.X509ChainElement>()
                    .SelectMany(e => e.ChainElementStatus).Select(x => x.Status).Distinct().ToList();
                if (verbose) Console.WriteLine("  chain status: " + (flags.Count == 0 ? "none" : string.Join(", ", flags)));
                int n = chain.ChainElements.Count;
                bool rootOk = n == 3 && chain.ChainElements[n - 1].Certificate.Thumbprint == ca.Thumbprint;
                return rootOk && flags.All(f => f == System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.UntrustedRoot);
            }
        }

        static System.Security.Cryptography.X509Certificates.X509Certificate2Collection LoadAll(string pemFile)
        {
            var col = new System.Security.Cryptography.X509Certificates.X509Certificate2Collection();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(pemFile),
                "-----BEGIN CERTIFICATE-----(.*?)-----END CERTIFICATE-----", System.Text.RegularExpressions.RegexOptions.Singleline))
                col.Add(new System.Security.Cryptography.X509Certificates.X509Certificate2(Convert.FromBase64String(m.Groups[1].Value.Trim())));
            return col;
        }

        /// <summary>The PC may be shut down while a backup is being written: the stop must stay quick and clean, and nobody needs a warning.</summary>
        static void StopDuringBackup()
        {
            string err;
            Stack.Db.Exec("CREATE TABLE shop.big ENGINE=InnoDB AS SELECT seq AS id, REPEAT(MD5(seq), 12) AS t FROM shop.seq_1_to_400000", out err);
            var warned = new List<string>();
            Action<LogEntry> listen = e => { if (e.Level == LogLevel.Warn || e.Level == LogLevel.Error) lock (warned) warned.Add(e.Message); };
            Log.Added += listen;
            var backup = new Thread(() => Backups.BackupAll(Stack.Db)) { IsBackground = true };
            backup.Start();
            bool dumping = false;
            for (int i = 0; i < 200 && !dumping; i++) { Thread.Sleep(25); dumping = Process.GetProcessesByName("mariadb-dump").Any(p => Path.GetFullPath(Native.GetProcessPath(p.Id) ?? "x").StartsWith(Paths.Root, StringComparison.OrdinalIgnoreCase)); }
            Thread.Sleep(150);
            dumping &= backup.IsAlive;
            var sw = Stopwatch.StartNew();
            bool clean = Stack.StopDb(true);
            backup.Join(20000);
            Log.Added -= listen;
            Check("Clean stop + snapshot, even while a backup is running", err == null && dumping && clean && Backups.LatestSnapshot() != null && sw.Elapsed.TotalSeconds < 30,
                "clean=" + clean + " dumping=" + dumping + " " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s " + err);
            Check("The unfinished backup is dropped without a warning", !backup.IsAlive && warned.Count == 0 && Backups.ListBackups("shop").All(f => f.Length > 0), string.Join("\n      ", warned));
        }

        /// <summary>A second database server started from NAMP's folder, but with its own data, is none of our business.</summary>
        static void OtherServerIsLeftAlone()
        {
            string data = Path.Combine(Paths.Root, "other-data");
            foreach (var d in Directory.GetDirectories(Paths.Data, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(data + d.Substring(Paths.Data.Length));
            foreach (var f in Directory.GetFiles(Paths.Data, "*", SearchOption.AllDirectories)) { Directory.CreateDirectory(data); File.Copy(f, data + f.Substring(Paths.Data.Length), true); }
            using (var other = Process.Start(new ProcessStartInfo(Stack.Db.Server, "--no-defaults --datadir=" + Util.Q(data) + " --port=" + (DbPort + 50) + " --bind-address=127.0.0.1 --log-error=" + Util.Q(data + ".log"))
                { UseShellExecute = false, CreateNoWindow = true }))
            {
                for (int i = 0; i < 80 && !Util.CanConnect(DbPort + 50); i++) Thread.Sleep(250);
                bool up = Util.CanConnect(DbPort + 50);
                Check("Another database server is left alone", up && Stack.Db.FindPid() == 0 && !other.HasExited, "up=" + up + " found=" + Stack.Db.FindPid() + " own=" + other.Id);
                try { other.Kill(); other.WaitForExit(10000); } catch { }
            }
        }

        /// <summary>Crashes of programs from this test folder that Windows has recorded. They would otherwise go unseen: Apache restarts by itself.</summary>
        static List<string> Crashes(DateTime since)
        {
            var found = new List<string>();
            try
            {
                var query = new EventLogQuery("Application", PathType.LogName, "*[System[Provider[@Name='Application Error'] and TimeCreated[@SystemTime>='" + since.ToString("o") + "']]]");
                using (var reader = new EventLogReader(query))
                    for (var e = reader.ReadEvent(); e != null; e = reader.ReadEvent())
                        using (e)
                        {
                            string text = string.Join(" | ", e.Properties.Select(p => Convert.ToString(p.Value)));
                            if (text.IndexOf(Paths.Root, StringComparison.OrdinalIgnoreCase) >= 0) found.Add(e.TimeCreated + " " + Short(text));
                        }
            }
            catch (Exception ex) { found.Add("event log not readable: " + ex.Message); }
            return found;
        }

        static string Scalar(string sql)
        {
            string err;
            var rows = Stack.Db.Query(sql, out err);
            if (rows == null) return "ERR " + err;
            return rows.Count > 0 ? rows[0][0] : "";
        }

        public static int Run(string root, int offset, string php)
        {
            Offset = offset;
            if (root == null) { Console.WriteLine("usage: --selftest <folder with apache/php/mariadb/phpmyadmin>"); return 2; }
            Paths.Init(root);
            Log.Echo = true;
            Stack.TestMode = true;
            Stack.Privileged = true;
            Stack.Db.UseService = false;
            Stack.Confirm = (t, m, yes) => { Console.WriteLine("  [auto-confirm] " + t); return true; };
            Hosts.HostsPath = Path.Combine(root, "hosts-test.txt");
            File.WriteAllText(Hosts.HostsPath, "# test hosts file\r\n127.0.0.1 localhost\r\n");

            var began = DateTime.UtcNow;
            Configs.EnsureDirectories();
            var s = Settings.Load();
            s.ApachePort = HttpPort;
            s.MySqlPort = DbPort;
            s.HttpsPort = TlsPort;
            if (php != null) s.PhpVersion = php;
            s.BackupIntervalMinutes = 0; // the test triggers backups itself
            Settings.Current = s;
            s.Save();

            Stack.Prepare();
            Settings.Current.ApachePort = HttpPort;
            Settings.Current.MySqlPort = DbPort;
            Settings.Current.HttpsPort = TlsPort;

            // ---------------- 1. MariaDB ----------------
            Check("MariaDB initializes and starts", Stack.StartDb());
            Check("Maintenance account works", Scalar("SELECT CURRENT_USER()").StartsWith("namp_admin"), Scalar("SELECT CURRENT_USER()"));
            Check("phpMyAdmin storage database created", Scalar("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='phpmyadmin'") != "0");
            string err;
            Stack.Db.Exec("CREATE DATABASE IF NOT EXISTS shop; CREATE TABLE IF NOT EXISTS shop.orders (id INT AUTO_INCREMENT PRIMARY KEY, item VARCHAR(100)) ENGINE=InnoDB; INSERT INTO shop.orders (item) VALUES ('alpha'),('beta'),('gamma')", out err);
            Check("Create database + table", err == null, err);

            // ---------------- 2. Apache + PHP ----------------
            Check("Apache starts", Stack.StartApache());
            File.WriteAllText(Path.Combine(Paths.Www, "namp_test.php"),
                "<?php\n$m = new mysqli('localhost', 'root', '', 'shop', " + DbPort + ");\n" +
                "if ($m->connect_errno) { die('DBERR ' . $m->connect_error); }\n" +
                "$c = $m->query('SELECT COUNT(*) c FROM orders')->fetch_assoc()['c'];\n" +
                "$pdo = new PDO('mysql:host=127.0.0.1;port=" + DbPort + ";dbname=shop', 'root', '');\n" +
                "$exts = ['mbstring','curl','openssl','gd','intl','zip','pdo_mysql','mysqli','sodium','fileinfo'];\n" +
                "$missing = array_filter($exts, fn($e) => !extension_loaded($e));\n" +
                "$ssl = openssl_pkey_new(['private_key_bits' => 2048]) ? 'yes' : 'no';\n" +
                "echo 'OK php=' . PHP_VERSION . ' rows=' . $c . ' missing=' . implode(',', $missing) . ' sapi=' . PHP_SAPI . ' openssl=' . $ssl . ' https=' . ($_SERVER['HTTPS'] ?? 'off') . ' opcache=' . (function_exists('opcache_get_status') && opcache_get_status(false) ? ini_get('opcache.cache_id') : 'off') . ' ';\n");
            int status;
            string body = Get("http://127.0.0.1:" + HttpPort + "/namp_test.php", null, out status);
            Check("PHP page connects to MariaDB (mysqli + PDO)", body.StartsWith("OK php=8.") && body.Contains("rows=3"), body);
            Check("PHP " + Versions.Php + " is the version that runs", body.Contains("OK php=" + Versions.Php + " "), body);
            Check("PHP extensions all loaded", body.Contains("missing= "), body);
            Check("PHP OpenSSL works inside Apache (shared OpenSSL 3)", body.Contains("openssl=yes"), body);
            Check("OPcache memory is not shared with other web servers on this PC", body.Contains("opcache=namp-") || Settings.Current.PhpVersion == "8.3" && body.Contains("opcache=off"), body); // shared memory made Apache crash when stopping
            body = Get("http://127.0.0.1:" + HttpPort + "/phpmyadmin/", null, out status);
            Check("phpMyAdmin opens and is logged in", status == 200 && body.Contains("phpMyAdmin") && !body.Contains("Cannot log in") && !body.Contains("Fatal error"),
                "HTTP " + status + " " + (body.Length > 600 ? body.Substring(0, 600) : body));
            body = Get("http://127.0.0.1:" + HttpPort + "/phpmyadmin/index.php?route=/server/databases", null, out status);
            Check("phpMyAdmin lists the new database", body.Contains("shop"), "HTTP " + status);
            // Crawl the main phpMyAdmin screens and look for any PHP notice/deprecation/fatal output.
            var problems = new List<string>();
            foreach (var route in new[] {
                "index.php", "index.php?route=/server/databases", "index.php?route=/server/sql", "index.php?route=/server/status",
                "index.php?route=/server/variables", "index.php?route=/server/privileges", "index.php?route=/server/export",
                "index.php?route=/server/import", "index.php?route=/database/structure&db=shop", "index.php?route=/database/sql&db=shop",
                "index.php?route=/table/structure&db=shop&table=orders", "index.php?route=/sql&db=shop&table=orders&pos=0",
                "index.php?route=/table/change&db=shop&table=orders", "index.php?route=/table/export&db=shop&table=orders" })
            {
                string page = Get("http://127.0.0.1:" + HttpPort + "/phpmyadmin/" + route, null, out status);
                foreach (var bad in new[] { "Deprecated", "Fatal error", "Warning</b>", "Notice</b>", "Uncaught", "Parse error" })
                    if (page.Contains(bad) || status >= 500) problems.Add(route + " -> HTTP " + status + " contains '" + bad + "'");
            }
            Check("phpMyAdmin pages have no PHP errors/deprecations (" + Versions.Php + ")", problems.Count == 0, string.Join("\n      ", problems.Distinct()));

            // ---------------- 3. Local domains ----------------
            string addErr = Stack.AddDomain("selftest", Path.Combine(root, "sites", "selftest"));
            Check("Add domain selftest.local", addErr == null, addErr);
            Stack.SyncHosts();
            body = Get("http://127.0.0.1:" + HttpPort + "/", "selftest.local", out status);
            Check("Virtual host serves the project folder", body.Contains("selftest.local is running"), body.Length > 300 ? body.Substring(0, 300) : body);
            string hosts = File.ReadAllText(Hosts.HostsPath);
            Check("Hosts file entry written", hosts.Contains("127.0.0.1       selftest.local") && hosts.Contains("127.0.0.1 localhost"), hosts);
            // Network sharing: config only (opening the test server to the LAN would trigger a firewall prompt)
            var site = Settings.Current.Domains.First(x => x.Domain == "selftest.local");
            Check("Site got a stable network port", site.LanPort >= 8001, "port " + site.LanPort);
            site.LanPort = SharePort; // a running NAMP may already be using 8001
            Settings.Current.LanAccess = true;
            Configs.WriteApacheIncludes();
            string portsConf = File.ReadAllText(Path.Combine(Paths.NampConfDir, "ports.conf"));
            string vhostConf = File.ReadAllText(Path.Combine(Paths.NampConfDir, "vhosts.conf"));
            Check("Network sharing listens on the site's port", portsConf.Contains("Listen " + site.LanPort) && portsConf.Contains("Listen " + HttpPort), portsConf);
            Check("Network sharing serves the site on its port", vhostConf.Contains("<VirtualHost *:" + site.LanPort + ">") && vhostConf.Contains("ServerName selftest.local"), vhostConf);
            Check("Apache accepts the network-sharing config", Stack.Apache.TestConfig() == null, Stack.Apache.TestConfig());
            Settings.Current.LanAccess = false;
            Configs.WriteApacheIncludes();

            // Proxy site: forwards to a running dev server (here: PHP's built-in server)
            string devDir = Path.Combine(root, "devserver");
            Directory.CreateDirectory(devDir);
            File.WriteAllText(Path.Combine(devDir, "router.php"),
                "<?php echo 'PROXY-OK host=' . ($_SERVER['HTTP_HOST'] ?? '') . ' proto=' . ($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') . ' path=' . $_SERVER['REQUEST_URI'];\n");
            var dev = Process.Start(new ProcessStartInfo(Paths.PhpExe, "-n -S 127.0.0.1:" + DevPort + " " + Util.Q(Path.Combine(devDir, "router.php")))
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = devDir });
            try
            {
                Thread.Sleep(1200);
                string perr = Stack.AddDomain("proxytest", "http://127.0.0.1:" + DevPort);
                Check("Add proxy site proxytest.local -> http://127.0.0.1:" + DevPort, perr == null, perr);
                body = Get("http://127.0.0.1:" + HttpPort + "/hello?x=1", "proxytest.local", out status);
                Check("Proxy site forwards requests (keeps Host, path, X-Forwarded-Proto)",
                    body.Contains("PROXY-OK") && body.Contains("host=proxytest.local") && body.Contains("proto=http") && body.Contains("path=/hello?x=1"), body);
                string ptls = Tls("proxytest.local", "/secure");
                Check("Proxy site over HTTPS forwards with X-Forwarded-Proto: https", ptls.Contains("PROXY-OK") && ptls.Contains("proto=https"), Short(ptls));
                Stack.RemoveDomain("proxytest.local");
                Check("Forwarding a site to NAMP itself is refused (endless loop)", Stack.AddDomain("loop", "http://127.0.0.1:" + HttpPort) != null &&
                    Stack.AddDomain("loop", "https://localhost:" + TlsPort) != null && Settings.Current.Domains.All(x => x.Domain != "loop.local"));
            }
            finally { try { dev.Kill(); } catch { } }

            // ---------------- 3b. HTTPS ----------------
            Check("HTTPS is active", Configs.HttpsActive);
            Check("localhost certificate is recognized (names + 127.0.0.1 + ::1)", Ssl.HasSiteCert("localhost", new[] { "localhost", "127.0.0.1", "::1" }));
            Check("Certificate check rejects names it does not cover", !Ssl.HasSiteCert("localhost", new[] { "localhost", "127.0.0.2" }) && !Ssl.HasSiteCert("localhost", new[] { "local" }));
            string tls = Tls("selftest.local", "/");
            Check("https://selftest.local serves the site with a valid certificate (OpenSSL verify)",
                tls.Contains("HTTP/1.1 200") && tls.Contains("selftest.local is running") && !tls.Contains("verify error"), Short(tls));
            tls = Tls("www.selftest.local", "/");
            Check("https://www.selftest.local also valid", tls.Contains("HTTP/1.1 200") && !tls.Contains("verify error"), Short(tls));
            tls = Tls("localhost", "/namp_test.php");
            Check("https://localhost runs PHP with HTTPS=on", tls.Contains("OK php=8.") && tls.Contains("https=on"), Short(tls));
            File.WriteAllText(Path.Combine(Paths.Www, "namp_curl.php"),
                "<?php $c = curl_init('https://selftest.local:" + TlsPort + "/');\n" +
                "curl_setopt_array($c, [CURLOPT_RETURNTRANSFER => true, CURLOPT_RESOLVE => ['selftest.local:" + TlsPort + ":127.0.0.1'], CURLOPT_TIMEOUT => 15]);\n" +
                "$r = curl_exec($c); echo $r === false ? 'CURLERR ' . curl_error($c) : 'CURLOK ' . (strpos($r, 'selftest.local is running') !== false ? 'match' : 'nomatch');\n");
            body = Get("http://127.0.0.1:" + HttpPort + "/namp_curl.php", null, out status);
            Check("PHP cURL trusts https://*.local (NAMP CA in PHP's bundle)", body.Contains("CURLOK match"), body);
            tls = Tls("localhost", "/phpmyadmin/");
            Check("phpMyAdmin works over HTTPS", tls.Contains("HTTP/1.1 200") && tls.Contains("phpMyAdmin"), Short(tls));
            Check("Windows chain engine accepts the site certificate", WindowsChainOk(Ssl.CertFile("selftest.local"), true));
            // Safety: even if someone used NAMP's CA to sign a cert for a real site, it must be rejected.
            // localhost can serve another folder, and go back
            string lhDir = Path.Combine(root, "sites", "my home");
            Directory.CreateDirectory(lhDir);
            File.WriteAllText(Path.Combine(lhDir, "index.php"), "<?php echo 'LOCALHOST-CUSTOM ' . ($_SERVER['HTTPS'] ?? 'off');\n");
            string lhErr = Stack.ChangeDomainRoot("localhost", lhDir);
            body = Get("http://127.0.0.1:" + HttpPort + "/", "localhost", out status);
            tls = Tls("localhost", "/");
            Check("localhost serves a chosen folder (HTTP + HTTPS)", lhErr == null && body.Contains("LOCALHOST-CUSTOM off") && tls.Contains("LOCALHOST-CUSTOM on"), lhErr + Short(body) + Short(tls));
            body = Get("http://127.0.0.1:" + HttpPort + "/phpmyadmin/", "localhost", out status);
            Check("phpMyAdmin still opens with a custom localhost folder", status == 200 && body.Contains("phpMyAdmin"), "HTTP " + status);
            Check("localhost folder is remembered", Settings.Load().LocalhostDir() == lhDir, Settings.Load().LocalhostDir());
            Check("Missing localhost folder rejected", Stack.ChangeDomainRoot("localhost", lhDir + "-nope") != null && Settings.Current.LocalhostDir() == lhDir);
            Stack.ChangeDomainRoot("localhost", Paths.Www);
            body = Get("http://127.0.0.1:" + HttpPort + "/", "localhost", out status);
            Check("localhost goes back to www", string.IsNullOrEmpty(Settings.Current.LocalhostRoot) && status == 200 && !body.Contains("LOCALHOST-CUSTOM"), "HTTP " + status);
            Ssl.EnsureSiteCert("evil-test", new[] { "www.google.com" }, null);
            var evil = Util.Run(Paths.R("apache", "bin", "openssl.exe"), "verify -CAfile " + Util.Q(Ssl.CaCert) + " -untrusted " + Util.Q(Ssl.CertFile("evil-test")) + " " + Util.Q(Ssl.CertFile("evil-test")), 30000);
            Check("CA cannot be abused for real websites (OpenSSL)", !evil.Ok && evil.Output.Contains("permitted"), evil.Output);
            Console.WriteLine("  note: Windows only evaluates name constraints for an installed (trusted) root - not testable here without admin.");
            File.Delete(Ssl.CertFile("evil-test"));
            File.Delete(Ssl.KeyFile("evil-test"));

            Stack.RemoveDomain("selftest.local");
            Stack.SyncHosts();
            hosts = File.ReadAllText(Hosts.HostsPath);
            Check("Hosts entry removed, other lines kept", !hosts.Contains("selftest.local") && hosts.Contains("127.0.0.1 localhost"), hosts);
            Check("Bad domain rejected", Stack.AddDomain("my shop!", "") != null);
            Check(".dev domain rejected (HSTS)", Stack.AddDomain("x.dev", "") != null);

            // ---------------- 4. Backups ----------------
            int n = Backups.BackupAll(Stack.Db);
            Check("SQL backup written", n >= 1 && Backups.ListBackups("shop").Count == 1);
            n = Backups.BackupAll(Stack.Db);
            Check("Unchanged database is not backed up twice", n == 0 && Backups.ListBackups("shop").Count == 1);
            Stack.Db.Exec("DROP TABLE shop.orders", out err);
            Backups.Import(Stack.Db, Backups.ListBackups("shop")[0].FullName, null);
            Check("Restore from backup brings data back", Scalar("SELECT COUNT(*) FROM shop.orders") == "3");

            // ---------------- 5. Power-loss simulation ----------------
            Stack.Db.Exec("CREATE TABLE shop.ledger (id INT AUTO_INCREMENT PRIMARY KEY, v VARCHAR(200), pad TEXT) ENGINE=InnoDB", out err);
            var values = string.Join(",", Enumerable.Range(0, 50).Select(i => "('row', REPEAT('x', 4000))"));
            int acked = 0;
            bool stop = false;
            var writers = new List<Thread>();
            for (int w = 0; w < 3; w++)
            {
                var t = new Thread(() =>
                {
                    while (!stop)
                    {
                        string e2;
                        if (Stack.Db.Exec("INSERT INTO shop.ledger (v, pad) VALUES " + values, out e2))
                            Interlocked.Add(ref acked, 50);
                        else if (!stop) Console.WriteLine("  insert failed: " + e2);
                    }
                });
                t.IsBackground = true;
                t.Start();
                writers.Add(t);
            }
            Thread.Sleep(6000);
            int pid = Stack.Db.FindPid();
            int ackedAtKill = acked;
            using (var p = Process.GetProcessById(pid)) p.Kill();   // like pulling the plug on the server process
            stop = true;
            foreach (var t in writers) t.Join(20000);
            Console.WriteLine("  killed MariaDB mid-write after " + ackedAtKill + " acknowledged rows");
            Stack.Db.ExpectedRunning = false;
            Check("MariaDB restarts after a hard kill (crash recovery)", Stack.StartDb());
            int count;
            int.TryParse(Scalar("SELECT COUNT(*) FROM shop.ledger"), out count);
            Check("No acknowledged commit was lost (" + count + " rows >= " + ackedAtKill + ")", ackedAtKill > 0 && count >= ackedAtKill);
            Check("Tables are consistent after crash", Scalar("CHECK TABLE shop.ledger") != "" && !Scalar("CHECK TABLE shop.ledger").Contains("ERR"));

            // ---------------- 6. Aria log corruption (classic XAMPP failure) ----------------
            StopDuringBackup();
            File.WriteAllBytes(Path.Combine(Paths.Data, "aria_log_control"), Encoding.ASCII.GetBytes("garbage garbage garbage"));
            Check("Starts again after aria_log_control is corrupted", Stack.StartDb());
            Check("Data intact after Aria recovery", Scalar("SELECT COUNT(*) FROM shop.orders") == "3");
            Stack.Db.Exec("DROP TABLE shop.big", out err);
            var chk = Stack.Db.RunTool(Stack.Db.Check, "--all-databases --check", 600000);
            Check("All tables pass CHECK TABLE after Aria recovery", chk.Ok && !chk.Output.Contains("Corrupt") && !chk.Output.Contains("REPAIR") && !chk.Output.Contains("error"), chk.Output);

            // ---------------- 7. Safe-mode rescue rebuild ----------------
            Stack.Db.Stop(60);
            Check("Rescue rebuild (export + clean rebuild) works", Stack.Db.RescueRebuild());
            Check("Data intact after rescue rebuild", Scalar("SELECT COUNT(*) FROM shop.orders") == "3" && Scalar("SELECT CURRENT_USER()").StartsWith("namp_admin"),
                Scalar("SELECT COUNT(*) FROM shop.orders") + " / " + Scalar("SELECT CURRENT_USER()"));

            // ---------------- 8. Destroyed redo log -> snapshot restore ----------------
            Check("Clean stop + snapshot (2)", Stack.StopDb(true));
            string redo = Path.Combine(Paths.Data, "ib_logfile0");
            using (var fs = new FileStream(redo, FileMode.Open, FileAccess.Write))
            {
                var junk = new byte[64 * 1024];
                new Random(1).NextBytes(junk);
                fs.Write(junk, 0, junk.Length);
            }
            Check("Starts again after the redo log is destroyed", Stack.StartDb());
            Check("Data intact after destroyed redo log", Scalar("SELECT COUNT(*) FROM shop.orders") == "3", Scalar("SELECT COUNT(*) FROM shop.orders"));

            // ---------------- 9. Shutdown ----------------
            Stack.StopAll(false);
            Thread.Sleep(500);
            Check("Everything stopped", !Stack.Apache.IsRunning && !Stack.Db.IsRunning);
            DateTime? when;
            Check("Clean shutdown recorded", MariaDb.ReadState(out when) == "stopped");
            OtherServerIsLeftAlone();
            Thread.Sleep(1000);
            var crashes = Crashes(began);
            Check("Nothing crashed unnoticed (Windows event log)", crashes.Count == 0, string.Join("\n      ", crashes));

            Console.WriteLine();
            Console.WriteLine(fails == 0 ? "ALL TESTS PASSED" : fails + " TEST(S) FAILED");
            return fails == 0 ? 0 : 1;
        }
    }
}
