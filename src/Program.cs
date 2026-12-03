using Practice;

// One program, several modes:
//   (none)  local: the site and your code on this computer, for the downloaded version; opens the browser
//   web     the site, in Docker; your code runs in the runner container
//   runner  compiles and judges code; runs in a container without internet
//   child   started per run, to execute the submitted code
//   verify  checks that reference solutions pass and known-bad ones fail
//   mcp     the AI tutor tools over stdio, for agents such as Claude Desktop
switch (args.FirstOrDefault())
{
    case null or "local": WebApp.Run(local: true, args.Skip(1).ToArray()); return 0;
    case { } option when option.StartsWith("--"): WebApp.Run(local: true, args); return 0; // options only, such as --no-browser
    case "web": WebApp.Run(local: false, args[1..]); return 0;
    case "runner": RunnerApp.Run(); return 0;
    case "child": return Child.Run();
    case "verify": return await Verify.RunAsync(args.ElementAtOrDefault(1) ?? "/verify");
    case "mcp": await Tutor.RunStdioAsync(args[1..]); return 0;
    default:
        Console.Error.WriteLine("Usage: InterviewPractice [local|web|runner|verify|mcp]");
        return 1;
}
