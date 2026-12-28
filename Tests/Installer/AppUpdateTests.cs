using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// REQ-041 isolated prototype tests. Synthetic files, a private temporary
// directory, an in-memory trusted key map and a fake registration callback
// only. No network, no real registry, no installed copies, no user data.
internal static partial class Setup {
    internal static class AppUpdateTests {
        static int passed;
        static string root = "", fixtureDir = "", target = "", desktop = "", startup = "";
        static RSACryptoServiceProvider keyA, keyB;
        static Dictionary<string, RSAParameters> trusted;
        static string engineDigest = "";
        static int registered;
        static readonly DateTime Now = new DateTime(2026, 12, 29, 8, 0, 0, DateTimeKind.Utc);
        const string Stable = "stable";

        static void Check(bool ok, string name) {
            if (!ok) throw new Exception("App update test failed: " + name);
            Console.WriteLine("PASS " + name);
            passed++;
        }

        static void Signal(Action action, string expected, string name) {
            try { action(); }
            catch (InvalidDataException ex) {
                if (ex.Message.IndexOf(expected, StringComparison.Ordinal) < 0)
                    throw new Exception("Wrong rejection [" + name + "]: " + ex.Message);
                Check(true, name);
                return;
            } catch (IOException ex) {
                if (ex.Message.IndexOf(expected, StringComparison.Ordinal) < 0)
                    throw new Exception("Wrong rejection [" + name + "]: " + ex.Message);
                Check(true, name);
                return;
            }
            throw new Exception("Expected rejection: " + name);
        }

        static void Refresh() { registered = (int)ReadReleaseState(Path.Combine(Target, ReleaseStateFile)).Sequence; }

        static string AppContent(string name, string version) { return name + "@" + version; }

        static string StageInstall(string dir, string version) {
            string stage = Path.Combine(dir, ".miku-setup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(stage, @"qb\translations"));
            foreach (string name in Files) {
                string path = Path.Combine(stage, name);
                if (name == "qb/qbittorrent.exe") File.Copy(Path.Combine(fixtureDir, "Fixture.dll"), path);
                else File.WriteAllText(path, AppContent(name, version));
            }
            return stage;
        }

        static void NewInstall(string name, string version, long sequence, bool desktopLink, bool startupLink) {
            string dir = Path.Combine(root, name);
            target = Path.Combine(dir, "App");
            desktop = Path.Combine(dir, "Desktop");
            startup = Path.Combine(dir, "Startup");
            Directory.CreateDirectory(desktop);
            Directory.CreateDirectory(startup);
            Target = target;
            AnimeTarget = null;
            string stage = StageInstall(dir, version);
            Commit(stage, desktopLink ? desktop : null, startupLink ? startup : null, delegate(Stack<Action> undo) { });
            CleanStage(dir, stage);
            WriteReleaseState(Path.Combine(target, ReleaseStateFile),
                new ReleaseState { Version = version, Sequence = sequence, Channel = Stable });
            engineDigest = Hash(Path.Combine(target, @"qb\qbittorrent.exe"));
            registered = (int)sequence;
            File.WriteAllText(Path.Combine(target, "state.json"), "{\"subscriptions\":1}");
            File.WriteAllText(Path.Combine(target, "library.path"), Path.Combine(dir, "Anime"));
            Directory.CreateDirectory(Path.Combine(dir, "Anime"));
            File.WriteAllText(Path.Combine(dir, "Anime", "ep01.mkv"), "media");
            Directory.CreateDirectory(Path.Combine(target, @"qb\profile"));
            File.WriteAllText(Path.Combine(target, @"qb\profile\qBittorrent.ini"), "progress=1");
        }

        static string BuildPackage(string name, string version, long sequence, string minVersion,
            string keyId, RSACryptoServiceProvider signer, Dictionary<string, string> overrides,
            string engineLine, string omitKey, string extraLine) {
            string pkg = Path.Combine(root, name);
            Directory.CreateDirectory(pkg);
            var fields = new Dictionary<string, string>(StringComparer.Ordinal) {
                { "product", "MikuBangumi" }, { "channel", Stable }, { "platform", "win-x64" },
                { "version", version }, { "sequence", sequence.ToString(CultureInfo.InvariantCulture) },
                { "min_version", minVersion }, { "issued", "2026-12-20T00:00:00Z" },
                { "expires", "2027-12-20T00:00:00Z" }, { "key", keyId }
            };
            if (overrides != null) foreach (var item in overrides) fields[item.Key] = item.Value;
            if (engineLine == null) engineLine = "qb/qbittorrent.exe|5.3.1|" + engineDigest;
            var sb = new StringBuilder();
            sb.Append("miku-app-update-v1\n");
            foreach (string key in new[] { "product", "channel", "platform", "version", "sequence", "min_version", "issued", "expires", "key" }) {
                if (omitKey == key) continue;
                string value;
                if (fields.TryGetValue(key, out value)) sb.Append(key).Append('=').Append(value).Append('\n');
            }
            if (omitKey != "engine") sb.Append("engine=").Append(engineLine).Append('\n');
            foreach (string file in AppOnlyFiles) {
                byte[] bytes = new UTF8Encoding(false).GetBytes(AppContent(file, version));
                File.WriteAllBytes(Path.Combine(pkg, file), bytes);
                string digest;
                using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                sb.Append("app_file=").Append(file).Append('|').Append(bytes.Length).Append('|').Append(digest).Append('\n');
            }
            if (extraLine != null) sb.Append(extraLine).Append('\n');
            string payload = sb.ToString();
            byte[] payloadBytes = new UTF8Encoding(false).GetBytes(payload);
            byte[] sig = signer.SignData(payloadBytes, "SHA256");
            string manifest = payload + "signature=" + Convert.ToBase64String(sig) + "\n";
            File.WriteAllBytes(Path.Combine(pkg, UpdateManifest), new UTF8Encoding(false).GetBytes(manifest));
            return pkg;
        }

        static string Pkg(string name, string version, long sequence) {
            return BuildPackage(name, version, sequence, "0.4.12", "release-a", keyA, null, null, null, null);
        }

        static string Apply(string pkg, bool allowRetryFailed) {
            return ApplyAppUpdate(pkg, trusted, desktop, startup, Refresh, Now, allowRetryFailed);
        }

        static Dictionary<string, string> SnapshotApp() {
            var data = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in AppOnlyFiles) data[name] = Hash(Path.Combine(Target, name));
            return data;
        }

