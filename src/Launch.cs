using System.Diagnostics;

namespace BradleysApps;

/// <summary>
/// Opens Cadence when the install is done. It is started apart from the installer (by the shell, so it lives on when
/// the installer closes), and as the person signed in to Windows: an installer someone ran as administrator hands the
/// start to Explorer, which runs it at the normal level, so Cadence never runs elevated. Then it waits a little for a
/// Cadence from that install to show up.
/// </summary>
public static class Launch
{
    /// <summary>How long Cadence gets to show up after the start.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Starts <paramref name="exe"/> and waits for a program named <paramref name="processName"/> from
    /// <paramref name="folder"/>. True once it is there; false when it didn't start or never showed up.
    /// <paramref name="viaShell"/> forces the Explorer route (for a test); otherwise it is used only when elevated.
    /// </summary>
    public static async Task<bool> Start(string exe, string folder, string processName, bool viaShell = false, CancellationToken ct = default)
    {
        var elevated = Environment.IsPrivilegedProcess;
        var shell = elevated || viaShell;
        Log.Write($"open {exe}: {(shell ? $"through Explorer{(elevated ? " (the installer is elevated)" : "")}" : "directly")}");
        try
        {
            if (shell)
            {
                // Explorer runs as the signed-in person at the normal level: what it starts is not elevated,
                // and not the installer's child
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Process.Start(new ProcessStartInfo(explorer) { ArgumentList = { exe }, UseShellExecute = false, WorkingDirectory = folder })?.Dispose();
            }
            else Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = folder })?.Dispose();
        }
        catch (Exception e)
        {
            Log.Write($"open {exe}: {e.Message}");
            return false;
        }
        var until = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < until)
        {
            if (RunningFrom(folder, processName) is { } pid) { Log.Write($"open {exe}: running (process {pid})"); return true; }
            await Task.Delay(250, ct);
        }
        Log.Write($"open {exe}: nothing from {folder} showed up in {Patience.TotalSeconds:0} seconds");
        return false;
    }

    /// <summary>A process named <paramref name="processName"/> whose program is in <paramref name="folder"/> (only ones it can read count).</summary>
    public static int? RunningFrom(string folder, string processName)
    {
        var inside = folder.TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcessesByName(processName))
        {
            try
            {
                if (p.MainModule?.FileName is { } path && path.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) return p.Id;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return null;
    }
}

/// <summary>
/// --open-test &lt;folder&gt;: no window. Puts a stand-in "Cadence" (a copy of Windows' Character Map) in the folder and opens
/// it the way Open does, once directly and once through Explorer (the route an elevated installer takes). Never touches
/// the Cadence on this PC. Prints each started process id and leaves them running, so a caller can see they outlive this
/// program (and close them). Exit code 0 when both showed up.
/// </summary>
public static class OpenTest
{
    public static int Run(string folder)
    {
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        var exe = Path.Combine(folder, "Cadence.exe");
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        File.Copy(Path.Combine(system, "charmap.exe"), exe, true);
        // its words live in a .mui beside it; without it the copy may not open
        var mui = Path.Combine(system, "en-US", "charmap.exe.mui");
        if (File.Exists(mui)) { Directory.CreateDirectory(Path.Combine(folder, "en-US")); File.Copy(mui, Path.Combine(folder, "en-US", "Cadence.exe.mui"), true); }
        Console.WriteLine($"open test in {folder}, this program elevated: {Environment.IsPrivilegedProcess}");
        var failures = 0;
        foreach (var viaShell in new[] { false, true })
        {
            if (Launch.RunningFrom(folder, "Cadence") is { } left) { try { Process.GetProcessById(left).Kill(); } catch { } Thread.Sleep(500); }
            var ok = Launch.Start(exe, folder, "Cadence", viaShell).GetAwaiter().GetResult();
            var pid = Launch.RunningFrom(folder, "Cadence");
            Console.WriteLine($"  {(viaShell ? "through Explorer" : "directly")}: {(ok ? $"started, process {pid}" : "DID NOT START")}");
            if (!ok) failures++;
            if (ok && !viaShell) { try { Process.GetProcessById(pid!.Value).Kill(); } catch { } Thread.Sleep(500); }
        }
        // a made-up folder with nothing in it: must come back false, not hang
        var none = Path.Combine(folder, "nothing-here");
        Directory.CreateDirectory(none);
        var missing = Launch.Start(Path.Combine(none, "Cadence.exe"), none, "Cadence").GetAwaiter().GetResult();
        Console.WriteLine($"  a missing Cadence: {(missing ? "WRONGLY counted as started" : "not started, as it should")}");
        if (missing) failures++;
        Console.WriteLine(failures == 0 ? "open test passed" : $"open test: {failures} failure(s)");
        return failures == 0 ? 0 : 1;
    }
}
