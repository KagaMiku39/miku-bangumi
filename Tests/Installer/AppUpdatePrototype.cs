using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// REQ-041 isolated prototype. This file is compiled into the installer test
// binary only; it is NOT part of Setup.exe or the product yet. It validates the
// mechanics the selected route depends on, using the same Setup internals
// (Files, receipt, own-payload checks) as the existing installer:
//   - signed app-only release manifest (RSA PKCS#1 v1.5 / SHA-256, key id)
//   - expiry, product/channel/platform, monotonic sequence and min version
//   - package file set, size and SHA-256
//   - installed engine (QBittorrent) digest pinned by the same manifest
//   - two-phase app-only transaction with retained backup, explicit confirm
//     after a healthy first run, rollback on failure, and failed-version pause
// No network, no real install, no registry write: tests inject trusted keys,
// the clock and a registration callback.
internal static partial class Setup {
    internal const string ReleaseStateFile = ".miku-release-v1";
    internal const string UpdateJournalFile = ".miku-update-v1";
    internal const string UpdateManifest = "update.manifest";
    // Test-only fault-injection point; null in normal use.
    internal static Action<string> ReplaceHook;

    static string[] BuildAppOnlyFiles() {
        var list = new List<string>();
        foreach (string name in Files)
            if (!name.StartsWith("qb/", StringComparison.Ordinal)) list.Add(name);
        return list.ToArray();
    }

    internal static readonly string[] AppOnlyFiles = BuildAppOnlyFiles();

    internal sealed class AppUpdatePackage {
        internal string Version = "";
        internal string MinVersion = "";
        internal string KeyId = "";
        internal string Channel = "";
        internal string EnginePath = "";
        internal string EngineVersion = "";
        internal string EngineDigest = "";
        internal string PrefixDigest = "";
        internal long Sequence;
        internal readonly Dictionary<string, long> Sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        internal readonly Dictionary<string, string> Digests = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    internal sealed class ReleaseState {
        internal string Version = "";
        internal long Sequence;
        internal string Channel = "";
        internal string FailedVersion = "";
        internal long FailedSequence;
    }

    internal sealed class UpdateJournal {
        internal string Phase = "";
        internal string Backup = "";
        internal string Version = "";
        internal long Sequence;
        internal string PriorVersion = "";
        internal long PriorSequence;
    }

    static string TrimDir(string path) {
        string full = Path.GetFullPath(path);
        while (full.Length > 3 && (full[full.Length - 1] == '\\' || full[full.Length - 1] == '/'))
            full = full.Substring(0, full.Length - 1);
        return full;
    }

    static bool UnderOrSame(string child, string parent) {
        string c = TrimDir(child), p = TrimDir(parent);
        if (String.Equals(c, p, StringComparison.OrdinalIgnoreCase)) return true;
        return c.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase);
    }

    static string BytesDigest(byte[] data) {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
    }

    static void UpdateDeny(string message) {
        throw new InvalidDataException("更新被拒绝：" + message);
    }

    static bool PlainHex(string value, int length) {
        if (value == null || value.Length != length) return false;
        for (int i = 0; i < value.Length; ++i) {
            char c = value[i];
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F'))) return false;
        }
        return true;
    }