        static void SameApp(Dictionary<string, string> before, string label) {
            foreach (string name in AppOnlyFiles)
                if (Hash(Path.Combine(Target, name)) != before[name]) throw new Exception("File changed unexpectedly: " + name);
            Check(true, label);
        }

        static string ReadApp(string name) { return File.ReadAllText(Path.Combine(Target, name)); }

        internal static void Run(string rootDir) {
            root = Path.Combine(rootDir, "AppUpdate");
            Directory.CreateDirectory(root);
            fixtureDir = rootDir;
            keyA = new RSACryptoServiceProvider(2048);
            keyA.PersistKeyInCsp = false;
            keyB = new RSACryptoServiceProvider(2048);
            keyB.PersistKeyInCsp = false;
            trusted = new Dictionary<string, RSAParameters>(StringComparer.Ordinal);
            trusted["release-a"] = keyA.ExportParameters(false);
            trusted["release-b"] = keyB.ExportParameters(false);
            try {
                HappyPathAndConfirm();
                RollbackAndRetryPolicy();
                ManifestRejections();
                ExtraManifestRejections();
                PackageAndInstallRejections();
                ShortcutBoundary();
                MidApplyFailure();
                PostReplaceHookFailure();
                RegistrationFailure();
                IncompleteUndoKeepsBackup();
                CleanupRegistrationFailure();
                BackupLossAndConfirmTamper();
                Console.WriteLine("App update prototype tests: " + passed + " passed");
            } finally {
                if (keyA != null) keyA.Dispose();
                if (keyB != null) keyB.Dispose();
            }
        }

