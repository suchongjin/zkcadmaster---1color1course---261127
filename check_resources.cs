using System;
using System.Reflection;
class P {
    static int Main() {
        try {
            var exePath = @"d:\ZKCAD\zkcadmaster_20260720\WarpKnittingCAD\bin\x64\Debug\ZKCAD.exe";
            if (!System.IO.File.Exists(exePath)) {
                Console.WriteLine("EXE not found: " + exePath);
                return 1;
            }
            var asm = Assembly.LoadFrom(exePath);
            var names = asm.GetManifestResourceNames();
            Console.WriteLine("=== All Resources ===");
            foreach (var n in names) {
                Console.WriteLine(n);
            }
            Console.WriteLine("=====================");
            bool found = false;
            foreach (var n in names) {
                if (n.IndexOf("chinese", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("language", StringComparison.OrdinalIgnoreCase) >= 0) {
                    Console.WriteLine("FOUND: " + n);
                    found = true;
                }
            }
            if (!found) {
                Console.WriteLine("NOT FOUND: No Chinese or Language resources in assembly!");
            }
            return 0;
        } catch (Exception ex) {
            Console.WriteLine("ERROR: " + ex.GetType().Name + ": " + ex.Message);
            if (ex.InnerException != null) {
                Console.WriteLine("Inner: " + ex.InnerException.Message);
            }
            return 2;
        }
    }
}
