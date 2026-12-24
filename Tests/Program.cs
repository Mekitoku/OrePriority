using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

internal static class Program
{
    private static int _failed;

    private static int Main()
    {
        string bin64 = GetMetadata("Bin64");
        // The game folder has the DLLs in the versions that belong together.
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            string file = Path.Combine(bin64, new AssemblyName(args.Name).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        Run(bin64);
        Console.WriteLine(_failed == 0 ? "All tests passed" : _failed + " tests failed");
        return _failed == 0 ? 0 : 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string bin64)
    {
        SharedTests.Run();
        ScriptTests.Run(bin64, File.ReadAllText(GetMetadata("Script")));
    }

    private static string GetMetadata(string key)
    {
        return typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value;
    }

    public static void Check(string name, bool ok, object details = null)
    {
        if (!ok)
            _failed++;
        Console.WriteLine((ok ? "ok      " : "FAILED  ") + name + (ok || details == null ? "" : "  ->  " + details));
    }
}