    static int[] ParseVersion(string value) {
        if (String.IsNullOrEmpty(value)) return null;
        string[] parts = value.Split('.');
        if (parts.Length < 2 || parts.Length > 4) return null;
        var result = new int[4];
        for (int i = 0; i < parts.Length; ++i) {
            if (parts[i].Length == 0 || parts[i].Length > 5) return null;
            for (int j = 0; j < parts[i].Length; ++j)
                if (parts[i][j] < '0' || parts[i][j] > '9') return null;
            int n;
            if (!Int32.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n)) return null;
            result[i] = n;
        }
        return result;
    }

    static int CompareVersions(string left, string right) {
        int[] a = ParseVersion(left), b = ParseVersion(right);
        if (a == null || b == null) throw new InvalidDataException("版本号格式无效。");
        for (int i = 0; i < 4; ++i) {
            if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
        }
        return 0;
    }

    static bool TryParseUtc(string value, out DateTime utc) {
        utc = DateTime.MinValue;
        if (String.IsNullOrEmpty(value)) return false;
        return DateTime.TryParseExact(value, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);
    }

    // Parse and authenticate an app-only manifest. The signature covers the
    // exact UTF-8 bytes before the final "signature=" line, so there is no
    // JSON canonicalisation dependency. LF-only, no BOM.
    internal static AppUpdatePackage VerifyAppUpdateManifest(byte[] raw, IDictionary<string, RSAParameters> trustedKeys, DateTime nowUtc) {
        if (raw == null || raw.Length == 0 || raw.Length > 65536) UpdateDeny("清单为空或过大。");
        if (raw[0] == 0xEF) UpdateDeny("清单不能带 BOM。");
        string text;
        try { text = new UTF8Encoding(false, true).GetString(raw); }
        catch (DecoderFallbackException) { UpdateDeny("清单不是有效的 UTF-8。"); return null; }
        if (text.IndexOf('\r') >= 0) UpdateDeny("清单必须使用 LF 换行。");
        if (text.Length == 0 || text[text.Length - 1] != '\n') UpdateDeny("清单末尾缺少换行。");
        int sigStart = text.LastIndexOf("\nsignature=", StringComparison.Ordinal);
        if (sigStart < 0) UpdateDeny("清单缺少签名。");
        string sigLine = text.Substring(sigStart + 1, text.Length - sigStart - 2);
        if (sigLine.IndexOf('\n') >= 0) UpdateDeny("签名必须是清单的最后一行。");
        string sigText = sigLine.Substring("signature=".Length);
        if (sigText.Length == 0) UpdateDeny("清单签名格式无效。");
        byte[] signature;
        try { signature = Convert.FromBase64String(sigText); }
        catch (FormatException) { UpdateDeny("清单签名不是有效的 Base64。"); return null; }
        string payload = text.Substring(0, sigStart + 1);
        byte[] payloadBytes = new UTF8Encoding(false, true).GetBytes(payload);
        string[] lines = payload.Split('\n');
        if (lines.Length < 2 || lines[0] != "miku-app-update-v1") UpdateDeny("清单类型不受支持。");
        var scalars = new Dictionary<string, string>(StringComparer.Ordinal);
        var appFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        var engineLine = "";
        for (int i = 1; i < lines.Length - 1; ++i) {
            string line = lines[i];
            if (line.Length == 0) UpdateDeny("清单包含空行。");
            if (line != line.Trim()) UpdateDeny("清单字段不能带首尾空白。");
            int eq = line.IndexOf('=');
            if (eq <= 0) UpdateDeny("清单字段格式无效。");
            string key = line.Substring(0, eq), value = line.Substring(eq + 1);
            if (value.Length == 0) UpdateDeny("清单字段不能为空：" + key);
            if (key == "app_file") {
                int bar = value.IndexOf('|');
                if (bar <= 0) UpdateDeny("清单 app_file 格式无效。");
                string name = value.Substring(0, bar);
                if (appFiles.ContainsKey(name)) UpdateDeny("清单 app_file 重复：" + name);
                appFiles.Add(name, value);
            } else if (key == "engine") {
                if (engineLine.Length != 0) UpdateDeny("清单 engine 重复。");
                engineLine = value;
            } else if (key == "product" || key == "channel" || key == "platform" || key == "version" ||
                       key == "sequence" || key == "min_version" || key == "issued" || key == "expires" || key == "key") {
                if (scalars.ContainsKey(key)) UpdateDeny("清单字段重复：" + key);
                scalars.Add(key, value);
            } else {
                UpdateDeny("清单包含未知字段：" + key);
            }
        }
        string keyId;
        if (!scalars.TryGetValue("key", out keyId)) { UpdateDeny("清单缺少 key。"); return null; }
        RSAParameters parameters = new RSAParameters();
        if (trustedKeys == null || !trustedKeys.TryGetValue(keyId, out parameters)) { UpdateDeny("清单使用了不受信任的签名密钥。"); return null; }
        if (parameters.Modulus == null || parameters.Modulus.Length * 8 < 2048 || parameters.Exponent == null || parameters.Exponent.Length == 0)
            UpdateDeny("受信任密钥长度不足或无效。");
        bool valid;
        using (var rsa = new RSACryptoServiceProvider()) {
            rsa.PersistKeyInCsp = false;
            rsa.ImportParameters(parameters);
            valid = rsa.VerifyData(payloadBytes, "SHA256", signature);
        }
        if (!valid) UpdateDeny("清单签名无效或内容被改动。");

        string product, channel, platform, version, minVersion, sequenceText, issuedText, expiresText;
        if (!scalars.TryGetValue("product", out product) || !scalars.TryGetValue("channel", out channel) ||
            !scalars.TryGetValue("platform", out platform) || !scalars.TryGetValue("version", out version) ||
            !scalars.TryGetValue("min_version", out minVersion) || !scalars.TryGetValue("sequence", out sequenceText) ||
            !scalars.TryGetValue("issued", out issuedText) || !scalars.TryGetValue("expires", out expiresText))
            { UpdateDeny("清单缺少必需字段。"); return null; }
        if (product != "MikuBangumi") UpdateDeny("产品不匹配。");
        if (channel != "stable") UpdateDeny("发布通道不受支持。");
        if (platform != "win-x64") UpdateDeny("平台或架构不匹配。");
        long sequence;
        if (!Int64.TryParse(sequenceText, NumberStyles.None, CultureInfo.InvariantCulture, out sequence) || sequence <= 0)
            UpdateDeny("发布序号无效。");
        if (ParseVersion(version) == null || CompareVersions(version, minVersion) < 0) UpdateDeny("版本号或最低兼容版本无效。");
        DateTime issued, expires;
        if (!TryParseUtc(issuedText, out issued) || !TryParseUtc(expiresText, out expires) || expires <= issued)
            { UpdateDeny("清单有效期无效。"); return null; }
        if (nowUtc < issued.AddMinutes(-5)) UpdateDeny("清单尚未生效。");
        if (nowUtc >= expires) UpdateDeny("清单已过期。");
        if (engineLine.Length == 0) { UpdateDeny("清单缺少 engine。"); return null; }
        string[] engine = engineLine.Split('|');
        if (engine.Length != 3 || engine[0] != "qb/qbittorrent.exe" || engine[1].Length == 0 || engine[1].Length > 32 ||
            !PlainHex(engine[2], 64)) { UpdateDeny("清单 engine 格式无效。"); return null; }
        for (int i = 0; i < engine[1].Length; ++i) {
            char c = engine[1][i];
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '.' || c == '+' || c == '-'))
                UpdateDeny("清单 engine 版本无效。");
        }
        if (appFiles.Count != AppOnlyFiles.Length) { UpdateDeny("清单主程序文件集合不完整。"); return null; }
        var manifest = new AppUpdatePackage {
            Version = version, MinVersion = minVersion, KeyId = keyId, Channel = channel,
            EnginePath = engine[0], EngineVersion = engine[1], EngineDigest = engine[2],
            Sequence = sequence, PrefixDigest = BytesDigest(payloadBytes)
        };
        long total = 0;
        foreach (string name in AppOnlyFiles) {
            string rawEntry;
            if (!appFiles.TryGetValue(name, out rawEntry)) { UpdateDeny("清单缺少主程序文件：" + name); return null; }
            string[] parts = rawEntry.Split('|');
            long size;
            if (parts.Length != 3 || parts[0] != name || !Int64.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out size) ||
                size <= 0 || size > Limit || !PlainHex(parts[2], 64))
                { UpdateDeny("清单主程序文件条目无效：" + name); return null; }
            total += size;
            manifest.Sizes[name] = size;
            manifest.Digests[name] = parts[2];
        }
        if (total > Limit * 2) UpdateDeny("清单主程序总大小超出限制。");
        return manifest;
    }

    static ReleaseState ReadReleaseState(string path) {
        if (!File.Exists(path)) UpdateDeny("当前安装缺少版本记录（旧版），不能使用主程序增量更新；需先用完整安装包升级到支持本通道的首版。");
        PlainFile(path);
        string[] lines = File.ReadAllLines(path, Utf8);
        if (lines.Length < 4 || lines[0] != "miku-release-v1") { UpdateDeny("版本记录格式无效。"); return null; }
        var state = new ReleaseState { FailedVersion = "", FailedSequence = 0 };
        var seen = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (int i = 1; i < lines.Length; ++i) {
            string line = lines[i];
            int eq = line.IndexOf('=');
            if (eq <= 0) { UpdateDeny("版本记录字段无效。"); return null; }
            string key = line.Substring(0, eq), value = line.Substring(eq + 1);
            if (seen.ContainsKey(key)) { UpdateDeny("版本记录字段重复。"); return null; }
            seen[key] = true;
            if (key == "version") state.Version = value;
            else if (key == "channel") state.Channel = value;
            else if (key == "failed_version") state.FailedVersion = value;
            else if (key == "sequence") {
                if (!Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out state.Sequence) || state.Sequence <= 0)
                    { UpdateDeny("版本记录序号无效。"); return null; }
            } else if (key == "failed_sequence") {
                if (!Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out state.FailedSequence) || state.FailedSequence <= 0)
                    { UpdateDeny("版本记录失败序号无效。"); return null; }
            } else { UpdateDeny("版本记录包含未知字段：" + key); return null; }
        }
        if (ParseVersion(state.Version) == null || state.Channel.Length == 0 || state.Sequence <= 0)
            { UpdateDeny("版本记录不完整。"); return null; }
        if (state.FailedVersion.Length != 0 && (ParseVersion(state.FailedVersion) == null || state.FailedSequence <= 0))
            { UpdateDeny("版本记录失败标记不完整。"); return null; }
        if (state.FailedVersion.Length == 0 && state.FailedSequence != 0) { UpdateDeny("版本记录失败标记不完整。"); return null; }
        return state;
    }

    static void WriteReleaseState(string path, ReleaseState state) {
        var lines = new List<string>();
        lines.Add("miku-release-v1");
        lines.Add("version=" + state.Version);
        lines.Add("sequence=" + state.Sequence.ToString(CultureInfo.InvariantCulture));
        lines.Add("channel=" + state.Channel);
        if (state.FailedVersion.Length != 0) {
            lines.Add("failed_version=" + state.FailedVersion);
            lines.Add("failed_sequence=" + state.FailedSequence.ToString(CultureInfo.InvariantCulture));
        }
        File.WriteAllLines(path, lines.ToArray(), Utf8);
    }

    static void WriteJournal(string target, UpdateJournal journal) {
        string path = Path.Combine(target, UpdateJournalFile);
        string tmp = Path.Combine(target, ".miku-journal-" + Guid.NewGuid().ToString("N") + ".tmp");
        var text = new StringBuilder();
        text.Append("miku-update-journal-v1\n");
        text.Append("phase=").Append(journal.Phase).Append('\n');
        text.Append("backup=").Append(journal.Backup).Append('\n');
        text.Append("version=").Append(journal.Version).Append('\n');
        text.Append("sequence=").Append(journal.Sequence.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append("prior_version=").Append(journal.PriorVersion).Append('\n');
        text.Append("prior_sequence=").Append(journal.PriorSequence.ToString(CultureInfo.InvariantCulture)).Append('\n');
        try {
            File.WriteAllText(tmp, text.ToString(), Utf8);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        } finally {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    internal static UpdateJournal ReadJournal(string target) {
        string path = Path.Combine(target, UpdateJournalFile);
        if (!File.Exists(path)) return null;
        PlainFile(path);
        string[] lines = File.ReadAllLines(path, Utf8);
        if (lines.Length != 7 || lines[0] != "miku-update-journal-v1") { UpdateDeny("更新日志格式无效。"); return null; }
        var journal = new UpdateJournal();
        var seen = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (int i = 1; i < lines.Length; ++i) {
            int eq = lines[i].IndexOf('=');
            if (eq <= 0) { UpdateDeny("更新日志字段无效。"); return null; }
            string key = lines[i].Substring(0, eq), value = lines[i].Substring(eq + 1);
            if (seen.ContainsKey(key)) { UpdateDeny("更新日志字段重复。"); return null; }
            seen[key] = true;
            if (key == "phase") journal.Phase = value;
            else if (key == "backup") journal.Backup = value;
            else if (key == "version") journal.Version = value;
            else if (key == "prior_version") journal.PriorVersion = value;
            else if (key == "sequence") {
                if (!Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out journal.Sequence) || journal.Sequence <= 0)
                    { UpdateDeny("更新日志序号无效。"); return null; }
            } else if (key == "prior_sequence") {
                if (!Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out journal.PriorSequence) || journal.PriorSequence <= 0)
                    { UpdateDeny("更新日志旧序号无效。"); return null; }
            } else { UpdateDeny("更新日志包含未知字段：" + key); return null; }
        }
        if (journal.Phase != "pending" && journal.Phase != "applying") { UpdateDeny("更新日志阶段无效。"); return null; }
        if (journal.Backup.Length == 0 || !journal.Backup.StartsWith("Backup-", StringComparison.Ordinal) ||
            journal.Backup.IndexOf('\\') >= 0 || journal.Backup.IndexOf('/') >= 0 || journal.Backup.IndexOf("..", StringComparison.Ordinal) >= 0)
            { UpdateDeny("更新日志备份路径无效。"); return null; }
        if (ParseVersion(journal.Version) == null || ParseVersion(journal.PriorVersion) == null)
            { UpdateDeny("更新日志版本无效。"); return null; }
        return journal;
    }

    internal static bool HasPendingAppUpdate() {
        return File.Exists(Path.Combine(TrimDir(Target ?? DefaultTarget), UpdateJournalFile));
    }

    static void DeleteBackupDir(string backup) {
        if (!Directory.Exists(backup)) return;
        DirectoryOnly(backup);
        foreach (string file in Directory.GetFiles(backup)) {
            PlainFile(file);
            File.Delete(file);
        }
        string newDir = Path.Combine(backup, "new");
        if (Directory.Exists(newDir)) {
            DirectoryOnly(newDir);
            foreach (string file in Directory.GetFiles(newDir)) {
                PlainFile(file);
                File.Delete(file);
            }
            Directory.Delete(newDir, false);
        }
        if (Directory.GetFileSystemEntries(backup).Length != 0) throw new IOException("备份目录含有未知项，已保留。");
        Directory.Delete(backup, false);
    }

    // Apply an app-only update. The caller must already have stopped the app
    // (the real Wizard/updater will wait for the process and hold a lock). On
    // success the old app files, receipt and release state stay under
    // Backup-*/ until ConfirmAppUpdate(); the QBittorrent engine, user data,
    // media and shortcuts are never written here.
    internal static string ApplyAppUpdate(string packageDir, IDictionary<string, RSAParameters> trustedKeys,
        string desktopDir, string startupDir, Action refreshRegistration, DateTime nowUtc, bool allowRetryFailed) {
        string target = TrimDir(Target);
        if (!Directory.Exists(target)) throw new IOException("安装目录不存在。");
        string package = TrimDir(packageDir);
        if (!Directory.Exists(package)) throw new IOException("更新包目录不存在。");
        if (UnderOrSame(package, target) || UnderOrSame(target, package))
            UpdateDeny("更新包不能位于安装目录内或包含安装目录。");
        if (File.Exists(Path.Combine(target, UpdateJournalFile)))
            UpdateDeny("上一次更新尚未确认或回滚，请先恢复。");
        string manifestPath = Path.Combine(package, UpdateManifest);
        if (!File.Exists(manifestPath)) { UpdateDeny("更新包缺少更新清单。"); return null; }
        PlainFile(manifestPath);
        if (new FileInfo(manifestPath).Length > 65536) UpdateDeny("更新清单过大。");
        AppUpdatePackage manifest = VerifyAppUpdateManifest(File.ReadAllBytes(manifestPath), trustedKeys, nowUtc);

        var expected = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (string name in AppOnlyFiles) expected[name] = true;
        expected[UpdateManifest] = true;
        string[] entries = Directory.GetFileSystemEntries(package);
        if (entries.Length != expected.Count) { UpdateDeny("更新包文件集合与清单不一致。"); return null; }
        foreach (string entry in entries) {
            string name = Path.GetFileName(entry);
            if (!expected.ContainsKey(name)) { UpdateDeny("更新包包含清单外的文件：" + name); return null; }
            if ((File.GetAttributes(entry) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                { UpdateDeny("更新包含有目录或重解析点：" + name); return null; }
        }
        foreach (string name in AppOnlyFiles) {
            string path = Path.Combine(package, name);
            if (!File.Exists(path)) { UpdateDeny("更新包缺少文件：" + name); return null; }
            if (new FileInfo(path).Length != manifest.Sizes[name]) { UpdateDeny("更新包文件大小不符：" + name); return null; }
            if (Hash(path) != manifest.Digests[name]) { UpdateDeny("更新包文件校验失败：" + name); return null; }
        }

        string receipt = Path.Combine(target, Receipt);
        if (!File.Exists(receipt)) { UpdateDeny("找不到原安装清单，不能使用主程序增量更新；请使用完整安装包重装，若原目录被拒绝请先卸载再重装。"); return null; }
        Dictionary<string, string> owned = Owned(receipt);
        string releasePath = Path.Combine(target, ReleaseStateFile);
        ReleaseState state = ReadReleaseState(releasePath);
        if (state.Channel != manifest.Channel) { UpdateDeny("发布通道不兼容。"); return null; }
        if (manifest.Sequence <= state.Sequence) UpdateDeny("发布序号未递增，拒绝降级或重复更新。");
        if (CompareVersions(state.Version, manifest.MinVersion) < 0) UpdateDeny("当前版本过旧，需要完整安装包升级到兼容版本。");
        if (CompareVersions(manifest.Version, state.Version) <= 0) UpdateDeny("目标版本号未递增。");
        if (!allowRetryFailed && state.FailedSequence > 0 && manifest.Sequence <= state.FailedSequence)
            UpdateDeny("该版本此前更新失败，已暂停自动重试；请手动重试；若文件或回执异常，需先卸载后用完整安装包重装。");

        foreach (string name in AppOnlyFiles) {
            if (!owned.ContainsKey(name)) { UpdateDeny("安装记录缺少主程序文件：" + name + "；完整安装包不会覆盖回执外的已有文件，请先卸载后用完整安装包重装，或等待适配恢复入口。"); return null; }
            string installed = Path.Combine(target, name);
            PlainFile(installed);
            if (!File.Exists(installed)) throw new IOException("已安装文件缺失：" + name);
            if (Hash(installed) != owned[name]) { UpdateDeny("已安装文件与安装记录不同（完整安装包不会直接覆盖回执不符的文件）；请先卸载后用完整安装包重装，或等待适配恢复入口：" + name); return null; }
        }
        string enginePath = Path.Combine(target, manifest.EnginePath.Replace('/', '\\'));
        PlainFile(enginePath);
        if (!File.Exists(enginePath)) { UpdateDeny("缺少内置下载器，已停止主程序更新；请先修复内置下载器（完整安装包/重装）后再试。"); return null; }
        if (!owned.ContainsKey(manifest.EnginePath) || owned[manifest.EnginePath] != manifest.EngineDigest)
            { UpdateDeny("内置下载器版本与本次更新要求不一致，已停止主程序更新（避免混装）；请先修复/更新内置下载器后再试。"); return null; }
        if (Hash(enginePath) != manifest.EngineDigest)
            { UpdateDeny("内置下载器文件校验不符，已停止主程序更新；请先修复内置下载器后再试。"); return null; }

        string deskLink = String.IsNullOrEmpty(desktopDir) ? null : Path.Combine(TrimDir(desktopDir), Product + ".lnk");
        string loginLink = String.IsNullOrEmpty(startupDir) ? null : Path.Combine(TrimDir(startupDir), Product + ".lnk");
        if (deskLink != null && Occupied(deskLink) && !MatchesShortcut(deskLink, false))
            UpdateDeny("桌面快捷方式与当前安装不符，已停止更新。");
        if (loginLink != null && Occupied(loginLink) && !MatchesShortcut(loginLink, true))
            UpdateDeny("登录启动项与当前安装不符，已停止更新。");

        string backupName = "Backup-" + Guid.NewGuid().ToString("N");
        string backup = Path.Combine(target, backupName);
        Directory.CreateDirectory(backup);
        DirectoryOnly(backup);
        var journal = new UpdateJournal {
            Phase = "applying", Backup = backupName, Version = manifest.Version, Sequence = manifest.Sequence,
            PriorVersion = state.Version, PriorSequence = state.Sequence
        };
        var undo = new Stack<Action>();
        try {
            WriteJournal(target, journal);
            var order = new List<string>();
            foreach (string name in AppOnlyFiles) if (name != AppFile) order.Add(name);
            order.Add(AppFile);
            foreach (string name in order) {
                string src = Path.Combine(package, name), dst = Path.Combine(target, name);
                string digest = manifest.Digests[name];
                if (Hash(dst) == digest) { owned[name] = digest; continue; }
                string staged = Path.Combine(backup, "new", name);
                Directory.CreateDirectory(Path.Combine(backup, "new"));
                DirectoryOnly(Path.Combine(backup, "new"));
                File.Copy(src, staged, false);
                if (Hash(staged) != digest) throw new InvalidDataException("更新包文件复制后校验失败：" + name);
                string prior = Path.Combine(backup, name);
                File.Replace(staged, dst, prior);
                string capturedDst = dst, capturedPrior = prior;
                undo.Push(delegate { File.Replace(capturedPrior, capturedDst, null); });
                // Register undo before any post-replace check or hook can throw.
                if (Hash(dst) != digest) throw new InvalidDataException("替换后的主程序文件校验失败：" + name);
                if (ReplaceHook != null) ReplaceHook(name);
                owned[name] = digest;
            }
            var receiptLines = new List<string>();
            foreach (var item in owned) receiptLines.Add(item.Value + " " + item.Key);
            string freshReceipt = Path.Combine(backup, "receipt.new");
            File.WriteAllLines(freshReceipt, receiptLines.ToArray(), Utf8);
            string oldReceipt = Path.Combine(backup, "receipt.old");
            File.Replace(freshReceipt, receipt, oldReceipt);
            undo.Push(delegate { File.Replace(oldReceipt, receipt, null); });
            var next = new ReleaseState { Version = manifest.Version, Sequence = manifest.Sequence, Channel = manifest.Channel };
            string freshState = Path.Combine(backup, "release.new");
            WriteReleaseState(freshState, next);
            string oldState = Path.Combine(backup, "release.old");
            File.Replace(freshState, releasePath, oldState);
            undo.Push(delegate { File.Replace(oldState, releasePath, null); });
            if (refreshRegistration != null) refreshRegistration();
            journal.Phase = "pending";
            WriteJournal(target, journal);
            if (deskLink != null && Occupied(deskLink) && !MatchesShortcut(deskLink, false))
                throw new IOException("桌面快捷方式在更新期间发生变化。");
            if (loginLink != null && Occupied(loginLink) && !MatchesShortcut(loginLink, true))
                throw new IOException("登录启动项在更新期间发生变化。");
            return backup;
        } catch (Exception error) {
            bool restored = true;
            while (undo.Count != 0) {
                try { undo.Pop()(); } catch { restored = false; }
            }
            // Never delete the backup or journal until every restore and the
            // registration refresh succeeded; a partial undo needs the backup.
            if (!restored) throw new IOException("更新失败且回滚未完成，保留的备份位于 " + backup, error);
            bool cleaned = true;
            try { if (refreshRegistration != null) refreshRegistration(); } catch { cleaned = false; }
            if (cleaned) {
                try { DeleteBackupDir(backup); } catch { cleaned = false; }
            }
            if (cleaned) {
                try {
                    string journalPath = Path.Combine(target, UpdateJournalFile);
                    if (File.Exists(journalPath)) { PlainFile(journalPath); File.Delete(journalPath); }
                } catch { cleaned = false; }
            }
            if (!cleaned) throw new IOException("更新失败，回滚后清理未完成，保留现场：" + backup, error);
            throw;
        }
    }

    // Mark a pending update healthy: verify the installed app files still match
    // the receipt, then release the rollback backup. Returns false when there
    // is nothing pending.
    internal static bool ConfirmAppUpdate() {
        string target = TrimDir(Target);
        UpdateJournal journal = ReadJournal(target);
        if (journal == null) return false;
        if (journal.Phase != "pending") { UpdateDeny("更新尚未进入待确认阶段。"); return false; }
        string releasePath = Path.Combine(target, ReleaseStateFile);
        ReleaseState state = ReadReleaseState(releasePath);
        if (state.Version != journal.Version || state.Sequence != journal.Sequence)
            { UpdateDeny("版本记录与待确认更新不一致。"); return false; }
        Dictionary<string, string> owned = Owned(Path.Combine(target, Receipt));
        foreach (string name in AppOnlyFiles) {
            string path = Path.Combine(target, name);
            PlainFile(path);
            if (!owned.ContainsKey(name) || Hash(path) != owned[name])
                { UpdateDeny("更新后的主程序文件校验失败，已保留回滚备份：" + name); return false; }
        }
        string backup = Path.Combine(target, journal.Backup);
        // A healthy, already-verified release can be accepted even if the
        // rollback backup was lost; only its removal is optional here.
        if (Directory.Exists(backup)) DeleteBackupDir(backup);
        string journalPath = Path.Combine(target, UpdateJournalFile);
        PlainFile(journalPath);
        File.Delete(journalPath);
        return true;
    }

    // Restore the previous app files, receipt and release state from the
    // retained backup. Idempotent until the backup is removed; a failed
    // rollback keeps the journal and backup for a later retry. The failed
    // target sequence is recorded so it is not auto-retried.
    internal static bool RollbackAppUpdate(Action refreshRegistration) {
        string target = TrimDir(Target);
        UpdateJournal journal = ReadJournal(target);
        if (journal == null) return false;
        string releasePath = Path.Combine(target, ReleaseStateFile);
        string journalPath = Path.Combine(target, UpdateJournalFile);
        string backup = Path.Combine(target, journal.Backup);
        if (!Directory.Exists(backup)) {
            ReleaseState current = File.Exists(releasePath) ? ReadReleaseState(releasePath) : null;
            if (current != null && current.Sequence == journal.Sequence)
                throw new IOException("回滚备份缺失，无法恢复旧版本：" + backup);
            PlainFile(journalPath);
            File.Delete(journalPath);
            return false;
        }
        DirectoryOnly(backup);
        string oldReceipt = Path.Combine(backup, "receipt.old");
        string oldState = Path.Combine(backup, "release.old");
        bool changed = false;
        foreach (string name in AppOnlyFiles) {
            string prior = Path.Combine(backup, name);
            if (!File.Exists(prior)) continue;
            PlainFile(prior);
            string dst = Path.Combine(target, name);
            PlainFile(dst);
            File.Copy(prior, dst, true);
            changed = true;
        }
        if (File.Exists(oldReceipt)) {
            PlainFile(oldReceipt);
            File.Copy(oldReceipt, Path.Combine(target, Receipt), true);
            changed = true;
        }
        if (File.Exists(oldState)) {
            PlainFile(oldState);
            File.Copy(oldState, releasePath, true);
            changed = true;
        }
        if (!changed) {
            if (refreshRegistration != null) refreshRegistration();
            DeleteBackupDir(backup);
            PlainFile(journalPath);
            File.Delete(journalPath);
            return false;
        }
        Dictionary<string, string> owned = Owned(Path.Combine(target, Receipt));
        foreach (string name in AppOnlyFiles) {
            string path = Path.Combine(target, name);
            PlainFile(path);
            if (!owned.ContainsKey(name) || Hash(path) != owned[name])
                throw new IOException("回滚后主程序文件校验失败，保留备份待重试：" + name);
        }
        ReleaseState restored = ReadReleaseState(releasePath);
        if (restored.Sequence != journal.PriorSequence || restored.Version != journal.PriorVersion)
            throw new IOException("回滚后的版本记录与预期不一致，保留备份待重试。");
        restored.FailedVersion = journal.Version;
        restored.FailedSequence = journal.Sequence;
        string fresh = Path.Combine(target, ".miku-release-" + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            WriteReleaseState(fresh, restored);
            File.Replace(fresh, releasePath, null);
        } finally {
            if (File.Exists(fresh)) File.Delete(fresh);
        }
        if (refreshRegistration != null) refreshRegistration();
        DeleteBackupDir(backup);
        PlainFile(journalPath);
        File.Delete(journalPath);
        return true;
    }
}
