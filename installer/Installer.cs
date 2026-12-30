
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    const string Build = "18336138";
    const string DataDir = "ENA-4-DreamBBQ_Data";
    const string BackupDir = "ENA-KO-backups";
    const string PackageResource = "EnaKo.Payload";
    const string FontLicenseResource = "EnaKo.GalmuriLicense";

    sealed class Entry
    {
        public string Path, Hash, StockHash, Delta;
        public long Length;
    }

    sealed class Change
    {
        public Entry Entry;
        public string Before;
    }


    const string Version = PatchBuildInfo.Version;
    static readonly string LogDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ENA-KO", "Logs");
    [ThreadStatic] static OperationLog log;

    sealed class PatchError : IOException
    {
        public readonly string Code;
        public PatchError(string code, string message, Exception cause = null) : base(message, cause) { Code = code; }
    }

    sealed class OperationLog : IDisposable
    {
        StreamWriter writer;
        public string FileName { get; private set; }
        public string Failure { get; private set; }

        public OperationLog()
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                FileName = Path.Combine(LogDirectory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log");
                writer = new StreamWriter(new FileStream(FileName, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
                writer.AutoFlush = true;
            }
            catch (Exception ex) { Failure = ex.Message; }
        }

        public void Write(string message)
        {
            try { if (writer != null) writer.WriteLine(DateTimeOffset.Now.ToString("O") + " " + message); }
            catch (Exception ex) { Failure = ex.Message; }
        }

        public void Dispose()
        {
            try { if (writer != null) writer.Dispose(); }
            catch (Exception ex) { Failure = ex.Message; }
        }
    }

    sealed class Result
    {
        public bool Success;
        public string Text, LogPath, LogFailure;
        public string Details()
        {
            if (!String.IsNullOrEmpty(LogFailure)) return Text + "\r\n\r\n진단 로그 기록 실패: " + LogFailure;
            if (!String.IsNullOrEmpty(LogPath)) return Text + "\r\n\r\n진단 로그: " + LogPath;
            return Text;
        }
    }

    static void Trace(string message) { if (log != null) log.Write(message); }

    static PatchError Explain(Exception error)
    {
        var relevant = error as PatchError;
        if (relevant != null) return relevant;
        var native = error.HResult & 0xffff;
        if (error is InvalidDataException)
            return new PatchError("PACKAGE", "설치기 안의 패치 데이터를 읽을 수 없습니다. 설치기를 다시 다운로드하세요.", error);
        if (error is PathTooLongException)
            return new PatchError("PATH_LENGTH", "경로가 너무 깁니다. Steam에서 더 짧은 경로의 라이브러리로 게임을 옮긴 뒤 다시 시도하세요.", error);
        if (error is UnauthorizedAccessException || native == 5)
            return new PatchError("ACCESS_DENIED", "게임 폴더에 쓸 수 없습니다. 폴더가 읽기 전용인지 확인하세요. 설치 폴더에 관리자 권한이 필요한 경우 설치기를 관리자 권한으로 실행하세요.", error);
        if (native == 32 || native == 33 || native == 1224)
            return new PatchError("FILE_LOCKED", "다른 프로그램이 게임 파일을 사용 중입니다. 게임, Steam의 다운로드·검사 작업, 에셋 편집기를 종료하고 다시 시도하세요.", error);
        if (native == 112 || native == 39)
            return new PatchError("DISK_SPACE", "게임이 설치된 드라이브의 여유 공간이 부족합니다. 공간을 확보하고 다시 시도하세요.", error);
        if (error is IOException)
            return new PatchError("IO_ERROR", "파일 작업에 실패했습니다. 다음 Windows 오류와 진단 로그를 확인하세요.\r\n" + error.Message, error);
        return new PatchError("UNEXPECTED", "예상하지 못한 오류가 발생했습니다. 진단 로그를 확인하세요.\r\n" + error.Message, error);
    }

    static Result Run(string mode, string folder)
    {
        var writer = new OperationLog();
        log = writer;
        var result = new Result();
        try
        {
            Trace("ENA-KO " + Version + ", supported Steam build=" + Build + ", operation=" + mode);
            Trace("Windows=" + Environment.OSVersion.VersionString + ", CLR=" + Environment.Version + ", selected folder=" + folder);
            result.Text = Execute(folder, mode == "--restore", mode == "--check");
            result.Success = true;
            Trace("SUCCESS: " + result.Text);
        }
        catch (Exception ex)
        {
            var failure = Explain(ex);
            Trace("FAILURE [" + failure.Code + "] " + failure);
            result.Text = "[" + failure.Code + "] " + failure.Message;
        }
        finally
        {
            writer.Dispose();
            result.LogPath = writer.FileName;
            result.LogFailure = writer.Failure;
            log = null;
        }
        return result;
    }

    [STAThread]
    static int Main(string[] args)
    {
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        if (args.Length != 0)
        {
            if ((args.Length != 2 && args.Length != 3) || !new[] { "--check", "--apply", "--restore" }.Contains(args[0])) return 2;
            var result = Run(args[0], args[1]);
            if (args.Length == 3)
            {
                try { File.WriteAllText(args[2], result.Details(), Encoding.UTF8); }
                catch (Exception) { return 3; }
            }
            return result.Success ? 0 : 1;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InstallerForm());
        return 0;
    }

    sealed class InstallerForm : Form
    {
        readonly ComboBox folder = new ComboBox();
        readonly Label status = new Label();
        readonly FlowLayoutPanel buttons = new FlowLayoutPanel();
        bool busy;

        public InstallerForm()
        {
            Text = "ENA: Dream BBQ 한국어 패치 " + Version;
            ClientSize = new Size(680, 264);
            MinimumSize = new Size(580, 275);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Malgun Gothic", 9);
            AutoScaleMode = AutoScaleMode.Font;
            Controls.Add(new Label { Text = "Steam 빌드 " + Build + " · UI 및 대사 한국어 패치", Location = new Point(16, 13), AutoSize = true });
            Controls.Add(new Label { Text = "게임 설치 폴더", Location = new Point(16, 45), AutoSize = true });
            folder.SetBounds(16, 70, 540, 28);
            folder.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var candidates = FindInstalls();
            folder.Items.AddRange(candidates.Cast<object>().ToArray());
            if (candidates.Count == 1) folder.SelectedIndex = 0;
            Controls.Add(folder);
            var browse = new Button { Text = "찾아보기…", Location = new Point(563, 67), Size = new Size(101, 30), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            browse.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "ENA-4-DreamBBQ.exe가 들어 있는 폴더를 선택하세요.";
                    if (Directory.Exists(folder.Text)) dialog.SelectedPath = folder.Text;
                    if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
                }
            };
            Controls.Add(browse);
            status.SetBounds(16, 111, 648, 63);
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            status.Text = candidates.Count > 1 ? "Steam 라이브러리에서 설치본을 여러 개 찾았습니다. 적용할 폴더를 선택하세요."
                : candidates.Count == 0 ? "설치 경로를 자동으로 찾지 못했습니다. 찾아보기로 게임 폴더를 선택하세요."
                : "게임을 종료한 상태에서 적용하세요. 바뀌는 파일은 적용 전에 백업합니다.";
            Controls.Add(status);
            buttons.SetBounds(16, 180, 648, 46);
            buttons.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            buttons.WrapContents = false;
            AddButton("설치 상태 확인", async delegate { await StartOperation("--check"); });
            AddButton("한국어 패치 적용", async delegate { await StartOperation("--apply"); });
            AddButton("직전 적용 복구", async delegate { await StartOperation("--restore"); });
            AddButton("로그 폴더 열기", delegate
            {
                try { Directory.CreateDirectory(LogDirectory); Process.Start(new ProcessStartInfo(LogDirectory) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, Explain(ex).Message, Text); }
            });
            Controls.Add(buttons);
            var license = new LinkLabel { Text = "갈무리11 글꼴 라이선스", Location = new Point(16, 229),
                AutoSize = true, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            license.LinkClicked += delegate
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(FontLicenseResource))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                using (var dialog = new Form { Text = "갈무리11 · SIL Open Font License 1.1",
                    Size = new Size(660, 500), StartPosition = FormStartPosition.CenterParent })
                {
                    dialog.Controls.Add(new TextBox { Text = reader.ReadToEnd().Replace("&copy;", "©").Replace("\r\n", "\n").Replace("\n", "\r\n"),
                        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill });
                    dialog.ShowDialog(this);
                }
            };
            Controls.Add(license);
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (busy) { e.Cancel = true; status.Text = "파일 작업이 끝난 뒤 창을 닫을 수 있습니다."; }
            };
        }

        void AddButton(string text, EventHandler action)
        {
            var button = new Button { Text = text, Size = new Size(125, 34) };
            button.Click += action;
            buttons.Controls.Add(button);
        }

        async Task StartOperation(string mode)
        {
            if (busy) return;
            busy = true;
            var location = folder.Text;
            folder.Enabled = false;
            buttons.Enabled = false;
            UseWaitCursor = true;
            status.Text = mode == "--restore" ? "백업과 현재 게임 파일을 확인하는 중입니다."
                : "게임 파일과 패치 상태를 확인하는 중입니다.";
            try
            {
                var result = await Task.Run(() => Run(mode, location));
                status.Text = result.Text.Split('\r', '\n')[0];
                MessageBox.Show(this, result.Details(), Text, MessageBoxButtons.OK,
                    result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Error);
            }
            finally { folder.Enabled = true; buttons.Enabled = true; UseWaitCursor = false; busy = false; }
        }
    }

    static List<string> FindInstalls()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var special in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            var dir = Environment.GetFolderPath(special);
            if (!String.IsNullOrEmpty(dir)) roots.Add(Path.Combine(dir, "Steam"));
        }
        foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
        {
            try
            {
                var value = Registry.GetValue(key, "SteamPath", null) as string ?? Registry.GetValue(key, "InstallPath", null) as string;
                if (!String.IsNullOrWhiteSpace(value)) roots.Add(value);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        foreach (var root in roots.ToArray())
        {
            try
            {
                var libraries = Path.Combine(root, @"steamapps\libraryfolders.vdf");
                if (!File.Exists(libraries)) continue;
                foreach (Match match in Regex.Matches(File.ReadAllText(libraries), "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
                    roots.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }
        foreach (var root in roots)
        {
            try
            {
                var manifest = Path.Combine(root, @"steamapps\appmanifest_2134320.acf");
                var installName = File.Exists(manifest) ? VdfValue(File.ReadAllText(manifest), "installdir") : null;
                if (String.IsNullOrEmpty(installName)) installName = "ENA Dream BBQ";
                var folder = Path.GetFullPath(Path.Combine(root, "steamapps", "common", installName));
                if (File.Exists(FullPath(folder, "ENA-4-DreamBBQ.exe"))) found.Add(folder);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }
        return found.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }
    static string VdfValue(string value, string key)
    {
        return Regex.Match(value, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase).Groups[1].Value;
    }


    static string ValidateRoot(string input)
    {
        if (String.IsNullOrWhiteSpace(input))
            throw new PatchError("PATH_EMPTY", "게임 설치 폴더를 선택하세요. Steam 라이브러리에서 게임을 우클릭한 뒤 관리 → 로컬 파일 찾아보기를 사용할 수 있습니다.");
        string root;
        try
        {
            root = new DirectoryInfo(Path.GetFullPath(input.Trim().Trim('"'))).FullName;
            var volume = Path.GetPathRoot(root);
            if (root.Length > volume.Length) root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (String.Equals(Path.GetFileName(root), "ENA-4-DreamBBQ.exe", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar)), DataDir, StringComparison.OrdinalIgnoreCase))
                root = Directory.GetParent(root).FullName;
        }
        catch (Exception ex)
        {
            if (!(ex is ArgumentException) && !(ex is NotSupportedException)) throw;
            throw new PatchError("PATH_INVALID", "경로 형식을 확인하세요. ENA-4-DreamBBQ.exe가 들어 있는 폴더를 선택하면 됩니다.", ex);
        }
        if (!File.Exists(FullPath(root, "ENA-4-DreamBBQ.exe")) || !Directory.Exists(FullPath(root, DataDir)))
            throw new PatchError("GAME_NOT_FOUND", "이 폴더에서 ENA: Dream BBQ를 찾을 수 없습니다. Steam → 관리 → 로컬 파일 찾아보기로 열린 폴더를 선택하세요.");

        Trace("Normalized game folder=" + root);
        var parent = Directory.GetParent(root);
        if (parent != null && parent.Parent != null && String.Equals(parent.Name, "common", StringComparison.OrdinalIgnoreCase))
        {
            var manifest = Path.Combine(parent.Parent.FullName, "appmanifest_2134320.acf");
            if (File.Exists(manifest))
            {
                var info = File.ReadAllText(manifest);
                var installDir = VdfValue(info, "installdir");
                if (String.IsNullOrEmpty(installDir) || String.Equals(installDir, Path.GetFileName(root), StringComparison.OrdinalIgnoreCase))
                {
                    var build = VdfValue(info, "buildid");
                    Trace("Steam metadata=" + manifest + ", detected build=" + build);
                    if (!String.IsNullOrEmpty(build) && build != Build)
                        throw new PatchError("UNSUPPORTED_BUILD", "현재 Steam 빌드는 " + build + "이며 이 패치는 " + Build + "용입니다. 현재 빌드에 맞는 패치를 사용하세요.");
                }
            }
        }
        Trace("File hashes determine compatibility even when Steam metadata is unavailable.");
        return root;
    }

    static string Execute(string input, bool restore, bool check)
    {
        var root = ValidateRoot(input);
        var data = FullPath(root, DataDir);
        var backups = FullPath(root, BackupDir);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(PackageResource))
        {
            if (stream == null) throw new PatchError("PACKAGE", "설치기에 패치 데이터가 없습니다. 설치기를 다시 다운로드하세요.");
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var manifest = ReadManifest(zip);
                if (check)
                {
                    CheckInterrupted(backups);
                    var pending = ValidateInstalled(data, manifest);
                    return pending.Count == 0 ? "이미 이 버전이 적용돼 있습니다." : "지원 파일을 확인했습니다. 교체할 파일: " + pending.Count + "개.";
                }
                var running = Process.GetProcessesByName("ENA-4-DreamBBQ");
                try
                {
                    if (running.Length != 0)
                        throw new PatchError("GAME_RUNNING", "게임이 실행 중입니다. 게임을 완전히 종료한 뒤 다시 시도하세요.");
                }
                finally { foreach (var proc in running) proc.Dispose(); }
                if (restore && !Directory.Exists(backups))
                    throw new PatchError("NO_BACKUP", "복구할 백업이 없습니다. 수동으로 설치했다면 직접 보관한 원본 파일을 사용하세요.");
                Directory.CreateDirectory(backups);
                using (AcquireLock(backups))
                {
                    if (restore) return Restore(data, backups, manifest);
                    CheckInterrupted(backups);
                    return Apply(data, backups, zip, manifest);
                }
            }
        }
    }

    static FileStream AcquireLock(string backups)
    {
        try { return new FileStream(FullPath(backups, "operation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex)
        {
            if ((ex.HResult & 0xffff) != 32 && (ex.HResult & 0xffff) != 33) throw;
            throw new PatchError("INSTALLER_BUSY", "같은 폴더에서 다른 설치기 작업이 진행 중입니다. 해당 작업이 끝난 뒤 다시 시도하세요.", ex);
        }
    }

    static string LatestSnapshot(string backups)
    {
        if (!Directory.Exists(backups)) return null;
        return Directory.GetDirectories(backups)
            .OrderByDescending(p => Path.GetFileName(p), StringComparer.Ordinal)
            .FirstOrDefault(p => File.Exists(FullPath(p, "backup.tsv")) && !File.Exists(FullPath(p, "restored")));
    }

    static void CheckInterrupted(string backups)
    {
        var snapshot = LatestSnapshot(backups);
        if (snapshot == null || !File.Exists(FullPath(snapshot, "journal-v2")) || File.Exists(FullPath(snapshot, "applied"))) return;
        Trace("Unfinished installation snapshot=" + snapshot);
        throw new PatchError("RECOVERY_REQUIRED", "이전에 중단된 설치의 백업이 있습니다. 직전 적용 복구를 눌러 상태를 되돌린 뒤 다시 적용하세요.\r\n백업: " + snapshot);
    }

    static long RequiredSpace(IEnumerable<Change> pending, string data, bool restore, string snapshot)
    {
        long preparation = 0, temporary = 0;
        foreach (var change in pending)
        {
            var existing = new FileInfo(FullPath(data, change.Entry.Path)).Length;
            var incoming = restore ? new FileInfo(FullPath(snapshot, change.Entry.Path)).Length : change.Entry.Length;
            preparation = checked(preparation + existing + (restore ? 0 : incoming));
            temporary = Math.Max(temporary, Math.Max(existing, incoming));
        }
        return checked(preparation + temporary + 1024 * 1024);
    }

    static void CheckSpace(string folder, long required)
    {
        var drive = Path.GetPathRoot(folder);
        if (String.IsNullOrEmpty(drive) || drive.StartsWith(@"\\")) { Trace("Free space not prechecked for network path."); return; }
        long available;
        try { available = new DriveInfo(drive).AvailableFreeSpace; }
        catch (IOException ex) { Trace("Free space unavailable: " + ex.Message); return; }
        catch (UnauthorizedAccessException ex) { Trace("Free space unavailable: " + ex.Message); return; }
        Trace("Disk: available=" + available + " bytes, required=" + required + " bytes");
        if (available < required)
            throw new PatchError("DISK_SPACE", "게임 드라이브의 여유 공간이 부족합니다. 백업과 교체에 약 " +
                ((required + 1048575L) / 1048576L) + " MiB가 필요합니다. 공간을 확보한 뒤 다시 시도하세요.");
    }

    static void EnsureWritableTargets(string data, IEnumerable<Change> pending)
    {
        foreach (var c in pending)
            if ((File.GetAttributes(FullPath(data, c.Entry.Path)) & FileAttributes.ReadOnly) != 0)
                throw new PatchError("READ_ONLY", "다음 게임 파일이 읽기 전용입니다. 파일 속성에서 읽기 전용을 해제한 뒤 다시 시도하세요.\r\n" + c.Entry.Path);
    }
    static List<Entry> ReadManifest(ZipArchive zip)
    {
        var list = new List<Entry>();
        var entry = zip.GetEntry("manifest.txt");
        if (entry == null) throw new InvalidDataException("Missing manifest.txt");
        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var fields = line.Split('\t');
                long length;
                if (fields.Length != 4 || !Regex.IsMatch(fields[0], @"^(?:[A-Za-z0-9_.-]+/)*[A-Za-z0-9_.-]+$") ||
                    fields[0].Split('/').Any(x => x == "." || x == "..") ||
                    !Regex.IsMatch(fields[1], "^[0-9a-f]{64}$") || !Regex.IsMatch(fields[2], "^[0-9a-f]{64}$") ||
                    !long.TryParse(fields[3], out length) || length <= 0)
                    throw new InvalidDataException("Invalid package manifest row");
                list.Add(new Entry { Path = fields[0], Hash = fields[1], StockHash = fields[2],
                    Length = length, Delta = "delta/" + list.Count + ".bin" });
            }
        }
        if (list.Count != 6 || list.Select(x => x.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
            throw new InvalidDataException("패치 파일 목록이 올바르지 않습니다.");
        return list;
    }

    static string FullPath(string folder, string relative)
    {
        var path = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
        if (path.Length < 240 || path.StartsWith(@"\\?\")) return path;
        if (path.StartsWith(@"\\")) return @"\\?\UNC\" + path.Substring(2);
        return @"\\?\" + path;
    }

    static List<Change> ValidateInstalled(string data, List<Entry> manifest)
    {
        var pending = new List<Change>();
        foreach (var entry in manifest)
        {
            var path = FullPath(data, entry.Path);
            if (!File.Exists(path)) throw new PatchError("FILE_MISSING", "게임 파일이 없습니다.\r\n" + entry.Path +
                "\r\nSteam → 속성 → 설치된 파일 → 게임 파일 무결성 검사를 실행한 뒤 다시 시도하세요.");
            var hash = HashFile(path);
            Trace("Installed " + entry.Path + " SHA256=" + hash + ", target=" + entry.Hash);
            if (hash == entry.Hash) continue;
            if (hash != entry.StockHash) throw new PatchError("FILE_MISMATCH",
                "지원 목록과 다른 게임 파일입니다.\r\n" + entry.Path +
                "\r\n다른 모드가 적용돼 있다면 원본을 복구하세요. 의도한 변경이 없다면 Steam에서 게임 파일 무결성을 검사하세요.");
            pending.Add(new Change { Entry = entry, Before = hash });
        }
        return pending;
    }


    static string Apply(string data, string backups, ZipArchive zip, List<Entry> manifest)
    {
        var pending = ValidateInstalled(data, manifest);
        if (pending.Count == 0) return "이미 이 버전이 적용돼 있습니다.";
        EnsureWritableTargets(data, pending);
        CheckSpace(data, RequiredSpace(pending, data, false, null));
        using (var staged = new PreparedFiles(backups, data, pending, zip))
            return CommitPatch(data, backups, pending, staged);
    }

    static string CommitPatch(string data, string backups, List<Change> pending, PreparedFiles staged)
    {
        var snapshot = FullPath(backups, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(snapshot);
        Trace("Snapshot=" + snapshot);
        foreach (var c in pending)
        {
            Trace("Backing up " + c.Entry.Path);
            var backup = FullPath(snapshot, c.Entry.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            File.Copy(FullPath(data, c.Entry.Path), backup, false);
            if (HashFile(backup) != c.Before)
                throw new PatchError("BACKUP_INVALID", "백업 파일의 해시가 일치하지 않습니다. 디스크 상태를 확인한 뒤 다시 시도하세요.\r\n" + c.Entry.Path);
        }
        var journal = FullPath(snapshot, "backup.tsv");
        File.WriteAllText(FullPath(snapshot, "journal-v2"), Version, Encoding.UTF8);
        using (var stream = new FileStream(journal + ".pending", FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            using (var writer = new StreamWriter(stream, Encoding.UTF8, 4096, true))
                foreach (var c in pending) writer.WriteLine(c.Entry.Path + "\t" + c.Before + "\t" + c.Entry.Hash);
            stream.Flush(true);
        }
        File.Move(journal + ".pending", journal);

        try
        {
            ChangeFiles(data, staged, snapshot, pending, false);
        }
        catch (PatchError ex)
        {
            if (ex.Code != "ROLLBACK_FAILED") RecordReturnedToBackup(data, snapshot, pending);
            throw;
        }
        try { File.WriteAllText(FullPath(snapshot, "applied"), DateTime.UtcNow.ToString("O")); }
        catch (Exception ex)
        {
            throw new PatchError("RECOVERY_REQUIRED", "파일은 교체됐으나 완료 기록을 저장하지 못했습니다. 직전 적용 복구를 실행한 뒤 다시 적용하세요.\r\n백업: " + snapshot, ex);
        }
        return "한국어 패치를 적용했습니다. 교체: " + pending.Count + "개.\r\n백업 폴더: " + snapshot;
    }

    static void RecordReturnedToBackup(string data, string snapshot, IEnumerable<Change> pending)
    {
        try
        {
            if (pending.All(c => HashFile(FullPath(data, c.Entry.Path)) == c.Before))
                File.WriteAllText(FullPath(snapshot, "restored"), DateTime.UtcNow.ToString("O"));
        }
        catch (Exception ex) { Trace("Could not mark snapshot as rolled back: " + ex); }
    }

    static string Restore(string data, string backups, List<Entry> manifest)
    {
        var snapshot = LatestSnapshot(backups);
        if (snapshot == null)
            throw new PatchError("NO_BACKUP", "이 설치기로 복구할 백업이 없습니다. 수동으로 설치했다면 직접 보관한 원본 파일을 사용하세요.");
        Trace("Restore snapshot=" + snapshot);
        var versioned = File.Exists(FullPath(snapshot, "journal-v2"));
        var pending = new List<Change>();
        var found = new HashSet<string>();
        foreach (var line in File.ReadAllLines(FullPath(snapshot, "backup.tsv"), Encoding.UTF8))
        {
            var fields = line.Split('\t');
            if (fields.Length != (versioned ? 3 : 2) || !found.Add(fields[0]))
                throw new PatchError("BACKUP_INVALID", "백업 목록이 손상되었습니다. 백업 폴더를 보관하고 진단 로그를 확인하세요.\r\n" + snapshot);
            var e = manifest.SingleOrDefault(m => m.Path == fields[0]);
            if (e == null || e.StockHash != fields[1])
                throw new PatchError("BACKUP_INVALID", "이 설치기의 지원 목록과 일치하지 않는 백업입니다. 해당 백업을 만든 설치기를 사용하세요.\r\n" + fields[0]);
            if (versioned && fields[2] != e.Hash)
                throw new PatchError("BACKUP_VERSION", "다른 버전의 설치기가 만든 백업입니다. 해당 백업을 만든 설치기를 사용하세요.\r\n" + fields[0]);
            var saved = FullPath(snapshot, e.Path);
            if (!File.Exists(saved) || HashFile(saved) != fields[1])
                throw new PatchError("BACKUP_INVALID", "백업 파일이 없거나 변경되었습니다. 백업 폴더를 보관하고 진단 로그를 확인하세요.\r\n" + e.Path);
            var target = FullPath(data, e.Path);
            if (!File.Exists(target))
                throw new PatchError("RESTORE_CONFLICT", "현재 게임 파일이 없어 직전 상태를 안전하게 확인할 수 없습니다. Steam에서 파일 무결성을 확인하세요.\r\n" + e.Path);
            var current = HashFile(target);
            Trace("Restore " + e.Path + " current=" + current + ", backup=" + fields[1] + ", expected patched=" + e.Hash);
            if (current == fields[1]) continue;
            if (current != e.Hash)
                throw new PatchError("RESTORE_CONFLICT", "백업 당시와 다른 파일이 설치돼 있어 중단했습니다. 이 백업을 만든 설치기와 현재 적용된 패치 버전을 확인하세요.\r\n" + e.Path);
            pending.Add(new Change { Entry = e, Before = fields[1] });
        }
        if (found.Count == 0) throw new PatchError("BACKUP_INVALID", "백업 목록이 비어 있습니다.\r\n" + snapshot);
        if (pending.Count != 0)
        {
            EnsureWritableTargets(data, pending);
            CheckSpace(data, RequiredSpace(pending, data, true, snapshot));
            using (var staged = new PreparedFiles(backups, data, pending, null))
                ChangeFiles(data, staged, snapshot, pending, true);
        }
        File.WriteAllText(FullPath(snapshot, "restored"), DateTime.UtcNow.ToString("O"));
        return pending.Count == 0 ? "파일이 이미 적용 전 상태입니다. 백업의 복구 기록을 정리했습니다."
            : "직전 적용 전 상태로 복구했습니다. 교체: " + pending.Count + "개.";
    }

    static void ChangeFiles(string data, PreparedFiles staged, string snapshot, List<Change> pending, bool restore)
    {
        var completed = new List<Change>();
        Change active = null;
        try
        {
            foreach (var c in pending)
            {
                active = c;
                var target = FullPath(data, c.Entry.Path);
                var expected = restore ? c.Entry.Hash : c.Before;
                var next = restore ? c.Before : c.Entry.Hash;
                Trace((restore ? "Restoring " : "Applying ") + c.Entry.Path);
                if (HashFile(target) != expected)
                    throw new PatchError("FILE_CHANGED", "작업 도중 게임 파일이 바뀌었습니다. Steam의 업데이트와 다른 패치 작업이 끝난 뒤 다시 시도하세요.");
                if (restore)
                {
                    using (var input = File.OpenRead(FullPath(snapshot, c.Entry.Path)))
                        ReplaceFile(target, input, next);
                }
                else ReplaceFile(target, staged.Read(c.Entry), next);
                completed.Add(c);
                if (HashFile(target) != next)
                    throw new PatchError("VERIFY_FAILED", "교체한 게임 파일의 해시가 일치하지 않습니다. 진단 로그를 확인하세요.");
            }
        }
        catch (Exception ex)
        {
            var failures = new List<string>();
            if (active != null && !completed.Contains(active))
            {
                try
                {
                    var hash = HashFile(FullPath(data, active.Entry.Path));
                    if (hash == (restore ? active.Before : active.Entry.Hash)) completed.Add(active);
                }
                catch (Exception inspect) { Trace("Could not inspect uncompleted target " + active.Entry.Path + ": " + inspect.Message); }
            }
            foreach (var c in completed.AsEnumerable().Reverse())
            {
                try
                {
                    var target = FullPath(data, c.Entry.Path);
                    if (HashFile(target) != (restore ? c.Before : c.Entry.Hash))
                        throw new IOException("File changed since replacement.");
                    if (restore) ReplaceFile(target, staged.Read(c.Entry), c.Entry.Hash);
                    else
                    {
                        using (var input = File.OpenRead(FullPath(snapshot, c.Entry.Path)))
                            ReplaceFile(target, input, c.Before);
                    }
                    if (HashFile(target) != (restore ? c.Entry.Hash : c.Before)) throw new IOException("Rollback hash mismatch.");
                    Trace("Rolled back " + c.Entry.Path);
                }
                catch (Exception rollback) { failures.Add(c.Entry.Path); Trace("Rollback error " + c.Entry.Path + ": " + rollback); }
            }
            var fault = Explain(ex);
            var message = fault.Message + (active == null ? "" : "\r\n문제 파일: " + active.Entry.Path);
            if (failures.Count != 0)
                throw new PatchError("ROLLBACK_FAILED", message + "\r\n자동 복구하지 못한 파일: " + String.Join(", ", failures) +
                    "\r\n게임을 실행하기 전에 파일 잠금을 해제하고 직전 적용 복구를 실행하세요.\r\n백업: " + snapshot, ex);
            throw new PatchError(fault.Code, message + (completed.Count == 0 ? "" : "\r\n이번 작업에서 먼저 교체한 파일은 원래대로 되돌렸습니다."), ex);
        }
    }

    sealed class PreparedFiles : IDisposable
    {
        readonly Dictionary<Entry, FileStream> files = new Dictionary<Entry, FileStream>();

        public PreparedFiles(string backups, string data, IEnumerable<Change> pending, ZipArchive zip)
        {
            try
            {
                foreach (var change in pending)
                {
                    var entry = change.Entry;
                    var temp = FullPath(backups, "prepared-" + Guid.NewGuid().ToString("N") + ".tmp");
                    var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite,
                        FileShare.None, 65536, FileOptions.DeleteOnClose);
                    files.Add(entry, output);
                    using (var input = File.OpenRead(FullPath(data, entry.Path)))
                    {
                        var expected = zip == null ? entry.Hash : change.Before;
                        if (Hash(input) != expected)
                            throw new PatchError("FILE_CHANGED", "작업 도중 게임 파일이 바뀌었습니다.\r\n" + entry.Path);
                        input.Position = 0;
                        if (zip == null) input.CopyTo(output);
                        else WritePatchedFile(zip, entry, input, output);
                    }
                    if (Hash(Read(entry)) != entry.Hash)
                        throw new PatchError("VERIFY_FAILED", "준비한 파일이 예상한 내용과 일치하지 않습니다.\r\n" + entry.Path);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public Stream Read(Entry entry)
        {
            var file = files[entry];
            file.Position = 0;
            return file;
        }

        public void Dispose()
        {
            foreach (var file in files.Values) file.Dispose();
        }
    }

    static void WritePatchedFile(ZipArchive zip, Entry entry, Stream input, Stream output)
    {
        var item = zip.Entries.SingleOrDefault(x => x.FullName.Replace('\\', '/') == entry.Delta);
        if (item == null) throw new InvalidDataException("Missing delta: " + entry.Path);
        using (var delta = item.Open())
        {
            if (entry.Path.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
            {
                using (var decoded = UnityBundle.Decode(input))
                    BinaryDelta.Apply(decoded, delta, output, entry.Length);
            }
            else BinaryDelta.Apply(input, delta, output, entry.Length);
        }
    }

    static void ReplaceFile(string target, Stream contents, string sha)
    {
        var temp = Path.Combine(Path.GetDirectoryName(target), ".ena-ko-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                contents.CopyTo(output);
                output.Flush(true);
            }
            if (HashFile(temp) != sha) throw new IOException("새 파일을 확인할 수 없습니다.\r\n" + target);
            File.Replace(temp, target, null);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) { Trace("Could not remove temporary file " + temp + ": " + ex.Message); }
        }
    }

    static string HashFile(string path) { using (var file = File.OpenRead(path)) return Hash(file); }
    static string Hash(Stream input)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }
}