        static void HappyPathAndConfirm() {
            NewInstall("happy", "0.4.12", 40, true, true);
            string qbPath = Path.Combine(target, @"qb\qbittorrent.exe");
            string qbProfile = Path.Combine(target, @"qb\profile\qBittorrent.ini");
            string statePath = Path.Combine(target, "state.json");
            string libraryPath = Path.Combine(target, "library.path");
            string mediaPath = Path.Combine(root, "happy", "Anime", "ep01.mkv");
            string qbHash = Hash(qbPath), qbProfileHash = Hash(qbProfile), stateHash = Hash(statePath),
                libraryHash = Hash(libraryPath), mediaHash = Hash(mediaPath);
            string deskHash = Hash(Path.Combine(desktop, Product + ".lnk"));
            string loginHash = Hash(Path.Combine(startup, Product + ".lnk"));
            var receiptBefore = File.ReadAllLines(Path.Combine(target, Receipt));
            var qbLines = new List<string>();
            foreach (string line in receiptBefore) if (line.EndsWith(" qb/qbittorrent.exe", StringComparison.Ordinal) ||
                line.EndsWith(" qb/qt.conf", StringComparison.Ordinal) || line.EndsWith(" qb/COPYING", StringComparison.Ordinal) ||
                line.EndsWith(" qb/SOURCE.txt", StringComparison.Ordinal) || line.EndsWith(" qb/translations/qtbase_zh_CN.qm", StringComparison.Ordinal))
                qbLines.Add(line);
            qbLines.Sort(StringComparer.Ordinal);
            Check(qbLines.Count == 5, "fixture receipt records five engine files");

            string p1 = Pkg("pkg-happy-1", "0.4.13", 41);
            string backup = Apply(p1, false);
            Check(backup != null && Directory.Exists(backup), "app-only update retains a rollback backup");
            Check(HasPendingAppUpdate(), "applied update is pending confirmation");
            var s1 = ReadReleaseState(Path.Combine(target, ReleaseStateFile));
            Check(s1.Version == "0.4.13" && s1.Sequence == 41 && s1.FailedSequence == 0, "release state advances to the target version");
            Check(registered == 41, "registration callback sees the target release");
            bool allNew = true;
            foreach (string name in AppOnlyFiles) if (ReadApp(name) != AppContent(name, "0.4.13")) allNew = false;
            Check(allNew, "all app-only files are replaced from the verified package");
            Check(Hash(qbPath) == qbHash && Hash(qbProfile) == qbProfileHash, "engine binary and engine profile stay byte-identical");
            Check(Hash(statePath) == stateHash && Hash(libraryPath) == libraryHash && Hash(mediaPath) == mediaHash,
                "subscriptions, library pointer and media stay byte-identical");
            Check(Hash(Path.Combine(desktop, Product + ".lnk")) == deskHash &&
                Hash(Path.Combine(startup, Product + ".lnk")) == loginHash, "desktop and startup links stay byte-identical");
            Check(MatchesShortcut(Path.Combine(desktop, Product + ".lnk"), false) &&
                MatchesShortcut(Path.Combine(startup, Product + ".lnk"), true), "links still target the updated app");
            var receiptAfter = File.ReadAllLines(Path.Combine(target, Receipt));
            var qbLinesAfter = new List<string>();
            foreach (string line in receiptAfter) if (line.IndexOf(" qb/", StringComparison.Ordinal) >= 0) qbLinesAfter.Add(line);
            qbLinesAfter.Sort(StringComparer.Ordinal);
            Check(String.Join("\n", qbLines.ToArray()) == String.Join("\n", qbLinesAfter.ToArray()),
                "engine receipt entries are unchanged");
            Check(File.Exists(Path.Combine(backup, "MikuBangumi.exe")) &&
                File.ReadAllText(Path.Combine(backup, "MikuBangumi.exe")) == AppContent("MikuBangumi.exe", "0.4.12"),
                "backup retains the previous exe for rollback");
            Check(ConfirmAppUpdate(), "confirm accepts the healthy update");
            Check(!HasPendingAppUpdate(), "confirm removes the pending journal");
            Check(!Directory.Exists(backup), "confirm releases the rollback backup");
            Check(!ConfirmAppUpdate(), "second confirm is a no-op");
            Check(ReadReleaseState(Path.Combine(target, ReleaseStateFile)).Sequence == 41, "confirmed release state stays at 41");

            string p2 = BuildPackage("pkg-happy-2", "0.4.14", 42, "0.4.12", "release-b", keyB, null, null, null, null);
            Check(Apply(p2, false) != null && ConfirmAppUpdate(), "a second update signed by a rotated trusted key succeeds");
            Check(ReadApp("MikuBangumi.exe") == AppContent("MikuBangumi.exe", "0.4.14") &&
                ReadReleaseState(Path.Combine(target, ReleaseStateFile)).Sequence == 42, "rotated-key update publishes 0.4.14");
            Check(Hash(qbPath) == qbHash && Hash(statePath) == stateHash && Hash(mediaPath) == mediaHash,
                "second update still preserves engine and user data");
        }

