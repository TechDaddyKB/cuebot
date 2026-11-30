using System.Diagnostics;

// launch.txt: the program, then one argument per line; this program's own folder comes first.
var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "launch.txt"));
var info = new ProcessStartInfo(lines[0]) { UseShellExecute = false };
info.ArgumentList.Add("app");
info.ArgumentList.Add(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
foreach (var line in lines[1..].Concat(args)) info.ArgumentList.Add(line);
using var process = Process.Start(info)!;
process.WaitForExit();
return process.ExitCode;
