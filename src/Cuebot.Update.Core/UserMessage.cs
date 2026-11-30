using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Cuebot.Update;

/// <summary>For the one case in which no Cuebot is left that could say it: a message of the system's own.</summary>
public static partial class UserMessage
{
    public static void Show(string text)
    {
        if (OperatingSystem.IsWindows())
        {
            const uint warning = 0x30, setForeground = 0x10000;
            _ = MessageBox(0, text, "Cuebot", warning | setForeground);
            return;
        }
        // The text is an argument, never part of a script.
        string[][] ways = OperatingSystem.IsMacOS()
            ? [["/usr/bin/osascript", "-e", "on run argv", "-e", "display dialog (item 1 of argv) with title \"Cuebot\" buttons {\"OK\"} default button 1 with icon caution", "-e", "end run", text]]
            : [["zenity", "--warning", "--no-markup", "--title=Cuebot", "--text=" + text], ["kdialog", "--title", "Cuebot", "--sorry", text], ["notify-send", "--urgency=critical", "--app-name=Cuebot", "--", "Cuebot", text]];
        foreach (var way in ways)
        {
            try
            {
                var info = new ProcessStartInfo(way[0]) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
                foreach (var arg in way[1..]) info.ArgumentList.Add(arg);
                using var process = Process.Start(info);
                if (process is not null) return;
            }
            catch (Win32Exception) { }   // not installed
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string text, string caption, uint type);
}
