namespace Practice;

/// <summary>
/// For the downloaded version: where your work is saved. It's one folder per user, outside the app's folder, so a
/// new version finds it without copying anything: Documents\InterviewPractice on Windows, ~/InterviewPractice on
/// Mac and Linux (on a Mac, Documents would ask for permission). Versions up to 1.5 kept it in a "work" folder next
/// to the program; the first start of a newer version finds the newest such folder nearby and copies it over.
/// The old copy is left as it was.
/// </summary>
public static class WorkFolder
{
    public const string FolderName = "InterviewPractice";
    static readonly string[] Programs = ["InterviewPractice.exe", "InterviewPractice"];

    /// <summary>The folder the work was copied from at this start, if it was.</summary>
    public static string? CopiedFrom { get; private set; }

    public static string Fixed()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(OperatingSystem.IsWindows() && documents != "" ? documents : home, FolderName);
    }

    /// <summary>The work folder for the downloaded version, with the work from an older copy the first time.</summary>
    public static string Prepare()
    {
        var root = Fixed();
        if (HasWork(root)) return root;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var app = Path.GetFullPath(AppContext.BaseDirectory);
        // Next to this program (unzipped over an old copy), the folders around it, and where zips usually end up.
        List<string> places = [app, Path.GetDirectoryName(app.TrimEnd(Path.DirectorySeparatorChar)) ?? app];
        if (Directory.GetParent(places[1])?.FullName is { } up) places.Add(up);
        if (OperatingSystem.IsWindows())
            places.AddRange([Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)]);
        if (FindOld(places, depth: 3) is { } old)
        {
            Copy(old, root);
            CopiedFrom = old;
        }
        return root;
    }

    /// <summary>Saved work: anything besides the log files.</summary>
    public static bool HasWork(string dir) =>
        Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(e => Path.GetFileName(e) != "logs");

    /// <summary>
    /// The "work" folder of an older copy of the app (a folder with the program and its work), searching each place
    /// a few folders down. With several copies, the one changed most recently.
    /// </summary>
    public static string? FindOld(IEnumerable<string> places, int depth)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        int visited = 0;
        var queue = new Queue<(string Dir, int Depth)>(places.Where(Directory.Exists).Select(p => (Path.GetFullPath(p), 0)));
        while (queue.Count > 0 && visited < 5000) // a full Downloads folder shouldn't slow the start down
        {
            var (dir, level) = queue.Dequeue();
            if (!seen.Add(dir)) continue;
            visited++;
            try
            {
                var work = Path.Combine(dir, "work");
                if (Programs.Any(p => File.Exists(Path.Combine(dir, p))) && HasWork(work)) found.Add(work);
                if (level < depth)
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                        if (Path.GetFileName(sub) is not ("work" or "wwwroot" or "problems" or "questions" or "solutions" or "node_modules") &&
                            !new DirectoryInfo(sub).Attributes.HasFlag(FileAttributes.ReparsePoint))
                            queue.Enqueue((sub, level + 1));
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        }
        return found.OrderByDescending(LastChange).FirstOrDefault();
    }

    static DateTime LastChange(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max();

    /// <summary>Copies the work, without the log files, into an empty folder.</summary>
    public static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            if (relative.Split(Path.DirectorySeparatorChar)[0] == "logs") continue;
            var target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: false);
        }
    }
}
