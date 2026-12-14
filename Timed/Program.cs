using System.Security.Cryptography;
using System.Text;
using Timed.Core;
using Timed.Core.Data;
using Timed.Forms;

namespace Timed;

internal static class Program
{
    /// <summary>
    /// --data and a folder keeps the database somewhere other than %APPDATA%\Timed. --tray opens without a window, which
    /// is how Windows starts it.
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);

        int data = Array.IndexOf(args, "--data");
        bool usualFolder = data < 0 || data + 1 >= args.Length;
        string folder = Path.GetFullPath(usualFolder
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Timed")
            : args[data + 1]);

        // The database lives in memory, so a second copy of the app would overwrite the first one's work.
        // Opening it again brings the first window back instead.
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..16];
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Timed-{key}", out bool first);
        if (!first)
        {
            show.Set();
            return;
        }

        TimedStore store;
        try
        {
            store = new TimedStore(folder);
        }
        catch (Exception ex)
        {
            string path = Path.Combine(folder, TimedStore.FileName);
            MessageBox.Show($"Couldn't open {path}.\n\n{ex.Message}\n\nThe save before last is next to it, as {TimedStore.FileName}.bak.",
                "Timed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using (store)
        {
            using var form = new MainForm(store, new Tracker(store, TimeProvider.System), folder, usualFolder, args.Contains("--tray"));
            ThreadPool.RegisterWaitForSingleObject(show, (_, _) => form.ShowFromAnotherThread(), null, Timeout.Infinite, false);
            Application.Run(form);
        }
    }
}
