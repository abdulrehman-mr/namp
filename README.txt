NAMP 1.0.1 - free local web server for Windows, by Lvato (https://lvato.com)
============================================================================

Apache 2.4.71 + PHP 8.5.14 / 8.6.1 / 8.3.38 + MariaDB 11.8.10 LTS + phpMyAdmin 5.2.3

START
  Double-click "NAMP" on the desktop. It runs as a normal user - no
  administrator prompt. The web server and database start automatically.
  Closing the window stops everything safely.

  If XAMPP is running, stop its Apache/MySQL first (ports 80, 443 and 3306),
  or change NAMP's ports in Settings.

ADDRESSES
  Websites:     http://localhost  and  https://localhost   -> C:\NAMP\www
  phpMyAdmin:   https://localhost/phpmyadmin/
  phpinfo():    https://localhost/namp/phpinfo.php

  PHP database connection:
     host 127.0.0.1 (or localhost), port 3306, user root, empty password

SITES (.local domains with HTTPS)
  Sites page -> type "myshop" (becomes myshop.local), pick the project folder
  (or leave it empty to get C:\NAMP\www\myshop) -> Add site.
  Open https://myshop.local - the certificate is trusted automatically.

  Laravel project: pick the project folder, NAMP serves its "public" folder.
  Dev server:      type its address (http://127.0.0.1:8780) instead of a folder
                   and the site forwards to it.

  "Manage" next to a site changes its folder, copies its address, opens its
  folder or logs, or removes it. The folder of localhost is changed there too.

  Allowed endings: .local .test .localhost .lan .internal .home.arpa
  (real internet endings like .com are refused so you can't hide a real site).

PHONES AND OTHER COMPUTERS
  Settings -> "Open my sites on phones". Each site then gets its own address in
  your network, like http://192.168.1.20:8001, shown on the Sites page (HTTP
  only). Everyone in the same network can open them, so turn it on only in
  networks you trust.

PHP VERSION
  Settings -> PHP version: 8.5 (default), 8.6 (newest) or 8.3. Apache restarts with
  the chosen version. Each version has its own php.ini in C:\NAMP\php\<version>.

POWER-LOSS PROTECTION
  - Every COMMIT is flushed to disk before it is confirmed; the doublewrite
    buffer protects against half-written pages.
  - MariaDB runs as the Windows service "NAMP-MariaDB": Windows stops it
    cleanly at shutdown even if NAMP was closed or killed.
  - After a power cut NAMP repairs automatically when the database starts:
    log cleanup -> table repair -> safe-mode export + clean rebuild ->
    last-good copy -> SQL backups. Damaged files are moved to
    C:\NAMP\backups\quarantine, never deleted.
  - A last-good copy of the database files is saved every time MariaDB stops
    cleanly, and every database is backed up as SQL every hour (unchanged
    ones are skipped, 10 versions kept). Change this in Settings; "Back up"
    and "Restore" are on the Databases page.

HOW IT WORKS WITHOUT ADMIN RIGHTS
  The installer sets up two Windows services once:
  - NAMP-MariaDB  the database (runs under its own low-privilege account)
  - NAMP-Helper   keeps the hosts file and the HTTPS certificates up to date
                  for your local sites. It only ever accepts local names.
  NAMP's HTTPS certificate authority can only issue certificates for local
  names; the key of its root certificate is destroyed right after setup.
  Program folders are read-only for normal users; www, data, logs, backups
  and config are writable.

FOLDERS
  C:\NAMP\www                       default website
  C:\NAMP\data\mariadb              database files
  C:\NAMP\backups                   snapshots, SQL backups, quarantine
  C:\NAMP\logs                      Apache / MariaDB / PHP / per-site logs
  C:\NAMP\php\8.5\php.ini           PHP 8.5 settings
  C:\NAMP\apache\conf\httpd.conf    Apache settings
  C:\NAMP\config\service\my-custom.ini   your MariaDB settings
                                    (edit as administrator - the database
                                    service reads it)

UNINSTALL
  Windows Settings -> Apps -> NAMP. The services, the HTTPS certificate and the
  hosts entries are removed; your websites, databases and backups in C:\NAMP
  are kept.

THIRD-PARTY SOFTWARE
  NAMP bundles software from these projects. Their license files remain in the
  installed component folders and continue to govern those components:

  - Apache HTTP Server 2.4.71 — Apache License 2.0
    Source: https://httpd.apache.org/download.cgi
  - PHP 8.6.1, 8.5.14 and 8.3.38 — PHP License
    Source: https://www.php.net/downloads.php
  - MariaDB 11.8.10 LTS — GNU GPL v2
    Source: https://github.com/MariaDB/server
  - phpMyAdmin 5.2.3 — GNU GPL v2
    Source: https://www.phpmyadmin.net/downloads/

PROJECT
  Source code and releases: https://github.com/abdulrehman-mr/namp