        static void RollbackAndRetryPolicy() {
            NewInstall("rollback", "0.4.12", 40, true, true);
            string qbHash = Hash(Path.Combine(target, @"qb\qbittorrent.exe"));
            string stateHash = Hash(Path.Combine(target, "state.json"));
            string qbProfileHash = Hash(Path.Combine(target, @"qb\profile\qBittorrent.ini"));
            string deskHash = Hash(Path.Combine(desktop, Product + ".lnk"));
            string p41 = Pkg("pkg-rollback-41", "0.4.13", 41);
            Check(Apply(p41, false) != null, "update applies before simulated first-run failure");
            Check(RollbackAppUpdate(Refresh), "rollback restores the previous release");
            bool allOld = true;
            foreach (string name in AppOnlyFiles) if (ReadApp(name) != AppContent(name, "0.4.12")) allOld = false;
            Check(allOld, "rollback restores every app-only file byte for byte");
            var restored = ReadReleaseState(Path.Combine(target, ReleaseStateFile));
            Check(restored.Version == "0.4.12" && restored.Sequence == 40 &&
                restored.FailedVersion == "0.4.13" && restored.FailedSequence == 41,
                "rollback restores release state and records the failed version");
            Check(registered == 40, "registration callback is refreshed to the restored release");
            Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "no pending journal or backup after rollback");
            Check(Hash(Path.Combine(target, @"qb\qbittorrent.exe")) == qbHash &&
                Hash(Path.Combine(target, "state.json")) == stateHash &&
                Hash(Path.Combine(target, @"qb\profile\qBittorrent.ini")) == qbProfileHash,
                "rollback keeps engine, user state and engine profile");
            Check(Hash(Path.Combine(desktop, Product + ".lnk")) == deskHash &&
                MatchesShortcut(Path.Combine(desktop, Product + ".lnk"), false), "rollback keeps the desktop link on the restored app");
            Check(!RollbackAppUpdate(Refresh), "second rollback is a no-op");

            Signal(delegate { Apply(p41, false); }, "暂停自动重试", "failed version is not auto-retried");
            Check(Apply(p41, true) != null, "explicit manual retry of the failed version is allowed");
            Check(RollbackAppUpdate(Refresh), "manual retry can be rolled back again");
            string p42 = Pkg("pkg-rollback-42", "0.4.14", 42);
            Check(Apply(p42, false) != null, "a newer release is still offered after a failure");
            Check(ConfirmAppUpdate(), "newer release confirms and clears the failed marker");
            Check(ReadReleaseState(Path.Combine(target, ReleaseStateFile)).FailedSequence == 0, "confirmed release clears the failed marker");
        }

