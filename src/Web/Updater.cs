using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Practice;

/// <summary>Where new versions go (null: next to this version) and whether the old version is removed after an update.</summary>
public record UpdateSettings(string? Folder = null, bool RemoveOld = true);

/// <summary>How an update is going, for the page. State: idle, downloading, checking, unzipping, starting or failed.</summary>
public record UpdateStatus(string State, int Percent = 0, string? Error = null, string? Folder = null);

/// <summary>What the last update did, for the page's notice: the old folder, and what happened to it (null while it's being removed).</summary>
public record UpdateDone(string From, string? Message);

/// <summary>Why an update stopped, in words for the page.</summary>
public class UpdateException(string message) : Exception(message);

/// <summary>
/// The options an old version passes to the new one it updated to: the old version's folder, its process (the new
/// one waits for it to stop, as both use the same address), and whether to remove the old folder once started.
/// </summary>
public record HandOver(string? UpdatedFrom = null, int? After = null, bool RemoveOld = false)
{
    public const string UpdatedFromOption = "--updated-from", AfterOption = "--after", RemoveOldOption = "--remove-old";

    /// <summary>The hand-over options in args, and the other options.</summary>
    public static (HandOver HandOver, string[] Options) Parse(string[] args)
    {
        var handOver = new HandOver();
        var rest = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == UpdatedFromOption && i + 1 < args.Length) handOver = handOver with { UpdatedFrom = args[++i] };
            else if (args[i] == AfterOption && i + 1 < args.Length && int.TryParse(args[i + 1], out var pid)) { handOver = handOver with { After = pid }; i++; }
            else if (args[i] == RemoveOldOption) handOver = handOver with { RemoveOld = true };
            else rest.Add(args[i]);
        }
        return (handOver, rest.ToArray());
    }
}

/// <summary>
/// The in-app update of the downloaded version, when you press "Update now":
/// 1. downloads this computer's zip from the GitHub release into the folder chosen in Settings (next to this version
///    unless you chose another);
/// 2. checks it against the SHA-256 that GitHub lists for that file, and stops if they differ;
/// 3. unzips it there as InterviewPractice-{version}, a new folder, so nothing this version uses is overwritten;
/// 4. starts the new version with the hand-over options, then stops. The new version waits for this one to stop,
///    starts on the same address (the open page reloads into it), and then moves this version's folder to the
///    Recycle Bin (Windows) or the Trash (Mac), or deletes it (Linux), if Settings say so and it is only the app.
/// Your work is in its own folder (see WorkFolder), which an update never touches. If anything fails before the new
/// version starts, this version keeps running and the page says what went wrong.
/// </summary>
public class Updater(HttpClient http, string workRoot, ILogger log, Action stopApp, string[] startOptions)
{
    const long MaxZip = 600L << 20; // a release zip is about 100 MB
    static readonly StringComparison PathCase = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>This version's folder.</summary>
    public static string AppFolder { get; } = Full(AppContext.BaseDirectory);

    /// <summary>Where new versions go unless you choose another folder: the folder this version's folder is in.</summary>
    public static string DefaultFolder => Path.GetDirectoryName(AppFolder) ?? AppFolder;

    public static string ProgramName => OperatingSystem.IsWindows() ? "InterviewPractice.exe" : "InterviewPractice";

    /// <summary>What happens to the old version, for the settings page.</summary>
    public static string RemoveLabel => OperatingSystem.IsWindows() ? "After updating, move the old version to the Recycle Bin"
        : OperatingSystem.IsMacOS() ? "After updating, move the old version to the Trash" : "After updating, delete the old version";

    /// <summary>Set in a new version that an update started: what happened to the old folder.</summary>
    public static UpdateDone? Done { get; set; }

    readonly Lock gate = new();
    UpdateStatus status = new("idle");

    public UpdateStatus Status { get { lock (gate) return status; } }
    void Set(UpdateStatus s) { lock (gate) status = s; }

    string SettingsFile => Path.Combine(workRoot, "settings.json");

