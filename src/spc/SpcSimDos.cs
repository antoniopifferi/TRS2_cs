using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    // Simulator of a realistic TRS measurement from the values in DosPage (1 detector, 1 board)
    public class SpcSimDos : Spc {
        private double _seconds;
        private double _trans; // mean transmission of the attenuator during the acquisition
        private double _sum;   // integral of the transmission (s)
        private double _start, _last, _lastTrans;   // s, start of the acquisition and last sample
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
                    if (d.File != "") throw new InvalidDataException($"Dos {d.Param}: file {d.File} needs a Loop");
                    continue;
                }
                var l = Set.Loop[d.Loop];
                double[] val = new double[l.Num];
                for (int il = 0; il < l.Num; il++) val[il] = l.Val(il);
                if (d.File != "") {
                    string path = Path.Combine(Konst.REPO_DIR, d.File + "." + d.Param);
                    if (!File.Exists(path)) throw new InvalidDataException($"Dos {d.Param}: file {path} not found");
                    var table = ReadTable(path);
                    for (int il = 0; il < l.Num; il++) {
                        int k = table.FindIndex(p => Math.Abs(p.x - val[il]) < 1e-6);
                        if (k < 0) throw new InvalidDataException($"Dos {d.Param}: value {val[il]} of LOOP{d.Loop + 1} not found in {path}");
                        val[il] = table[k].y;
                    }
                }
                _val[i] = val;
            }
        }
        protected override void CloseDev() { }
        protected override void StartDev() { _sum = 0; _start = _last = Clock.Now; _lastTrans = Run.data!.Trans(); }
        protected override void RestartDev() { StartDev(); }
        protected override void StopDev() { }
        protected override void SetTimeDev(double seconds) { _seconds = seconds; }

        // Photons are collected also while the attenuator moves: the mean is on the transmission, not on the dB. Leaves at once on Stop
        protected override void WaitDev() {
            double end = Clock.Now + _seconds;
            while (Running && Clock.Now < end) { Thread.Sleep(2); PollDev(); }
        }

        protected override void PollDev() {
            double now = Clock.Now;
            double trans = Run.data!.Trans();
            _sum += (trans + _lastTrans) / 2 * (now - _last);
            _last = now;
            _lastTrans = trans;
        }

        protected override void GetDev() {
            PollDev();
            _trans = _sum / (_last - _start);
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
            double a = k * photons * collect * TimeEff * _trans;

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
