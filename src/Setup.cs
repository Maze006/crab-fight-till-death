// The one-click installer. It carries the app and its trained brains inside
// itself, puts them in the person's own programs folder (no administrator
// needed), adds shortcuts, and starts the fight. Run again it updates, keeping
// what the crabs have learned; run with /uninstall it takes everything away.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup
{
    const string Name = "Crab Fight", App = Name + ".exe", Remover = "Uninstall.exe", Brains = "fighters.dat";
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\CrabFight";
    // Everything this puts in its folder, or the app writes there: all that uninstalling deletes.
    static readonly string[] Files = { App, Brains, Brains + ".new", "settings.txt" };

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);

    [STAThread]
    static int Main(string[] args)
    {
        // /dir=FOLDER installs somewhere else, by itself: no shortcuts, no entry in Settings, nothing started.
        string elsewhere = args.Where(a => a.StartsWith("/dir=")).Select(a => a.Substring(5)).FirstOrDefault();
        bool isQuiet = args.Contains("/quiet") || elsewhere != null;
        string home = elsewhere ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        try
        {
            if (args.Contains("/uninstall")) Uninstall(home, elsewhere == null, isQuiet);
            else Install(home, elsewhere == null, isQuiet);
            return 0;
        }
        catch (Exception e)
        {
            if (!isQuiet) MessageBox.Show(e.Message, Name + " setup could not finish", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static void Install(string home, bool isWhole, bool isQuiet)
    {
        if (isWhole) StopApp();
        Directory.CreateDirectory(home);
        Unpack(App, Path.Combine(home, App));
        // Upgrade to the bundled brains if this computer has none yet or fewer lessons;
        // keep local brains that have already trained further.
        string brainFile = Path.Combine(home, Brains);
        int have = -1, bundled = TaughtIn(Assembly.GetExecutingAssembly().GetManifestResourceStream(Brains));
        if (File.Exists(brainFile)) using (var s = File.OpenRead(brainFile)) have = TaughtIn(s);
        if (have < bundled) Unpack(Brains, brainFile);
        string me = Assembly.GetExecutingAssembly().Location, remover = Path.Combine(home, Remover);
        if (!string.Equals(me, remover, StringComparison.OrdinalIgnoreCase)) File.Copy(me, remover, true);
        if (!isWhole) return;

        foreach (string link in Links()) Link(link, Path.Combine(home, App), home);
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key))
        {
            key.SetValue("DisplayName", Name);
            key.SetValue("DisplayIcon", Path.Combine(home, App));
            key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            key.SetValue("Publisher", "Maze006");
            key.SetValue("InstallLocation", home);
            key.SetValue("UninstallString", "\"" + remover + "\" /uninstall");
            key.SetValue("QuietUninstallString", "\"" + remover + "\" /uninstall /quiet");
            key.SetValue("NoModify", 1);
            key.SetValue("NoRepair", 1);
        }
        if (!isQuiet) Process.Start(Path.Combine(home, App));
    }

    static void Uninstall(string home, bool isWhole, bool isQuiet)
    {
        if (!isQuiet && MessageBox.Show("Remove " + Name + " and everything the crabs have learned?", Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        if (isWhole)
        {
            StopApp();
            foreach (string link in Links()) File.Delete(link);
            Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        }
        foreach (string file in Files) File.Delete(Path.Combine(home, file));
        // A program cannot delete itself while it runs, so the last step waits for it to end.
        // The folder goes only if it is empty: anything someone else put there stays.
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + Path.Combine(home, Remover) + "\" & rmdir \"" + home + "\"")
        {
            CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath()
        });
        if (!isQuiet) MessageBox.Show(Name + " has been removed.", Name);
    }

    static string[] Links()
    {
        return new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), Name + ".lnk")).ToArray();
    }

    static int TaughtIn(Stream s)
    {
        if (s == null) return -1;
        var b = new byte[12];
        int got = 0;
        using (s)
        {
            while (got < 12)
            {
                int n = s.Read(b, got, 12 - got);
                if (n <= 0) return -1;
                got += n;
            }
        }
        int magic = BitConverter.ToInt32(b, 0);
        int taught = BitConverter.ToInt32(b, 8);
        return magic == 0x43524233 || magic == 0x43524234 || magic == 0x43524235 ? taught : -1;
    }

    static void Unpack(string name, string path)
    {
        using (Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (FileStream to = File.Create(path)) from.CopyTo(to);
    }

    static void Link(string path, string target, string folder)
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(type);
        object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
        Action<string, string> set = (what, value) => link.GetType().InvokeMember(what, BindingFlags.SetProperty, null, link, new object[] { value });
        set("TargetPath", target);
        set("WorkingDirectory", folder);
        set("Description", "Two crabs fight across your screen");
        link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
    }

    // Presses the app's own stop button, and waits for it to close.
    static void StopApp()
    {
        IntPtr button = FindWindow(null, "Stop Crab Fight");
        if (button == IntPtr.Zero) return;
        var at = new IntPtr(20 << 16 | 40);
        PostMessage(button, 0x201, new IntPtr(1), at);
        PostMessage(button, 0x202, IntPtr.Zero, at);
        for (int k = 0; k < 60; k++)
        {
            Mutex running;
            if (!Mutex.TryOpenExisting("CrabFight.OneAtATime", out running)) return;
            running.Dispose();
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("Crab Fight is still running. Click its red STOP button, then try again.");
    }
}
