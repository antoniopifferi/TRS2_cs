using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;

namespace TRS2 {
    // Error returned by a vendor function, with the vendor code and message (C: ErrHandler)
    public class DevError(string device, string func, int code, string message) : Exception(message) {
        public string Device = device, Func = func;
        public int Code = code;
    }

    // User abort: leaves the measurement like an error, but without pop-up
    public class AbortError() : Exception("Aborted by user") { }

    // Error handling: any error is thrown, caught once in Run.Safely, the system is put at rest, then Err.Show
    public static class Err {
        private static readonly object sync = new();

        // For vendor DLLs returning an error code (ret<0), e.g. Err.Check(HH_Initialize(...), "HYDRA", HH_GetErrorString)
        public static void Check(int ret, string device, Func<int, string> vendorMsg, [CallerMemberName] string func = "") {
            if (ret < 0) throw new DevError(device, func, ret, vendorMsg(ret));
        }

        // Log the error and show the pop-up (can be called from any thread)
        public static void Show(Exception ex) {
            Log(ex);
            Application.Current?.Dispatcher.Invoke(() =>
                MessageBox.Show(Text(ex), "TRS2 ERROR", MessageBoxButton.OK, MessageBoxImage.Error));
        }

        // Append time, short text and full stack trace to set\Error.log (never raises a new error)
        public static void Log(Exception ex) {
            try { lock (sync) File.AppendAllText(Konst.FILE_ERR, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{Text(ex)}\n{ex}\n\n"); }
            catch { }
        }

        // Text of the pop-up: Device, Function, Code (only for DevError), Message, Where
        public static string Text(Exception ex) {
            string s = ex is DevError d ? $"Device = {d.Device}\nFunction = {d.Func}\nCode = {d.Code}\n" : $"Error = {ex.GetType().Name}\n";
            return s + $"Message = {ex.Message}\nWhere = {Where(ex)}";
        }

        // First TRS2 method of the stack trace, i.e. where the error was raised in our code
        private static string Where(Exception ex) {
            foreach (var f in new StackTrace(ex, true).GetFrames()) {
                var m = f.GetMethod();
                if (m?.DeclaringType?.Namespace != "TRS2") continue;
                int line = f.GetFileLineNumber();
                return $"{m.DeclaringType!.Name}.{m.Name}" + (line > 0 ? $", line {line}" : "");
            }
            return "unknown";
        }
    }
}
