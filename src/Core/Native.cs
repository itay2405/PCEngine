using System;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)] // Windows' own libraries only: never one of the same name lying beside PCEngine, as in a downloads folder

namespace PCEngine
{
    static unsafe partial class N
    {
        [DllImport("user32")] public static extern short GetAsyncKeyState(int k); [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32")] public static extern int GetWindowThreadProcessId(IntPtr w, out int pid);
        [DllImport("kernel32", SetLastError = true)] public static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte* b, nint n, out nint got);
        [DllImport("kernel32", SetLastError = true)] public static extern bool DebugActiveProcess(int pid);
        [DllImport("kernel32", SetLastError = true)] public static extern bool DebugActiveProcessStop(int pid);
        [DllImport("kernel32")] public static extern bool DebugSetProcessKillOnExit(bool kill);
        [DllImport("kernel32", SetLastError = true)] public static extern bool WaitForDebugEvent(byte* e, uint ms);
        [DllImport("kernel32", SetLastError = true)] public static extern bool ContinueDebugEvent(int pid, int tid, uint status);
        [DllImport("kernel32", SetLastError = true)] public static extern IntPtr OpenThread(uint access, bool inherit, int tid);
        [DllImport("kernel32")] public static extern uint SuspendThread(IntPtr t);
        [DllImport("kernel32")] public static extern uint ResumeThread(IntPtr t);
        [DllImport("ntdll")] public static extern int NtSuspendProcess(IntPtr h); [DllImport("ntdll")] public static extern int NtResumeProcess(IntPtr h);
        [DllImport("kernel32", SetLastError = true)] public static extern bool GetThreadContext(IntPtr t, byte* c);
        [DllImport("kernel32", SetLastError = true)] public static extern bool SetThreadContext(IntPtr t, byte* c);
        [DllImport("kernel32", SetLastError = true)] public static extern bool Wow64GetThreadContext(IntPtr t, byte* c);
        [DllImport("kernel32", SetLastError = true)] public static extern bool Wow64SetThreadContext(IntPtr t, byte* c);
    }

    public static class Disk
    {
        /// <summary>Whether a path leads to a drive of this PC. A path out of a game, a file or an AI's question may name another computer, and Windows signs in to that one with the user's password hash as soon as it is opened.</summary>
        public static bool Here(string path)
        {
            try
            {
                return System.IO.Path.GetFullPath(path) is var p && char.IsAsciiLetter(p[0]) && p[1..].StartsWith(@":\");
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or System.IO.IOException) { return false; }
        }
        /// <summary>Puts a whole new text in place of a file, so that a crash never leaves half of one. A virus scanner or a backup may hold the old file for a moment: that is waited out.</summary>
        public static void Save(string file, string text)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            System.IO.File.WriteAllText(file + ".new", text);
            for (int i = 0; ; i++)
                try
                {
                    System.IO.File.Move(file + ".new", file, true);
                    return;
                }
                catch (Exception e) when (i < 12 && (e is System.IO.IOException or UnauthorizedAccessException)) { System.Threading.Thread.Sleep(25); }
        }
    }

    public static class Log
    {
        /// <summary>Where PCEngine keeps its files; tests point it elsewhere.</summary>
        public static string Folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCEngine");
        public static string File_ => System.IO.Path.Combine(Folder, "log.txt"); static readonly object gate = new object();
        public static void Write(string s)
        {
            try
            {
                lock (gate)
                {
                    System.IO.Directory.CreateDirectory(Folder);
                    System.IO.File.AppendAllText(System.IO.Path.Combine(Folder, "log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}\n");
                }
            }
            catch (System.IO.IOException) { }
        }
    }
}
