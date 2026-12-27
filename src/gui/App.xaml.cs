using Microsoft.VisualBasic;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace TRS2 {
    public partial class App : Application {
        public App() {
            // Pop-ups asked by the core: opened on the GUI thread, the worker waits for the answer
            Display.ErrorRequested += text => Dispatcher.Invoke(() => MessageBox.Show(text, "TRS2 ERROR", MessageBoxButton.OK, MessageBoxImage.Error));
            Display.FileRequested += path => Dispatcher.Invoke(() => AskFile(path));
            // Safety net for errors outside Run (e.g. GUI events): show and log them instead of closing TRS2
            DispatcherUnhandledException += (s, e) => { Err.Show(e.Exception); e.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Err.Log((Exception)e.ExceptionObject);
        }

        // Ask until the file is free or the user accepts to overwrite; null = go on without saving
        private static string? AskFile(string path) {
            while (File.Exists(path)) {
                var answer = MessageBox.Show($"File already exists:\n{path}\n\nOverwrite?", "TRS2", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Yes) return path;
                if (answer != MessageBoxResult.No) return null;
                string name = Interaction.InputBox("Enter the new filename without directory or extension:", "TRS2", Path.GetFileNameWithoutExtension(path));
                if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || Path.HasExtension(name)) return null;
                path = Path.Combine(Path.GetDirectoryName(path)!, name + Path.GetExtension(path));
            }
            return path;
        }
    }

    /// <summary>
    /// A compact label/value row for a single-object parameter group.
    /// Its complete visual format is defined once in App.xaml.
    /// </summary>
    public class ParmRow : HeaderedContentControl { }
}
