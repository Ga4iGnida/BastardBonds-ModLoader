using System;
using System.IO;

namespace BBSetup {
    class Program {
        static int Main(string[] args) {
            try {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string root = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(baseDir, ".."));
                string action = args.Length > 1 ? args[1].ToLowerInvariant() : "install";
                switch (action) {
                    case "verify":
                        Patcher.VerifyPayload(baseDir);
                        Console.WriteLine("OK");
                        return 0;
                    case "status":
                        Console.WriteLine(Patcher.DetectState(root).ToString());
                        return 0;
                    case "install":
                        Console.WriteLine(Patcher.Install(root, baseDir, true));
                        return 0;
                    case "apply-patchers":
                        Console.WriteLine(Patcher.Install(root, baseDir, false));
                        return 0;
                    case "remove":
                        Console.WriteLine(Patcher.Remove(root));
                        return 0;
                    default:
                        Console.Error.WriteLine("Usage: BBSetup.exe <GameDir> [install|remove|status|apply-patchers|verify]");
                        return 2;
                }
            } catch (Exception e) {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }
    }
}
