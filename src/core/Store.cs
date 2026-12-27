using System.IO;
using System.Runtime.InteropServices;

namespace TRS2 {
    public static class Store {
        private static byte[] header = new byte[Konst.HEAD_LEN];
        public static string DataPath = string.Empty; // full path to data file
        private static FileStream? datafileobj;

        // Open the data file. If the user chooses not to save (Save off, Cancel, no valid name) go on without file.
        // Any error in creating the file is thrown and aborts the measurement.
        public static void Init() {
            var store = Set.Store;
            DataPath = Path.Combine(store.Fdir,$"{store.Prefix}{store.Tag:D4}.{store.Fext.TrimStart('.')}");
            if (!store.Save) return;
            if (File.Exists(DataPath)) {
                string? path = Display.AskFile(DataPath);
                if (path == null) { Display.Text("File NOT saved"); return; }
                DataPath = path;
                }
            CompileHead();
            datafileobj = new FileStream(DataPath,FileMode.Create,FileAccess.Write,FileShare.Read);
            datafileobj.Write(header);
            Display.Text("Initialised File: " + DataPath);
            }

        public static void Save() {
            var data = Run.data;
            var file = datafileobj;
            if (data is null || file is null) return;
            file.Write(MemoryMarshal.AsBytes(data.Archive.AsSpan()));
            }

        public static void Close() {
            datafileobj?.Close();
            datafileobj = null;
            }

        private static void CompileHead() {
            Array.Clear(header);
            BitConverter.GetBytes((Int16)(-Konst.HEAD_VER_DUE)).CopyTo(header, 0);
            BitConverter.GetBytes((Int16)Konst.HEAD_VER_GEN).CopyTo(header, 2);
            BitConverter.GetBytes((Int32)Konst.HEAD_IS_SUB).CopyTo(header, 4);
            BitConverter.GetBytes((Int32)Konst.HEAD_VER_SUB_UNO).CopyTo(header, 8);
            }
        }
    }
