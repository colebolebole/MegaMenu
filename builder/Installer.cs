// MegaMenuSetup.exe: installs the ready-built mod, BepInEx if it is missing, and MegaMenuBuilder.exe.
// Options for scripts: --silent, --uninstall, --game <folder>. Silent mode returns 0 on success.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("MegaMenu Setup")]

static class Installer
{
    [STAThread]
    static int Main(string[] args)
    {
        string game = null;
        var i = Array.IndexOf(args, "--game");
        if (i >= 0 && i + 1 < args.Length) game = args[i + 1];
        if (game == null) game = Common.FindGame();

        if (args.Contains("--silent"))
        {
            try
            {
                if (args.Contains("--uninstall")) Uninstall(game); else Install(game, _ => { });
                return 0;
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "MegaMenuSetup-error.txt"), e.Message);
                return 1;
            }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SetupWindow(game));
        return 0;
    }

    static void Check(string game)
    {
        if (!Common.IsGame(game)) throw new Exception("Megabonk was not found in this folder. You need your own copy of the game, installed through Steam.");
        if (Common.GameRunning) throw new Exception("Megabonk is running. Close it first.");
    }

    /// Returns the text to show when done.
    public static string Install(string game, Action<string> status)
    {
        Check(game);
        if (!Common.HasBepInEx(game))
        {
            var temp = Path.Combine(Path.GetTempPath(), "MegaMenuSetup");
            var zip = Common.BepInExZip(temp, () => status("Downloading BepInEx..."), p => status("Downloading BepInEx... " + p + "%"));
            status("Installing BepInEx...");
            Common.Extract(zip, game);
            Directory.Delete(temp, true);
        }
        Common.TurnOffConsole(game);

        status("Installing MegaMenu...");
        Write("MegaMenu.dll", Common.PluginFolder(game));
        Write("MegaMenuBuilder.exe", Path.Combine(game, "MegaMenu"));

        var done = "MegaMenu is installed. Start Megabonk from Steam and press F1.\nThe first start can take a minute or two.";
        if (!Common.Hash(Path.Combine(game, "GameAssembly.dll"), SHA256.Create()).Equals(Text("game.txt"), StringComparison.OrdinalIgnoreCase))
            done += "\n\nYour game is a different version than this release was built for. If the menu does not work, run MegaMenuBuilder.exe in the MegaMenu folder inside the game folder.";
        return done;
    }

    public static string Uninstall(string game)
    {
        Check(game);
        foreach (var folder in new[] { Common.PluginFolder(game), Path.Combine(game, "MegaMenu") })
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        return "MegaMenu was removed. BepInEx and other mods were left in place.";
    }

    static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    static string Text(string name) { using (var r = new StreamReader(Resource(name))) return r.ReadToEnd().Trim(); }

    static void Write(string name, string folder)
    {
        Directory.CreateDirectory(folder);
        using (var from = Resource(name))
        using (var to = File.Create(Path.Combine(folder, name))) from.CopyTo(to);
    }
}

class SetupWindow : Form
{
    readonly TextBox _folder = new TextBox { Left = 20, Top = 148, Width = 390 };
    readonly Button _browse = new Button { Left = 418, Top = 146, Width = 82, Height = 27, Text = "Browse..." };
    readonly Button _install = new Button { Left = 290, Top = 262, Width = 100, Height = 32, Text = "Install" };
    readonly Button _uninstall = new Button { Left = 400, Top = 262, Width = 100, Height = 32, Text = "Uninstall" };
    readonly Label _status = new Label { Left = 20, Top = 184, Width = 480, Height = 72 };

    public SetupWindow(string game)
    {
        Text = "MegaMenu Setup 1.0.0";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(520, 310);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        Controls.Add(new Label { Left = 20, Top = 14, Width = 480, Height = 32, Text = "MegaMenu for Megabonk", Font = new Font("Segoe UI Semibold", 15f) });
        Controls.Add(new Label
        {
            Left = 20, Top = 50, Width = 480, Height = 72,
            Text = "You need your own copy of Megabonk, installed through Steam. The game is not included.\n"
                 + "Unofficial fan project for educational purposes. Megabonk is by vedinad and Dani."
        });
        Controls.Add(new Label { Left = 20, Top = 126, Width = 480, Height = 20, Text = "Megabonk folder:" });
        Controls.AddRange(new Control[] { _folder, _browse, _status, _install, _uninstall });
        AcceptButton = _install;

        _folder.Text = game ?? "";
        _status.Text = game == null ? "Megabonk was not found. Choose its folder."
            : Common.HasBepInEx(game) ? "Ready to install."
            : "Ready to install. This also downloads BepInEx, the mod loader (40 MB), from builds.bepinex.dev.";

        _browse.Click += (s, e) =>
        {
            using (var d = new FolderBrowserDialog { Description = "Choose the Megabonk folder", SelectedPath = _folder.Text })
                if (d.ShowDialog(this) == DialogResult.OK) _folder.Text = d.SelectedPath;
        };
        _install.Click += (s, e) => Start(folder => Installer.Install(folder, Show));
        _uninstall.Click += (s, e) =>
        {
            if (MessageBox.Show(this, "Remove MegaMenu?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Start(Installer.Uninstall);
        };
    }

    void Show(string text) { if (IsHandleCreated) BeginInvoke((Action)(() => _status.Text = text)); }

    async void Start(Func<string, string> work)
    {
        var folder = _folder.Text.Trim();
        SetBusy(true);
        string result;
        try { result = await Task.Run(() => work(folder)); }
        catch (UnauthorizedAccessException) { result = "Windows did not allow changes in this folder. Right-click the installer and choose Run as administrator."; }
        catch (Exception e) { result = e.Message; }
        SetBusy(false);
        _status.Text = result;
    }

    void SetBusy(bool busy)
    {
        _folder.Enabled = _browse.Enabled = _install.Enabled = _uninstall.Enabled = !busy;
        ControlBox = !busy; // closing halfway would leave a partial install
        UseWaitCursor = busy;
    }
}