        static void ManifestRejections() {
            NewInstall("policy", "0.4.12", 40, false, false);
            var original = SnapshotApp();
            string pkg;

            pkg = Pkg("pkg-bad-product", "0.4.13", 41);
            RewriteManifest(pkg, delegate(string text) {
                return text.Replace("product=MikuBangumi\n", "product=MikuBangumiX\n");
            });
            Signal(delegate { Apply(pkg, false); }, "签名无效", "tampered manifest payload is rejected");

            pkg = BuildPackage("pkg-wrong-signer", "0.4.13", 41, "0.4.12", "release-a", keyB, null, null, null, null);
            Signal(delegate { Apply(pkg, false); }, "签名无效", "signature by a different trusted key is rejected");

            pkg = BuildPackage("pkg-unknown-key", "0.4.13", 41, "0.4.12", "release-x", keyB, null, null, null, null);
            Signal(delegate { Apply(pkg, false); }, "不受信任", "unknown key id is rejected");

            pkg = BuildPackage("pkg-expired", "0.4.13", 41, "0.4.12", "release-a", keyA,
                new Dictionary<string, string> { { "expires", "2026-12-28T00:00:00Z" }, { "issued", "2026-12-01T00:00:00Z" } },
                null, null, null);
            Signal(delegate { Apply(pkg, false); }, "已过期", "expired manifest is rejected");

            pkg = BuildPackage("pkg-future", "0.4.13", 41, "0.4.12", "release-a", keyA,
                new Dictionary<string, string> { { "issued", "2026-12-30T00:00:00Z" }, { "expires", "2027-12-30T00:00:00Z" } },
                null, null, null);
            Signal(delegate { Apply(pkg, false); }, "尚未生效", "not-yet-valid manifest is rejected");

            string[][] negatives = new string[][] {
                new[] { "product", "OtherProduct", "产品不匹配", "wrong product" },
                new[] { "channel", "beta", "发布通道不受支持", "wrong channel" },
                new[] { "platform", "win-arm64", "平台或架构不匹配", "wrong platform" },
                new[] { "sequence", "40", "发布序号未递增", "same sequence" },
                new[] { "sequence", "39", "发布序号未递增", "downgrade sequence" },
                new[] { "version", "0.4.12", "目标版本号未递增", "non-increasing version" },
                new[] { "min_version", "0.4.13", "当前版本过旧", "current version below minimum" }
            };
            int index = 0;
            foreach (string[] item in negatives) {
                index++;
                pkg = BuildPackage("pkg-field-" + index, "0.4.13", 41, "0.4.12", "release-a", keyA,
                    new Dictionary<string, string> { { item[0], item[1] } }, null, null, null);
                string expected = item[2], label = item[3];
                Signal(delegate { Apply(pkg, false); }, expected, "policy rejects " + label);
            }

            pkg = BuildPackage("pkg-omit-key", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, "key", null);
            Signal(delegate { Apply(pkg, false); }, "缺少 key", "manifest without key id is rejected");

            pkg = BuildPackage("pkg-unknown-field", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, null, "unexpected=1");
            Signal(delegate { Apply(pkg, false); }, "未知字段", "signed manifest with an unknown field is rejected");

            pkg = BuildPackage("pkg-missing-app", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, null, null);
            File.Delete(Path.Combine(pkg, "miku.jpg"));
            Signal(delegate { Apply(pkg, false); }, "文件集合与清单不一致", "package missing an app file is rejected");

            pkg = Pkg("pkg-crlf", "0.4.13", 42);
            RewriteManifest(pkg, delegate(string text) { return text.Replace("\n", "\r\n"); });
            Signal(delegate { Apply(pkg, false); }, "LF 换行", "CRLF manifest is rejected");

            pkg = Pkg("pkg-bom", "0.4.13", 42);
            byte[] withBom = File.ReadAllBytes(Path.Combine(pkg, UpdateManifest));
            byte[] bom = new byte[withBom.Length + 3];
            bom[0] = 0xEF; bom[1] = 0xBB; bom[2] = 0xBF;
            Array.Copy(withBom, 0, bom, 3, withBom.Length);
            File.WriteAllBytes(Path.Combine(pkg, UpdateManifest), bom);
            Signal(delegate { Apply(pkg, false); }, "BOM", "BOM manifest is rejected");

            pkg = Pkg("pkg-no-signature", "0.4.13", 42);
            RewriteManifest(pkg, delegate(string text) {
                int index2 = text.LastIndexOf("\nsignature=", StringComparison.Ordinal);
                return text.Substring(0, index2 + 1);
            });
            Signal(delegate { Apply(pkg, false); }, "缺少签名", "unsigned manifest is rejected");

            SameApp(original, "all rejected manifests leave every installed file untouched");
            Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "rejected manifests leave no journal or backup");
        }

        static void RewriteManifest(string pkg, Func<string, string> change) {
            string path = Path.Combine(pkg, UpdateManifest);
            string text = File.ReadAllText(path, new UTF8Encoding(false));
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(change(text)));
        }

        static void ExtraManifestRejections() {
            NewInstall("policy2", "0.4.12", 40, false, false);
            var original = SnapshotApp();
            string pkg;
            pkg = BuildPackage("pkg-dup-version", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, null,
                "version=0.4.13");
            Signal(delegate { Apply(pkg, false); }, "清单字段重复", "duplicate scalar field is rejected");
            pkg = BuildPackage("pkg-dup-engine", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, null,
                "engine=qb/qbittorrent.exe|5.3.1|" + engineDigest);
            Signal(delegate { Apply(pkg, false); }, "清单 engine 重复", "duplicate engine line is rejected");
            pkg = BuildPackage("pkg-dup-appfile", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, null,
                "app_file=MikuBangumi.exe|1|" + new string('A', 64));
            Signal(delegate { Apply(pkg, false); }, "清单 app_file 重复", "duplicate app_file entry is rejected");
            pkg = BuildPackage("pkg-missing-product", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, "product", null);
            Signal(delegate { Apply(pkg, false); }, "缺少必需字段", "manifest missing required product field is rejected");
            pkg = BuildPackage("pkg-missing-engine", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, "engine", null);
            Signal(delegate { Apply(pkg, false); }, "缺少 engine", "manifest missing engine line is rejected");
            SameApp(original, "extra malformed manifests leave every installed file untouched");
            Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "extra malformed manifests leave no journal or backup");

            string good = Pkg("pkg-good-for-journal", "0.4.13", 41);
            Check(Apply(good, false) != null, "update applies before journal corruption check");
            File.WriteAllText(Path.Combine(target, UpdateJournalFile), "corrupt");
            Signal(delegate { RollbackAppUpdate(Refresh); }, "更新日志格式无效",
                "corrupt update journal is rejected without touching files");
            Check(HasPendingAppUpdate(), "corrupt update journal is left for manual recovery");
        }

        static void PackageAndInstallRejections() {
            NewInstall("integrity", "0.4.12", 40, false, false);
            var original = SnapshotApp();
            string pkg;

            pkg = Pkg("pkg-tampered-file", "0.4.13", 41);
            string tampered = Path.Combine(pkg, "miku.jpg");
            string content = File.ReadAllText(tampered);
            File.WriteAllText(tampered, content.Substring(0, content.Length - 1) + "!");
            Signal(delegate { Apply(pkg, false); }, "更新包文件校验失败", "tampered package file with the same size is rejected");

            pkg = Pkg("pkg-extra-file", "0.4.13", 41);
            File.WriteAllText(Path.Combine(pkg, "extra.txt"), "extra");
            Signal(delegate { Apply(pkg, false); }, "文件集合与清单不一致", "package with an extra file is rejected");

            pkg = BuildPackage("pkg-engine-mismatch", "0.4.13", 41, "0.4.12", "release-a", keyA, null,
                "qb/qbittorrent.exe|5.3.2|" + new string('A', 64), null, null);
            Signal(delegate { Apply(pkg, false); }, "内置下载器版本与本次更新要求不一致", "engine digest conflict blocks mixed install");

            pkg = BuildPackage("pkg-engine-missing", "0.4.13", 41, "0.4.12", "release-a", keyA, null,
                "qb/missing.exe|5.3.1|" + engineDigest, null, null);
            Signal(delegate { Apply(pkg, false); }, "engine 格式无效", "engine entry outside qb/qbittorrent.exe is rejected");

            SameApp(original, "package and engine rejections leave installed files untouched");

            string installed = Path.Combine(target, "miku.jpg");
            File.WriteAllText(installed, "user modified");
            pkg = Pkg("pkg-modified-install", "0.4.13", 41);
            Signal(delegate { Apply(pkg, false); }, "已安装文件与安装记录不同", "locally modified app file blocks update");
            File.WriteAllText(installed, AppContent("miku.jpg", "0.4.12"));

            string releasePath = Path.Combine(target, ReleaseStateFile);
            string releaseBackup = File.ReadAllText(releasePath);
            File.Delete(releasePath);
            Signal(delegate { Apply(pkg, false); }, "缺少版本记录", "install without release state requires the full Wizard");
            File.WriteAllText(releasePath, releaseBackup);

            string receiptPath = Path.Combine(target, Receipt);
            string receiptBackup = File.ReadAllText(receiptPath);
            File.Delete(receiptPath);
            Signal(delegate { Apply(pkg, false); }, "找不到原安装清单", "legacy install without receipt requires the full Wizard");
            File.WriteAllText(receiptPath, receiptBackup);

            string enginePath = Path.Combine(target, @"qb\qbittorrent.exe");
            byte[] engineBackup = File.ReadAllBytes(enginePath);
            File.Delete(enginePath);
            Signal(delegate { Apply(pkg, false); }, "缺少内置下载器", "missing engine requires the full Wizard");
            File.WriteAllBytes(enginePath, engineBackup);
            Check(Hash(enginePath) == engineDigest, "engine fixture restored after rejection checks");

            string inside = Path.Combine(target, "pkg-inside");
            string pkgInside = BuildPackage("ignored", "0.4.13", 41, "0.4.12", "release-a", keyA, null, null, null, null);
            Directory.Move(pkgInside, inside);
            Signal(delegate { Apply(inside, false); }, "不能位于安装目录内", "package inside the install directory is rejected");
            Directory.Move(inside, pkgInside);
        }

        static void ShortcutBoundary() {
            NewInstall("links", "0.4.12", 40, false, true);
            string login = Path.Combine(startup, Product + ".lnk");
            string loginHash = Hash(login);
            string desk = Path.Combine(desktop, Product + ".lnk");
            Check(!File.Exists(desk) && MatchesShortcut(login, true), "fixture has only the startup link");
            string pkg = Pkg("pkg-links-ok", "0.4.13", 41);
            Check(Apply(pkg, false) != null && ConfirmAppUpdate(), "update succeeds with a missing desktop link and matching startup link");
            Check(!File.Exists(desk), "a deliberately absent desktop link is not created by the update");
            Check(Hash(login) == loginHash && MatchesShortcut(login, true), "matching startup link is preserved byte for byte");
            Check(!MatchesShortcut(login, false), "startup link still carries --tray only");

            NewInstall("links-foreign", "0.4.12", 40, true, true);
            var original = SnapshotApp();
            File.WriteAllText(Path.Combine(desktop, Product + ".lnk"), "foreign");
            string pkg2 = Pkg("pkg-links-foreign", "0.4.13", 41);
            Signal(delegate { Apply(pkg2, false); }, "桌面快捷方式与当前安装不符", "foreign desktop shortcut blocks the update");
            SameApp(original, "blocked shortcut update leaves app files untouched");
            Check(!HasPendingAppUpdate(), "blocked shortcut update leaves no journal");
        }

        static void MidApplyFailure() {
            NewInstall("locked", "0.4.12", 40, true, true);
            var original = SnapshotApp();
            string qbHash = Hash(Path.Combine(target, @"qb\qbittorrent.exe"));
            string stateHash = Hash(Path.Combine(target, "state.json"));
            string receiptHash = Hash(Path.Combine(target, Receipt));
            string releaseHash = Hash(Path.Combine(target, ReleaseStateFile));
            string pkg = Pkg("pkg-locked", "0.4.13", 41);
            using (var hold = new FileStream(Path.Combine(target, "miku-tray.ico"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
                Signal(delegate { Apply(pkg, false); }, "", "a file locked against replacement fails the update");
                SameApp(original, "mid-apply failure restores all already-replaced app files");
                Check(Hash(Path.Combine(target, Receipt)) == receiptHash && Hash(Path.Combine(target, ReleaseStateFile)) == releaseHash,
                    "mid-apply failure restores receipt and release state");
                Check(registered == 40, "mid-apply failure refreshes registration back to 40");
                Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                    "mid-apply failure leaves no journal or backup");
                Check(Hash(Path.Combine(target, @"qb\qbittorrent.exe")) == qbHash && Hash(Path.Combine(target, "state.json")) == stateHash,
                    "mid-apply failure keeps engine and user data");
            }
            Check(Apply(pkg, false) != null && ConfirmAppUpdate(), "retry after releasing the lock succeeds");
        }

        static void RegistrationFailure() {
            NewInstall("registry", "0.4.12", 40, false, false);
            var original = SnapshotApp();
            string pkg = Pkg("pkg-registry", "0.4.13", 41);
            Action failing = delegate {
                ReleaseState state = ReadReleaseState(Path.Combine(Target, ReleaseStateFile));
                if (state.Version == "0.4.13") throw new IOException("injected registration failure");
                registered = (int)state.Sequence;
            };
            Signal(delegate { ApplyAppUpdate(pkg, trusted, desktop, startup, failing, Now, false); },
                "injected registration failure", "registration failure rolls the update back");
            SameApp(original, "registration failure restores all app files");
            Check(registered == 40, "registration failure leaves the old registration");
            Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "registration failure leaves no journal or backup");
            Check(ReadReleaseState(Path.Combine(target, ReleaseStateFile)).Sequence == 40, "registration failure restores release 40");
        }

        static void BackupLossAndConfirmTamper() {
            NewInstall("lost-backup", "0.4.12", 40, false, false);
            Check(Apply(Pkg("pkg-lost-backup", "0.4.13", 41), false) != null, "update applies before simulated backup loss");
            string backup = Directory.GetDirectories(target, "Backup-*")[0];
            DeleteBackupDir(backup);
            Signal(delegate { RollbackAppUpdate(Refresh); }, "回滚备份缺失", "rollback fails loudly when the backup is missing");
            Check(HasPendingAppUpdate(), "missing backup keeps the pending journal for manual recovery");
            Check(ConfirmAppUpdate() && !HasPendingAppUpdate(),
                "a healthy, verified release can still be confirmed after backup loss");

            NewInstall("confirm-tamper", "0.4.12", 40, false, false);
            Check(Apply(Pkg("pkg-confirm-tamper", "0.4.13", 41), false) != null, "update applies before simulated post-update tamper");
            File.WriteAllText(Path.Combine(target, "miku.jpg"), "changed after update");
            Signal(delegate { ConfirmAppUpdate(); }, "更新后的主程序文件校验失败", "confirm refuses modified post-update files");
            Check(HasPendingAppUpdate(), "tampered confirm keeps the pending journal and backup for rollback");
            Check(RollbackAppUpdate(Refresh), "tampered update can still be rolled back");
            Check(ReadApp("miku.jpg") == AppContent("miku.jpg", "0.4.12"), "rollback after tamper restores the previous file");
        }

        static void IncompleteUndoKeepsBackup() {
            NewInstall("partial-undo", "0.4.12", 40, true, true);
            var original = SnapshotApp();
            string qbHash = Hash(Path.Combine(target, @"qb\qbittorrent.exe"));
            string stateHash = Hash(Path.Combine(target, "state.json"));
            string pkg = Pkg("pkg-partial-undo", "0.4.13", 41);
            FileStream held = null;
            try {
                ReplaceHook = delegate(string name) {
                    if (name == "使用说明.txt")
                        held = new FileStream(Path.Combine(Target, name), FileMode.Open, FileAccess.Read, FileShare.Read);
                };
                using (var block = new FileStream(Path.Combine(target, "miku-tray.ico"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
                    Signal(delegate { Apply(pkg, false); }, "回滚未完成",
                        "a failed undo keeps the backup and journal instead of deleting them");
                    Check(HasPendingAppUpdate(), "incomplete rollback keeps the update journal for recovery");
                    string[] backups = Directory.GetDirectories(target, "Backup-*");
                    Check(backups.Length == 1 && File.Exists(Path.Combine(backups[0], "使用说明.txt")),
                        "incomplete rollback keeps the previous bytes in the retained backup");
                }
            } finally {
                ReplaceHook = null;
                if (held != null) held.Dispose();
            }
            Check(RollbackAppUpdate(Refresh), "rollback retry after releasing locks recovers the previous release");
            SameApp(original, "retry rollback restores every app file after an incomplete undo");
            var state = ReadReleaseState(Path.Combine(target, ReleaseStateFile));
            Check(state.Sequence == 40 && state.FailedSequence == 41,
                "retry rollback restores release state and records the failed version");
            Check(registered == 40 && !HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "retry rollback refreshes registration and cleans journal/backup");
            Check(Hash(Path.Combine(target, @"qb\qbittorrent.exe")) == qbHash && Hash(Path.Combine(target, "state.json")) == stateHash,
                "retry rollback keeps engine and user data");
        }

        static void PostReplaceHookFailure() {
            NewInstall("post-replace", "0.4.12", 40, true, true);
            var original = SnapshotApp();
            string qbHash = Hash(Path.Combine(target, @"qb\qbittorrent.exe"));
            string stateHash = Hash(Path.Combine(target, "state.json"));
            string receiptHash = Hash(Path.Combine(target, Receipt));
            string releaseHash = Hash(Path.Combine(target, ReleaseStateFile));
            string pkg = Pkg("pkg-post-replace", "0.4.13", 41);
            try {
                ReplaceHook = delegate(string name) {
                    if (name == "miku.jpg") throw new IOException("injected post-replace hook failure");
                };
                Signal(delegate { Apply(pkg, false); }, "injected post-replace hook failure",
                    "a hook failure after replacing the current file rolls that file back too");
            } finally {
                ReplaceHook = null;
            }
            SameApp(original, "post-replace hook failure restores all app files including the current one");
            Check(Hash(Path.Combine(target, Receipt)) == receiptHash &&
                Hash(Path.Combine(target, ReleaseStateFile)) == releaseHash,
                "post-replace hook failure restores receipt and release state");
            Check(registered == 40, "post-replace hook failure refreshes registration back to 40");
            Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "post-replace hook failure leaves no journal or backup");
            Check(Hash(Path.Combine(target, @"qb\qbittorrent.exe")) == qbHash &&
                Hash(Path.Combine(target, "state.json")) == stateHash,
                "post-replace hook failure keeps engine and user data");
            Check(Apply(pkg, false) != null && ConfirmAppUpdate(), "retry after the post-replace hook failure succeeds");
        }

        static void CleanupRegistrationFailure() {
            NewInstall("cleanup-reg", "0.4.12", 40, false, false);
            var original = SnapshotApp();
            string pkg = Pkg("pkg-cleanup-reg", "0.4.13", 41);
            int calls = 0;
            Action flaky = delegate {
                calls++;
                if (calls == 1) throw new IOException("injected cleanup registration failure");
                registered = (int)ReadReleaseState(Path.Combine(Target, ReleaseStateFile)).Sequence;
            };
            using (var block = new FileStream(Path.Combine(target, "miku-tray.ico"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
                Signal(delegate { ApplyAppUpdate(pkg, trusted, desktop, startup, flaky, Now, false); }, "回滚后清理未完成",
                    "a registration failure during rollback cleanup keeps the backup and journal");
                Check(calls == 1 && HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 1,
                    "cleanup registration failure retains journal and backup");
                SameApp(original, "cleanup registration failure still restores all app files");
            }
            Check(!RollbackAppUpdate(flaky), "retry rollback with nothing left to restore still refreshes registration and cleans up");
            Check(calls == 2 && registered == 40, "retry rollback refreshes registration from the restored release");
            Check(!HasPendingAppUpdate() && Directory.GetDirectories(target, "Backup-*").Length == 0,
                "retry rollback after cleanup failure removes journal and backup");
        }
    }
}
