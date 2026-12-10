using Practice;

// One program, several modes:
//   (none)  local: the site and your code on this computer, for the downloaded version; opens the browser
//   web     the site, in Docker; your code runs in the runner container
//   runner  compiles and judges code; runs in a container without internet
//   child   started per run, to execute the submitted code
//   verify  checks that reference solutions pass and known-bad ones fail
//   mcp     the AI tutor tools over stdio, for agents such as Claude Desktop
// The downloaded Windows program has no console window (see Web/DesktopWindow.cs); options that keep it running
// with no page to close get one, so it can be stopped.
static int Local(string[] options)
{
    DesktopWindow.Init(keepWindow: options.Contains("--no-browser") || options.Contains("--keep-running"));
    return WebApp.Run(local: true, options);
}

switch (args.FirstOrDefault())
{
    case null or "local": return Local(args.Skip(1).ToArray());
    case { } option when option.StartsWith("--"): return Local(args); // options only, such as --no-browser
    case "web": return WebApp.Run(local: false, args[1..]);
    case "runner": RunnerApp.Run(); return 0;
    case "child": return Child.Run();
    case "verify": return await Verify.RunAsync(args.ElementAtOrDefault(1) ?? "/verify");
    case "mcp": await Tutor.RunStdioAsync(args[1..]); return 0;
    default:
        DesktopWindow.Init(keepWindow: false);
        Console.Error.WriteLine("Usage: InterviewPractice [local|web|runner|verify|mcp]");
        return 1;
}
