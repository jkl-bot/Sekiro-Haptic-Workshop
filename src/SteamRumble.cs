using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Steam launch option: "<mod folder>\Full\SteamRumble.exe" %command%
// Sekiro has no default arguments. The original executable is a sanity check
// only. The existing mod launcher starts the game exactly once through me3.
internal static class SteamRumble
{
    private static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;

    private static void Note(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Dir, "steam-launch.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message +
                Environment.NewLine, new UTF8Encoding(true));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void Validate(string[] args, bool check)
    {
        int offset = check ? 1 : 0;
        if (args.Length != offset + 1 ||
            !String.Equals(Path.GetFileName(args[offset]), "sekiro.exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(args[offset]))
            throw new InvalidOperationException("没有收到《只狼》的游戏路径。请检查启动选项末尾的 %command% 是否完整。");
        string id = Environment.GetEnvironmentVariable("SteamAppId");
        if (!String.IsNullOrEmpty(id) && id != "814380")
            throw new InvalidOperationException("此启动器仅适用于 Steam 版《只狼》。");
        foreach (string relative in new [] {
            "Rumble.exe", "Rumble.ini", "full.me3", @"data\chr\c0000.anibnd.dcx",
            @"data\param\gameparam\gameparam.parambnd.dcx", @"..\runtime\me3-v0.14.0\bin\me3.exe" })
            if (!File.Exists(Path.Combine(Dir, relative)))
                throw new FileNotFoundException("震动 Mod 缺少文件 " + relative);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool check = args.Length > 0 && args[0] == "--check";
        try
        {
            Validate(args, check);
            bool first;
            using (var instance = new Mutex(true, check ? null : @"Local\SekiroRumble_Steam_814380", out first))
            {
                if (!first) return 0;
                if (!check && Process.GetProcessesByName("sekiro").Length != 0)
                    return 0;
                var start = new ProcessStartInfo(Path.Combine(Dir, "Rumble.exe"), check ? "--test" : "--launch");
                start.WorkingDirectory = Dir;
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                using (var child = Process.Start(start))
                {
                    if (!check) Note("Steam 已传入 sekiro.exe，启动完整版，PID=" + child.Id);
                    child.WaitForExit();
                    if (child.ExitCode != 0)
                        throw new InvalidOperationException("震动程序退出，代码 " + child.ExitCode + "。请查看 Full\\latest.log。");
                    if (!check) Note("完整版已正常结束。");
                    return 0;
                }
            }
        }
        catch (Exception error)
        {
            if (!check)
            {
                Note(error.Message);
                MessageBox.Show(error.Message + "\n\n如需临时使用原版，可清空 Steam 中《只狼》的启动选项。",
                    "只狼手柄震动", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return 1;
        }
    }
}