    public UpdateSettings Settings()
    {
        try { return JsonSerializer.Deserialize<UpdateSettings>(File.ReadAllText(SettingsFile), Problems.Json) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>The folder new versions go in: the chosen one if it's still there, otherwise next to this version.</summary>
    public static string FolderFor(UpdateSettings s) =>
        s.Folder is { Length: > 0 } f && Directory.Exists(f) && !IsInside(Full(f), AppFolder) ? Full(f) : DefaultFolder;

    /// <summary>Saves the settings; returns why not if the folder can't be used.</summary>
    public string? Save(UpdateSettings s)
    {
        string? folder = null;
        if (!string.IsNullOrWhiteSpace(s.Folder))
        {
            var f = s.Folder.Trim();
            if (!Path.IsPathFullyQualified(f)) return "Give the full path of a folder.";
            f = Full(f);
            if (!Directory.Exists(f)) return "That folder doesn't exist.";
            if (IsInside(f, AppFolder)) return "That folder is inside this version's folder, which an update removes. Choose another one.";
            if (!CanWrite(f)) return "The app can't save files in that folder. Choose another one.";
            if (!Same(f, DefaultFolder)) folder = f; // the default follows the app's folder
        }
        WorkStore.Write(SettingsFile, JsonSerializer.Serialize(new UpdateSettings(folder, s.RemoveOld), Problems.Json));
        return null;
    }

    /// <summary>Starts updating to the version in the background; false if an update is already going.</summary>
    public bool Start(NewVersion version)
    {
        lock (gate)
        {
            if (status.State is not ("idle" or "failed")) return false;
            status = new("downloading");
        }
        _ = Task.Run(() => InstallAsync(version));
        return true;
    }

    async Task InstallAsync(NewVersion v)
    {
        var settings = Settings();
        var folder = FolderFor(settings);
        var zip = Path.Combine(folder, $"InterviewPractice-{v.Version}.zip.download");
        try
        {
            if (v.Download is null || v.Sha256 is null) throw new UpdateException("This release can't be installed from the app. Download it yourself.");
            log.LogInformation("Updating to {Version} in {Folder}", v.Version, folder);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(20));
            await DownloadAsync(http, v.Download, zip, p => Set(new("downloading", p, Folder: folder)), timeout.Token);
            Set(new("checking", 100, Folder: folder));
            if (!HashMatches(zip, v.Sha256))
                throw new UpdateException("The download doesn't match the release's SHA-256, so it wasn't used. Try again later, or download it yourself.");
            Set(new("unzipping", 100, Folder: folder));
            var app = Unzip(zip, folder, v.Version);
            TryDelete(zip);
            Set(new("starting", 100, Folder: app));
            log.LogInformation("Starting version {Version} from {Folder}; this version stops", v.Version, app);
            var timer = Stopwatch.StartNew();
            StartNew(app, AppFolder, settings.RemoveOld, startOptions);
            // A new program's first start can wait for the antivirus to scan it, on Windows up to half a minute.
            log.LogInformation("Version {Version} started after {Seconds} s", v.Version, timer.Elapsed.TotalSeconds.ToString("0.0"));
            await Task.Delay(1500); // so the page sees "starting" before this version stops
            stopApp();
        }
        catch (Exception e)
        {
            TryDelete(zip);
            var message = e switch
            {
                UpdateException => e.Message,
                UnauthorizedAccessException => $"The app can't save files in {folder}. Choose another folder in Settings.",
                HttpRequestException or TaskCanceledException => $"The download failed ({e.Message}). Check your internet connection and try again.",
                IOException => $"The update failed: {e.Message}",
                _ => $"The update failed: {e.Message}"
            };
            log.LogWarning(e, "Update to {Version} failed: {Message}", v.Version, message);
            Set(new("failed", 0, message, folder));
        }
    }

    /// <summary>Downloads url into file, saying the percentage done as it goes.</summary>
    public static async Task DownloadAsync(HttpClient http, string url, string file, Action<int> progress, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd($"InterviewPractice/{typeof(Updater).Assembly.GetName().Version?.ToString(3)}");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        if (total > MaxZip) throw new UpdateException("The download is much larger than a release, so it was stopped.");
        await using var from = await response.Content.ReadAsStreamAsync(token);
        await using var to = File.Create(file);
        var buffer = new byte[1 << 16];
        long done = 0;
        int read, last = -1;
        while ((read = await from.ReadAsync(buffer, token)) > 0)
        {
            await to.WriteAsync(buffer.AsMemory(0, read), token);
            done += read;
            if (done > MaxZip) throw new UpdateException("The download is much larger than a release, so it was stopped.");
            var percent = total > 0 ? (int)(done * 100 / total.Value) : 0;
            if (percent != last) progress(last = percent);
        }
    }

    public static bool HashMatches(string file, string sha256)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(stream)) == sha256.ToLowerInvariant();
    }

    /// <summary>
    /// Unzips a release (a zip with one InterviewPractice folder) into folder/InterviewPractice-{version}, or
    /// "… (2)" if that's taken, and returns that folder. It unzips beside it first, so a half-unzipped copy is never left.
    /// </summary>
    public static string Unzip(string zip, string folder, string version)
    {
        var staging = Path.Combine(folder, $".InterviewPractice-{version}-unzipping");
        TryDeleteFolder(staging);
        try
        {
            ZipFile.ExtractToDirectory(zip, staging); // refuses entries that would land outside staging
            var inner = Path.Combine(staging, "InterviewPractice");
            if (!File.Exists(Path.Combine(inner, ProgramName)))
                throw new UpdateException("The download doesn't contain the program. Download it yourself.");
            var target = Unique(Path.Combine(folder, $"InterviewPractice-{version}"));
            Directory.Move(inner, target);
            if (!OperatingSystem.IsWindows())
                foreach (var program in new[] { ProgramName, "createdump" }.Select(p => Path.Combine(target, p)).Where(File.Exists))
                    File.SetUnixFileMode(program, File.GetUnixFileMode(program) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            return target;
        }
        finally { TryDeleteFolder(staging); }
    }

    /// <summary>Starts the version in app, telling it which folder and process it replaces.</summary>
    public static void StartNew(string app, string oldFolder, bool removeOld, string[] options)
    {
        string[] handOver = [.. options, HandOver.UpdatedFromOption, oldFolder, HandOver.AfterOption, Environment.ProcessId.ToString(),
            .. removeOld ? [HandOver.RemoveOldOption] : Array.Empty<string>()];
        var program = Path.Combine(app, ProgramName);
        ProcessStartInfo start;
        if (OperatingSystem.IsWindows()) start = new(program);
        else
        {
            // On a Mac the app usually runs in a Terminal window, which ends this version's process group when it
            // closes; nohup in the background lets the new version outlive it. Its log file still records everything.
            start = new("/bin/sh");
            foreach (var a in new[] { "-c", "nohup \"$0\" \"$@\" >/dev/null 2>&1 &", program }) start.ArgumentList.Add(a);
        }
        foreach (var a in handOver) start.ArgumentList.Add(a);
        start.UseShellExecute = false;
        start.WorkingDirectory = app; // not the old folder, which couldn't be removed while it's a working directory on Windows
        using var process = Process.Start(start) ?? throw new UpdateException("The new version didn't start.");
    }

    /// <summary>Waits for a process to end, up to max.</summary>
    public static void WaitForExit(int pid, TimeSpan max)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.WaitForExit(max);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { } // already gone
    }

    /// <summary>
    /// Removes the old version's folder after an update, if it's only the app (see CanRemove). Returns what happened, in
    /// words for the page. Tries a few times, as Windows may still hold the old program's files for a moment.
    /// </summary>
    public static string RemoveOld(string old, string replacement, string workRoot)
    {
        if (CanRemove(old, replacement, workRoot) is { } reason) return $"The old version in {old} was left where it is: {reason}. You can delete it yourself.";
        for (int attempt = 1; ; attempt++)
        {
            try { return $"The old version in {old} {Remove(old)}."; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 5) { Thread.Sleep(1000); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"The old version in {old} couldn't be removed ({e.Message}). You can delete it yourself."; }
        }
    }

    // Files that a folder of the app can have besides the new version's own: .NET files of older versions, and the
    // files Windows and macOS leave in folders you open.
    static readonly string[] AppExtensions = [".dll", ".so", ".dylib", ".pdb", ".json", ".exe", ".md"];
    static readonly string[] SystemFiles = [".DS_Store", "Thumbs.db", "desktop.ini"];

    /// <summary>
    /// Why the old folder must stay, or null if it's only a copy of the app: its program, wwwroot and problems are there,
    /// and nothing else that the new version doesn't have, such as your own files or saved work (versions up to 1.5).
    /// Never a folder such as Downloads or Documents, the work folder, or a folder that holds the new version.
    /// </summary>
    public static string? CanRemove(string old, string replacement, string workRoot)
    {
        old = Full(old);
        replacement = Full(replacement);
        if (!Directory.Exists(old)) return "it isn't there anymore";
        if (Same(old, replacement) || IsInside(replacement, old) || IsInside(old, replacement)) return "the new version is in the same folder";
        if (Same(old, Full(workRoot)) || IsInside(Full(workRoot), old)) return "your work is saved in it";
        if (IsSpecial(old)) return "it isn't the app's own folder";
        if (!File.Exists(Path.Combine(old, ProgramName)) || !Directory.Exists(Path.Combine(old, "wwwroot")) || !Directory.Exists(Path.Combine(old, "problems")))
            return "it doesn't look like a copy of the app";
        if (WorkFolder.HasWork(Path.Combine(old, "work"))) return "it has saved work in it";
        var folders = Directory.GetDirectories(replacement).Select(Path.GetFileName).Append("work").Append("logs").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = Directory.GetFiles(replacement).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var other = Directory.GetDirectories(old).Select(Path.GetFileName).FirstOrDefault(d => !folders.Contains(d))
            ?? Directory.GetFiles(old).Select(Path.GetFileName).FirstOrDefault(f => !files.Contains(f) && !SystemFiles.Contains(f, StringComparer.OrdinalIgnoreCase)
                && !AppExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));
        return other is null ? null : $"it has {other} in it, which isn't part of the app";
    }

    // Home, Desktop, Documents, Downloads, the system's folders, a drive, and any folder that holds one of them.
    static bool IsSpecial(string dir)
    {
        if (Same(dir, Path.GetPathRoot(dir) ?? "")) return true;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var special = new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }
            .Select(Environment.GetFolderPath).Append(home == "" ? "" : Path.Combine(home, "Downloads")).Where(p => p != "").Select(Full);
        return special.Any(s => Same(dir, s) || IsInside(s, dir));
    }

    /// <summary>Moves the folder to the Recycle Bin or the Trash where it can, otherwise deletes it; says which.</summary>
    static string Remove(string dir)
    {
        if (OperatingSystem.IsWindows() && RecycleBin.Send(dir)) return "was moved to the Recycle Bin";
        if (OperatingSystem.IsMacOS())
        {
            try
            {
                Directory.Move(dir, Unique(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".Trash", Path.GetFileName(dir))));
                return "was moved to the Trash";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // another disk, or no access: delete it
        }
        Directory.Delete(dir, recursive: true);
        return "was deleted";
    }

    public static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    static bool Same(string a, string b) => string.Equals(Full(a), Full(b), PathCase);
    static bool IsInside(string path, string folder) => Full(path).StartsWith(Full(folder) + Path.DirectorySeparatorChar, PathCase);

    static string Unique(string path)
    {
        var candidate = path;
        for (int n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++) candidate = $"{path} ({n})";
        return candidate;
    }

    static bool CanWrite(string folder)
    {
        var probe = Path.Combine(folder, $".InterviewPractice-{Guid.NewGuid():N}.tmp");
        try { File.WriteAllText(probe, ""); File.Delete(probe); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static void TryDeleteFolder(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Windows' Recycle Bin, through the shell, with no questions or progress windows.</summary>
    static class RecycleBin
    {
        public static bool Send(string dir)
        {
            var op = new ShFileOp
            {
                Func = 3, // delete
                From = dir + '\0', // a list ending in two nulls; marshalling adds the second
                Flags = 0x0040 | 0x0010 | 0x0400 | 0x0004, // allow undo (Recycle Bin), no confirmation, no error windows, silent
            };
            return SHFileOperationW(ref op) == 0 && !op.Aborted && !Directory.Exists(dir);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShFileOp
        {
            public IntPtr Window;
            public uint Func;
            public string From;
            public string? To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
            public IntPtr NameMappings;
            public string? ProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperationW(ref ShFileOp op);
    }
}
