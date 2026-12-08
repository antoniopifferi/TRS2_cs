using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    // Test device that simulates a realistic TRS measurement from the values in DosPage (1 detector, 1 board)
    public class SpcDos : Spc {
        private double _seconds;
        private TypeData[] _staging = [];
        private double[][] _val = []; // values of each Dos row: 1 value (Loop NONE) or one per loop step

        // Each Dos row: Loop NONE -> Value; Loop + no File -> loop value; Loop + File -> value read from repo\File.Param
        protected override void InitDev() {
            _staging = new TypeData[Set.Spc.NumBins];
            _val = new double[Set.Dos.Length][];
            for (int i = 0; i < Set.Dos.Length; i++) {
                var d = Set.Dos[i];
                _val[i] = [d.Value];
                if (d.Loop < 0) {
                    if (d.File != "") { Error($"Dos {d.Param}: file {d.File} needs a Loop"); return; }
                    continue;
                }
                var l = Set.Loop[d.Loop];
                double[] val = new double[l.Num];
                for (int il = 0; il < l.Num; il++) val[il] = l.First + il * l.Delta;
                if (d.File != "") {
                    string path = Path.Combine(Konst.REPO_DIR, d.File + "." + d.Param);
                    if (!File.Exists(path)) { Error($"Dos {d.Param}: file {path} not found"); return; }
                    var table = ReadTable(path);
                    for (int il = 0; il < l.Num; il++) {
                        int k = table.FindIndex(p => Math.Abs(p.x - val[il]) < 1e-6);
                        if (k < 0) { Error($"Dos {d.Param}: value {val[il]} of LOOP{d.Loop + 1} not found in {path}"); return; }
                        val[il] = table[k].y;
                    }
                }
                _val[i] = val;
            }
        }
        protected override void CloseDev() { }
        protected override void StartDev() { }
        protected override void StopDev() { }
        protected override void SetTimeDev(double seconds) { _seconds = seconds; }
        protected override void WaitDev() { System.Threading.Thread.Sleep((int)(_seconds * 1000)); }

        protected override void GetDev() {
            double binWidth = Set.Spc.BinWidth; // ps
            double rho = Get("Rho"); // cm
            double mua = Get("Mua"); // cm-1
            double mus = Get("Mus"); // cm-1 (reduced)
            double v = Konst.TEST_V; // cm/ps
            double z0 = 1.0 / mus; // cm

            // A = K * Power * Responsivity * AcqTime
            double k = z0 * Math.Pow(3.0 * mus / (4.0 * Math.PI * v), 1.5); // R(rho,t) = k * t^-5/2 * exp(...) [cm-2 ps-1]
            double photons = Get("Power") * 1e-3 * Get("Lambda") * 1e-9 / (Konst.PLANCK * Konst.C_LIGHT); // mW -> photons/s
            double collect = Get("Responsivity") * 1e-2 / Math.PI; // mm2 sr -> cm2, Lambertian radiance R/pi
            double a = k * photons * collect * _seconds;

            for (int ib = 0; ib < _staging.Length; ib++) {
                double t = (ib + 0.5) * binWidth;
                double mean = a * binWidth * Math.Pow(t, -2.5) * Math.Exp(-mua * v * t - 3.0 * mus * (rho * rho + z0 * z0) / (4.0 * v * t));
                _staging[ib] = Poisson(mean);
            }
        }

        protected override void CopyDev(Span<TypeData> destination) {
            _staging.AsSpan().CopyTo(destination);
        }

        protected override void ClearDev() {
            _staging.AsSpan().Clear();
        }

        // Current value of a Dos row: index 0 if it has a single value, else the actual step of its loop
        private double Get(string param) {
            int i = Array.FindIndex(Set.Dos, d => d.Param == param);
            double[] v = _val[i];
            return v[v.Length == 1 ? 0 : Set.Loop[Set.Dos[i].Loop].Actual];
        }

        // Read the numeric (x, y) rows of a 2-column file, skipping the header
        private static List<(double x, double y)> ReadTable(string path) {
            var table = new List<(double x, double y)>();
            foreach (string row in File.ReadLines(path)) {
                string[] f = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length >= 2 && double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                                  && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                    table.Add((x, y));
            }
            return table;
        }

        // Show the error and abort the measurement
        private static void Error(string message) {
            Run.Abort = true;
            Application.Current.Dispatcher.Invoke(() => MessageBox.Show(message, "SpcDos", MessageBoxButton.OK, MessageBoxImage.Error));
        }

        // Poisson sample: exact (Knuth) for small mean, Gaussian approximation for large mean
        private static TypeData Poisson(double mean) {
            if (mean < 30) {
                double l = Math.Exp(-mean), p = 1.0;
                int n = -1;
                do { n++; p *= Random.Shared.NextDouble(); } while (p > l);
                return (TypeData)n;
            }
            double g = Math.Sqrt(-2.0 * Math.Log(1.0 - Random.Shared.NextDouble())) * Math.Cos(2.0 * Math.PI * Random.Shared.NextDouble());
            return (TypeData)Math.Clamp(Math.Round(mean + Math.Sqrt(mean) * g), 0, TypeData.MaxValue);
        }
    }
}
