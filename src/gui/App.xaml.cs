using System;
using System.Windows;
using System.Windows.Controls;

namespace TRS2 {
    public partial class App : Application {
        public App() {
            // Safety net for errors outside Run (e.g. GUI events): show and log them instead of closing TRS2
            DispatcherUnhandledException += (s, e) => { Err.Show(e.Exception); e.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Err.Log((Exception)e.ExceptionObject);
        }
    }

    /// <summary>
    /// A compact label/value row for a single-object parameter group.
    /// Its complete visual format is defined once in App.xaml.
    /// </summary>
    public class ParmRow : HeaderedContentControl { }
}
